using System.Text.RegularExpressions;

namespace DeveloperSignal.Domain;

public static partial class TextTokens
{
    private static readonly HashSet<string> Stopwords = new(StringComparer.Ordinal)
    {
        "the", "a", "an", "and", "or", "of", "to", "in", "on", "for", "with", "is", "are",
        "was", "were", "be", "been", "it", "its", "this", "that", "now", "new", "has", "have",
        "from", "by", "at", "as", "into", "your", "you", "we", "our", "how", "what", "why"
    };

    public static IReadOnlyList<string> Tokenize(string text)
    {
        var tokens = new List<string>();
        foreach (var raw in SplitRegex().Split(text.ToLowerInvariant()))
        {
            string token = raw.Trim('.');
            if (token.Length == 0)
                continue;
            if (token.Length > 1 && token[0] == 'v' && char.IsDigit(token[1]))
                token = token[1..];
            if (token.Length < 2 && !token.Any(char.IsDigit))
                continue;
            if (Stopwords.Contains(token))
                continue;
            tokens.Add(token);
        }
        return tokens;
    }

    public static HashSet<string> TokenSet(string text) => Tokenize(text).ToHashSet(StringComparer.Ordinal);

    // Salient entities: tokens carrying a number (versions like 8.0.11, years, model numbers).
    public static HashSet<string> EntitySet(string text) =>
        Tokenize(text).Where(t => t.Any(char.IsDigit)).ToHashSet(StringComparer.Ordinal);

    [GeneratedRegex(@"[^a-z0-9.]+")]
    private static partial Regex SplitRegex();
}
