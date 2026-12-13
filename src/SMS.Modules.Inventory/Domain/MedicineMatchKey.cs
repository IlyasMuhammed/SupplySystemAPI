using System.Security.Cryptography;
using System.Text;

namespace SMS.Modules.Inventory.Domain;

/// <summary>
/// Pharmacy — which medicines can stand in for one another: the same salts, each at the same strength, in the same dosage
/// form. Spacing, case, salt order and a few spellings of a form make no difference. Null when any of the three is
/// missing, or a combination does not give one strength per salt: an unsure match is no match.
/// </summary>
internal static class MedicineMatchKey
{
    public const int MaxLength = 450;

    public static string? Of(string? genericName, string? strength, string? dosageForm)
    {
        var salts = Parts(genericName);
        var strengths = Parts(strength);
        var form = Form(dosageForm);
        if (salts.Count == 0 || salts.Count != strengths.Count || form is null) return null;

        var pairs = salts.Zip(strengths, (s, st) => $"{Squash(s)}={Squash(st)}").OrderBy(p => p, StringComparer.Ordinal);
        var key = $"{string.Join("+", pairs)}|{form}";
        return key.Length <= MaxLength ? key : "h:" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key)));
    }

    private static List<string> Parts(string? value) =>
        (value ?? "").Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();

    private static string Squash(string value) =>
        new(value.Where(c => !char.IsWhiteSpace(c)).Select(char.ToLowerInvariant).ToArray());

    private static string? Form(string? form)
    {
        var words = (form ?? "").ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList();
        if (words.Count == 0 || words is ["unknown"]) return null;
        // "Tablet", "Tablets" and "Oral Tablet" are one form; "Extended Release Oral Tablet" stays its own.
        words.Remove("oral");
        var last = words.Count - 1;
        if (last >= 0 && words[last].Length > 3 && words[last].EndsWith('s')) words[last] = words[last][..^1];
        return words.Count == 0 ? null : string.Join(" ", words);
    }
}
