using System.IO;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using WPFLLM.Models;

namespace WPFLLM.Services;

public interface ILocalEmbeddingService
{
    Task<float[]> GetEmbeddingAsync(string text, CancellationToken cancellationToken = default);
    Task<float[]> GetEmbeddingAsync(string text, bool isQuery, CancellationToken cancellationToken = default);
    Task<float[]> EmbedWithAsync(string modelId, string text, bool isQuery, CancellationToken cancellationToken);
    Task<bool> IsAvailableAsync();
    string? LoadedModel { get; }
    Task UnloadAsync(string modelId);
    Task InitializeAsync(string modelId, CancellationToken cancellationToken = default);
    void Dispose();
    int GetDimensions();
}

public class LocalEmbeddingService : ILocalEmbeddingService, IDisposable
{
    private InferenceSession? _session;
    private Tokenizers.HuggingFace.Tokenizer.Tokenizer? _tokenizer;
    private string? _currentModelId;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly CancellationTokenSource _lifetime = new();
    private volatile bool _disposed;
    private const int MaxSequenceLength = 512;
    public string? LoadedModel => Volatile.Read(ref _currentModelId);

    public Task InitializeAsync(string modelId, CancellationToken cancellationToken = default) =>
        RunExclusiveAsync(modelId, null, false, cancellationToken);
    public Task<float[]> GetEmbeddingAsync(string text, CancellationToken cancellationToken = default) =>
        GetEmbeddingAsync(text, true, cancellationToken);

    public Task<float[]> GetEmbeddingAsync(string text, bool isQuery, CancellationToken cancellationToken = default) =>
        RunExclusiveAsync(null, text, isQuery, cancellationToken);

    public Task<float[]> EmbedWithAsync(string modelId, string text, bool isQuery, CancellationToken cancellationToken) =>
        RunExclusiveAsync(modelId, text, isQuery, cancellationToken);

