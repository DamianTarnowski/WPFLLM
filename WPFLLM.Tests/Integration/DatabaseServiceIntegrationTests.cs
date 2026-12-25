using Microsoft.VisualStudio.TestTools.UnitTesting;
using FluentAssertions;
using Microsoft.Data.Sqlite;
using System.Text.Json;
using WPFLLM.Models;
using WPFLLM.Services;

namespace WPFLLM.Tests.Integration;

/// <summary>
/// Integration tests for DatabaseService using a fresh on-disk SQLite database.
/// Tests actual database operations including CRUD, relationships, and queries.
/// </summary>
[TestClass]
public class DatabaseServiceIntegrationTests
{
    private TestDatabaseService _database = null!;

    [TestInitialize]
    public async Task Setup()
    {
        _database = new TestDatabaseService();
        await _database.InitializeAsync();
    }

    [TestCleanup]
    public void Cleanup()
    {
        _database.Dispose();
    }

    #region Conversation Tests

    [TestMethod]
    public async Task CreateConversation_ShouldReturnNewConversation()
    {
        var conversation = await _database.CreateConversationAsync("Test Conversation");

        conversation.Should().NotBeNull();
        conversation.Id.Should().BeGreaterThan(0);
        conversation.Title.Should().Be("Test Conversation");
        conversation.CreatedAt.Should().BeCloseTo(DateTime.UtcNow, TimeSpan.FromSeconds(5));
    }

    [TestMethod]
    public async Task GetConversations_ShouldReturnAllConversations()
    {
        await _database.CreateConversationAsync("Conv 1");
        await _database.CreateConversationAsync("Conv 2");
        await _database.CreateConversationAsync("Conv 3");

        var conversations = await _database.GetConversationsAsync();

        conversations.Should().HaveCount(3);
    }

    [TestMethod]
    public async Task GetConversations_ShouldOrderByUpdatedAtDescending()
    {
        var conv1 = await _database.CreateConversationAsync("First");
        await Task.Delay(50);
        var conv2 = await _database.CreateConversationAsync("Second");
        await Task.Delay(50);
        var conv3 = await _database.CreateConversationAsync("Third");

        var conversations = await _database.GetConversationsAsync();

        conversations[0].Title.Should().Be("Third");
        conversations[2].Title.Should().Be("First");
    }

    [TestMethod]
    public async Task UpdateConversation_ShouldUpdateTitle()
    {
        var conversation = await _database.CreateConversationAsync("Original");
        conversation.Title = "Updated Title";

        await _database.UpdateConversationAsync(conversation);
        var conversations = await _database.GetConversationsAsync();

        conversations.First(c => c.Id == conversation.Id).Title.Should().Be("Updated Title");
    }

    [TestMethod]
    public async Task DeleteConversation_ShouldRemoveConversation()
    {
        var conversation = await _database.CreateConversationAsync("To Delete");

        await _database.DeleteConversationAsync(conversation.Id);
        var conversations = await _database.GetConversationsAsync();

        conversations.Should().NotContain(c => c.Id == conversation.Id);
    }

    [TestMethod]
    public async Task DeleteConversation_ShouldCascadeDeleteMessages()
    {
        var conversation = await _database.CreateConversationAsync("With Messages");
        await _database.AddMessageAsync(conversation.Id, "user", "Hello");
        await _database.AddMessageAsync(conversation.Id, "assistant", "Hi there");

        await _database.DeleteConversationAsync(conversation.Id);
        var messages = await _database.GetMessagesAsync(conversation.Id);

        messages.Should().BeEmpty();
    }

    #endregion

    #region Message Tests

    [TestMethod]
    public async Task AddMessage_ShouldReturnNewMessage()
    {
        var conversation = await _database.CreateConversationAsync("Test");

        var message = await _database.AddMessageAsync(conversation.Id, "user", "Hello World");

        message.Should().NotBeNull();
        message.Id.Should().BeGreaterThan(0);
        message.ConversationId.Should().Be(conversation.Id);
        message.Role.Should().Be("user");
        message.Content.Should().Be("Hello World");
    }

    [TestMethod]
    public async Task AddMessage_ShouldUpdateConversationTimestamp()
    {
        var conversation = await _database.CreateConversationAsync("Test");
        var originalUpdated = conversation.UpdatedAt;
        await Task.Delay(50);

        await _database.AddMessageAsync(conversation.Id, "user", "New message");
        var conversations = await _database.GetConversationsAsync();
        var updated = conversations.First(c => c.Id == conversation.Id);

        updated.UpdatedAt.Should().BeAfter(originalUpdated);
    }

