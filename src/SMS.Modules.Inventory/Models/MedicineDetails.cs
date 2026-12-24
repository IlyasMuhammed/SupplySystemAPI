using SMS.Modules.Inventory.Domain;
using SMS.Shared.Exceptions;

namespace SMS.Modules.Inventory.Models;

/// <summary>
/// A product's medicine details, in requests and responses. In a request the object replaces all five values (a blank one
/// is cleared); leaving the object out keeps what the product has.
/// </summary>
public sealed class MedicineDetails
{
    internal const int GenericNameMax = 300, StrengthMax = 100, DosageFormMax = 100, PackSizeMax = 100, DrapRegNoMax = 50;

    public string? GenericName { get; set; }
    public string? Strength { get; set; }
    public string? DosageForm { get; set; }
    public string? PackSize { get; set; }
    public string? DrapRegNo { get; set; }

    internal bool IsEmpty => string.IsNullOrWhiteSpace(GenericName) && string.IsNullOrWhiteSpace(Strength)
        && string.IsNullOrWhiteSpace(DosageForm) && string.IsNullOrWhiteSpace(PackSize) && string.IsNullOrWhiteSpace(DrapRegNo);

    internal static MedicineDetails? Of(PharmaFields? f) => f is null ? null : new MedicineDetails
    {
        GenericName = f.GenericName, Strength = f.Strength, DosageForm = f.DosageForm, PackSize = f.PackSize, DrapRegNo = f.DrapRegNo
    };

    /// <summary>The row to keep after this request: <paramref name="current"/> updated, a new one, or null when all is blank.</summary>
    internal T? ApplyTo<T>(T? current) where T : PharmaFields, new()
    {
        if (IsEmpty) return null;
        var row = current ?? new T();
        row.GenericName = Clean(GenericName, "Generic name", GenericNameMax);
        row.Strength    = Clean(Strength, "Strength", StrengthMax);
        row.DosageForm  = Clean(DosageForm, "Dosage form", DosageFormMax);
        row.PackSize    = Clean(PackSize, "Pack size", PackSizeMax);
        row.DrapRegNo   = Clean(DrapRegNo, "DRAP registration number", DrapRegNoMax);
        return row;
    }

    /// <summary>What of these differs per variant. The generic name is the product's and is not kept here.</summary>
    internal void ApplyTo(ProductVariant variant)
    {
        variant.Strength   = Clean(Strength, "Strength", StrengthMax);
        variant.DosageForm = Clean(DosageForm, "Dosage form", DosageFormMax);
        variant.PackSize   = Clean(PackSize, "Pack size", PackSizeMax);
        variant.DrapRegNo  = Clean(DrapRegNo, "DRAP registration number", DrapRegNoMax);
    }

    private static string? Clean(string? value, string label, int max)
    {
        var text = value?.Trim();
        if (string.IsNullOrEmpty(text)) return null;
        return text.Length <= max ? text : throw new BadRequestException($"{label} can be at most {max} characters.");
    }
}
