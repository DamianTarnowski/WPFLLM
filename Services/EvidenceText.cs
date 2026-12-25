using System.Globalization;
using System.Numerics;
using System.Text;
using System.Text.RegularExpressions;
using WPFLLM.Models;

namespace WPFLLM.Services;

public static partial class EvidenceText
{
    // One bit per query term and one spare for a native match that .NET
    // cannot attribute to a particular term.
    private const int TermLimit = 24;

    [GeneratedRegex(@"[\p{L}\p{M}\p{Nd}]+", RegexOptions.CultureInvariant)]
    private static partial Regex Words();

    public static string[] Terms(string query) => Words().Matches(query)
        .Select(match => match.Value)
        .Where(value => value.Length is > 0 and <= 100)
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .Take(TermLimit)
        .ToArray();

    // FTS5 returns original text with a per-query delimiter on both sides
    // of each match. Map it to .NET UTF-16 offsets, retaining no marker text.
    internal static IReadOnlyList<KeywordMatch> Locate(
        string text, string marked, string marker, IReadOnlyList<string> termKeys)
    {
        if (marker.Length == 0 || text.Contains(marker, StringComparison.Ordinal)) return [];

        var offset = 0;
        var cursor = 0;
        int? start = null;
        List<KeywordMatch> matches = [];
        while (true)
        {
            var next = marked.IndexOf(marker, cursor, StringComparison.Ordinal);
            var literal = marked.AsSpan(cursor, (next < 0 ? marked.Length : next) - cursor);
            if (!text.AsSpan(offset).StartsWith(literal, StringComparison.Ordinal)) return [];
            offset += literal.Length;
            if (next < 0)
                return offset == text.Length && start is null ? matches : [];

            if (start is int begin)
            {
                if (begin == offset) return [];
                matches.Add(Classify(text, begin, offset, termKeys));
                start = null;
            }
            else start = offset;
            cursor = next + marker.Length;
        }
    }

    // Fold a comparison copy only. Offsets and excerpts always refer to the
    // stored text, including its original spelling and combining characters.
    internal static string TermKey(string word)
    {
        if (word.All(char.IsAscii)) return word;
        var normalized = word.Normalize(NormalizationForm.FormD);
        return new string([.. normalized.Where(c => char.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)]);
    }

    internal static bool AllowPrefix(string key, int termCount) =>
        termCount == 1 || key.Length != 1 || !char.IsLetterOrDigit(key[0]);

    internal static string[] Keys(string[] terms) =>
        [.. terms.Select(TermKey).Where(k => k.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase)];

    // Vector-only hits have no FTS markers. Use the same word and prefix
    // rules for local highlighting without changing the rank or the source.
    internal static IReadOnlyList<KeywordMatch> MatchesFor(RetrievedChunk hit, string[] terms)
    {
        if (hit.KeywordMatches.Count > 0) return hit.KeywordMatches;
        if (terms.Length == 0) return [];
        var keys = Keys(terms);
        List<KeywordMatch> matches = [];
        foreach (Match word in Words().Matches(hit.Content))
        {
            var match = Classify(hit.Content, word.Index, word.Index + word.Length, keys);
            if (match.Term != TermLimit) matches.Add(match);
        }
        return matches;
    }

    private static KeywordMatch Classify(string text, int start, int end, IReadOnlyList<string> keys)
    {
        var word = TermKey(text[start..end]);
        var best = TermLimit;
        var length = 0;
        for (var i = 0; i < keys.Count; i++)
        {
            var key = keys[i];
            if (key.Length <= length || !word.StartsWith(key, StringComparison.OrdinalIgnoreCase)) continue;
            if (key.Length == word.Length) return new(start, end, i, true);
            if (AllowPrefix(key, keys.Count))
            {
                best = i;
                length = key.Length;
            }
        }
        return new(start, end, best, false);
    }

    // Consume ordered matches once. Repeating one word cannot crowd out a
    // line that covers more of the query. A whole word wins a tie with a prefix.
    internal static (int Coverage, int Whole) ScoreLine(
        IReadOnlyList<KeywordMatch> matches, ref int index, int start, int end)
    {
        uint covered = 0;
        uint whole = 0;
        while (index < matches.Count && matches[index].Start < end)
        {
            var match = matches[index++];
            if (match.Start < start || match.End > end) continue;
            var bit = 1u << match.Term;
            covered |= bit;
            if (match.Whole) whole |= bit;
        }
        return (BitOperations.PopCount(covered), BitOperations.PopCount(whole));
    }

    internal static List<string> MatchedWords(RetrievedChunk hit, Passage? quote, string[] terms)
    {
        return [.. MatchesFor(hit, terms)
            .Where(m => quote is null || m.Start >= quote.Start && m.End <= quote.End)
            .OrderByDescending(m => m.Whole)
            .DistinctBy(m => m.Term)
            .OrderBy(m => m.Start)
            .Select(m => hit.Content[m.Start..m.End])
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(TermLimit)];
    }
}
