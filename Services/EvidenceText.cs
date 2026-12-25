using System.Text.RegularExpressions;

namespace WPFLLM.Services;

public static partial class EvidenceText
{
    [GeneratedRegex(@"[\p{L}\p{M}\p{Nd}]+", RegexOptions.CultureInvariant)]
    private static partial Regex Words();

    public static string[] Terms(string query) => Words().Matches(query)
        .Select(match => match.Value)
        .Where(value => value.Length is > 0 and <= 100)
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .Take(24)
        .ToArray();
}
