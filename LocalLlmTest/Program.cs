using Microsoft.Extensions.DependencyInjection;
using WPFLLM.Models;
using WPFLLM.Services;

if (Environment.GetEnvironmentVariable("RUN_LIVE_TESTS") != "1" ||
    args.Length is < 1 or > 2 || (args.Length == 2 && args[1] != "--download") ||
    (!EmbeddingModels.Available.ContainsKey(args[0]) && !LocalLlmModels.Available.ContainsKey(args[0])))
{
    Console.Error.WriteLine("Set RUN_LIVE_TESTS=1 and pass a local model ID. Add --download to fetch weights.");
    return 2;
}

var id = args[0];
using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(40));
var ct = timeout.Token;
Console.CancelKeyPress += (_, e) => { e.Cancel = true; timeout.Cancel(); };
var services = new ServiceCollection();
services.AddHttpClient();
services.AddSingleton<IModelDownloadService, ModelDownloadService>();
services.AddSingleton<ILocalEmbeddingService, LocalEmbeddingService>();
services.AddSingleton<ILocalLlmService, LocalLlmService>();
using var host = services.BuildServiceProvider();
var downloads = host.GetRequiredService<IModelDownloadService>();
if (args.Length == 2)
{
    Console.WriteLine($"Downloading and verifying {id} in the local model folder.");
    await downloads.DownloadModelAsync(id, cancellationToken: ct);
}
if (!await downloads.IsModelDownloadedAsync(id))
{
    Console.Error.WriteLine("The model is incomplete. Use --download to install it.");
    return 3;
}
Console.WriteLine($"{id} · {await downloads.GetDownloadedSizeAsync(id)} bytes");

if (EmbeddingModels.Available.TryGetValue(id, out var info))
{
    var model = host.GetRequiredService<ILocalEmbeddingService>();
    await model.InitializeAsync(id, ct);
    using var aborted = new CancellationTokenSource();
    aborted.Cancel();
    try
    {
        await model.GetEmbeddingAsync("Stopped lookup", true, aborted.Token);
        throw new InvalidDataException("A cancelled lookup completed.");
    }
    catch (OperationCanceledException) when (aborted.IsCancellationRequested) { }
    var query = await model.GetEmbeddingAsync("Which gate opens at night?", true, ct);
    var match = await model.GetEmbeddingAsync("The east gate opens at night.", false, ct);
    var other = await model.GetEmbeddingAsync("Bake the bread with flour and yeast.", false, ct);
    static double Dot(float[] x, float[] y) => x.Zip(y, (a, b) => (double)a * b).Sum();
    foreach (var vector in new[] { query, match, other })
        if (vector.Length != info.Dimensions || !vector.All(float.IsFinite) || Math.Abs(Dot(vector, vector) - 1) > 0.001)
            throw new InvalidDataException("Unexpected embedding shape or norm.");
    Console.WriteLine($"Dimensions {query.Length} · gate {Dot(query, match):F4} · bread {Dot(query, other):F4}");
    if (Dot(query, match) <= Dot(query, other)) throw new InvalidDataException("Unexpected passage ranking.");
}
else
{
    var model = host.GetRequiredService<ILocalLlmService>();
    await model.InitializeAsync(id, ct);
    using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
    var started = false;
    try
    {
        await foreach (var piece in model.GenerateStreamAsync("List all numbers from 1 to 50.", cancellationToken: stop.Token))
        {
            if (started) throw new InvalidDataException("A token arrived after cancellation.");
            started = true;
            stop.Cancel();
        }
        throw new InvalidDataException("Cancellation was ignored.");
    }
    catch (OperationCanceledException) when (started && stop.IsCancellationRequested && !ct.IsCancellationRequested)
    {
        Console.WriteLine("Stopped after the first token. Reusing the same session.");
    }
    var answer = "";
    await foreach (var token in model.GenerateStreamAsync("Which gate? The shuttle uses gate 12.",
        "Reply with only the gate number.", ct))
    {
        answer += token;
        if (answer.Contains("12", StringComparison.Ordinal) || answer.Length > 40) break;
    }
    Console.WriteLine($"Answer {answer.Trim()}");
    if (!answer.Contains("12", StringComparison.Ordinal)) throw new InvalidDataException("Unexpected local answer.");
}
return 0;
