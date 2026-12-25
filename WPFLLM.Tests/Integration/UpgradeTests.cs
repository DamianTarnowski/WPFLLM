using System.Text.Json;
using Microsoft.Data.Sqlite;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using WPFLLM.Models;
using WPFLLM.Services;

namespace WPFLLM.Tests.Integration;

[TestClass]
public sealed class UpgradeTests
{
    // Captured from v1.0.2 (9e9f622), Services/DatabaseService.InitializeAsync.
    private const string Schema = """
            CREATE TABLE IF NOT EXISTS Conversations (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                Title TEXT NOT NULL,
                CreatedAt TEXT NOT NULL,
                UpdatedAt TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS Messages (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                ConversationId INTEGER NOT NULL,
                Role TEXT NOT NULL,
                Content TEXT NOT NULL,
                CreatedAt TEXT NOT NULL,
                Embedding TEXT,
                FOREIGN KEY (ConversationId) REFERENCES Conversations(Id) ON DELETE CASCADE
            );

            CREATE TABLE IF NOT EXISTS Documents (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                FileName TEXT NOT NULL,
                Content TEXT NOT NULL,
                CreatedAt TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS Chunks (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                DocumentId INTEGER NOT NULL,
                Content TEXT NOT NULL,
                ChunkIndex INTEGER NOT NULL,
                Embedding TEXT,
                FOREIGN KEY (DocumentId) REFERENCES Documents(Id) ON DELETE CASCADE
            );

            CREATE TABLE IF NOT EXISTS Settings (
                Id INTEGER PRIMARY KEY CHECK (Id = 1),
                Data TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS SavedModels (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                ModelId TEXT NOT NULL UNIQUE,
                DisplayName TEXT NOT NULL,
                Provider TEXT NOT NULL,
                Description TEXT,
                ContextLength INTEGER,
                PricingInfo TEXT,
                IsFavorite INTEGER DEFAULT 0,
                LastUsed TEXT,
                UseCount INTEGER DEFAULT 0,
                CreatedAt TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS ApiKeys (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                Provider TEXT NOT NULL UNIQUE,
                ApiKey TEXT NOT NULL,
                CreatedAt TEXT NOT NULL,
                UpdatedAt TEXT NOT NULL
            );

            -- FTS5 virtual table for full-text search on chunks
            CREATE VIRTUAL TABLE IF NOT EXISTS ChunksFts USING fts5(
                Content,
                content='Chunks',
                content_rowid='Id'
            );
            """;

    [TestMethod]
    public async Task ReopeningVersionOnePreservesMessagesAndFilesAndRepairsItsSearchIndex()
    {
        using var db = new TestDatabaseService();
        using var conn = new SqliteConnection("Data Source=" + db.DatabasePath + ";Pooling=False");
        await conn.OpenAsync();
        using var seed = conn.CreateCommand();
        seed.CommandText = Schema + """
            INSERT INTO Conversations VALUES (7, 'Trip', $date, $date);
            INSERT INTO Messages VALUES (9, 7, 'user', 'What time?', $date, '[]');
            INSERT INTO Documents VALUES (4, 'notice.txt', 'Observatory opens at 19:45.', $date);
            INSERT INTO Chunks VALUES (18, 4, 'Observatory opens at 19:45.', 0, '[]');
            INSERT INTO Settings VALUES (1, '{"Language":"pl-PL","UseRag":true,"Model":"saved-choice"}');
            """;
        seed.Parameters.AddWithValue("$date", "2026-01-04T10:00:00.0000000Z");
        await seed.ExecuteNonQueryAsync();

        for (var pass = 0; pass < 2; pass++)
        {
            await db.InitializeAsync();
            var profile = await db.GetSettingsAsync();
            Assert.AreEqual("pl-PL", profile.Language);
            Assert.AreEqual("saved-choice", profile.Model);
            Assert.IsTrue(profile.UseRag);
            Assert.IsFalse(profile.GenerateTitles || profile.UseMemoryServer);
            Assert.AreEqual("Trip", (await db.GetConversationsAsync()).Single().Title);
            var message = (await db.GetMessagesAsync(7)).Single();
            Assert.AreEqual("What time?", message.Content);
            Assert.AreEqual(DateTimeKind.Utc, message.CreatedAt.Kind);
            Assert.AreEqual("notice.txt", (await db.GetDocumentsAsync()).Single().FileName);
            var chunk = (await db.SearchChunksFtsAsync("observatory")).Single().Chunk;
            Assert.AreEqual(18L, chunk.Id);
            Assert.AreEqual("[]", chunk.Embedding);
            Assert.IsNull(new EmbeddingIndex(profile).Read(chunk.Embedding));
            Assert.IsNull(await db.GetLastTitleChangeAsync(7));
        }
    }

    [TestMethod, OSCondition(OperatingSystems.Windows), TestCategory("WindowsProfile")]
    public async Task APreUpgradeKeyIsReadableAndProtectedOnTheNextSave()
    {
        using var db = new TestDatabaseService();
        using var conn = new SqliteConnection("Data Source=" + db.DatabasePath + ";Pooling=False");
        await conn.OpenAsync();
        const string marker = "legacy-local-marker";
        const string other = "separate-project-marker";
        using var sql = conn.CreateCommand();
        sql.CommandText = Schema + "INSERT INTO Settings VALUES (1, $old)";
        sql.Parameters.AddWithValue("$old", JsonSerializer.Serialize(new { ApiKey = marker }));
        await sql.ExecuteNonQueryAsync();
        await db.InitializeAsync();
        var profile = await db.GetSettingsAsync();
        Assert.AreEqual(marker, profile.ApiKey);
        await db.SaveSettingsAsync(profile with { MemoryKey = other });
        sql.CommandText = "SELECT Data FROM Settings WHERE Id=1";
        var stored = (string)(await sql.ExecuteScalarAsync())!;
        Assert.IsFalse(stored.Contains(marker) || stored.Contains(other));
        using var json = JsonDocument.Parse(stored);
        foreach (var name in new[] { "ApiKey", "MemoryKey" })
            StringAssert.StartsWith(json.RootElement.GetProperty(name).GetString()!, "dpapi:v1:");
        var restored = await db.GetSettingsAsync();
        Assert.AreEqual(marker, restored.ApiKey);
        Assert.AreEqual(other, restored.MemoryKey);
    }
}
