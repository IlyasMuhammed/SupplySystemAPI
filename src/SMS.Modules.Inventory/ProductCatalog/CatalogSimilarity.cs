using System.Text.RegularExpressions;

namespace SMS.Modules.Inventory.ProductCatalog;

/// <summary>A51 BR-51-018 — how alike two product names are, from 0 to 1.</summary>
internal static partial class CatalogSimilarity
{
    /// <summary>At or above this, two names are treated as the same product.</summary>
    public const double Threshold = 0.85;

    [GeneratedRegex(@"\d+(\.\d+)?")]
    private static partial Regex Numbers();

    /// <summary>
    /// Levenshtein similarity of the names without case, spaces or punctuation. Names whose numbers differ are different
    /// products however alike the words are ("Round Bar 12mm" / "Round Bar 16mm"), so they never reach the threshold.
    /// </summary>
    public static double Score(string a, string b)
    {
        var x = Normalize(a);
        var y = Normalize(b);
        if (x.Length == 0 || y.Length == 0) return 0;

        var sameNumbers = NumbersOf(a).SequenceEqual(NumbersOf(b));
        var score = x == y ? 1.0 : 1.0 - Distance(x, y) / (double)Math.Max(x.Length, y.Length);
        return sameNumbers ? score : Math.Min(score, 0.5);
    }

    private static string Normalize(string value) =>
        new(value.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());

    private static IEnumerable<string> NumbersOf(string value) => Numbers().Matches(value).Select(m => m.Value).Order();

    private static int Distance(string a, string b)
    {
        var previous = new int[b.Length + 1];
        var current = new int[b.Length + 1];
        for (var j = 0; j <= b.Length; j++) previous[j] = j;

        for (var i = 1; i <= a.Length; i++)
        {
            current[0] = i;
            for (var j = 1; j <= b.Length; j++)
                current[j] = Math.Min(Math.Min(current[j - 1] + 1, previous[j] + 1), previous[j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1));
            (previous, current) = (current, previous);
        }
        return previous[b.Length];
    }
}
