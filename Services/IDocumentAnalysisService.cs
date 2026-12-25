using WPFLLM.Models;

namespace WPFLLM.Services;

public interface IDocumentAnalysisService
{
    Task<DocumentAnalysisResult> AnalyzeAsync(string text, CancellationToken cancellationToken = default,
        Action<string>? onProgress = null);
    IAsyncEnumerable<string> AnalyzeStreamingAsync(string text, CancellationToken cancellationToken = default);
}
