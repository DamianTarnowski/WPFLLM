using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using WPFLLM.Models;
using WPFLLM.Services;
using Ziarno;

namespace WPFLLM.Tests.Integration;

[TestClass]
public sealed class ProviderLiveTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod, TestCategory("LiveProvider")]
    public async Task ZiarnoExtractsTheGateFromLocalEvidenceAndEmbedsIt()
    {
        var key = Environment.GetEnvironmentVariable("WPFLLM_TEST_OPENAI_KEY");
        if (Environment.GetEnvironmentVariable("RUN_LIVE_TESTS") != "1" || string.IsNullOrWhiteSpace(key))
            Assert.Inconclusive("Set RUN_LIVE_TESTS and the test provider credential to run paid checks.");

        var ledger = new Usage();
        using var db = new TestDatabaseService();
        await db.InitializeAsync();
        using var host = new TestServices(db, ledger, Environment.GetEnvironmentVariable("WPFLLM_TEST_OPENAI_ORG"));
        var settings = await host.Settings.GetSettingsAsync();
        settings.ApiKey = key!;
        settings.UseOpenRouter = false;
        settings.NativeProvider = "OpenAI";
        settings.ApiEndpoint = ApiProviders.GetEndpoint("OpenAI");
        settings.Model = "gpt-6-luna";
        settings.MaxTokens = 256;
        settings.EmbeddingModel = "text-embedding-3-large";
        settings.SystemPrompt = "Identify the boarding gate using the supplied notice.";
        settings.UseRag = true;
        settings.RagRetrievalMode = RetrievalMode.Keyword;
        settings.GenerateTitles = true;
        settings.TitleMode = AiAutomationMode.Suggest;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(80));
        var ct = timeout.Token;
        const string text = "The night shuttle uses gate 12.";
        await db.ImportDocumentAsync("notice.txt", text, [text]);
        try
        {
            var hit = await host.Rag.RetrieveWithTraceAsync("night shuttle", mode: RetrievalMode.Keyword, cancellationToken: ct);
            Assert.AreEqual(0, host.Status.NetworkCallCount);
            Assert.AreEqual(text, hit.Result.Evidence!.Items.Single().Text);
            var chat = new ChatService(db, host.Models, host.Rag, host.Settings);
            var thread = await chat.CreateConversationAsync("Untitled");
            const string question = "Which gate does the night shuttle use? Start with its number.";
            var answer = new StringBuilder();
            await foreach (var piece in chat.SendMessageAsync(thread.Id, question, ct))
                answer.Append(piece);
            Assert.IsTrue(answer.ToString().Contains("12", StringComparison.Ordinal));
            Assert.AreEqual(question, (await chat.GetMessagesAsync(thread.Id)).Single().Content);
            await chat.AddMessageAsync(thread.Id, "assistant", answer.ToString());
            var title = await chat.GenerateConversationTitleAsync(question, answer.ToString(), ct);
            var proposal = await db.ProposeTitleAsync(thread.Id, thread.Title, title, settings.TitleMode);
            Assert.IsTrue(proposal is TitleChange { CanApply: true });
            Assert.AreEqual(thread.Title, (await chat.GetConversationsAsync()).Single().Title);
            var pending = (await db.GetLastTitleChangeAsync(thread.Id))!;
            Assert.IsTrue(await db.DecideTitleAsync(thread.Id, pending.Id, TitleChoice.Apply) is TitleChange { CanUndo: true });
            var applied = (await db.GetLastTitleChangeAsync(thread.Id))!;
            Assert.AreEqual(title.Trim(), (await chat.GetConversationsAsync()).Single().Title);
            Assert.IsTrue(await db.DecideTitleAsync(thread.Id, applied.Id, TitleChoice.Undo) is TitleChange { Step: TitleStep.Undone });
            Assert.AreEqual(thread.Title, (await chat.GetConversationsAsync()).Single().Title);
            await host.Rag.GenerateEmbeddingsAsync(cancellationToken: ct);
            var vector = await host.Rag.RetrieveWithTraceAsync("shuttle", minSimilarity: 0.0, mode: RetrievalMode.Vector, cancellationToken: ct);
            Assert.AreEqual(1, vector.Result.Chunks.Count);
            Assert.AreEqual("notice.txt", vector.Result.Chunks.Single().DocumentName);
            Assert.AreEqual(4, ledger.Rows.Count);
            Assert.AreEqual(4, host.Status.NetworkCallCount);
            Assert.IsTrue(ledger.Rows.All(r => r.Success && r.TokenSource == UsageTokenSource.Provider && r.Cost is > 0));
        }
        finally
        {
            var index = 0;
            foreach (var r in ledger.Rows)
                TestContext.WriteLine(string.Create(CultureInfo.InvariantCulture,
                    $"USAGE {++index} {r.Task} {r.InputTokens} {r.OutputTokens} {r.Cost:0.000000000} {r.Currency} {r.TokenSource}"));
        }
    }

    [TestMethod, TestCategory("LiveAnalysis")]
    public async Task AnalysisStreamsAndParsesOneProviderResponse()
    {
        var key = Environment.GetEnvironmentVariable("WPFLLM_TEST_OPENAI_KEY");
        if (Environment.GetEnvironmentVariable("RUN_LIVE_TESTS") != "1" || string.IsNullOrWhiteSpace(key))
            Assert.Inconclusive("Use a scoped profile and RUN_LIVE_TESTS for live analysis.");

        using var db = new TestDatabaseService();
        await db.InitializeAsync();
        var ledger = new Usage();
        using var host = new TestServices(db, ledger, Environment.GetEnvironmentVariable("WPFLLM_TEST_OPENAI_ORG"));
        var settings = await host.Settings.GetSettingsAsync();
        settings.ApiKey = key!;
        settings.UseOpenRouter = false;
        settings.NativeProvider = "OpenAI";
        settings.ApiEndpoint = ApiProviders.GetEndpoint("OpenAI");
        settings.Model = "gpt-6-luna";
        settings.MaxTokens = 1300;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(80));
        var service = new DocumentAnalysisService(host.Models, host.Settings);
        var displayed = "";
        var updates = 0;
        try
        {
            var result = await service.AnalyzeAsync(
                "The winter observatory tour starts at 19:45. Please confirm the starting time by Friday.",
                timeout.Token, text => { displayed = text; updates++; });
            Assert.IsTrue(updates > 0 && displayed.Contains("19:45", StringComparison.Ordinal));
            Assert.IsTrue(!string.IsNullOrWhiteSpace(result.Summary) && displayed.Contains(result.Summary, StringComparison.Ordinal));
            Assert.IsTrue(result.KeyPoints.Count > 0);
            Assert.AreEqual(1, host.Status.NetworkCallCount);
            var call = ledger.Rows.Single();
            Assert.IsTrue(call.Success && call.Task == ModelTasks.Analysis &&
                call.TokenSource == UsageTokenSource.Provider && call.Cost > 0);
        }
        finally
        {
            var index = 0;
            foreach (var r in ledger.Rows)
                TestContext.WriteLine(string.Create(CultureInfo.InvariantCulture,
                    $"USAGE {++index} {r.Task} {r.InputTokens} {r.OutputTokens} {r.Cost:0.000000000} {r.Currency} {r.TokenSource}"));
        }
    }

    private sealed class Usage : ILlmUsageSink
    {
        public ConcurrentQueue<LlmUsageRecord> Rows { get; } = new();
        public ValueTask RecordAsync(LlmUsageRecord record, CancellationToken cancellationToken)
        {
            Rows.Enqueue(record);
            return ValueTask.CompletedTask;
        }
    }
}
