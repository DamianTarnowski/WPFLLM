using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using WPFLLM.Models;
using WPFLLM.Services;

internal static class Observations
{
    internal static string Term(bool polish) => polish ? "wejscie" : "gat";

    internal static SourceLookup CreateLookup(IDatabaseService db, IServiceProvider host) =>
        new(db, new SettingsService(db), host.GetRequiredService<IHttpClientFactory>());

    // Only the two fictional libraries can enter the downloadable example.
    // The browser displays these results. It does not imitate SQLite ranking.
    internal static async Task<string> RecordAsync()
    {
        using var sample = new SampleLibrary();
        await using var host = new ServiceCollection().AddHttpClient().BuildServiceProvider();
        List<Example> examples = [];
        foreach (bool polish in new[] { false, true })
        {
            var database = await sample.OpenAsync(polish);
            var lookup = CreateLookup(database, host);
            var query = Term(polish);
            List<Source> sources = [];
            List<Measurement> runs = [];
            foreach (int limit in new[] { 256, 320, 420, 640, 1024 })
            {
                var page = await lookup.FilesAsync(query, limit, default);
                if (page.Bytes > limit) throw new InvalidDataException("Evidence exceeds its budget.");
                List<Excerpt> items = [];
                foreach (var card in page.Items)
                {
                    if (await lookup.CheckAsync(card, default) is not SourceMatch verified || !card.Matches(verified.Content))
                        throw new InvalidDataException("The selected passage could not be verified.");
                    var source = new Source(card.Name, verified.Content);
                    if (!sources.Contains(source)) sources.Add(source);
                    items.Add(new(sources.IndexOf(source), card.Start, card.End, card.Text));
                }
                runs.Add(new(limit, page.Bytes, page.Omitted, page.Status, items));
            }
            examples.Add(new(polish ? "pl" : "en", query, sources, runs));
        }
        return JsonSerializer.Serialize(examples, JsonSerializerOptions.Web);
    }

    private sealed record Source(string Name, string Content);
    private sealed record Excerpt(int Source, int Start, int End, string Text);
    private sealed record Measurement(int Limit, int Bytes, int Omitted, string Status, List<Excerpt> Items);
    private sealed record Example(string Language, string Query, List<Source> Sources, List<Measurement> Runs);
}
