using System.Text.Json;
using WPFLLM.Models;

namespace WPFLLM.Services;

/// <summary>
/// A model ID alone is insufficient. Two endpoints may serve unrelated vectors with the same shape.
/// Old unlabelled arrays remain readable by older versions and are re-indexed only on explicit request.
/// </summary>
internal sealed class EmbeddingIndex
{
    private sealed record Entry(string Space, float[] Values);
    private readonly AppSettings _profile;
    private readonly string? _space;

    internal EmbeddingIndex(AppSettings settings)
    {
        _profile = settings with { };
        if (_profile.UseLocalEmbeddings)
        {
            if (!string.IsNullOrWhiteSpace(_profile.LocalEmbeddingModel) &&
                EmbeddingModels.Available.ContainsKey(_profile.LocalEmbeddingModel) &&
                ModelCatalog.Packages.TryGetValue(_profile.LocalEmbeddingModel, out var model))
                _space = $"e5-v2/{model.Repository}@{model.Revision}";
        }
        else if (!_profile.UseLocalLlm && ModelRouting.Select(_profile) is ProviderRoute { EmbeddingModel: { } id } route)
            _space = $"api-v1/{route.Type}/{route.Endpoint}/{id}";
    }

    internal string Encode(float[] values)
    {
        if (_space is null || values.Length == 0 || !values.All(float.IsFinite))
            throw new InvalidDataException("A usable embedding model and vector are required.");
        return JsonSerializer.Serialize(new Entry(_space, values));
    }

    internal float[]? Read(string? data)
    {
        if (_space is null || string.IsNullOrWhiteSpace(data) || data[0] != '{') return null;
        try
        {
            var entry = JsonSerializer.Deserialize<Entry>(data);
            return entry is { Values.Length: > 0 } && entry.Space == _space && entry.Values.All(float.IsFinite)
                ? entry.Values : null;
        }
        catch (JsonException) { return null; }
    }

    internal Task<float[]> EmbedAsync(ILlmService client, string text, bool isQuery, CancellationToken ct) =>
        _space is null ? Task.FromResult(Array.Empty<float>()) : client.GetEmbeddingAsync(text, isQuery, _profile, ct);
}