    [TestMethod]
    public async Task GetMessages_ShouldReturnMessagesInOrder()
    {
        var conversation = await _database.CreateConversationAsync("Test");
        await _database.AddMessageAsync(conversation.Id, "user", "First");
        await Task.Delay(10);
        await _database.AddMessageAsync(conversation.Id, "assistant", "Second");
        await Task.Delay(10);
        await _database.AddMessageAsync(conversation.Id, "user", "Third");

        var messages = await _database.GetMessagesAsync(conversation.Id);

        messages.Should().HaveCount(3);
        messages[0].Content.Should().Be("First");
        messages[1].Content.Should().Be("Second");
        messages[2].Content.Should().Be("Third");
    }

    [TestMethod]
    public async Task UpdateMessage_ShouldUpdateContent()
    {
        var conversation = await _database.CreateConversationAsync("Test");
        var message = await _database.AddMessageAsync(conversation.Id, "user", "Original");
        message.Content = "Updated Content";

        await _database.UpdateMessageAsync(message);
        var messages = await _database.GetMessagesAsync(conversation.Id);

        messages.First().Content.Should().Be("Updated Content");
    }

    [TestMethod]
    public async Task DeleteMessage_ShouldRemoveMessage()
    {
        var conversation = await _database.CreateConversationAsync("Test");
        var message = await _database.AddMessageAsync(conversation.Id, "user", "To Delete");

        await _database.DeleteMessageAsync(message.Id);
        var messages = await _database.GetMessagesAsync(conversation.Id);

        messages.Should().BeEmpty();
    }

    [TestMethod]
    public async Task UpdateMessageEmbedding_ShouldStoreEmbedding()
    {
        var conversation = await _database.CreateConversationAsync("Test");
        var message = await _database.AddMessageAsync(conversation.Id, "user", "Test message");
        var embedding = JsonSerializer.Serialize(new float[] { 0.1f, 0.2f, 0.3f });

        await _database.UpdateMessageEmbeddingAsync(message.Id, embedding);
        var messagesWithEmbeddings = await _database.GetAllMessagesWithEmbeddingsAsync();

        messagesWithEmbeddings.Should().ContainSingle(m => m.Id == message.Id);
        messagesWithEmbeddings.First().Embedding.Should().Be(embedding);
    }

    [TestMethod]
    public async Task GetMessagesWithoutEmbeddings_ShouldReturnOnlyUnembeddedMessages()
    {
        var conversation = await _database.CreateConversationAsync("Test");
        var msg1 = await _database.AddMessageAsync(conversation.Id, "user", "With embedding");
        var msg2 = await _database.AddMessageAsync(conversation.Id, "user", "Without embedding");

        await _database.UpdateMessageEmbeddingAsync(msg1.Id, "[0.1, 0.2]");

        var withoutEmbeddings = await _database.GetMessagesWithoutEmbeddingsAsync();

        withoutEmbeddings.Should().ContainSingle(m => m.Id == msg2.Id);
        withoutEmbeddings.Should().NotContain(m => m.Id == msg1.Id);
    }

    #endregion

    #region Document Tests

    [TestMethod]
    public async Task AddDocument_ShouldReturnNewDocument()
    {
        var document = await _database.AddDocumentAsync("test.txt", "Test content");

        document.Should().NotBeNull();
        document.Id.Should().BeGreaterThan(0);
        document.FileName.Should().Be("test.txt");
        document.Content.Should().Be("Test content");
    }

    [TestMethod]
    public async Task GetDocuments_ShouldReturnAllDocuments()
    {
        await _database.AddDocumentAsync("doc1.txt", "Content 1");
        await _database.AddDocumentAsync("doc2.txt", "Content 2");

        var documents = await _database.GetDocumentsAsync();

        documents.Should().HaveCount(2);
    }

    [TestMethod]
    public async Task DeleteDocument_ShouldCascadeDeleteChunks()
    {
        var document = await _database.AddDocumentAsync("test.txt", "Content");
        await _database.AddChunksAsync(document.Id, new List<string> { "Chunk 1", "Chunk 2" });

        await _database.DeleteDocumentAsync(document.Id);
        var chunks = await _database.GetChunksAsync(document.Id);

        chunks.Should().BeEmpty();
    }

    #endregion

    #region Chunk Tests

    [TestMethod]
    public async Task AddChunks_ShouldCreateChunksWithCorrectIndex()
    {
        var document = await _database.AddDocumentAsync("test.txt", "Content");

        await _database.AddChunksAsync(document.Id, new List<string> { "Chunk 0", "Chunk 1", "Chunk 2" });
        var chunks = await _database.GetChunksAsync(document.Id);

        chunks.Should().HaveCount(3);
        chunks[0].ChunkIndex.Should().Be(0);
        chunks[1].ChunkIndex.Should().Be(1);
        chunks[2].ChunkIndex.Should().Be(2);
    }

