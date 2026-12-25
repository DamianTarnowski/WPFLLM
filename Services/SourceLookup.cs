using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using WPFLLM.Models;

namespace WPFLLM.Services;

public sealed class SourceLookup(
    IDatabaseService database,
    ISettingsService settings,
    IHttpClientFactory clients)
{
    public const string ClientName = "llm-memory";

    /// <summary>Search only the local SQLite full-text index. No model or remote fallback.</summary>
    public async Task<SourcePage> FilesAsync(string query, int budget, CancellationToken ct,
        IDatabaseService? sample = null)
    {
        var db = sample ?? database;
        if (string.IsNullOrWhiteSpace(query)) return new("no_matches", [], 0, 0);
        ct.ThrowIfCancellationRequested();
        var rows = await db.SearchChunksFtsAsync(query, 12);
        List<RetrievedChunk> ranked = [];
        Dictionary<long, string> names = [];
        foreach (var (candidate, score) in rows)
        {
            ct.ThrowIfCancellationRequested();
            var chunk = await db.FindChunkAsync(candidate.Id);
            if (chunk is null || chunk.Content != candidate.Content) continue;
            if (!names.TryGetValue(chunk.DocumentId, out var name))
            {
                if (await db.GetDocumentNameAsync(chunk.DocumentId) is not { } found) continue;
                names[chunk.DocumentId] = name = found;
            }
            ranked.Add(new RetrievedChunk
            {
                DocumentId = chunk.DocumentId, ChunkId = chunk.Id, DocumentName = name,
                Content = chunk.Content, ChunkIndex = chunk.ChunkIndex, KeywordScore = score,
                KeywordMatches = candidate.KeywordMatches,
            });
        }
        var packet = PassageWindow.Pack(ranked, query, budget);
        var cards = packet.Items.Select((item, index) => new SourceCard(
            new FileSource(item.DocumentId, item.ChunkId, item.ChunkIndex),
            item.Source, index + 1, item.Start, item.End, item.ChunkLength, item.Text)).ToArray();
        return new(packet.Status, cards, packet.ToUtf8().Length, packet.Omitted);
    }

    /// <summary>Send search terms only to a server explicitly selected by the user.</summary>
    public async Task<SourcePage> MemoryAsync(string query, int budget, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(query)) return new("no_matches", [], 0, 0);
        query = query.Trim();
        if (query.Length > PassageWindow.MaxQueryLength)
            throw new ArgumentOutOfRangeException(nameof(query), "Memory search accepts up to 512 characters.");
        var config = (await settings.GetSettingsAsync()) with { };
        ct.ThrowIfCancellationRequested();
        using var http = Client(config);
        var maxBytes = Math.Clamp(budget, PassageWindow.MinBytes, PassageWindow.MaxBytes);
        // Inspect the status before buffering. A large proxy error is not an evidence packet.
        // ResponseHeadersRead stops the HttpClient timeout at the headers, so cover the body too.
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(http.Timeout);
        using var request = new HttpRequestMessage(HttpMethod.Post, "api/recall")
        {
            Content = JsonContent.Create(new { query, maxBytes, maxResults = 6, mode = "text" })
        };
        using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, deadline.Token);
        var json = await ReadEvidenceAsync(response, maxBytes, deadline.Token);
        var packet = JsonSerializer.Deserialize<ServerPacket>(json.Span, JsonSerializerOptions.Web);
        if (packet is not { Items.Count: <= 6, Omitted: >= 0 } || packet.Status is not ("ok" or "abstained" or "no_matches" or "budget_too_small") ||
            (packet.Status == "ok") != (packet.Items.Count > 0))
            throw new InvalidDataException("The selected endpoint did not return LLM Memory 2.0 evidence.");

        List<SourceCard> cards = [];
        foreach (var item in packet.Items)
        {
            if (item is null || item.NoteId == Guid.Empty || string.IsNullOrEmpty(item.Text) ||
                item.Start < 0 || item.End <= item.Start || item.NoteLength < item.End || item.End - item.Start != item.Text.Length)
                throw new InvalidDataException("The selected endpoint returned an invalid source range.");
            cards.Add(new(new ServerSource(http.BaseAddress!.AbsoluteUri, item.NoteId) { Session = config.MemorySession },
                "LLM Memory", cards.Count + 1,
                item.Start, item.End, item.NoteLength, item.Text));
        }
        ct.ThrowIfCancellationRequested();
        if (!SameConnection(await settings.GetSettingsAsync(), config.MemorySession, http.BaseAddress!.AbsoluteUri))
            throw new InvalidOperationException("The memory connection changed. Search again.");
        return new(packet.Status, cards, json.Length, packet.Omitted);
    }

    internal static async Task<ReadOnlyMemory<byte>> ReadEvidenceAsync(HttpResponseMessage response, int maxBytes,
        CancellationToken ct)
    {
        response.EnsureSuccessStatusCode();
        const string message = "The response exceeded the requested evidence budget.";
        if (response.Content.Headers.ContentLength > maxBytes) throw new InvalidDataException(message);
        // The caller owns the response, which also owns this stream.
        var stream = await response.Content.ReadAsStreamAsync(ct);
        var buffer = new byte[maxBytes + 1];
        var count = await stream.ReadAtLeastAsync(buffer, buffer.Length, throwOnEndOfStream: false, cancellationToken: ct);
        if (count > maxBytes) throw new InvalidDataException(message);
        return buffer.AsMemory(0, count);
    }

    public async Task<SourceCheck> CheckAsync(SourceCard quote, CancellationToken ct, IDatabaseService? sample = null)
    {
        ct.ThrowIfCancellationRequested();
        switch (quote.Source)
        {
            case FileSource local:
                var db = sample ?? database;
                var chunk = await db.FindChunkAsync(local.Chunk);
                if (chunk is null || chunk.DocumentId != local.Document || chunk.ChunkIndex != local.Index ||
                    !quote.Matches(chunk.Content) || await db.GetDocumentNameAsync(local.Document) != quote.Name)
                    return new SourceUnavailable("The stored file or passage has changed.");
                return new SourceMatch(chunk.Content);

            case ServerSource remote:
                var config = (await settings.GetSettingsAsync()) with { };
                ct.ThrowIfCancellationRequested();
                if (!SameConnection(config, remote.Session, remote.Origin))
                    return new SourceUnavailable("The memory connection changed. Search again.");
                using (var http = Client(config))
                {
                    var proof = new { remote.NoteId, quote.Start, quote.Text };
                    using var response = await http.PostAsJsonAsync("api/recall/verify", proof, ct);
                    response.EnsureSuccessStatusCode();
                    if ((await response.Content.ReadFromJsonAsync<Verdict>(ct))?.Verified != true)
                        return new SourceUnavailable("This quote no longer verifies in the current project.");
                    ct.ThrowIfCancellationRequested();
                    if (!SameConnection(await settings.GetSettingsAsync(), remote.Session, remote.Origin))
                        return new SourceUnavailable("The memory connection changed. Search again.");
                    using var original = await http.GetAsync($"api/notes/{remote.NoteId:D}", ct);
                    if (original.StatusCode == HttpStatusCode.NotFound) return new SourceUnavailable("The note is unavailable.");
                    original.EnsureSuccessStatusCode();
                    var note = await original.Content.ReadFromJsonAsync<SourceNote>(ct);
                    if (note is null || note.IsSuperseded || note.Id != remote.NoteId || !quote.Matches(note.Content) ||
                        !SameConnection(await settings.GetSettingsAsync(), remote.Session, remote.Origin))
                        return new SourceUnavailable("The note changed. Search again.");
                    return new SourceMatch(note.Content);
                }

            case null:
                return new SourceUnavailable("Missing source.");
        }
        throw new InvalidOperationException("Unknown source type.");
    }

    private static bool SameConnection(AppSettings config, object? session, string origin) =>
        config.UseMemoryServer && ReferenceEquals(config.MemorySession, session) &&
        !string.IsNullOrWhiteSpace(config.MemoryKey) && ModelRouting.SafeEndpoint(config.MemoryEndpoint) &&
        new Uri(config.MemoryEndpoint.Trim().TrimEnd('/') + "/").AbsoluteUri == origin;

    private HttpClient Client(AppSettings config)
    {
        if (!config.UseMemoryServer || !ModelRouting.SafeEndpoint(config.MemoryEndpoint) ||
            string.IsNullOrWhiteSpace(config.MemoryKey))
            throw new InvalidOperationException("Configure the LLM Memory address and project key in Settings.");
        var http = clients.CreateClient(ClientName);
        http.BaseAddress = new Uri(config.MemoryEndpoint.Trim().TrimEnd('/') + "/");
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", config.MemoryKey.Trim());
        return http;
    }

    private sealed record ServerPacket(string Status, int Omitted, List<ServerQuote> Items);
    private sealed record ServerQuote(Guid NoteId, int Start, int End, int NoteLength, string Text);
    private sealed record Verdict(bool Verified);
    private sealed record SourceNote(Guid Id, string Content, bool IsSuperseded);
}
