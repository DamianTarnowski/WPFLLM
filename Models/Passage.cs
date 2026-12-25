using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Unicode;

namespace WPFLLM.Models;

public sealed record Passage(long DocumentId, long ChunkId, string Source, int ChunkIndex,
    int Start, int End, int ChunkLength, string Text)
{
    public bool Partial => Start > 0 || End < ChunkLength;

    public bool Matches(RagChunk? chunk) =>
        chunk is not null && chunk.Id == ChunkId && chunk.DocumentId == DocumentId &&
        chunk.ChunkIndex == ChunkIndex && ChunkLength == chunk.Content.Length &&
        Start >= 0 && End > Start && End <= ChunkLength && End - Start == Text.Length &&
        chunk.Content.AsSpan(Start, Text.Length).SequenceEqual(Text);
}

public sealed record EvidencePacket(string Status, int Omitted, IReadOnlyList<Passage> Items)
{
    internal static readonly JsonSerializerOptions Wire = new(JsonSerializerDefaults.Web)
    {
        Encoder = JavaScriptEncoder.Create(UnicodeRanges.All),
    };

    public byte[] ToUtf8() => JsonSerializer.SerializeToUtf8Bytes(this, Wire);
    public string ToJson() => JsonSerializer.Serialize(this, Wire);
}
