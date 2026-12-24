using Microsoft.EntityFrameworkCore;
using SMS.Modules.Demand.Data;
using SMS.Modules.Demand.Domain;
using SMS.Shared.Common;
using SMS.Shared.Exceptions;

namespace SMS.Modules.Demand.Services;

/// <param name="LineUuid">The purchase order line's uuid, chosen by the receipt so both sides can name each other.</param>
internal sealed record ReceiptPoLine(Guid LineUuid, Guid VariantUuid, string Description, string? Unit, decimal Quantity, decimal UnitPrice);

/// <summary>
/// Goods that arrive with only the supplier's bill. Everything after a receipt (the supplier's invoice, matching, ledgers, returns,
/// reports) hangs on a purchase order line, so a bill without an order gets one of its own (<see cref="PurchaseOrderSources.Direct"/>,
/// already sent), and an item the order did not have is added to the order it came with.
/// </summary>
internal interface IReceiptPurchaseOrders
{
    Task<(Guid Uuid, string Number)> CreateAsync(Guid traceId, Guid supplierId, string supplierName, string billNumber, DateTime billDate,
        Guid? warehouseUuid, IReadOnlyList<ReceiptPoLine> lines, int userId);

    Task AddLinesAsync(Guid poUuid, string billNumber, IReadOnlyList<ReceiptPoLine> lines, int userId);

    /// <summary>Takes back what a receipt that did not go through had made: a direct order goes, added lines leave their order.</summary>
    Task UndoAsync(Guid poUuid, IReadOnlyCollection<Guid> lineUuids, int userId);

    /// <summary>A rejected receipt closes its direct order; any other order stays open for the goods to come again.</summary>
    Task CancelDirectAsync(Guid poUuid);
}

internal sealed class ReceiptPurchaseOrders : IReceiptPurchaseOrders
{
    private readonly DemandDbContext _db;
    private readonly IDocumentNumberGenerator _numbers;
    private readonly IPurchaseOrderLineFactory _lines;
    private readonly ICurrencyService? _currency;
    private readonly IOrganizationCurrencyService? _orgCurrency;

    public ReceiptPurchaseOrders(DemandDbContext db, IDocumentNumberGenerator numbers, IPurchaseOrderLineFactory lines, ICurrencyService? currency = null,
        IOrganizationCurrencyService? orgCurrency = null)
    {
        _db          = db;
        _numbers     = numbers;
        _lines       = lines;
        _currency    = currency;
        _orgCurrency = orgCurrency;
    }

    private Guid Org => _db.TenantContext.OrganizationId;

    public async Task<(Guid Uuid, string Number)> CreateAsync(Guid traceId, Guid supplierId, string supplierName, string billNumber, DateTime billDate,
        Guid? warehouseUuid, IReadOnlyList<ReceiptPoLine> lines, int userId)
    {
        var now = DateTime.UtcNow;
        var po = new PurchaseOrder
        {
            UUID                = Guid.NewGuid(),
            TraceId             = traceId,
            PoNumber            = await _numbers.NextAsync("PO", now),
            Title               = Clip($"Supplier bill {billNumber}", 200),
            SupplierId          = supplierId,
            SupplierName        = supplierName,
            Status              = "SENT",
            Source              = PurchaseOrderSources.Direct,
            OrderDate           = billDate.Date,
            DeliveryDate        = billDate.Date,
            DeliveryWarehouseId = warehouseUuid,
            // The prices are the ones on the bill, typed in the organization's own purchase currency.
            CurrencyId          = await DemandCurrency.BaseAsync(_orgCurrency, Org, TransactionDomain.Purchase),
            Notes               = "Made when the goods were received with the supplier's bill.",
            IsActive            = true,
            CreatedBy           = userId,
            CreatedDate         = now
        };
        await AddToAsync(po, lines, billNumber);

        if (po.CurrencyId is { } currencyId
            && await DemandCurrency.LockAsync(_currency, _orgCurrency, Org, currencyId, DemandCurrency.Today(now), TransactionDomain.Purchase) is { } rate)
            DemandCurrency.Apply(po, rate, now);

        _db.PurchaseOrders.Add(po);
        await _db.SaveChangesAsync();
        return (po.UUID, po.PoNumber);
    }

