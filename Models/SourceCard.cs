namespace WPFLLM.Models;

public sealed record FileSource(long Document, long Chunk, int Index);
public sealed record ServerSource(string Origin, Guid NoteId)
{
    internal object? Session { get; init; }
    public override string ToString() => $"LLM Memory · {NoteId:D}";
}
public union CitationSource(FileSource, ServerSource);

/// <summary>Start and End refer to UTF-16 offsets in the stored chunk or active memory note.</summary>
public sealed record SourceCard(CitationSource Source, string Name, int Rank, int Start, int End, int Length, string Text)
{
    public bool Partial => Start > 0 || End < Length;
    public string Label => Source switch
    {
        FileSource file => $"§ {file.Index + 1}",
        ServerSource server => $"#{server.NoteId.ToString("N")[..8]}",
        null => throw new InvalidOperationException("Missing citation source."),
    };

    public string Range => $"[{Start}, {End})";
    public string Citation => $"“{Text}”\n{Name} · {Locator} · UTF-16 {Range}";

    // Copy an unambiguous ID without leaking the project key or the private server URL.
    private string Locator => Source switch
    {
        FileSource file => $"doc #{file.Document} · § {file.Index + 1} (#{file.Chunk})",
        ServerSource server => server.NoteId.ToString("D"),
        null => throw new InvalidOperationException("Missing citation source."),
    };

    public bool Matches(string? content) =>
        content is not null && content.Length == Length && Start >= 0 && End > Start && End <= Length &&
        End - Start == Text.Length && content.AsSpan(Start, Text.Length).SequenceEqual(Text);
}

public sealed record SourcePage(string Status, IReadOnlyList<SourceCard> Items, int Bytes, int Omitted);
public sealed record SourceMatch(string Content);
public sealed record SourceUnavailable(string Reason);
public union SourceCheck(SourceMatch, SourceUnavailable);
