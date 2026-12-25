using System.IO;
using System.Net.Http;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using WPFLLM.Models;

namespace WPFLLM.Services;

public interface IModelDownloadService
{
    Task<bool> IsModelDownloadedAsync(string modelId);
    Task<ModelDownloadStatus> GetDownloadStatusAsync(string modelId);
    Task DownloadModelAsync(string modelId, IProgress<ModelDownloadProgress>? progress = null, CancellationToken cancellationToken = default);
    Task CancelDownloadAsync(string modelId);
    Task DeleteModelAsync(string modelId);
    Task<long> GetDownloadedSizeAsync(string modelId);
}

public class ModelDownloadProgress
{
    public string FileName { get; set; } = string.Empty;
    public long BytesDownloaded { get; set; }
    public long TotalBytes { get; set; }
    public double ProgressPercent => TotalBytes > 0 ? (double)BytesDownloaded / TotalBytes * 100 : 0;
    public string Status { get; set; } = string.Empty;
    public bool IsComplete { get; set; }
    public string? Error { get; set; }
}

public enum ModelDownloadStatus
{
    NotDownloaded,
    Downloading,
    PartiallyDownloaded,
    Downloaded,
    Error
}

public sealed class ModelDownloadService(IHttpClientFactory clients) : IModelDownloadService
{
    private readonly Lock _sync = new();
    private sealed record Transfer(CancellationTokenSource Cancellation, TaskCompletionSource Finished);
    private readonly Dictionary<string, Transfer> _active = new();

    private static string DirectoryFor(string id)
    {
        ModelCatalog.Get(id);
        var parent = new DirectoryInfo(EmbeddingModels.GetModelsPath());
        var directory = new DirectoryInfo(Path.Combine(parent.FullName, id));
        if (parent.LinkTarget is not null || directory.LinkTarget is not null)
            throw new IOException("The model folder cannot be a symbolic link.");
        return directory.FullName;
    }

    private static FileInfo Part(string directory, string name)
    {
        var file = new FileInfo(Path.Combine(directory, name));
        if (file.LinkTarget is not null) throw new IOException("Model files cannot be symbolic links.");
        return file;
    }

    public Task<bool> IsModelDownloadedAsync(string modelId)
    {
        if (!ModelCatalog.Packages.TryGetValue(modelId, out var package)) return Task.FromResult(false);
        var dir = DirectoryFor(modelId);
        return Task.FromResult(package.Files.All(f => Part(dir, f.Name) is { Exists: true } file && file.Length == f.Bytes));
    }

    public async Task<ModelDownloadStatus> GetDownloadStatusAsync(string modelId)
    {
        lock (_sync)
            if (_active.ContainsKey(modelId)) return ModelDownloadStatus.Downloading;
        if (await IsModelDownloadedAsync(modelId)) return ModelDownloadStatus.Downloaded;
        return await GetDownloadedSizeAsync(modelId) > 0
            ? ModelDownloadStatus.PartiallyDownloaded : ModelDownloadStatus.NotDownloaded;
    }

    public Task<long> GetDownloadedSizeAsync(string modelId)
    {
        if (!ModelCatalog.Packages.TryGetValue(modelId, out var package)) return Task.FromResult(0L);
        var dir = DirectoryFor(modelId);
        long total = 0;
        foreach (var spec in package.Files)
        {
            var final = Part(dir, spec.Name);
            var partial = Part(dir, spec.Name + ".partial");
            total += final.Exists && final.Length == spec.Bytes ? spec.Bytes :
                partial.Exists ? Math.Min(partial.Length, spec.Bytes) : 0;
        }
        return Task.FromResult(total);
    }

    public async Task CancelDownloadAsync(string modelId)
    {
        Transfer? transfer;
        lock (_sync) _active.TryGetValue(modelId, out transfer);
        if (transfer is null) return;
        try { await transfer.Cancellation.CancelAsync().ConfigureAwait(false); }
        catch (ObjectDisposedException) { /* Transfer already finished. */ }
        await transfer.Finished.Task.ConfigureAwait(false);
    }

    public Task DeleteModelAsync(string modelId)
    {
        var dir = DirectoryFor(modelId);
        lock (_sync)
        {
            if (_active.ContainsKey(modelId)) throw new InvalidOperationException("Cancel the download first.");
            // A user may keep extra files in this folder. Only remove known model artifacts.
            foreach (var spec in ModelCatalog.Get(modelId).Files)
                foreach (var name in new[] { spec.Name, spec.Name + ".partial" })
                    if (Part(dir, name) is { Exists: true } file) file.Delete();
        }
        return Task.CompletedTask;
    }