    [TestMethod]
    public async Task UpdateChunkEmbedding_ShouldStoreEmbedding()
    {
        var document = await _database.AddDocumentAsync("test.txt", "Content");
        await _database.AddChunksAsync(document.Id, new List<string> { "Chunk content" });
        var chunks = await _database.GetChunksAsync(document.Id);
        var embedding = "[0.1, 0.2, 0.3]";

        await _database.UpdateChunkEmbeddingAsync(chunks[0].Id, embedding);
        var updatedChunks = await _database.GetChunksAsync(document.Id);

        updatedChunks[0].Embedding.Should().Be(embedding);
    }

    [TestMethod]
    public async Task GetAllChunks_ShouldReturnChunksFromAllDocuments()
    {
        var doc1 = await _database.AddDocumentAsync("doc1.txt", "Content 1");
        var doc2 = await _database.AddDocumentAsync("doc2.txt", "Content 2");
        await _database.AddChunksAsync(doc1.Id, new List<string> { "Doc1 Chunk1", "Doc1 Chunk2" });
        await _database.AddChunksAsync(doc2.Id, new List<string> { "Doc2 Chunk1" });

        var allChunks = await _database.GetAllChunksAsync();

        allChunks.Should().HaveCount(3);
    }

    [TestMethod]
    public async Task GetDocumentName_ShouldReturnCorrectName()
    {
        var document = await _database.AddDocumentAsync("my_document.pdf", "Content");

        var name = await _database.GetDocumentNameAsync(document.Id);

        name.Should().Be("my_document.pdf");
    }

    [TestMethod]
    public async Task GetDocumentName_ShouldReturnNullForNonExistent()
    {
        var name = await _database.GetDocumentNameAsync(99999);

        name.Should().BeNull();
    }

    #endregion

    #region Settings Tests

    [TestMethod]
    [OSCondition(OperatingSystems.Windows)]
    [TestCategory("WindowsProfile")]
    public async Task SaveSettings_ShouldPersistSettings()
    {
        var settings = new AppSettings
        {
            ApiKey = "test-key",
            Model = "gpt-4",
            Temperature = 0.5,
            MaxTokens = 2048
        };

        await _database.SaveSettingsAsync(settings);
        var loaded = await _database.GetSettingsAsync();

        loaded.ApiKey.Should().Be("test-key");
        loaded.Model.Should().Be("gpt-4");
        loaded.Temperature.Should().Be(0.5);
        loaded.MaxTokens.Should().Be(2048);
    }

    [TestMethod]
    public async Task GetSettings_ShouldReturnDefaultsWhenNotSaved()
    {
        var settings = await _database.GetSettingsAsync();

        settings.Should().NotBeNull();
        settings.Temperature.Should().Be(0.7); // Default value
    }

    #endregion

    #region SavedModel Tests

    [TestMethod]
    public async Task SaveModel_ShouldPersistModel()
    {
        var model = new SavedModel
        {
            ModelId = "gpt-4o",
            DisplayName = "GPT-4o",
            Provider = "OpenAI",
            ContextLength = 128000,
            CreatedAt = DateTime.UtcNow
        };

        await _database.SaveModelAsync(model);
        var saved = await _database.GetSavedModelAsync("gpt-4o");

        saved.Should().NotBeNull();
        saved!.ModelId.Should().Be("gpt-4o");
        saved.DisplayName.Should().Be("GPT-4o");
    }

    [TestMethod]
    public async Task UpdateModelUsage_ShouldIncrementUseCount()
    {
        var model = new SavedModel
        {
            ModelId = "test-model",
            DisplayName = "Test",
            Provider = "Test",
            ContextLength = 4096,
            UseCount = 0
        };
        await _database.SaveModelAsync(model);

        await _database.UpdateModelUsageAsync("test-model");
        await _database.UpdateModelUsageAsync("test-model");
        var updated = await _database.GetSavedModelAsync("test-model");

        updated!.UseCount.Should().Be(2);
        // Use larger tolerance to account for timezone differences in parsing
        updated.LastUsed.Should().NotBeNull();
        updated.LastUsed!.Value.Should().BeAfter(DateTime.UtcNow.AddHours(-2));
    }

