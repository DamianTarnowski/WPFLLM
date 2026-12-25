using Microsoft.Data.Sqlite;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System.Text;
using System.Text.Json;
using WPFLLM.Models;
using WPFLLM.Services;

namespace WPFLLM.Tests.Integration;

[TestClass]
public sealed class EvidenceTests
{
    private TestDatabaseService _database = null!;
    private TestServices _services = null!;

    [TestInitialize]
    public async Task Initialize()
    {
        _database = new();
        await _database.InitializeAsync();
        _services = new(_database);
    }

    [TestCleanup]
    public void Cleanup()
    {
        _services.Dispose();
        _database.Dispose();
    }

    [TestMethod]
    public async Task ImportedTextIsSearchableImmediatelyAndDeletionWithdrawsTheQuote()
    {
        const string text = "The gate opens at 19:45.";
        var file = Path.Combine(Path.GetDirectoryName(_database.DatabasePath)!, "tiny.md");
        await File.WriteAllTextAsync(file, text);
        var doc = await _services.Rag.AddDocumentAsync(file);
        Assert.AreEqual(1, await _database.CountChunksAsync());
        var page = await _services.Lookup.FilesAsync("gate", 512, default);
        var quote = page.Items.Single();
        Assert.AreEqual(text, quote.Text);
        Assert.IsTrue(await _services.Lookup.CheckAsync(quote, default) is SourceMatch);
        Assert.IsTrue(await _services.Lookup.CheckAsync(quote with { End = int.MaxValue }, default) is SourceUnavailable);
        Assert.IsTrue(await _services.Lookup.CheckAsync(quote with { Text = "A different statement" }, default) is SourceUnavailable);

        await _database.DeleteDocumentAsync(doc.Id);
        Assert.IsTrue(await _services.Lookup.CheckAsync(quote, default) is SourceUnavailable);
        Assert.AreEqual("no_matches", (await _services.Lookup.FilesAsync("gate", 512, default)).Status);
        Assert.AreEqual(0, _services.Status.NetworkCallCount);
    }

    [TestMethod]
    public async Task ReopenRepairsAnOlderIndexWithoutDuplicatingEntries()
    {
        await using var connection = new SqliteConnection("Data Source=" + _database.DatabasePath + ";Pooling=False");
        await connection.OpenAsync();
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = "DROP TRIGGER ChunksInsert; DROP TRIGGER ChunksDelete; DROP TRIGGER ChunksUpdate;";
        await cmd.ExecuteNonQueryAsync();
        await _database.ImportDocumentAsync("legacy.txt", "Legacy passage", ["Legacy passage"]);
        Assert.AreEqual(0, (await _database.SearchChunksFtsAsync("legacy")).Count);
        await _database.InitializeAsync();
        await _database.InitializeAsync();
        Assert.AreEqual(1, (await _database.SearchChunksFtsAsync("legacy")).Count);
        cmd.CommandText = "UPDATE Chunks SET Content = 'New passage' WHERE Content = 'Legacy passage'";
        await cmd.ExecuteNonQueryAsync();
        Assert.AreEqual(0, (await _database.SearchChunksFtsAsync("legacy")).Count);
        Assert.AreEqual(1, (await _database.SearchChunksFtsAsync("New")).Count);
    }

    [TestMethod]
    public async Task LegacyFragmentsWithAMissingParentAreExcludedFromEveryLookup()
    {
        var doc = await _database.ImportDocumentAsync("legacy.md", "Forgotten gate", ["Forgotten gate"]);
        var quote = (await _services.Lookup.FilesAsync("gate", 512, default)).Items.Single();
        await using var old = new SqliteConnection("Data Source=" + _database.DatabasePath + ";Pooling=False;Foreign Keys=False");
        await old.OpenAsync();
        using var edit = old.CreateCommand();
        edit.CommandText = "DELETE FROM Documents WHERE Id = $id";
        edit.Parameters.AddWithValue("$id", doc.Id);
        Assert.AreEqual(1, await edit.ExecuteNonQueryAsync());
        edit.CommandText = "SELECT COUNT(*) FROM Chunks";
        Assert.AreEqual(1L, await edit.ExecuteScalarAsync());
        Assert.AreEqual(0, await _database.CountChunksAsync());
        Assert.IsEmpty(await _database.GetAllChunksAsync());
        Assert.IsEmpty(await _database.GetChunksAsync(doc.Id));
        Assert.IsEmpty(await _database.SearchChunksFtsAsync("gate"));
        Assert.IsTrue(await _services.Lookup.CheckAsync(quote, default) is SourceUnavailable);
        var (result, trace) = await _services.Rag.RetrieveWithTraceAsync("gate");
        Assert.AreEqual("", result.CombinedContext);
        Assert.AreEqual(0, trace.IncludedChunks);
        Assert.AreEqual(0, _services.Status.NetworkCallCount);
    }

