using System.Runtime.CompilerServices;
using Microsoft.ML.OnnxRuntimeGenAI;
using WPFLLM.Models;

namespace WPFLLM.Services;

public sealed class LocalLlmService(IModelDownloadService downloads) : ILocalLlmService, IDisposable
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly CancellationTokenSource _lifetime = new();
    private OgaHandle? _handle;
    private Model? _model;
    private Tokenizer? _tokenizer;
    private volatile string? _currentModelId;
    private volatile bool _disposed;

    public Task<bool> IsAvailableAsync() => Task.FromResult(_currentModelId is not null);
    public Task<bool> IsModelDownloadedAsync(string modelId) =>
        LocalLlmModels.Available.ContainsKey(modelId) ? downloads.IsModelDownloadedAsync(modelId) : Task.FromResult(false);

    public async Task InitializeAsync(string modelId, CancellationToken ct = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        using var request = CancellationTokenSource.CreateLinkedTokenSource(ct, _lifetime.Token);
        ct = request.Token;
        if (!LocalLlmModels.Available.ContainsKey(modelId)) throw new ArgumentException("Unknown chat model.");
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_currentModelId == modelId) return;
            var directory = await ModelDownloadService.VerifiedDirectoryAsync(modelId, ct).ConfigureAwait(false);
            await Task.Run(() =>
            {
                _handle ??= new OgaHandle();
                using var config = new Config(directory);
                config.Overlay("""
                    {"model":{"decoder":{"session_options":{"intra_op_num_threads":4,"inter_op_num_threads":1}}}}
                    """);
                var model = new Model(config);
                Tokenizer tokenizer;
                try
                {
                    ct.ThrowIfCancellationRequested();
                    tokenizer = new Tokenizer(model);
                }
                catch { model.Dispose(); throw; }
                _tokenizer?.Dispose();
                _model?.Dispose();
                _model = model;
                _tokenizer = tokenizer;
                _currentModelId = modelId;
            }, ct).ConfigureAwait(false);
            ct.ThrowIfCancellationRequested();
        }
        finally { Release(); }
    }

    public async IAsyncEnumerable<string> GenerateStreamAsync(string prompt, string? systemPrompt = null,
        [EnumeratorCancellation] CancellationToken ct = default, int maxNewTokens = 512)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        using var request = CancellationTokenSource.CreateLinkedTokenSource(ct, _lifetime.Token);
        ct = request.Token;
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_model is null || _tokenizer is null || _currentModelId is null)
                throw new InvalidOperationException("Load the local chat model first.");
            var limit = LocalLlmModels.Available[_currentModelId].ContextLength;
            var system = systemPrompt ?? "You are a helpful assistant.";
            var fullPrompt = $"<|system|>\n{system}<|end|>\n<|user|>\n{prompt}<|end|>\n<|assistant|>\n";
            using var input = _tokenizer.Encode(fullPrompt);
            var promptLength = input[0].Length;
            if (promptLength >= limit)
                throw new InvalidOperationException("This chat is too long for the local model. Start a new conversation or reduce the evidence budget.");

            using var options = new GeneratorParams(_model);
            options.SetSearchOption("max_length", Math.Min(limit, promptLength + Math.Clamp(maxNewTokens, 1, limit)));
            options.SetSearchOption("repetition_penalty", 1.1);
            using var generator = new Generator(_model, options);
            using var stream = _tokenizer.CreateStream();
            await Task.Run(() => generator.AppendTokenSequences(input), ct).ConfigureAwait(false);
            while (true)
            {
                ct.ThrowIfCancellationRequested();
                if (generator.IsDone()) break;
                // Each MoveNext can resume on the WPF dispatcher after a yield.
                await Task.Run(generator.GenerateNextToken, ct).ConfigureAwait(false);
                ct.ThrowIfCancellationRequested();
                var tokens = generator.GetNextTokens();
                if (tokens.Length == 0) continue;
                var text = stream.Decode(tokens[0]);
                if (!string.IsNullOrEmpty(text)) yield return text;
            }
        }
        finally { Release(); }
    }

    public Task DownloadModelAsync(string modelId, IProgress<(long downloaded, long total, string status)>? progress = null,
        CancellationToken ct = default)
    {
        if (!LocalLlmModels.Available.ContainsKey(modelId)) throw new ArgumentException("Unknown chat model.");
        return downloads.DownloadModelAsync(modelId, progress is null ? null : new DownloadProgress(progress), ct);
    }

    private sealed class DownloadProgress(IProgress<(long, long, string)> output) : IProgress<ModelDownloadProgress>
    {
        public void Report(ModelDownloadProgress value) =>
            output.Report((value.BytesDownloaded, value.TotalBytes, value.Status));
    }

    private void Release()
    {
        // A consumer may still be between tokens when the window closes.
        _gate.Release();
        if (_disposed) DisposeIfIdle();
    }

    private void DisposeIfIdle()
    {
        if (!_gate.Wait(0)) return;
        try
        {
            _currentModelId = null;
            _tokenizer?.Dispose();
            _tokenizer = null;
            _model?.Dispose();
            _model = null;
            _handle?.Dispose();
            _handle = null;
        }
        finally { _gate.Release(); }
    }

    public void Dispose()
    {
        _disposed = true;
        _lifetime.Cancel();
        DisposeIfIdle();
    }
}