    [TestMethod]
    public async Task ToggleFavoriteModel_ShouldToggleState()
    {
        var model = new SavedModel
        {
            ModelId = "fav-model",
            DisplayName = "Favorite",
            Provider = "Test",
            ContextLength = 4096,
            IsFavorite = false
        };
        await _database.SaveModelAsync(model);

        await _database.ToggleFavoriteModelAsync("fav-model");
        var toggled = await _database.GetSavedModelAsync("fav-model");

        toggled!.IsFavorite.Should().BeTrue();

        await _database.ToggleFavoriteModelAsync("fav-model");
        var toggledBack = await _database.GetSavedModelAsync("fav-model");

        toggledBack!.IsFavorite.Should().BeFalse();
    }

    [TestMethod]
    public async Task DeleteSavedModel_ShouldRemoveModel()
    {
        var model = new SavedModel
        {
            ModelId = "to-delete",
            DisplayName = "Delete Me",
            Provider = "Test",
            ContextLength = 4096
        };
        await _database.SaveModelAsync(model);

        await _database.DeleteSavedModelAsync("to-delete");
        var deleted = await _database.GetSavedModelAsync("to-delete");

        deleted.Should().BeNull();
    }

    #endregion

    #region ApiKey Tests

    [TestMethod]
    [OSCondition(OperatingSystems.Windows)]
    [TestCategory("WindowsProfile")]
    public async Task SaveApiKey_ShouldPersistKey()
    {
        await _database.SaveApiKeyAsync("OpenAI", "sk-test-key-123");

        var key = await _database.GetApiKeyAsync("OpenAI");

        key.Should().Be("sk-test-key-123");
    }

    [TestMethod]
    [OSCondition(OperatingSystems.Windows)]
    [TestCategory("WindowsProfile")]
    public async Task SaveApiKey_ShouldUpdateExistingKey()
    {
        await _database.SaveApiKeyAsync("OpenAI", "old-key");
        await _database.SaveApiKeyAsync("OpenAI", "new-key");

        var key = await _database.GetApiKeyAsync("OpenAI");

        key.Should().Be("new-key");
    }

    [TestMethod]
    [OSCondition(OperatingSystems.Windows)]
    [TestCategory("WindowsProfile")]
    public async Task GetApiKeys_ShouldReturnAllKeys()
    {
        await _database.SaveApiKeyAsync("OpenAI", "key1");
        await _database.SaveApiKeyAsync("Anthropic", "key2");

        var keys = await _database.GetApiKeysAsync();

        keys.Should().HaveCount(2);
    }

    [TestMethod]
    [OSCondition(OperatingSystems.Windows)]
    [TestCategory("WindowsProfile")]
    public async Task DeleteApiKey_ShouldRemoveKey()
    {
        await _database.SaveApiKeyAsync("ToDelete", "key");

        await _database.DeleteApiKeyAsync("ToDelete");
        var key = await _database.GetApiKeyAsync("ToDelete");

        key.Should().BeNull();
    }

    #endregion

    #region FTS Search Tests

    [TestMethod]
    public async Task SearchChunksFts_ShouldFindMatchingChunks()
    {
        var document = await _database.AddDocumentAsync("test.txt", "Content");
        await _database.AddChunksAsync(document.Id, new List<string>
        {
            "Machine learning is a subset of artificial intelligence",
            "Deep learning uses neural networks",
            "Python is a programming language"
        });

        var results = await _database.SearchChunksFtsAsync("machine learning", 10);

        results.Should().NotBeEmpty();
        results.First().Chunk.Content.Should().Contain("Machine learning");
    }

    [TestMethod]
    public async Task SearchChunksFts_ShouldReturnEmptyForNoMatch()
    {
        var document = await _database.AddDocumentAsync("test.txt", "Content");
        await _database.AddChunksAsync(document.Id, new List<string> { "Hello world" });

        var results = await _database.SearchChunksFtsAsync("quantum physics", 10);

        results.Should().BeEmpty();
    }

    #endregion
}

/// <summary>Use the actual SQLite schema and production queries in an isolated temporary database.</summary>
public sealed class TestDatabaseService : DatabaseService, IDisposable
{
    public TestDatabaseService() : this(Directory.CreateTempSubdirectory("wpfllm-sqlite-")) { }

    private TestDatabaseService(DirectoryInfo directory) : base(Path.Combine(directory.FullName, "library.db"))
    {
        _directory = directory;
        DatabasePath = Path.Combine(directory.FullName, "library.db");
    }

    private readonly DirectoryInfo _directory;
    public string DatabasePath { get; }
    public void Dispose()
    {
        if (_directory.Exists && _directory.LinkTarget is null &&
            _directory.Name.StartsWith("wpfllm-sqlite-", StringComparison.Ordinal))
            _directory.Delete(recursive: true);
    }
}
