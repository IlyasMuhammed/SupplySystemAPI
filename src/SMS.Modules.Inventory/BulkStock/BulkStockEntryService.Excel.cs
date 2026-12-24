using System.Globalization;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using SMS.Modules.Inventory.Domain;
using SMS.Shared.Exceptions;

namespace SMS.Modules.Inventory.BulkStock;

public sealed class BulkImportResult
{
    public int SheetRows { get; set; }
    /// <summary>Rows put into the draft.</summary>
    public int Imported { get; set; }
    /// <summary>Rows left out (unknown product, a number or date that cannot be read).</summary>
    public int Skipped { get; set; }
    public List<BulkIssue> Errors { get; set; } = [];
    public BulkEntryModel Entry { get; set; } = null!;
}

public interface IBulkStockExcelService
{
    /// <summary>The catalog under the grid's filters as an Excel sheet to fill in.</summary>
    Task<(byte[] Content, string FileName)> ExportTemplateAsync(BulkGridFilter filter, CancellationToken ct = default);
    /// <summary>Fills the draft from an uploaded sheet; rows the draft cannot take, and rules a row breaks, come back as errors by sheet row.</summary>
    Task<BulkImportResult> ImportAsync(Guid uuid, Stream file, int userId, CancellationToken ct = default);
}

internal sealed partial class BulkStockEntryService : IBulkStockExcelService
{
    internal const string SheetName = "Stock entry";
    internal static readonly string[] TemplateColumns =
    [
        "SKU", "Product", "Salt", "Strength", "Form", "Manufacturer", "Category", "Batch / expiry needed", "Current stock",
        "Quantity", "Batch", "Expiry (yyyy-mm-dd)", "Cost", "Selling price", "Reorder level"
    ];
    private const int InputColumn = 10;   // "Quantity" onward is typed in
    private const int MaxTemplateRows = 50_000;
    private static readonly string[] DateFormats = ["yyyy-MM-dd", "dd/MM/yyyy", "d-MMM-yyyy", "dd-MMM-yyyy", "yyyy/MM/dd", "d/M/yyyy"];

    public async Task<(byte[] Content, string FileName)> ExportTemplateAsync(BulkGridFilter filter, CancellationToken ct = default)
    {
        var warehouseId = await WarehouseIdAsync(filter.WarehouseUuid, ct);
        var all = new List<BulkGridRow>();
        var page = 1;
        while (all.Count < MaxTemplateRows)
        {
            var batch = await GridAsync(new BulkGridFilter
            {
                Search = filter.Search, CategoryId = filter.CategoryId, Salt = filter.Salt, Form = filter.Form,
                Manufacturer = filter.Manufacturer, Brand = filter.Brand, SupplierUuid = filter.SupplierUuid, ZeroStockOnly = filter.ZeroStockOnly, WarehouseUuid = filter.WarehouseUuid,
                Page = page++, PageSize = 200
            }, ct);
            all.AddRange(batch.Items);
            if (all.Count >= batch.Total || batch.Items.Count == 0) break;
        }

        using var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add(SheetName);
        for (var c = 0; c < TemplateColumns.Length; c++)
        {
            var cell = ws.Cell(1, c + 1);
            cell.Value = TemplateColumns[c];
            cell.Style.Font.Bold = true;
            cell.Style.Fill.BackgroundColor = c + 1 >= InputColumn ? XLColor.FromHtml("#DCEBFF") : XLColor.FromHtml("#EEEEEE");
        }

        var r = 2;
        foreach (var row in all)
        {
            ws.Cell(r, 1).Value = row.Sku;
            ws.Cell(r, 2).Value = row.Name;
            ws.Cell(r, 3).Value = row.GenericName;
            ws.Cell(r, 4).Value = row.Strength;
            ws.Cell(r, 5).Value = row.DosageForm;
            ws.Cell(r, 6).Value = row.Manufacturer;
            ws.Cell(r, 7).Value = row.CategoryName;
            ws.Cell(r, 8).Value = row.ExpiryRequired ? "Batch + expiry" : row.BatchRequired ? "Batch" : string.Empty;
            ws.Cell(r, 9).Value = row.OnHand;
            if (row.SellingPrice is { } sp) ws.Cell(r, 14).Value = sp;
            if (row.ReorderLevel is { } rl) ws.Cell(r, 15).Value = rl;
            r++;
        }
        ws.Range(2, 1, Math.Max(r - 1, 2), 9).Style.Font.FontColor = XLColor.FromHtml("#555555");
        ws.Column(12).Style.DateFormat.Format = "yyyy-mm-dd";
        ws.Column(11).Style.NumberFormat.Format = "@";   // batch numbers stay text (leading zeros)
        ws.SheetView.FreezeRows(1);
        ws.Columns().AdjustToContents(1, Math.Min(r, 200));
        ws.Column(2).Width = Math.Min(ws.Column(2).Width, 50);

        var help = wb.Worksheets.Add("How to fill");
        var lines = new[]
        {
            "Fill the blue columns (Quantity, Batch, Expiry, Cost, Selling price, Reorder level). Leave the grey columns as they are.",
            "Do not change the SKU: it is how a row finds its product.",
            "A product with a quantity needs a cost. Medicines (and batch-tracked products) also need a batch; medicines need an expiry date.",
            "To add a second batch of a product, copy its row and give it the other batch, quantity and expiry.",
            "A row with no quantity but a selling price or reorder level only updates those two values.",
            "Expired dates are refused. Leave a row blank to skip it.",
            "After uploading, the draft shows every problem; nothing moves until the draft is posted."
        };
        for (var i = 0; i < lines.Length; i++) help.Cell(i + 1, 1).Value = lines[i];
        help.Column(1).Width = 120;

        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        _ = warehouseId;
        return (ms.ToArray(), "bulk-stock-entry-template.xlsx");
    }

