using System.Globalization;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using SMS.Modules.Inventory.Data;
using SMS.Modules.Inventory.Domain;
using SMS.Modules.Inventory.Models;
using SMS.Shared.Exceptions;

namespace SMS.Modules.Inventory.ProductCatalog;

public sealed class CatalogExcelResult
{
    public int TotalRows { get; set; }
    public int Imported { get; set; }
    /// <summary>Rows whose code the category already has. An import never changes an existing product.</summary>
    public int Skipped { get; set; }
    public List<string> Errors { get; } = [];
}

public interface ICatalogExcelService
{
    Task<(byte[] Content, string FileName)> ExportAsync(int categoryId, CancellationToken ct = default);
    Task<CatalogExcelResult> ImportAsync(int categoryId, Stream file, string user, CancellationToken ct = default);
}

/// <summary>A51 — one catalog category to and from Excel. The export is also the template: same columns, same order.</summary>
internal sealed class CatalogExcelService : ICatalogExcelService
{
    internal static readonly string[] Columns =
        ["Code", "Name", "Description", "UoM", "SalePrice", "CostPrice", "Currency", "TaxCode", "Brand", "Manufacturer", "Tags", "MinStock", "ReorderQty", "Barcode"];

    /// <summary>Added to a pharmacy category's sheet.</summary>
    internal static readonly string[] MedicineColumns = ["GenericName", "Strength", "DosageForm", "PackSize", "DrapRegNo", "Mrp"];

    private static readonly string[] RequiredColumns = ["Code", "Name", "UoM"];
    private const int MaxRows = 2000;

    private readonly InventoryDbContext _db;
    private readonly CatalogService _catalog;

    public CatalogExcelService(InventoryDbContext db, CatalogService catalog)
    {
        _db = db;
        _catalog = catalog;
    }

    public async Task<(byte[] Content, string FileName)> ExportAsync(int categoryId, CancellationToken ct = default)
    {
        var category = await FindAsync(categoryId, ct);
        var products = await _db.CatalogProducts.AsNoTracking().Include(p => p.Pharma)
            .Where(p => p.CatalogCategoryId == categoryId && p.Status != CatalogProductStatus.Deleted)
            .OrderBy(p => p.Code).ToListAsync(ct);

        using var book = new XLWorkbook();
        var sheet = book.Worksheets.Add("Products");
        var medicine = products.Any(p => p.Pharma is not null) || await _catalog.IsPharmacyIndustryAsync(category.IndustryCode, ct);
        string[] columns = medicine ? [.. Columns, .. MedicineColumns] : Columns;
        for (var c = 0; c < columns.Length; c++) sheet.Cell(1, c + 1).Value = columns[c];
        var header = sheet.Range(1, 1, 1, columns.Length);
        header.Style.Font.Bold = true;
        header.Style.Fill.BackgroundColor = XLColor.LightGray;

        for (var i = 0; i < products.Count; i++)
        {
            var p = products[i];
            var row = i + 2;
            XLCellValue[] values =
            [
                p.Code, p.Name, p.Description, p.DefaultUomCode, p.DefaultSalePrice, p.DefaultCostPrice, p.CurrencyCode,
                p.DefaultTaxCode, p.Brand, p.Manufacturer, p.Tags, p.DefaultMinStock, p.DefaultReorderQty, p.DefaultBarcode
            ];
            if (medicine)
                values = [.. values, p.Pharma?.GenericName, p.Pharma?.Strength, p.Pharma?.DosageForm, p.Pharma?.PackSize, p.Pharma?.DrapRegNo, p.Mrp];
            for (var c = 0; c < values.Length; c++) sheet.Cell(row, c + 1).Value = values[c];
        }
        sheet.SheetView.FreezeRows(1);
        sheet.Columns().AdjustToContents();

        using var stream = new MemoryStream();
        book.SaveAs(stream);
        return (stream.ToArray(), $"catalog-{category.CategoryCode.ToLowerInvariant()}.xlsx");
    }

