namespace WPFLLM.Services;

public interface ILocalLlmService
{
    Task<bool> IsAvailableAsync();
    Task InitializeAsync(string modelId, CancellationToken cancellationToken = default);
    IAsyncEnumerable<string> GenerateStreamAsync(string prompt, string? systemPrompt = null, CancellationToken cancellationToken = default, int maxNewTokens = 512);
    Task<bool> IsModelDownloadedAsync(string modelId);
    Task DownloadModelAsync(string modelId, IProgress<(long downloaded, long total, string status)>? progress = null, CancellationToken cancellationToken = default);
    void Dispose();
}