    public async Task<BulkImportResult> ImportAsync(Guid uuid, Stream file, int userId, CancellationToken ct = default)
    {
        var entry = await LoadAsync(uuid, track: false, ct);
        if (entry.Status != BulkStockStatus.Draft) throw new ConflictException("This entry is already posted and can no longer be changed.");

        XLWorkbook wb;
        try { wb = new XLWorkbook(file); }
        catch (Exception) { throw new BadRequestException("The file is not a readable Excel (.xlsx) workbook."); }

        using (wb)
        {
            var ws = wb.Worksheets.FirstOrDefault(w => string.Equals(w.Name, SheetName, StringComparison.OrdinalIgnoreCase)) ?? wb.Worksheets.First();
            var headers = ws.Row(1).CellsUsed().ToDictionary(c => Normalize(c.GetString()), c => c.Address.ColumnNumber);
            int? Col(params string[] names) => names.Select(Normalize).Where(headers.ContainsKey).Select(n => (int?)headers[n]).FirstOrDefault();

            var skuCol = Col("sku", "product code", "code") ?? throw new BadRequestException("The sheet has no SKU column. Download the template and fill that.");
            var qtyCol = Col("quantity", "qty");
            var batchCol = Col("batch", "batch number", "lot");
            var expiryCol = Col("expiry", "expiry date", "expiry (yyyy-mm-dd)");
            var costCol = Col("cost", "unit cost");
            var priceCol = Col("selling price", "price", "sale price");
            var reorderCol = Col("reorder level", "reorder", "reorder point");
            if (qtyCol is null && priceCol is null && reorderCol is null)
                throw new BadRequestException("The sheet has none of the Quantity, Selling price or Reorder level columns. Download the template and fill that.");

            var last = ws.LastRowUsed()?.RowNumber() ?? 1;
            if (last - 1 > MaxLines) throw new BadRequestException($"A sheet holds at most {MaxLines} rows.");

            var result = new BulkImportResult();
            var parsed = new List<(int Row, BulkLineModel Line)>();
            var skus = new List<(int Row, string Sku)>();

            for (var r = 2; r <= last; r++)
            {
                string? Text(int? c) => c is null ? null : (ws.Cell(r, c.Value).GetString() is { } s && s.Trim().Length > 0 ? s.Trim() : null);
                var sku = Text(skuCol);
                var inputs = new[] { qtyCol, batchCol, expiryCol, costCol, priceCol, reorderCol }.Select(Text).ToArray();
                if (inputs.All(i => i is null)) continue;   // nothing typed: the row is skipped silently
                result.SheetRows++;

                void Bad(string field, string code, string message) =>
                    result.Errors.Add(new BulkIssue { Row = r, Sku = sku, Field = field, Code = code, Message = message });

                if (sku is null) { Bad("sku", "REQUIRED", "The SKU is empty."); result.Skipped++; continue; }

                var failed = false;
                decimal? Number(int? c, string field)
                {
                    if (Text(c) is null) return null;
                    var cell = ws.Cell(r, c!.Value);
                    if (cell.DataType == XLDataType.Number) return Convert.ToDecimal(cell.GetDouble(), CultureInfo.InvariantCulture);
                    if (decimal.TryParse(cell.GetString().Trim().Replace(",", string.Empty), NumberStyles.Number, CultureInfo.InvariantCulture, out var n)) return n;
                    Bad(field, "BAD_NUMBER", $"'{cell.GetString().Trim()}' is not a number.");
                    failed = true;
                    return null;
                }
                DateTime? Day(int? c)
                {
                    if (Text(c) is null) return null;
                    var cell = ws.Cell(r, c!.Value);
                    if (cell.DataType == XLDataType.DateTime) return cell.GetDateTime().Date;
                    var text = cell.GetString().Trim();
                    if (DateTime.TryParseExact(text, DateFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)) return d.Date;
                    Bad("expiryDate", "BAD_DATE", $"'{text}' is not a date (use yyyy-mm-dd).");
                    failed = true;
                    return null;
                }

                var line = new BulkLineModel
                {
                    Sku = sku, Quantity = Number(qtyCol, "quantity"), BatchNumber = Text(batchCol), ExpiryDate = Day(expiryCol),
                    UnitCost = Number(costCol, "unitCost"), SellingPrice = Number(priceCol, "sellingPrice"), ReorderLevel = Number(reorderCol, "reorderLevel")
                };
                if (failed) { result.Skipped++; continue; }
                parsed.Add((r, line));
                skus.Add((r, sku));
            }

            // SKU → variant: the variant's own SKU, or the product SKU for its default variant.
            var org = Org;
            var wanted = skus.Select(s => s.Sku).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            var bySku = new Dictionary<string, Guid>(StringComparer.OrdinalIgnoreCase);
            var current = new Dictionary<Guid, (decimal? Price, decimal? Reorder)>();
            foreach (var chunk in wanted.Chunk(1000))
            {
                var found = await _db.ProductVariants.IgnoreQueryFilters().AsNoTracking()
                    .Where(v => v.OrganizationId == org && (chunk.Contains(v.Sku) || (v.IsDefault && chunk.Contains(v.Product.Sku))))
                    .Select(v => new { v.Uuid, v.Sku, ProductSku = v.Product.Sku, v.IsDefault, v.SellingPrice, v.ReorderPoint }).ToListAsync(ct);
                foreach (var v in found) current[v.Uuid] = (v.SellingPrice, v.ReorderPoint);
                foreach (var v in found.Where(v => chunk.Contains(v.Sku, StringComparer.OrdinalIgnoreCase))) bySku.TryAdd(v.Sku, v.Uuid);
                foreach (var v in found.Where(v => v.IsDefault)) bySku.TryAdd(v.ProductSku, v.Uuid);
            }

            var accepted = new List<(int Row, BulkLineModel Line)>();
            foreach (var (row, line) in parsed)
            {
                if (!bySku.TryGetValue(line.Sku!, out var variantUuid))
                {
                    result.Errors.Add(new BulkIssue { Row = row, Sku = line.Sku, Field = "sku", Code = "UNKNOWN_PRODUCT", Message = $"SKU '{line.Sku}' is not in this organization's catalog." });
                    result.Skipped++;
                    continue;
                }
                line.VariantUuid = variantUuid;
                // The template arrives with today's price and reorder level filled in: a row left as it came changes nothing.
                if (IsUntouched(line, current[variantUuid])) { result.SheetRows--; continue; }
                accepted.Add((row, line));
            }

            // The rows read are judged by the same rules as the screen and the post; their problems are listed by sheet row.
            result.Errors.AddRange(await CheckAsync(accepted, ct));
            result.Errors = result.Errors.OrderBy(e => e.Row).ThenBy(e => e.Field).ToList();
            result.Imported = accepted.Count;

            // The file's rows replace the draft's lines for the same products; the rest of the draft stays.
            var draftLines = (await GetAsync(uuid, ct)).Lines;
            var inFile = accepted.Select(a => a.Line.VariantUuid).ToHashSet();
            var merged = draftLines.Where(l => !inFile.Contains(l.VariantUuid)).Concat(accepted.Select(a => a.Line)).ToList();
            result.Entry = await SaveAsync(uuid, new BulkSaveRequest { WarehouseUuid = entry.Warehouse.Uuid, Notes = entry.Notes, Lines = merged }, userId, ct);
            return result;
        }
    }

    private static bool IsUntouched(BulkLineModel l, (decimal? Price, decimal? Reorder) now) =>
        l.Quantity is null && l.BatchNumber is null && l.ExpiryDate is null && l.UnitCost is null
        && (l.SellingPrice is null || l.SellingPrice == now.Price) && (l.ReorderLevel is null || l.ReorderLevel == now.Reorder);

    private static string Normalize(string header) => header.Trim().ToLowerInvariant();
}