    public async Task DownloadModelAsync(string modelId, IProgress<ModelDownloadProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var package = ModelCatalog.Get(modelId);
        var dir = DirectoryFor(modelId);
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        cts.CancelAfter(TimeSpan.FromHours(2));
        var transfer = new Transfer(cts, new(TaskCreationOptions.RunContinuationsAsynchronously));
        lock (_sync)
            if (!_active.TryAdd(modelId, transfer)) throw new InvalidOperationException("This download is already running.");
        try
        {
            Directory.CreateDirectory(dir);
            using var client = clients.CreateClient();
            long done = 0;
            void Report(string name, long count, bool complete = false) => progress?.Report(new()
            {
                FileName = name, BytesDownloaded = done + count, TotalBytes = package.Bytes,
                Status = name, IsComplete = complete,
            });
            foreach (var spec in package.Files)
            {
                cts.Token.ThrowIfCancellationRequested();
                var final = Part(dir, spec.Name);
                if (!await MatchesAsync(final, spec, cts.Token).ConfigureAwait(false))
                {
                    var partial = Part(dir, spec.Name + ".partial");
                    if (!await MatchesAsync(partial, spec, cts.Token).ConfigureAwait(false))
                    {
                        if (partial.Exists && partial.Length >= spec.Bytes) partial.Delete();
                        await ReceiveAsync(client, package.Address(spec), partial, spec, n => Report(spec.Name, n),
                            cts.Token).ConfigureAwait(false);
                        if (!await MatchesAsync(partial, spec, cts.Token).ConfigureAwait(false))
                        {
                            partial.Delete();
                            throw new InvalidDataException($"File verification failed for {spec.Name}. Download again.");
                        }
                    }
                    cts.Token.ThrowIfCancellationRequested();
                    File.Move(partial.FullName, final.FullName, overwrite: true);
                }
                done += spec.Bytes;
                Report(spec.Name, 0);
            }
            Report("", 0, true);
        }
        finally
        {
            lock (_sync) _active.Remove(modelId);
            transfer.Finished.TrySetResult();
        }
    }

    internal static async Task<string> VerifiedDirectoryAsync(string id, CancellationToken ct)
    {
        var dir = DirectoryFor(id);
        foreach (var spec in ModelCatalog.Get(id).Files)
        {
            ct.ThrowIfCancellationRequested();
            if (!await MatchesAsync(Part(dir, spec.Name), spec, ct).ConfigureAwait(false))
                throw new InvalidDataException($"Download {id} again. {spec.Name} is missing or does not match the pinned release.");
        }
        return dir;
    }

    internal static async Task<bool> MatchesAsync(FileInfo file, ModelFile spec, CancellationToken ct)
    {
        file.Refresh();
        if (!file.Exists || file.Length != spec.Bytes) return false;
        await using var stream = new FileStream(file.FullName, FileMode.Open, FileAccess.Read, FileShare.Read,
            128 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
        var actual = await SHA256.HashDataAsync(stream, ct).ConfigureAwait(false);
        return Convert.ToHexStringLower(actual) == spec.Sha256;
    }

    internal static long ResumeOffset(HttpResponseMessage response, long existing, long expected)
    {
        response.EnsureSuccessStatusCode();
        if (response.StatusCode == HttpStatusCode.OK) return 0; // Server ignored Range. Truncate rather than append.
        if (response.StatusCode == HttpStatusCode.PartialContent && response.Content.Headers.ContentRange is
            { Unit: "bytes", From: { } start, To: { } end, Length: { } length } &&
            start == existing && end == expected - 1 && length == expected)
            return existing;
        throw new InvalidDataException("A download returned an unexpected byte range.");
    }

    private static async Task ReceiveAsync(HttpClient client, Uri url, FileInfo file, ModelFile spec,
        Action<long> report, CancellationToken ct)
    {
        file.Refresh();
        long offset = file.Exists ? file.Length : 0;
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        if (offset > 0) request.Headers.Range = new RangeHeaderValue(offset, null);
        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
        offset = ResumeOffset(response, offset, spec.Bytes);
        if (response.Content.Headers.ContentLength is long length && length != spec.Bytes - offset)
            throw new InvalidDataException("A download has an unexpected length.");
        await using var input = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
        await using var output = new FileStream(file.FullName, offset > 0 ? FileMode.Append : FileMode.Create,
            FileAccess.Write, FileShare.None, 128 * 1024, FileOptions.Asynchronous);
        if (output.Length != offset) throw new IOException("The partial file changed.");
        var buffer = new byte[128 * 1024];
        var lastUpdate = Environment.TickCount64;
        report(offset);
        int count;
        while ((count = await input.ReadAsync(buffer, ct).ConfigureAwait(false)) != 0)
        {
            if (count > spec.Bytes - offset) throw new InvalidDataException("A download exceeded the expected size.");
            await output.WriteAsync(buffer.AsMemory(0, count), ct).ConfigureAwait(false);
            offset += count;
            if (Environment.TickCount64 - lastUpdate >= 120)
            {
                report(offset);
                lastUpdate = Environment.TickCount64;
            }
        }
        if (offset != spec.Bytes) throw new EndOfStreamException("The transfer stopped early. Resume the download.");
    }
}
