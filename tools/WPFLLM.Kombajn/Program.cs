using Kombajn.Testing.Scenarios;
using Microsoft.Extensions.DependencyInjection;
using WPFLLM.Models;
using WPFLLM.Services;

var scenario = new Scenario<Library>("wpfllm-notice", seed: 12, [
    new("import", async (s, _) =>
    {
        const string line = "Night arrivals must use the east gate.";
        var content = new string('x', 760) + "\n" + line;
        var document = await s.Database.ImportDocumentAsync("Handbook.md", content, [content]);
        s.DocumentId = document.Id;
        s.Expected = 1;
    }),
    new("quote", async (s, ct) =>
    {
        var result = await s.Lookup.FilesAsync("night arrivals", 320, ct);
        if (result.Bytes > 320 || result.Items.Count != 1) throw new InvalidDataException("Unexpected evidence.");
        s.Saved = result.Items.Single();
    }),
    new("reopen", async (s, _) => await s.Database.InitializeAsync()),
    new("withdraw", async (s, _) =>
    {
        await s.Database.DeleteDocumentAsync(s.DocumentId);
        s.Expected = 0;
    }),
], [
    new("index-and-storage", async (s, ct) =>
    {
        var matches = await s.Database.SearchChunksFtsAsync("arrivals");
        if (matches.Count != s.Expected || await s.Database.CountChunksAsync() != s.Expected)
            return InvariantCheck.Violated("index-or-record-mismatch");
        if (s.Saved is { } quote)
        {
            var check = await s.Lookup.CheckAsync(quote, ct);
            if ((check is SourceMatch) != (s.Expected == 1)) return InvariantCheck.Violated("stale-quote");
            if (quote.Text != "Night arrivals must use the east gate.")
                return InvariantCheck.Violated("match-lost-at-budget");
        }
        return InvariantCheck.Passed();
    }),
]);

var runner = new ScenarioRunner<Library>(async (_, _) =>
{
    var library = new Library();
    await library.Database.InitializeAsync();
    return library;
});
var report = await runner.RunAsync(scenario);
report.ThrowIfNotPassed();
var replay = await runner.ReplayAsync(scenario, report.Replay);
replay.ThrowIfNotPassed();
Console.WriteLine($"Kombajn {report.Status} · {report.ExecutedStepIds.Count} steps · replay {replay.Status}");

sealed class Library : IAsyncDisposable
{
    private readonly DirectoryInfo _temp = Directory.CreateTempSubdirectory("wpfllm-scenario-");
    private readonly ServiceProvider _host;
    public DatabaseService Database { get; }
    public SourceLookup Lookup { get; }
    public long DocumentId { get; set; }
    public int Expected { get; set; }
    public SourceCard? Saved { get; set; }

    public Library()
    {
        Database = new DatabaseService(Path.Combine(_temp.FullName, "scenario.db"));
        var services = new ServiceCollection();
        services.AddHttpClient();
        _host = services.BuildServiceProvider();
        Lookup = new SourceLookup(Database, new SettingsService(Database), _host.GetRequiredService<IHttpClientFactory>());
    }

    public async ValueTask DisposeAsync()
    {
        await _host.DisposeAsync();
        if (_temp.Exists && _temp.LinkTarget is null && _temp.Name.StartsWith("wpfllm-scenario-", StringComparison.Ordinal))
            _temp.Delete(recursive: true);
    }
}