    public async Task AddLinesAsync(Guid poUuid, string billNumber, IReadOnlyList<ReceiptPoLine> lines, int userId)
    {
        var po = await _db.PurchaseOrders.Include(p => p.Lines).FirstOrDefaultAsync(p => p.UUID == poUuid && !p.IsDelete)
                 ?? throw new NotFoundException("PurchaseOrder", poUuid);
        foreach (var line in await AddToAsync(po, lines, billNumber))
        {
            _db.PurchaseOrderLines.Add(line);
            if (po.ExchangeRate is not { } rate) continue;
            line.UnitPriceBase = line.UnitPrice * rate;
            line.LineTotalBase = line.LineTotal * rate;
        }
        await SaveTotalsAsync(po, userId);
    }

    public async Task UndoAsync(Guid poUuid, IReadOnlyCollection<Guid> lineUuids, int userId)
    {
        var po = await _db.PurchaseOrders.Include(p => p.Lines).FirstOrDefaultAsync(p => p.UUID == poUuid && !p.IsDelete);
        if (po is null) return;
        if (po.Source == PurchaseOrderSources.Direct)
        {
            po.IsDelete     = true;
            po.IsActive     = false;
            po.ModifiedBy   = userId;
            po.ModifiedDate = DateTime.UtcNow;
            await _db.SaveChangesAsync();
            return;
        }
        var added = po.Lines.Where(l => lineUuids.Contains(l.UUID) && l.QtyReceived == 0m && l.QtyInvoiced == 0m).ToList();
        if (added.Count == 0) return;
        foreach (var line in added) po.Lines.Remove(line);
        _db.PurchaseOrderLines.RemoveRange(added);
        await SaveTotalsAsync(po, userId);
    }

    public async Task CancelDirectAsync(Guid poUuid)
    {
        var po = await _db.PurchaseOrders.FirstOrDefaultAsync(p => p.UUID == poUuid && !p.IsDelete && p.Source == PurchaseOrderSources.Direct);
        if (po is null || po.Status != "SENT") return;
        po.Status       = "CANCELLED";
        po.ModifiedDate = DateTime.UtcNow;
        await _db.SaveChangesAsync();
    }

    private async Task<List<PurchaseOrderLine>> AddToAsync(PurchaseOrder po, IReadOnlyList<ReceiptPoLine> lines, string billNumber)
    {
        var no = po.Lines.Count == 0 ? 0 : po.Lines.Max(l => l.LineNo);
        var added = new List<PurchaseOrderLine>();
        foreach (var l in lines)
        {
            var line = (await _lines.CreateLineAsync(po, new CreateLineInput
            {
                Origin              = LineOrigin.SupplierBill,
                LineNo              = ++no,
                VariantUuid         = l.VariantUuid,
                ItemDescription     = Clip(l.Description, 300),
                UnitOfMeasure       = l.Unit,
                Quantity            = l.Quantity,
                SuppliedPrice       = l.UnitPrice,
                SuppliedPriceSource = PriceSource.Manual,
                RequiresInspection  = false,
                LineNotes           = Clip($"Added when received, supplier bill {billNumber}", 300)
            })).Line;
            line.UUID           = l.LineUuid;
            line.OrganizationId = po.OrganizationId;
            added.Add(line);
        }
        foreach (var line in added) po.Lines.Add(line);
        po.TotalAmount = po.Lines.Sum(l => l.LineTotal);
        return added;
    }

    private async Task SaveTotalsAsync(PurchaseOrder po, int userId)
    {
        po.TotalAmount = po.Lines.Sum(l => l.LineTotal);
        if (po.TotalAmountBase is not null) po.TotalAmountBase = po.Lines.Sum(l => l.LineTotalBase ?? 0m);
        po.ModifiedBy   = userId;
        po.ModifiedDate = DateTime.UtcNow;
        await _db.SaveChangesAsync();
    }

    private static string Clip(string text, int max) => text.Length <= max ? text : text[..max];
}