    // Keep model selection and inference in one lease. A settings change cannot switch tokenizers
    // halfway through a request. Native loading and inference stay off the UI thread.
    private async Task<float[]> RunExclusiveAsync(string? modelId, string? text, bool isQuery, CancellationToken ct)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        using var request = CancellationTokenSource.CreateLinkedTokenSource(ct, _lifetime.Token);
        ct = request.Token;
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (modelId is not null && _currentModelId != modelId)
            {
                if (!EmbeddingModels.Available.ContainsKey(modelId)) throw new ArgumentException("Unknown embedding model.");
                var directory = await ModelDownloadService.VerifiedDirectoryAsync(modelId, ct).ConfigureAwait(false);
                await Task.Run(() => Load(modelId, directory), ct).ConfigureAwait(false);
                ct.ThrowIfCancellationRequested();
            }
            if (text is null) return [];
            var result = await Task.Run(() => Infer(text, isQuery, ct), ct).ConfigureAwait(false);
            ct.ThrowIfCancellationRequested();
            return result;
        }
        catch (OnnxRuntimeException) when (ct.IsCancellationRequested) { throw new OperationCanceledException(ct); }
        finally { Release(); }
    }

    private void Load(string id, string directory)
    {
        Unload();
        using var options = new SessionOptions
        {
            GraphOptimizationLevel = GraphOptimizationLevel.ORT_ENABLE_ALL,
            IntraOpNumThreads = Math.Clamp(Environment.ProcessorCount / 2, 1, 4),
            InterOpNumThreads = 1,
        };
        var tokenizer = Tokenizers.HuggingFace.Tokenizer.Tokenizer.FromFile(Path.Combine(directory, "tokenizer.json"));
        try
        {
            _session = new InferenceSession(Path.Combine(directory, "model.onnx"), options);
            _tokenizer = tokenizer;
            Volatile.Write(ref _currentModelId, id);
        }
        catch
        {
            tokenizer.Dispose();
            throw;
        }
    }

    private float[] Infer(string text, bool isQuery, CancellationToken ct)
    {
        if (_session is null || _tokenizer is null) throw new InvalidOperationException("Load a local embedding model first.");
        var prefixedText = PrepareE5Text(text, isQuery);
        var encoded = _tokenizer.Encode(prefixedText, true, includeAttentionMask: true).First();
        var inputIds = encoded.Ids.Take(MaxSequenceLength).Select(x => (long)x).ToArray();
        if (inputIds.Length == 0) throw new InvalidDataException("The tokenizer produced no tokens.");
        if (encoded.Ids.Count > inputIds.Length) inputIds[^1] = encoded.Ids[^1];
        var attentionMask = encoded.AttentionMask.Take(inputIds.Length).Select(x => (long)x).ToArray();
        var ids = new DenseTensor<long>(inputIds, [1, inputIds.Length]);
        var mask = new DenseTensor<long>(attentionMask, [1, attentionMask.Length]);
        var inputs = new List<NamedOnnxValue>
        {
            NamedOnnxValue.CreateFromTensor("input_ids", ids),
            NamedOnnxValue.CreateFromTensor("attention_mask", mask)
        };
        // BERT graphs request segment IDs for a single sequence. XLM-R graphs generally omit them.
        if (_session.InputMetadata.ContainsKey("token_type_ids"))
            inputs.Add(NamedOnnxValue.CreateFromTensor("token_type_ids", new DenseTensor<long>(new long[inputIds.Length], [1, inputIds.Length])));
        using var options = new RunOptions();
        using var terminate = ct.Register(() => options.Terminate = true);
        ct.ThrowIfCancellationRequested();
        using var results = _session.Run(inputs, _session.OutputMetadata.Keys.ToArray(), options);
        var output = results.FirstOrDefault(r => r.Name == "last_hidden_state") ?? results.First();
        var normalized = L2Normalize(MeanPooling(output.AsTensor<float>(), attentionMask));
        if (normalized.Length != GetDimensions() || !normalized.All(float.IsFinite))
            throw new InvalidDataException("The ONNX output does not match the selected encoder.");
        return normalized;
    }

    private string PrepareE5Text(string text, bool isQuery)
    {
        // Get model info for instruct format check
        if (_currentModelId != null && EmbeddingModels.Available.TryGetValue(_currentModelId, out var modelInfo))
        {
            if (modelInfo.IsInstructModel)
            {
                // Instruct models: "Instruct: {task}\nQuery: {query}" for queries, no prefix for documents
                if (isQuery)
                {
                    if (text.StartsWith("Instruct:"))
                        return text;
                    return $"Instruct: {modelInfo.DefaultTaskInstruction}\nQuery: {text}";
                }
                else
                {
                    // Documents don't need prefix for instruct models
                    return text;
                }
            }
        }
        
        // Standard E5 models: query:/passage: prefixes
        var prefix = isQuery ? "query: " : "passage: ";
        
        // Don't double-prefix
        if (text.StartsWith("query:") || text.StartsWith("passage:"))
            return text;
            
        return prefix + text;
    }

    private static float[] MeanPooling(Tensor<float> lastHiddenState, long[] attentionMask)
    {
        var dimensions = lastHiddenState.Dimensions.ToArray();
        
        // Shape: [batch, seq_len, hidden_size]
        if (dimensions.Length == 2)
        {
            var result = new float[dimensions[1]];
            for (int i = 0; i < dimensions[1]; i++)
                result[i] = lastHiddenState[0, i];
            return result;
        }

        var seqLen = dimensions[1];
        var hiddenSize = dimensions[2];
        var embedding = new float[hiddenSize];
        var sumMask = 0f;

        for (int i = 0; i < seqLen; i++)
        {
            if (attentionMask[i] == 1)
            {
                for (int j = 0; j < hiddenSize; j++)
                    embedding[j] += lastHiddenState[0, i, j];
                sumMask += 1f;
            }
        }

        if (sumMask > 0)
            for (int i = 0; i < hiddenSize; i++)
                embedding[i] /= sumMask;

        return embedding;
    }

    private static float[] L2Normalize(float[] vector)
    {
        var norm = (float)Math.Sqrt(vector.Sum(x => x * x));
        if (norm < 1e-12f) return vector;
        return vector.Select(x => x / norm).ToArray();
    }

    public Task<bool> IsAvailableAsync() => Task.FromResult(LoadedModel is not null);
    public int GetDimensions() => LoadedModel is { } id ? EmbeddingModels.Available[id].Dimensions : 0;

    public async Task UnloadAsync(string modelId)
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try { if (_currentModelId == modelId) Unload(); }
        finally { Release(); }
    }

    private void Unload()
    {
        Volatile.Write(ref _currentModelId, null);
        _tokenizer?.Dispose();
        _tokenizer = null;
        _session?.Dispose();
        _session = null;
    }

    private void Release()
    {
        _gate.Release();
        if (_disposed) DisposeIfIdle();
    }

    private void DisposeIfIdle()
    {
        if (!_gate.Wait(0)) return;
        try { Unload(); }
        finally { _gate.Release(); }
    }

    public void Dispose()
    {
        _disposed = true;
        _lifetime.Cancel();
        DisposeIfIdle();
    }
}