    public async Task<CatalogExcelResult> ImportAsync(int categoryId, Stream file, string user, CancellationToken ct = default)
    {
        var category = await FindAsync(categoryId, ct);
        XLWorkbook book;
        try
        {
            book = new XLWorkbook(file);
        }
        catch (Exception)
        {
            throw new BadRequestException("The file is not a readable .xlsx workbook.");
        }

        using (book)
        {
            var sheet = book.Worksheets.First();
            var headers = sheet.Row(1).CellsUsed()
                .GroupBy(c => c.GetString().Trim(), StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First().Address.ColumnNumber, StringComparer.OrdinalIgnoreCase);
            var missing = RequiredColumns.Where(r => !headers.ContainsKey(r)).ToList();
            if (missing.Count > 0) throw new BadRequestException($"Missing column(s): {string.Join(", ", missing)}.");

            var rows = sheet.RowsUsed().Where(r => r.RowNumber() > 1).ToList();
            if (rows.Count == 0) throw new BadRequestException("The sheet has no product rows.");
            if (rows.Count > MaxRows) throw new BadRequestException($"At most {MaxRows} rows can be imported at once.");

            var existing = (await _db.CatalogProducts.Where(p => p.CatalogCategoryId == categoryId).Select(p => p.Code).ToListAsync(ct))
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            var inFile = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var result = new CatalogExcelResult { TotalRows = rows.Count };

            foreach (var row in rows)
            {
                string? Text(string column) =>
                    headers.TryGetValue(column, out var c) && row.Cell(c).GetFormattedString().Trim() is { Length: > 0 } v ? v : null;

                var code = Text("Code");
                if (code is not null && existing.Contains(code)) { result.Skipped++; continue; }

                try
                {
                    if (code is null) throw new BadRequestException("Code is required.");
                    var product = await _catalog.BuildProductAsync(new CatalogProductRequest
                    {
                        CatalogCategoryId = categoryId,
                        Code = code,
                        Name = Text("Name"),
                        Description = Text("Description"),
                        DefaultUomCode = Text("UoM"),
                        DefaultSalePrice = Number(row, headers, "SalePrice"),
                        DefaultCostPrice = Number(row, headers, "CostPrice"),
                        Mrp = Number(row, headers, "Mrp"),
                        CurrencyCode = Text("Currency"),
                        DefaultTaxCode = Text("TaxCode"),
                        Brand = Text("Brand"),
                        Manufacturer = Text("Manufacturer"),
                        Tags = Text("Tags"),
                        DefaultMinStock = (int?)Number(row, headers, "MinStock"),
                        DefaultReorderQty = (int?)Number(row, headers, "ReorderQty"),
                        DefaultBarcode = Text("Barcode"),
                        Medicine = new MedicineDetails
                        {
                            GenericName = Text("GenericName"), Strength = Text("Strength"), DosageForm = Text("DosageForm"),
                            PackSize = Text("PackSize"), DrapRegNo = Text("DrapRegNo")
                        }
                    }, category, user, inFile, ct);
                    _db.CatalogProducts.Add(product);
                    result.Imported++;
                }
                catch (Exception ex) when (ex is BadRequestException or ConflictException)
                {
                    result.Errors.Add($"Row {row.RowNumber()}: {ex.Message}");
                }
            }

            await _db.SaveChangesAsync(ct);
            await _catalog.RecountAsync(categoryId, ct);
            return result;
        }
    }

    private static decimal? Number(IXLRow row, Dictionary<string, int> headers, string column)
    {
        if (!headers.TryGetValue(column, out var c)) return null;
        var cell = row.Cell(c);
        if (cell.IsEmpty()) return null;
        if (cell.DataType == XLDataType.Number) return (decimal)cell.GetDouble();
        var text = cell.GetString().Trim();
        if (text.Length == 0) return null;
        return decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out var value)
            ? value
            : throw new BadRequestException($"{column} '{text}' is not a number.");
    }

    private async Task<CatalogCategory> FindAsync(int id, CancellationToken ct) =>
        await _db.CatalogCategories.AsNoTracking().FirstOrDefaultAsync(c => c.Id == id, ct)
        ?? throw new NotFoundException("Catalog category not found.");
}
