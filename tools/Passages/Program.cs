using System.Globalization;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using WPFLLM.Models;
using WPFLLM.Services;

Console.OutputEncoding = Encoding.UTF8;
const string Help = """
    dotnet run -- [en|pl] [bytes] ["search text"] [--withdraw]

    dotnet run -- --snapshots

    Search the temporary observatory library. The default budget is 320 bytes.
    --withdraw removes the first matching document from this temporary copy
    and checks the same citation again. No user library or model is opened.
    """;
if (args is ["--snapshots"])
{
    Console.WriteLine(await Observations.RecordAsync());
    return 0;
}
if (args is ["-h"] or ["--help"])
{
    Console.WriteLine(Help);
    return 0;
}

bool withdraw = args is [.., "--withdraw"];
var inputs = withdraw ? args[..^1] : args;
if (inputs.Length > 3 || (inputs.Length > 0 && inputs[0] is not ("en" or "pl")))
    return Usage();

bool polish = inputs.Length > 0 && inputs[0] == "pl";
int budget = 320;
if (inputs.Length > 1 && (!int.TryParse(inputs[1], NumberStyles.None, CultureInfo.InvariantCulture, out budget)
    || budget is < PassageWindow.MinBytes or > PassageWindow.MaxBytes))
    return Usage();

var query = inputs.Length > 2 ? inputs[2] : Observations.Term(polish);
if (string.IsNullOrWhiteSpace(query) || query.Length > PassageWindow.MaxQueryLength ||
    query.Any(char.IsControl) || query.StartsWith("--", StringComparison.Ordinal))
    return Usage();

// Reuse the desktop's sample, source lookup, byte accounting and verification.
// The client factory is part of SourceLookup's constructor. Only local methods run.
using var sample = new SampleLibrary();
var db = await sample.OpenAsync(polish);
await using var host = new ServiceCollection().AddHttpClient().BuildServiceProvider();
var lookup = Observations.CreateLookup(db, host);
var results = await lookup.FilesAsync(query, budget, default);

Console.WriteLine(polish ? $"Obserwatorium  ·  „{query}”" : $"Observatory  ·  “{query}”");
Console.WriteLine($"{results.Status}  ·  {results.Bytes}/{budget} B  ·  " +
    (polish ? $"pominięte fragmenty {results.Omitted}" : $"omitted chunks {results.Omitted}"));
if (results.Bytes > budget) return Failed("Evidence exceeds its budget.");
if (results.Items.Count == 0)
{
    Console.WriteLine((polish, results.Status) switch
    {
        (true, "budget_too_small") => "Zwiększ limit. Żaden pasujący wiersz nie mieści się w całości.",
        (false, "budget_too_small") => "Increase the budget. No matching line fits in full.",
        (true, _) => "Nie znaleziono takiego hasła.",
        (false, _) => "No matching term in the sample."
    });
    if (withdraw)
    {
        Console.Error.WriteLine(polish
            ? "Brak cytatu. Nie wycofano dokumentu."
            : "No passage was selected. No document was withdrawn.");
        return 3;
    }
    return 0;
}

foreach (var card in results.Items)
{
    if (await lookup.CheckAsync(card, default) is not SourceMatch source || !card.Matches(source.Content))
        return Failed("A passage no longer matches the stored source.");
    Console.WriteLine();
    Console.WriteLine(card.Citation);
    Console.WriteLine(polish ? "Zgodność ze źródłem potwierdzona." : "Verified against the stored chunk.");
}

if (withdraw)
{
    var first = results.Items[0];
    if (first.Source is not FileSource file) return Failed("The sample returned an unexpected source.");
    await db.DeleteDocumentAsync(file.Document);
    if (await lookup.CheckAsync(first, default) is not SourceUnavailable)
        return Failed("The withdrawn document still verified.");
    Console.WriteLine();
    Console.WriteLine(polish
        ? "Po wycofaniu dokumentu pierwszy cytat stracił potwierdzenie."
        : "After withdrawal the first citation no longer verifies.");
}
return 0;

static int Failed(string message)
{
    Console.Error.WriteLine(message);
    return 1;
}

static int Usage()
{
    Console.Error.WriteLine(Help);
    return 2;
}
