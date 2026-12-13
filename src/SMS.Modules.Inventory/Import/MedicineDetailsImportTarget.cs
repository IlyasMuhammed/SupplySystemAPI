using Microsoft.EntityFrameworkCore;
using SMS.Modules.Inventory.Data;
using SMS.Modules.Inventory.Domain;
using SMS.Modules.Inventory.Models;
using SMS.Shared.Common;
using SMS.Shared.Exceptions;
using static SMS.Modules.Inventory.Import.ImportValues;

namespace SMS.Modules.Inventory.Import;

/// <summary>
/// Medicine details (salt, strength, form, pack, DRAP number) for products the organization already has, matched by SKU.
/// Listed, validated and applied only while the Pharmacy module is on. A product that already has details counts as an
/// existing record; updating one leaves a blank column as it is.
/// </summary>
internal sealed class MedicineDetailsImportTarget : IImportTarget
{
    private const int Chunk = 1000;

    private readonly InventoryDbContext _db;
    private readonly IModuleGate? _modules;

    public MedicineDetailsImportTarget(InventoryDbContext db, IModuleGate? modules = null)
    {
        _db = db;
        _modules = modules;
    }

    public ImportProfileDefinition Describe() => new(
        ImportEntityTypes.MedicineDetails, "Medicine details",
        "Salt, strength, dosage form, pack and DRAP registration number for products you already have (matched by SKU).",
        ImportOrder: 4, IsOpeningBalance: false, MatchFields: ["sku"],
        Fields:
        [
            new("sku", "SKU", "The product's SKU. Import products first.", ImportFieldTypes.Text, true, true, 1, "PRD-0001",
                MaxLength: 30, Aliases: ["product_code", "product code", "item code", "code"]),
            new("generic_name", "Generic Name (Salt)", null, ImportFieldTypes.Text, false, false, 2, "Paracetamol",
                MaxLength: MedicineDetails.GenericNameMax, Aliases: ["salt", "generic", "composition", "ingredient"]),
            new("strength", "Strength", null, ImportFieldTypes.Text, false, false, 3, "500 mg", MaxLength: MedicineDetails.StrengthMax),
            new("dosage_form", "Dosage Form", null, ImportFieldTypes.Text, false, false, 4, "Tablet",
                MaxLength: MedicineDetails.DosageFormMax, Aliases: ["form"]),
            new("pack_size", "Pack Size", null, ImportFieldTypes.Text, false, false, 5, "10 x 10",
                MaxLength: MedicineDetails.PackSizeMax, Aliases: ["pack", "packing"]),
            new("drap_reg_no", "DRAP Reg No", null, ImportFieldTypes.Text, false, false, 6, "000123",
                MaxLength: MedicineDetails.DrapRegNoMax, Aliases: ["registration no", "reg no", "drap"])
        ],
        RequiresModule: ModuleCodes.Pharmacy);

    public Task<IReadOnlyList<ImportTemplateList>> GetTemplateListsAsync(Guid organizationId, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<ImportTemplateList>>([]);

    public async Task<IReadOnlyList<ImportRowCheck>> ValidateAsync(Guid organizationId, IReadOnlyList<ImportRowInput> rows, CancellationToken ct = default) =>
        (await CheckAsync(organizationId, rows.Select(r => (r.RowNumber, r.Values)).ToList(), ct)).Checks.ToList();

    public Task<IReadOnlyList<ImportRowOutcome>> ApplyAsync(Guid organizationId, int userId, IReadOnlyList<ImportApplyRow> rows, CancellationToken ct = default) =>
        ImportUnitOfWork.RunAsync<IReadOnlyList<ImportRowOutcome>>(_db, async _tx =>
        {
            var (checks, products) = await CheckAsync(organizationId, rows.Select(r => (r.RowNumber, r.Values)).ToList(), ct);
            checks.ThrowIfAny();

            var outcomes = new List<ImportRowOutcome>();
            foreach (var row in rows)
            {
                var product = products[row.RowNumber];
                var current = product.Pharma;
                if (row.Action == "UPDATE" && current is null)
                    throw new UnprocessableEntityException($"Row {row.RowNumber}: '{product.Sku}' has no medicine details to update.");
                if (row.Action != "UPDATE" && current is not null)
                    throw new UnprocessableEntityException($"Row {row.RowNumber}: '{product.Sku}' already has medicine details.");

                var v = row.Values;
                var merged = new MedicineDetails
                {
                    GenericName = Text(v, "generic_name") ?? current?.GenericName,
                    Strength    = Text(v, "strength")     ?? current?.Strength,
                    DosageForm  = Text(v, "dosage_form")  ?? current?.DosageForm,
                    PackSize    = Text(v, "pack_size")    ?? current?.PackSize,
                    DrapRegNo   = Text(v, "drap_reg_no")  ?? current?.DrapRegNo
                };
                product.Pharma = merged.ApplyTo(current);
                if (product.Pharma is { } kept) kept.OrganizationId = organizationId;
                outcomes.Add(new ImportRowOutcome(row.RowNumber, row.Action == "UPDATE" ? "UPDATED" : "IMPORTED", product.Uuid));
            }

            await _db.SaveChangesAsync(ct);
            return outcomes;
        }, ct);

    private async Task<(RowChecks Checks, Dictionary<int, Product> Products)> CheckAsync(
        Guid org, IReadOnlyList<(int RowNumber, IReadOnlyDictionary<string, string?> Values)> rows, CancellationToken ct)
    {
        if (_modules is not null && !await _modules.IsEnabledAsync(org, ModuleCodes.Pharmacy, ct))
            throw new BadRequestException("Medicine details need the Pharmacy module.");

        var skus = rows.Select(r => Text(r.Values, "sku")).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var found = new List<Product>();
        foreach (var chunk in skus.Chunk(Chunk))
            found.AddRange(await _db.Products.IgnoreQueryFilters().Include(p => p.Pharma)
                .Where(p => p.OrganizationId == org && chunk.Contains(p.Sku)).ToListAsync(ct));
        var bySku = found.GroupBy(p => p.Sku, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        var checks = new RowChecks(rows.Select(r => r.RowNumber));
        var products = new Dictionary<int, Product>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (row, v) in rows)
        {
            var sku = Text(v, "sku");
            if (sku is null)
            {
                checks.Error(row, "sku", ImportErrorCodes.Required, "SKU is required.");
                continue;
            }
            if (!seen.Add(sku))
                checks.Error(row, "sku", ImportErrorCodes.DuplicateInFile, $"SKU '{sku}' appears more than once in the file.", sku);
            if (!bySku.TryGetValue(sku, out var product))
            {
                checks.Error(row, "sku", ImportErrorCodes.MissingDependency, $"There is no product with SKU '{sku}'.", sku);
                continue;
            }
            products[row] = product;
            if (product.Pharma is not null) checks.Existing(row, product.Uuid);
            else if (Text(v, "generic_name") is null && Text(v, "strength") is null && Text(v, "dosage_form") is null
                     && Text(v, "pack_size") is null && Text(v, "drap_reg_no") is null)
                checks.Error(row, "generic_name", ImportErrorCodes.Required, "Give at least one medicine detail.");
        }
        return (checks, products);
    }
}
