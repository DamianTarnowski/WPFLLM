using Microsoft.VisualStudio.TestTools.UnitTesting;
using WPFLLM.Models;

namespace WPFLLM.Tests.Integration;

[TestClass]
public sealed class MemoryServerTests
{
    [TestMethod, TestCategory("LiveMemory")]
    public async Task PublicServerReturnsCurrentEvidenceAndRejectsAnAlteredQuote()
    {
        var url = Environment.GetEnvironmentVariable("WPFLLM_TEST_MEMORY_URL");
        var key = Environment.GetEnvironmentVariable("WPFLLM_TEST_MEMORY_KEY");
        var second = Environment.GetEnvironmentVariable("WPFLLM_TEST_SECOND_KEY");
        var noteId = Environment.GetEnvironmentVariable("WPFLLM_TEST_NOTE_ID");
        if (Environment.GetEnvironmentVariable("WPFLLM_TEST_MEMORY") != "1" ||
            !Uri.TryCreate(url, UriKind.Absolute, out var address) || !address.IsLoopback ||
            string.IsNullOrEmpty(key) || string.IsNullOrEmpty(second) || !Guid.TryParse(noteId, out _))
            Assert.Inconclusive("Use the disposable LLM Memory integration check.");

        using var db = new TestDatabaseService();
        await db.InitializeAsync();
        using var host = new TestServices(db);
        var settings = await host.Settings.GetSettingsAsync();
        settings.UseMemoryServer = true;
        settings.MemoryEndpoint = $"  {url}/  ";
        settings.MemoryKey = key!;
        var result = await host.Lookup.MemoryAsync("observatory", 384, default);
        Assert.IsTrue(result.Bytes <= 384);
        var item = result.Items.Single();
        Assert.IsTrue(item.Source is ServerSource server && server.NoteId == Guid.Parse(noteId!));
        Assert.AreEqual(string.Concat(Enumerable.Repeat("🌙 Noc na Łysej Górze. ", 60)).Length + 2, item.Start);
        Assert.AreEqual("The observatory opens at 19:45.", item.Text);
        Assert.IsFalse(item.Citation.Contains(url!, StringComparison.Ordinal));
        Assert.IsFalse(item.Citation.Contains(key!, StringComparison.Ordinal));
        Assert.IsTrue(await host.Lookup.CheckAsync(item, default) is SourceMatch);
        Assert.IsTrue(await host.Lookup.CheckAsync(item with { Text = item.Text.Replace("19:45", "20:45") }, default)
            is SourceUnavailable);
        var requests = host.Status.NetworkCallCount;
        settings.MemoryKey = second!;
        Assert.IsTrue(await host.Lookup.CheckAsync(item, default) is SourceUnavailable);
        Assert.AreEqual(requests, host.Status.NetworkCallCount, "A new project must not receive the old excerpt.");
        Assert.AreEqual("no_matches", (await host.Lookup.MemoryAsync("observatory", 384, default)).Status);
        settings.MemoryKey = key!;
        var current = (await host.Lookup.MemoryAsync("observatory", 384, default)).Items.Single();
        Assert.IsTrue(await host.Lookup.CheckAsync(current, default) is SourceMatch);

        // Only the disposable fixture withdraws its own note. The desktop client is read-only.
        using var owner = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false });
        owner.DefaultRequestHeaders.Authorization = new("Bearer", key);
        using var removal = await owner.DeleteAsync($"{url}/api/notes/{Guid.Parse(noteId!):D}");
        Assert.AreEqual(System.Net.HttpStatusCode.NoContent, removal.StatusCode);
        Assert.IsTrue(await host.Lookup.CheckAsync(current, default) is SourceUnavailable);
        Assert.AreEqual("no_matches", (await host.Lookup.MemoryAsync("observatory", 384, default)).Status);
        requests = host.Status.NetworkCallCount;
        settings.UseMemoryServer = false;
        Assert.IsTrue(await host.Lookup.CheckAsync(current, default) is SourceUnavailable);
        Assert.AreEqual(requests, host.Status.NetworkCallCount);
        Assert.AreEqual(0, await db.CountChunksAsync());
    }
}
