namespace SMS.Modules.Inventory.ProductCatalog;

/// <summary>
/// A51 — finds the catalog category an organization's own category most likely means, by name. "Grocery" finds
/// "Grocery &amp; Staples" and "Baby Care" finds "Baby care items". It only ever proposes: the super admin still decides.
/// </summary>
internal static class CatalogCategoryMatcher
{
    /// <summary>At or above this a category is shown as a likely match.</summary>
    public const double Likely = 0.8;

    /// <summary>At or above this a suggestion starts its approval on the category by itself.</summary>
    public const double Certain = 0.9;

    internal sealed record Named(int Id, string Name);

    public static double Score(string a, string b)
    {
        var x = Words(a);
        var y = Words(b);
        if (x.Count == 0 || y.Count == 0) return 0;
        var joinedX = string.Concat(x);
        var joinedY = string.Concat(y);
        if (joinedX == joinedY) return 1.0;

        // One name is the other plus more words ("Grocery" / "Grocery & Staples"): the shorter one's words are all there.
        var (small, large) = x.Count <= y.Count ? (x, y) : (y, x);
        var contained = small.All(large.Contains) ? 0.9 : 0;

        var typo = CatalogSimilarity.Score(joinedX, joinedY);
        var shared = x.Intersect(y).Count() / (double)x.Union(y).Count();
        return Math.Max(contained, Math.Max(typo, shared >= 0.5 ? 0.8 + (shared - 0.5) * 0.2 : 0));
    }

    public static (Named? Best, double Score) Best(IEnumerable<Named> candidates, string name) =>
        candidates.Select(c => (Best: (Named?)c, Score: Score(name, c.Name))).OrderByDescending(x => x.Score).FirstOrDefault();

    /// <summary>Lower case words without punctuation; "and" is dropped and a trailing "s" is not held against a word.</summary>
    private static List<string> Words(string value) =>
        new string(value.ToLowerInvariant().Select(ch => char.IsLetterOrDigit(ch) ? ch : ' ').ToArray())
            .Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Where(w => w != "and")
            .Select(w => w.Length > 3 && w.EndsWith('s') ? w[..^1] : w)
            .ToList();
}