    [TestMethod]
    public async Task AShorterPassageCanFillTheOnlySlotWhenTheFirstResultDoesNotFit()
    {
        var longLine = "gate gate gate " + new string('x', 500);
        await _database.ImportDocumentAsync("large", longLine, [longLine]);
        await _database.ImportDocumentAsync("short", "Gate 42 is open.", ["Gate 42 is open."]);
        Assert.AreEqual(longLine, (await _database.SearchChunksFtsAsync("gate")).First().Chunk.Content);
        (await _services.Settings.GetSettingsAsync()).EvidenceBudget = 256;
        var (result, trace) = await _services.Rag.RetrieveWithTraceAsync("gate", topK: 1, mode: RetrievalMode.Keyword);
        Assert.AreEqual("Gate 42 is open.", result.Evidence!.Items.Single().Text);
        Assert.AreEqual(1, trace.IncludedChunks);
        Assert.AreEqual(1, result.Evidence.Omitted);
        Assert.IsTrue(result.Evidence.ToUtf8().Length <= 256);
        Assert.AreEqual(0, _services.Status.NetworkCallCount);
    }

    [TestMethod]
    public async Task FailedChunkRollsBackDocumentAndIndex()
    {
        await using var connection = new SqliteConnection("Data Source=" + _database.DatabasePath + ";Pooling=False");
        await connection.OpenAsync();
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            CREATE TRIGGER stop_second_chunk BEFORE INSERT ON Chunks WHEN new.ChunkIndex = 1 BEGIN
                SELECT RAISE(ABORT, 'isolated rollback check');
            END;
            """;
        await cmd.ExecuteNonQueryAsync();
        await Assert.ThrowsExactlyAsync<SqliteException>(() =>
            _database.ImportDocumentAsync("partial.txt", "first second", ["first", "second"]));
        Assert.AreEqual(0, (await _database.GetDocumentsAsync()).Count);
        Assert.AreEqual(0, (await _database.SearchChunksFtsAsync("first")).Count);
    }

    [TestMethod]
    public async Task MixedScriptTermsAndPunctuationReturnTheExactStoredText()
    {
        const string line = "Przystań Łódź • red gate opens at 22:00.";
        var content = new string('z', 900) + "\r\n" + line + "\r\n" + new string('p', 390);
        await _database.ImportDocumentAsync("Żegluga.txt", content, [content]);
        var page = await _services.Lookup.FilesAsync("\"Łódź\" (gate): 22:00?", 320, default);
        Assert.AreEqual("ok", page.Status);
        Assert.IsTrue(page.Bytes <= 320);
        var record = page.Items.Single();
        Assert.AreEqual(902, record.Start);
        Assert.AreEqual(line, content[record.Start..record.End]);
        Assert.AreEqual(line, record.Text);
        Assert.AreEqual(0, (await _database.SearchChunksFtsAsync("... && **")).Count);
    }

    [TestMethod]
    [DataRow("przystan", "Przystań")]
    [DataRow("przys", "Przystań")]
    [DataRow("szlak", "Szlakiem")]
    [DataRow("zaba", "Z\u0307aba")]
    [DataRow("wejscie", "wejście")]
    public async Task SqliteMatchCanSupplyAShortExactSourceLine(string query, string spelling)
    {
        var prefix = "⚓ " + new string('x', 810) + "\r\n";
        var line = $"Port_{spelling} • 22:00";
        var content = prefix + line + "\r\n" + new string('z', 420);
        await _database.ImportDocumentAsync("port.md", content, [content]);

        // First establish what this SQLite build actually matched.
        Assert.AreEqual(1, (await _database.SearchChunksFtsAsync(query)).Count);
        var page = await _services.Lookup.FilesAsync(query, 320, default);
        Assert.AreEqual("ok", page.Status);
        var card = page.Items.Single();
        Assert.AreEqual(prefix.Length, card.Start);
        Assert.AreEqual(prefix.Length + line.Length, card.End);
        Assert.AreEqual(content[card.Start..card.End], card.Text);
        Assert.AreEqual(line, card.Text);
        Assert.IsTrue(page.Bytes <= 320);
        Assert.IsTrue(await _services.Lookup.CheckAsync(card, default) is SourceMatch);

        var settings = await _services.Settings.GetSettingsAsync();
        settings.EvidenceBudget = 320;
        var (result, trace) = await _services.Rag.RetrieveWithTraceAsync(query, mode: RetrievalMode.Keyword);
        Assert.AreEqual(line, result.Evidence!.Items.Single().Text);
        var row = trace.Candidates.Single();
        Assert.AreEqual(line, row.Preview);
        Assert.IsTrue(row.MatchedTerms!.Contains(spelling));
        Assert.IsTrue(Encoding.UTF8.GetByteCount(result.CombinedContext) <= 320);
        Assert.AreEqual(0, _services.Status.NetworkCallCount);
    }

    [TestMethod]
    public async Task SqliteMatchSkipsAnOversizedEarlierLineAndKeepsTheOriginalPunctuation()
    {
        const string shortLine = "🚲 Przystań [A] <wejście> — kierunek południe.";
        var content = "Przystań " + new string('a', 560) + "\r\n\r\n" + shortLine + "\n" + new string('z', 600);
        await _database.ImportDocumentAsync("rowery.md", content, [content]);

        var result = await _services.Lookup.FilesAsync("przystan", 340, default);
        var quote = result.Items.Single();
        Assert.AreEqual(shortLine, quote.Text);
        Assert.AreEqual(shortLine, content[quote.Start..quote.End]);
        Assert.IsTrue(result.Bytes <= 340);
        Assert.AreEqual(0, _services.Status.NetworkCallCount);
    }

    [TestMethod]
    public async Task SqliteMatchStillPrefersTheFullLiteralPhraseOverAPrefix()
    {
        const string best = "Gate opens at 19:45.";
        var content = "Gateway opens later.\n" + new string('m', 500) + "\n" + best;
        var document = await _database.ImportDocumentAsync("door.md", content, [content]);
        var page = await _services.Lookup.FilesAsync("gate", 320, default);
        var quote = page.Items.Single();
        Assert.AreEqual(best, quote.Text);
        Assert.AreEqual(best, content[quote.Start..quote.End]);
        await _database.DeleteDocumentAsync(document.Id);
        Assert.IsTrue(await _services.Lookup.CheckAsync(quote, default) is SourceUnavailable);
        Assert.AreEqual(0, _services.Status.NetworkCallCount);
    }

    [TestMethod]
    [DataRow("przystan wejscie", "Przystań", "Przystań: wejście od północy.")]
    [DataRow("przystan", "Przystankowy rozkład", "Przystań otwarta.")]
    [DataRow("wejscie na przystan", "Uwaga na pogodę", "Wejście na Przystań")]
    [DataRow("port przystan", "Port", "Port_Przystań")]
    [DataRow("wejscie w przystan", "Warunki, wiatr, woda", "Przystań • wejście")]
    [DataRow("wejscie lod", "Wejście wejście wejście", "Wejście i lodowisko")]
    public async Task SqliteMatchRanksDistinctQueryWordsBeforeRepeatedPrefixes(string query, string first, string expected)
    {
        var text = first + "\n" + new string('x', 580) + "\n" + expected + "\n" + new string('y', 420);
        await _database.ImportDocumentAsync("guide.md", text, [text]);
        var page = await _services.Lookup.FilesAsync(query, 320, default);
        Assert.AreEqual(expected, page.Items.Single().Text);
        var settings = await _services.Settings.GetSettingsAsync();
        settings.EvidenceBudget = 320;
        var (result, trace) = await _services.Rag.RetrieveWithTraceAsync(
            query, mode: RetrievalMode.Hybrid, hybridBalance: 0);
        Assert.AreEqual(expected, result.Evidence!.Items.Single().Text);
        var terms = trace.Candidates.Single().MatchedTerms!;
        Assert.IsTrue(terms.Count > 0);
        Assert.IsTrue(terms.All(word => expected.Contains(word, StringComparison.Ordinal)));
        Assert.AreEqual(0, _services.Status.NetworkCallCount);
    }

    [TestMethod]
    public async Task SqliteMatchTreatsAnInitialInAMultiwordQueryAsAWord()
    {
        await _database.ImportDocumentAsync("noise.md", "Wiatr wieje.", ["Wiatr wieje."]);
        await _database.ImportDocumentAsync("exact.md", "Spotkanie w porcie.", ["Spotkanie w porcie."]);
        var rows = await _database.SearchChunksFtsAsync("w przystan");
        Assert.AreEqual("Spotkanie w porcie.", rows.Single().Chunk.Content);
        Assert.AreEqual(2, (await _database.SearchChunksFtsAsync("w")).Count);
    }

    [TestMethod]
    [DataRow("ż przystan", "Zima", "Dane ż")]
    [DataRow("z\u0307 przystan", "Zima", "Dane ż")]
    [DataRow("brama 2", "Godzina 22:00", "Wejście 2")]
    public async Task SqliteMatchUsesAWholeSingleSymbolInLongerQueries(string query, string noise, string expected)
    {
        await _database.ImportDocumentAsync("noise.md", noise, [noise]);
        await _database.ImportDocumentAsync("actual.md", expected, [expected]);
        var hits = await _database.SearchChunksFtsAsync(query);
        Assert.AreEqual(expected, hits.Single().Chunk.Content);
        Assert.AreEqual(0, _services.Status.NetworkCallCount);
    }

    [TestMethod]
    public async Task KeywordRetrievalAndTraceDeliverTheSameEvidenceAndBudget()
    {
        const string line = "Gate 12 is open on Saturday.";
        var content = new string('b', 500) + "\n" + line;
        await _database.ImportDocumentAsync("gate.txt", content, [content]);
        var settings = await _services.Settings.GetSettingsAsync();
        settings.EvidenceBudget = 256;
        var (result, trace) = await _services.Rag.RetrieveWithTraceAsync("gate", mode: RetrievalMode.Keyword, hybridBalance: 1);
        Assert.AreEqual(1, result.Metrics.FinalResults);
        Assert.AreEqual(1, trace.IncludedChunks);
        Assert.AreEqual("gate.txt", trace.Candidates.Single().SourceName);
        Assert.AreEqual(line, trace.Candidates.Single().Preview);
        Assert.IsTrue(Encoding.UTF8.GetByteCount(result.CombinedContext) <= 256);
        Assert.AreEqual(line, JsonDocument.Parse(result.CombinedContext).RootElement.GetProperty("items")[0].GetProperty("text").GetString());
        Assert.AreEqual(0, _services.Status.NetworkCallCount);
    }

    [TestMethod]
    public async Task HybridWithNoVectorWeightNeverSendsAQuery()
    {
        var settings = await _services.Settings.GetSettingsAsync();
        settings.UseLocalEmbeddings = true;
        settings.LocalEmbeddingModel = "not-installed";
        await _database.ImportDocumentAsync("guide", "Map legend", ["Map legend"]);
        var results = await _services.Rag.RetrieveAsync("map", mode: RetrievalMode.Hybrid, hybridBalance: 0);
        Assert.AreEqual(1, results.Chunks.Count);
        Assert.AreEqual(0, _services.Status.NetworkCallCount);
    }

    [TestMethod]
    public async Task LocalModelFailureNeverFallsBackToAProvider()
    {
        var settings = await _services.Settings.GetSettingsAsync();
        settings.UseLocalEmbeddings = true;
        settings.LocalEmbeddingModel = "not-installed";
        await Assert.ThrowsExactlyAsync<ArgumentException>(() => _services.Models.GetEmbeddingAsync("Local input"));
        settings.UseLocalLlm = true;
        settings.UseLocalEmbeddings = false;
        Assert.AreEqual(0, (await _services.Models.GetEmbeddingAsync("Private lookup")).Length);
        Assert.AreEqual(0, _services.Status.NetworkCallCount);
    }

    [TestMethod]
    public async Task CancelledSearchDoesNotOpenAnyProvider()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            _services.Rag.RetrieveWithTraceAsync("cancel me", cancellationToken: cts.Token));
        Assert.AreEqual(0, _services.Status.NetworkCallCount);
    }

    [TestMethod]
    public async Task BlankOrDisabledMemoryNeverStartsARequest()
    {
        var settings = await _services.Settings.GetSettingsAsync();
        settings.UseMemoryServer = true;
        settings.MemoryEndpoint = "  https://example.org/  ";
        settings.MemoryKey = "";
        var quote = new SourceCard(new ServerSource("https://example.org/", Guid.NewGuid()),
            "LLM Memory", 1, 0, 3, 3, "ABC");
        Assert.IsTrue((await _services.Lookup.CheckAsync(quote, default)) is SourceUnavailable);
        Assert.AreEqual(0, (await _services.Lookup.MemoryAsync(" ", 500, default)).Items.Count);
        Assert.AreEqual(0, _services.Status.NetworkCallCount);
    }

    [TestMethod]
    public async Task OversizedProjectQueriesAreRejectedLocally()
    {
        await Assert.ThrowsExactlyAsync<ArgumentOutOfRangeException>(() =>
            _services.Lookup.MemoryAsync(new string('m', 513), 256, default));
        Assert.AreEqual(0, _services.Status.NetworkCallCount);
    }

    [TestMethod]
    public async Task RemoteBudgetLimitsTheSuccessBodyAndPreservesTheHttpFailure()
    {
        using var rejected = new HttpResponseMessage(System.Net.HttpStatusCode.TooManyRequests)
        {
            Content = new ByteArrayContent(new byte[4096])
        };
        var error = await Assert.ThrowsExactlyAsync<HttpRequestException>(() =>
            SourceLookup.ReadEvidenceAsync(rejected, 256, default));
        Assert.AreEqual(System.Net.HttpStatusCode.TooManyRequests, error.StatusCode);

        rejected.StatusCode = System.Net.HttpStatusCode.OK;
        await Assert.ThrowsExactlyAsync<InvalidDataException>(() => SourceLookup.ReadEvidenceAsync(rejected, 256, default));
        using var body = new MemoryStream(new byte[4096]);
        using var chunked = new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new StreamContent(body) };
        chunked.Content.Headers.ContentLength = null;
        await Assert.ThrowsExactlyAsync<InvalidDataException>(() => SourceLookup.ReadEvidenceAsync(chunked, 256, default));
        Assert.AreEqual(257L, body.Position);
        using var exact = new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new ByteArrayContent(new byte[256]) };
        Assert.AreEqual(256, (await SourceLookup.ReadEvidenceAsync(exact, 256, default)).Length);
    }

    [TestMethod]
    public async Task ChangingOnlyTheProjectInvalidatesQuotesBeforeSendingAnyBytes()
    {
        var profile = await _services.Settings.GetSettingsAsync();
        profile.UseMemoryServer = true;
        profile.MemoryEndpoint = "https://example.org/";
        profile.MemoryKey = "first-test-profile";
        var quote = new SourceCard(new ServerSource(profile.MemoryEndpoint, Guid.NewGuid())
            { Session = profile.MemorySession }, "LLM Memory", 1, 0, 3, 3, "ABC");
        Assert.AreSame(profile.MemorySession, (profile with { EvidenceBudget = 567 }).MemorySession);
        Assert.IsFalse(JsonSerializer.Serialize(quote).Contains(profile.MemoryKey, StringComparison.Ordinal));
        Assert.IsFalse(JsonSerializer.Serialize(profile).Contains("MemorySession", StringComparison.Ordinal));
        profile.MemoryKey = "second-test-profile";
        Assert.IsTrue(await _services.Lookup.CheckAsync(quote, default) is SourceUnavailable);
        profile.MemoryKey = "first-test-profile";
        Assert.IsTrue(await _services.Lookup.CheckAsync(quote, default) is SourceUnavailable);
        Assert.AreEqual(0, _services.Status.NetworkCallCount);
    }

    [TestMethod]
    public async Task ARelabeledQuoteCannotPassVerification()
    {
        await _database.ImportDocumentAsync("real.txt", "Gate 42", ["Gate 42"]);
        var quote = (await _services.Lookup.FilesAsync("gate", 500, default)).Items.Single();
        Assert.IsTrue(await _services.Lookup.CheckAsync(quote, default) is SourceMatch);
        Assert.IsTrue(await _services.Lookup.CheckAsync(quote with { Name = "wrong.txt" }, default) is SourceUnavailable);
    }

    [TestMethod]
    public async Task SampleStaysOutOfTheUserDatabaseInBothLanguages()
    {
        using var sample = new SampleLibrary();
        foreach (var polish in new[] { false, true })
        {
            var library = await sample.OpenAsync(polish);
            var results = await _services.Lookup.FilesAsync(polish ? "nocne wejście 22:00" : "night arrivals 22:00",
                896, default, library);
            Assert.AreEqual(3, results.Items.Count);
            var first = results.Items.First();
            Assert.IsTrue(first.Text.Contains(polish ? "wschodnią bramę" : "east gate", StringComparison.Ordinal));
            Assert.IsTrue(await _services.Lookup.CheckAsync(first, default, library) is SourceMatch);
        }
        Assert.AreEqual(0, await _database.CountChunksAsync());
        Assert.AreEqual(0, _services.Status.NetworkCallCount);
    }
}
