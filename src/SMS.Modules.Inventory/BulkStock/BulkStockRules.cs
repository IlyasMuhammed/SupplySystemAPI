using SMS.Shared.Common;

namespace SMS.Modules.Inventory.BulkStock;

/// <summary>What the rules need to know about a product variant.</summary>
internal sealed record BulkVariantInfo(
    int Id, Guid Uuid, Guid ProductUuid, string Sku, string ProductName, bool IsActive, bool IsStockable, bool IsSerialTracked,
    bool IsBatchTracked, bool IsMedicine, decimal? Mrp)
{
    public bool BatchRequired => IsMedicine || IsBatchTracked;
}

/// <summary>A batch already on the shelf, so a different expiry for it can be refused.</summary>
internal sealed record BulkHeldBatch(int VariantId, string BatchNumber, DateTime ExpiryDate);

/// <summary>
/// The rules of a bulk stock entry line, the same ones opening stock applies: a medicine needs its batch and expiry, an
/// expired date never comes in, a batch already on the shelf keeps its expiry. Pure: no database, so the screen's draft,
/// the Excel import and the post all judge a line the same way.
/// </summary>
internal static class BulkStockRules
{
    public const int MaxBatchLength = 42;

    public static List<BulkIssue> Check(
        IReadOnlyList<(int Row, BulkLineModel Line)> lines,
        IReadOnlyDictionary<Guid, BulkVariantInfo> variants,
        IReadOnlyCollection<BulkHeldBatch> held,
        ExpiryCalendar calendar)
    {
        var issues = new List<BulkIssue>();
        var stockKeys = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var prices = new Dictionary<Guid, (decimal? Selling, decimal? Reorder, int Row)>();

        foreach (var (row, line) in lines)
        {
            void Error(string field, string code, string message, string? sku) =>
                issues.Add(new BulkIssue { Row = row, Sku = sku, Field = field, Code = code, Message = message });

            if (!variants.TryGetValue(line.VariantUuid, out var v))
            {
                Error("sku", "UNKNOWN_PRODUCT", "This product is not in the catalog of this organization.", line.Sku);
                continue;
            }
            var sku = v.Sku;

            if (!v.IsActive) { Error("sku", "INACTIVE", $"'{sku}' is inactive.", sku); continue; }
            if (!v.IsStockable) { Error("sku", "NOT_STOCKABLE", $"'{sku}' is not a stocked product (e.g. a service).", sku); continue; }
            if (v.IsSerialTracked)
            {
                Error("sku", "SERIAL_TRACKED", $"'{sku}' is serial-tracked: its units are entered serial by serial through a goods receipt.", sku);
                continue;
            }

            var quantity = line.Quantity ?? 0m;
            var batch = string.IsNullOrWhiteSpace(line.BatchNumber) ? null : line.BatchNumber.Trim();
            var hasStock = quantity > 0m;

            if (quantity < 0m) Error("quantity", "OUT_OF_RANGE", "Quantity cannot be negative.", sku);
            else if (decimal.Round(quantity, 4) != quantity) Error("quantity", "INVALID_PRECISION", "Quantity has more than 4 decimal places.", sku);

            if (line.SellingPrice is < 0m) Error("sellingPrice", "OUT_OF_RANGE", "Selling price cannot be negative.", sku);
            else if (line.SellingPrice is { } sp && v.Mrp is { } mrp && sp > mrp)
                Error("sellingPrice", "ABOVE_MRP", $"Selling price {sp:0.##} is above the printed retail price (MRP) {mrp:0.##}.", sku);
            else if (line.SellingPrice is { } sp4 && decimal.Round(sp4, 4) != sp4)
                Error("sellingPrice", "INVALID_PRECISION", "Selling price has more than 4 decimal places.", sku);

            if (line.ReorderLevel is < 0m) Error("reorderLevel", "OUT_OF_RANGE", "Reorder level cannot be negative.", sku);
            else if (line.ReorderLevel is { } rl && decimal.Round(rl, 4) != rl)
                Error("reorderLevel", "INVALID_PRECISION", "Reorder level has more than 4 decimal places.", sku);

            if (!hasStock && quantity == 0m && line.SellingPrice is null && line.ReorderLevel is null)
            {
                Error("quantity", "EMPTY_LINE", "Nothing to post on this line: give a quantity, a selling price or a reorder level.", sku);
                continue;
            }

            // The price and reorder level belong to the product: two lines for it must agree.
            if (line.SellingPrice is not null || line.ReorderLevel is not null)
            {
                if (prices.TryGetValue(v.Uuid, out var earlier))
                {
                    if ((line.SellingPrice is not null && earlier.Selling is not null && line.SellingPrice != earlier.Selling)
                        || (line.ReorderLevel is not null && earlier.Reorder is not null && line.ReorderLevel != earlier.Reorder))
                        Error("sellingPrice", "CONFLICTING_VALUES", $"'{sku}' has a different selling price or reorder level on row {earlier.Row}: they apply to the product, not the batch.", sku);
                }
                else prices[v.Uuid] = (line.SellingPrice, line.ReorderLevel, row);
            }

            if (!hasStock)
            {
                // No stock coming in: a batch / expiry / cost typed here would be silently ignored, so say so.
                if (batch is not null || line.ExpiryDate is not null || line.UnitCost is not null)
                    Error("quantity", "QUANTITY_REQUIRED", "A batch, expiry or cost needs a quantity.", sku);
                continue;
            }

            if (line.UnitCost is null) Error("unitCost", "REQUIRED", "Cost is required when stock comes in.", sku);
            else if (line.UnitCost < 0m) Error("unitCost", "OUT_OF_RANGE", "Cost cannot be negative.", sku);
            else if (decimal.Round(line.UnitCost.Value, 4) != line.UnitCost) Error("unitCost", "INVALID_PRECISION", "Cost has more than 4 decimal places.", sku);

            if (v.BatchRequired && batch is null)
                Error("batchNumber", "REQUIRED", v.IsMedicine ? $"'{sku}' is a medicine: a batch number is required." : $"'{sku}' is batch-tracked: a batch number is required.", sku);
            else if (!v.BatchRequired && batch is not null)
                Error("batchNumber", "BATCH_NOT_TRACKED", $"'{sku}' is not batch-tracked; leave the batch empty.", sku);
            else if (batch is { Length: > MaxBatchLength })
                Error("batchNumber", "TOO_LONG", $"Batch number is longer than {MaxBatchLength} characters.", sku);

            if (!v.BatchRequired && line.ExpiryDate is not null)
                Error("expiryDate", "BATCH_NOT_TRACKED", $"'{sku}' is not batch-tracked; leave the expiry empty.", sku);
            else if (v.IsMedicine && line.ExpiryDate is null)
                Error("expiryDate", "REQUIRED", $"'{sku}' is a medicine: an expiry date is required.", sku);
            else if (line.ExpiryDate is { } expiry)
            {
                var day = expiry.Date;
                if (calendar.IsExpired(day))
                    Error("expiryDate", "EXPIRED", $"'{sku}' batch {batch ?? "-"} expired on {day:yyyy-MM-dd} and cannot be brought into stock.", sku);
                else if (batch is not null
                         && held.Where(h => h.VariantId == v.Id && string.Equals(h.BatchNumber, batch, StringComparison.OrdinalIgnoreCase))
                                .Select(h => (DateOnly?)calendar.DayOf(h.ExpiryDate)).FirstOrDefault() is { } known
                         && known != DateOnly.FromDateTime(day))
                    Error("expiryDate", "EXPIRY_MISMATCH", $"'{sku}' batch {batch} is already in stock with expiry {known:yyyy-MM-dd}. Check the date on the pack.", sku);
            }

            var key = $"{v.Uuid}|{(v.BatchRequired ? batch : null)}";
            if (stockKeys.TryGetValue(key, out var firstRow))
                Error("sku", "DUPLICATE_IN_DRAFT", v.BatchRequired
                    ? $"'{sku}' batch {batch} is already on row {firstRow}; add the quantities together."
                    : $"'{sku}' is already on row {firstRow}; add the quantities together.", sku);
            else stockKeys[key] = row;
        }
        return issues;
    }
}
