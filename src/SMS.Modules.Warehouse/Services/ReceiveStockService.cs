using Hangfire;
using Microsoft.EntityFrameworkCore;
using SMS.Modules.Demand.Data;
using SMS.Modules.Demand.Domain;
using SMS.Modules.Demand.Services;
using SMS.Modules.Inventory.Data;
using SMS.Modules.Warehouse.Data;
using SMS.Modules.Warehouse.Domain;
using SMS.Modules.Warehouse.Models;
using SMS.Modules.Warehouse.Repositories;
using SMS.Shared.Common;
using SMS.Shared.Exceptions;
using SMS.WorkflowEngine.Jobs;
using SMS.WorkflowEngine.Models;

namespace SMS.Modules.Warehouse.Services;

public interface IReceiveStockService
{
    Task<IReadOnlyList<ReceiveItemModel>> FindItemsAsync(string? search, string? barcode, CancellationToken ct = default);
    /// <summary>True when the barcode was kept on the item; false when it already has another one.</summary>
    Task<bool> LinkBarcodeAsync(Guid variantUuid, string barcode, CancellationToken ct = default);
    /// <summary>The supplier's orders with goods still to come, newest first.</summary>
    Task<IReadOnlyList<ReceiveOrderModel>> OpenOrdersAsync(Guid supplierId, CancellationToken ct = default);
    Task<SavedReceiptModel> GetSavedAsync(Guid uuid, CancellationToken ct = default);
    Task<ReceiveStockResult> SaveAsync(ReceiveStockRequest req, int userId, CancellationToken ct = default);
}

/// <summary>
/// Receiving in one step, from the supplier's bill: with or without a purchase order, several batches of an item, free goods, the
/// billed price and the new selling price. The receipt is an ordinary GRN and goes the ordinary way (quality check, approval, stock,
/// invoice), so nothing after it needs to know how it was entered.
/// </summary>
internal sealed class ReceiveStockService : IReceiveStockService
{
    /// <summary>Bills are rounded to the rupee; the lines may differ from the total by less than one.</summary>
    internal const decimal RoundingAllowed = 1m;
    private const decimal OverReceiptTolerance = 1.03m;
    private const decimal MaxQuantity = 999_999m;

    private readonly WarehouseDbContext _wh;
    private readonly DemandDbContext _demand;
    private readonly InventoryDbContext _inv;
    private readonly IReceiptPurchaseOrders _orders;
    private readonly IGrnService _grns;
    private readonly IAuditService _audit;
    private readonly IBackgroundJobClient _jobs;
    private readonly IModuleGate? _modules;
    private readonly IOrganizationTimeZoneLookup? _zones;

    public ReceiveStockService(WarehouseDbContext wh, DemandDbContext demand, InventoryDbContext inv, IReceiptPurchaseOrders orders,
        IGrnService grns, IAuditService audit, IBackgroundJobClient jobs, IModuleGate? modules = null, IOrganizationTimeZoneLookup? zones = null)
    {
        _wh      = wh;
        _demand  = demand;
        _inv     = inv;
        _orders  = orders;
        _grns    = grns;
        _audit   = audit;
        _jobs    = jobs;
        _modules = modules;
        _zones   = zones;
    }

    private Guid Org => _wh.TenantContext.OrganizationId;

    // ── Looking things up ─────────────────────────────────────────────────────

    public async Task<IReadOnlyList<ReceiveItemModel>> FindItemsAsync(string? search, string? barcode, CancellationToken ct = default)
    {
        var active = _inv.ProductVariants.AsNoTracking().Where(v => v.IsActive && v.Product.IsActive);
        if (!string.IsNullOrWhiteSpace(barcode))
        {
            var code = barcode.Trim();
            return await ItemsAsync(active.Where(v => v.Barcode == code || v.Sku == code || (v.IsDefault && v.Product.Sku == code)), 5, ct);
        }
        var term = search?.Trim().ToLower();
        if (string.IsNullOrEmpty(term)) return [];
        return await ItemsAsync(active.Where(v => v.Product.Name.ToLower().Contains(term) || v.VariantName.ToLower().Contains(term)
            || v.Sku.ToLower().Contains(term) || (v.Barcode != null && v.Barcode.Contains(term))
            || (v.Product.Pharma != null && v.Product.Pharma.GenericName != null && v.Product.Pharma.GenericName.ToLower().Contains(term))), 20, ct);
    }

    private async Task<List<ReceiveItemModel>> ItemsAsync(IQueryable<Inventory.Domain.ProductVariant> variants, int take, CancellationToken ct)
    {
        var rows = await variants.OrderBy(v => v.Product.Name).ThenBy(v => v.SortOrder).Take(take).Select(v => new
        {
            v.Uuid, ProductUuid = v.Product.Uuid, Product = v.Product.Name, v.VariantName, v.IsDefault, v.Sku, v.Barcode, v.Product.UomCode,
            PackSize = v.Product.Pharma == null ? null : v.Product.Pharma.PackSize, v.Product.IsBatchTracked, v.Product.NeedsReview,
            v.LastPurchasePrice, v.PurchasePrice, v.SellingPrice, v.Mrp
        }).ToListAsync(ct);
        var medicines = await PharmacyReceipt.MedicineVariantsAsync(_inv, _modules, Org, rows.Select(r => (Guid?)r.Uuid));
        return rows.Select(r => new ReceiveItemModel
        {
            VariantUuid = r.Uuid, ProductUuid = r.ProductUuid, Name = r.IsDefault || r.VariantName == r.Product ? r.Product : $"{r.Product} - {r.VariantName}",
            Sku = r.Sku, Barcode = r.Barcode, Unit = r.UomCode, PackSize = r.PackSize, BatchRequired = medicines.Contains(r.Uuid), ToReview = r.NeedsReview,
            LastPrice = r.LastPurchasePrice ?? (r.PurchasePrice > 0m ? r.PurchasePrice : null), SalePrice = r.SellingPrice, Mrp = r.Mrp
        }).ToList();
    }

    private async Task<Dictionary<Guid, ReceiveItemModel>> ItemsByIdAsync(IEnumerable<Guid?> uuids, CancellationToken ct)
    {
        var wanted = uuids.Where(u => u.HasValue).Select(u => u!.Value).Distinct().ToList();
        return wanted.Count == 0 ? []
            : (await ItemsAsync(_inv.ProductVariants.AsNoTracking().Where(v => wanted.Contains(v.Uuid)), wanted.Count, ct)).ToDictionary(i => i.VariantUuid);
    }

    public async Task<bool> LinkBarcodeAsync(Guid variantUuid, string barcode, CancellationToken ct = default)
    {
        var code = Clip(barcode, 50) ?? throw new BadRequestException("The barcode is empty.");
        var variant = await _inv.ProductVariants.FirstOrDefaultAsync(v => v.Uuid == variantUuid, ct) ?? throw new NotFoundException("ProductVariant", variantUuid);
        if (variant.Barcode == code) return true;
        if (!string.IsNullOrWhiteSpace(variant.Barcode)) return false;
        if (await _inv.ProductVariants.AnyAsync(v => v.Barcode == code, ct)) throw new ConflictException($"Barcode {code} belongs to another item.");
        variant.Barcode = code;
        await _inv.SaveChangesAsync(ct);
        return true;
    }

    public async Task<IReadOnlyList<ReceiveOrderModel>> OpenOrdersAsync(Guid supplierId, CancellationToken ct = default)
    {
        var orders = await _demand.PurchaseOrders.AsNoTracking().Include(p => p.Lines)
            .Where(p => !p.IsDelete && p.SupplierId == supplierId && (p.Status == "SENT" || p.Status == "PARTIALLY_RECEIVED")
                     && p.Source != PurchaseOrderSources.DropShip && p.Source != PurchaseOrderSources.Direct
                     && p.Lines.Any(l => l.Quantity > l.QtyReceived))
            .OrderByDescending(p => p.OrderDate).ThenByDescending(p => p.Id).Take(20).ToListAsync(ct);
        var items = await ItemsByIdAsync(orders.SelectMany(o => o.Lines).Select(l => l.VariantUuid), ct);
        return orders.Select(o => ToModel(o, items)).ToList();
    }

    private static ReceiveOrderModel ToModel(PurchaseOrder o, IReadOnlyDictionary<Guid, ReceiveItemModel> items)
    {
        var waiting = o.Lines.Where(l => l.Quantity > l.QtyReceived).OrderBy(l => l.LineNo).ToList();
        return new ReceiveOrderModel
        {
            Uuid = o.UUID, PoNumber = o.PoNumber, Status = o.Status, OrderDate = o.OrderDate, Total = o.TotalAmount,
            QtyWaiting = waiting.Sum(l => l.Quantity - l.QtyReceived), WarehouseUuid = o.DeliveryWarehouseId,
            Lines = waiting.Select(l => new ReceiveOrderLineModel
            {
                PoLineUuid = l.UUID, Description = l.ItemDescription, Specification = l.Specification, Unit = l.UnitOfMeasure,
                Waiting = l.Quantity - l.QtyReceived, Price = l.UnitPrice, RequiresInspection = l.RequiresInspection,
                Item = l.VariantUuid is { } v ? items.GetValueOrDefault(v) : null
            }).ToList()
        };
    }

    public async Task<SavedReceiptModel> GetSavedAsync(Guid uuid, CancellationToken ct = default)
    {
        var grn = await _wh.Grns.AsNoTracking().Include(g => g.Lines).FirstOrDefaultAsync(g => g.UUID == uuid && !g.IsDelete, ct)
                  ?? throw new NotFoundException("GRN", uuid);
        var direct = grn.PoUuid != Guid.Empty && await IsDirectAsync(grn.PoUuid, ct);
        var lines = grn.Lines.OrderBy(l => l.LineNo).ToList();
        return new SavedReceiptModel
        {
            Uuid = grn.UUID, GrnNumber = grn.GrnNumber, Status = grn.Status, SupplierId = grn.SupplierId, SupplierName = grn.SupplierName,
            BillNumber = grn.InvoiceNo, BillTotal = grn.BillTotal, PoUuid = direct || grn.PoUuid == Guid.Empty ? null : grn.PoUuid,
            WarehouseUuid = grn.WarehouseUuid, ReceivedAt = grn.ReceivedAt, DeliveryNoteNo = grn.DeliveryNoteNo, VehicleNo = grn.VehicleNo,
            DriverName = grn.DriverName, Notes = grn.Notes,
            Lines = lines.Select(l => new ReceiveStockLine
            {
                PoLineUuid = l.AddedOnReceipt || l.PoLineUuid == Guid.Empty ? null : l.PoLineUuid, VariantUuid = l.VariantUuid,
                Description = l.ItemDescription, Unit = l.UnitOfMeasure, BatchNumber = l.BatchNumber, ExpiryDate = l.ExpiryDate,
                Quantity = l.QtyReceived, Free = l.QtyFree, Rejected = l.QtyRejected, RejectionReason = l.RejectionReason,
                Price = l.UnitCost ?? 0m, SalePrice = l.SalePrice
            }).ToList(),
            Items = (await ItemsByIdAsync(lines.Select(l => l.VariantUuid), ct)).Values.ToList()
        };
    }

    private Task<bool> IsDirectAsync(Guid poUuid, CancellationToken ct) =>
        _demand.PurchaseOrders.AnyAsync(p => p.UUID == poUuid && p.Source == PurchaseOrderSources.Direct, ct);

    // ── Saving ────────────────────────────────────────────────────────────────

    public async Task<ReceiveStockResult> SaveAsync(ReceiveStockRequest req, int userId, CancellationToken ct = default)
    {
        if (req.Uuid == Guid.Empty) throw new BadRequestException("The receipt has no id.");
        if (req.SupplierId == Guid.Empty || string.IsNullOrWhiteSpace(req.SupplierName)) throw new BadRequestException("Choose the supplier.");

        var grn = await _wh.Grns.Include(g => g.Lines).FirstOrDefaultAsync(g => g.UUID == req.Uuid && !g.IsDelete, ct);
        if (grn is not null && grn.Status != "DRAFT")
        {
            // The same receipt sent twice (a slow line, a second click) is answered with what became of the first.
            if (req.Finish) return Result(grn);
            throw new ConflictException($"{grn.GrnNumber} was already received and can no longer be changed.");
        }

        var po = await OrderAsync(req, ct);
        var lines = Lines(req, po);
        if (req.Finish) await CheckAsync(req, lines, ct);

        // The documents of one purchase share a trace id (requisition, order, receipt, invoice); a receipt joins its order's.
        var tracedBefore = grn is not null && grn.PoUuid != Guid.Empty ? grn.TraceId : (Guid?)null;
        if (grn is null)
        {
            grn = new Grn
            {
                UUID = req.Uuid, GrnNumber = await GrnRepository.NextNumberAsync(_wh, DateTime.UtcNow.Year), Status = "DRAFT",
                TraceId = po?.TraceId ?? Guid.NewGuid(), ReceivedBy = userId, IsActive = true, CreatedBy = userId, CreatedDate = DateTime.UtcNow
            };
            _wh.Grns.Add(grn);
        }
        else
        {
            await UndoOrderAsync(grn, userId, ct);   // a receipt sent back from its approval may still carry the order made for it
            _wh.GrnLines.RemoveRange(grn.Lines);
            grn.Lines.Clear();
            grn.ModifiedBy   = userId;
            grn.ModifiedDate = DateTime.UtcNow;
        }

        grn.PoUuid             = po?.UUID ?? Guid.Empty;
        grn.PoNumber           = po?.PoNumber ?? string.Empty;
        if (po is not null) grn.TraceId = po.TraceId;
        else if (tracedBefore is not null) grn.TraceId = Guid.NewGuid();   // no longer for that order
        grn.SupplierId         = req.SupplierId;
        grn.SupplierName       = Clip(req.SupplierName.Trim(), 200)!;
        grn.WarehouseUuid      = req.WarehouseUuid ?? po?.DeliveryWarehouseId;
        grn.ReceivedAt         = req.ReceivedAt == default ? DateTime.UtcNow : req.ReceivedAt;
        grn.InvoiceNo          = Clip(req.BillNumber, 50);
        grn.BillTotal          = req.BillTotal;
        grn.DeliveryNoteNo     = Clip(req.DeliveryNoteNo, 50);
        grn.VehicleNo          = Clip(req.VehicleNo, 30);
        grn.DriverName         = Clip(req.DriverName, 100);
        grn.Notes              = Clip(req.Notes, 300);
        grn.RequiresInspection = lines.Any(l => l.RequiresInspection);
        foreach (var line in lines) grn.Lines.Add(line);
        await _wh.SaveChangesAsync(ct);
        await _audit.LogAsync(userId, null, "WAREHOUSE", "SAVE", "GRN", grn.UUID,
            notes: $"{grn.GrnNumber} {(req.Finish ? "received" : "saved for later")}, supplier bill {grn.InvoiceNo ?? "not entered"}");
        if (po is not null && tracedBefore != po.TraceId) Trace(grn.TraceId, "GRN_CREATED", "GRN", grn.UUID, grn.GrnNumber, DateTime.UtcNow, userId);
        if (!req.Finish) return Result(grn);

        var startedAt = DateTime.UtcNow;
        await OrderForExtrasAsync(grn, userId, ct);
        try
        {
            await _grns.SubmitAsync(grn.UUID, userId);
        }
        catch
        {
            // It stays as saved for later: nothing entered stock, so the order made for it goes too.
            var status = await _wh.Grns.AsNoTracking().Where(g => g.UUID == grn.UUID).Select(g => g.Status).FirstOrDefaultAsync(CancellationToken.None);
            if (status == "DRAFT") await UndoOrderAsync(grn, userId, CancellationToken.None);
            throw;
        }
        if (po is null)
        {
            // Without an order the history starts here, with the order made for the bill; and only once the receipt went through.
            Trace(grn.TraceId, "PO_CREATED", "PO", grn.PoUuid, grn.PoNumber, startedAt, userId);
            Trace(grn.TraceId, "GRN_CREATED", "GRN", grn.UUID, grn.GrnNumber, startedAt, userId);
        }
        return Result(await _wh.Grns.AsNoTracking().FirstAsync(g => g.UUID == grn.UUID, ct));
    }

    private void Trace(Guid traceId, string type, string document, Guid uuid, string number, DateTime at, int userId) =>
        _jobs.Enqueue<ITimelineAppendJob>(j => j.AppendAsync(traceId, new TimelineEvent(type, document, uuid, number, at, userId, null), document, number));

    private async Task<PurchaseOrder?> OrderAsync(ReceiveStockRequest req, CancellationToken ct)
    {
        if (req.PoUuid is not { } uuid || uuid == Guid.Empty) return null;
        var po = await _demand.PurchaseOrders.AsNoTracking().Include(p => p.Lines).FirstOrDefaultAsync(p => p.UUID == uuid && !p.IsDelete, ct)
                 ?? throw new NotFoundException("PurchaseOrder", uuid);
        if (po.SupplierId != req.SupplierId) throw new BadRequestException($"Order {po.PoNumber} is for {po.SupplierName}, not for this supplier.");
        if (po.Source == PurchaseOrderSources.DropShip)
            throw new UnprocessableEntityException($"Order {po.PoNumber} is delivered straight to the customer and cannot be received here.");
        if (po.Status != "SENT" && po.Status != "PARTIALLY_RECEIVED")
            throw new UnprocessableEntityException($"Order {po.PoNumber} cannot receive goods (status {po.Status}).");
        return po;
    }

    private static List<GrnLine> Lines(ReceiveStockRequest req, PurchaseOrder? po)
    {
        var onOrder = po?.Lines.ToDictionary(l => l.UUID) ?? [];
        var lines = new List<GrnLine>();
        foreach (var l in req.Lines)
        {
            if (l.Quantity < 0m || l.Free < 0m || l.Rejected < 0m || l.Price < 0m || l.SalePrice is < 0m || l.Quantity > MaxQuantity || l.Free > MaxQuantity)
                throw new BadRequestException($"'{l.Description}': quantities and prices cannot be negative or above {MaxQuantity:N0}.");
            PurchaseOrderLine? poLine = null;
            if (l.PoLineUuid is { } id && !onOrder.TryGetValue(id, out poLine))
                throw new BadRequestException($"'{l.Description}' is not on order {po?.PoNumber ?? "of this receipt"}.");
            lines.Add(new GrnLine
            {
                UUID               = Guid.NewGuid(),
                LineNo             = lines.Count + 1,
                PoLineUuid         = poLine?.UUID ?? Guid.Empty,
                AddedOnReceipt     = poLine is null,
                VariantUuid        = poLine?.VariantUuid ?? l.VariantUuid,
                RequiresInspection = poLine?.RequiresInspection ?? false,
                ItemDescription    = Clip(poLine?.ItemDescription ?? l.Description, 300) ?? "Item",
                UnitOfMeasure      = Clip(poLine?.UnitOfMeasure ?? l.Unit, 20),
                QtyOrdered         = l.Quantity,
                QtyReceived        = l.Quantity,
                QtyAccepted        = Math.Max(0m, l.Quantity - l.Rejected),
                QtyRejected        = l.Rejected,
                RejectionReason    = l.Rejected > 0m ? Clip(l.RejectionReason, 500) : null,
                QtyFree            = l.Free,
                BatchNumber        = Clip(l.BatchNumber, 100),
                ExpiryDate         = l.ExpiryDate?.Date,
                UnitCost           = Math.Round(l.Price, 2, MidpointRounding.AwayFromZero),
                BillPrice          = Math.Round(l.Price, 2, MidpointRounding.AwayFromZero),
                SalePrice          = l.SalePrice is { } sale ? Math.Round(sale, 2, MidpointRounding.AwayFromZero) : null,
                InspectionResult   = poLine?.RequiresInspection == true ? null : "NotRequired",
                // What was counted at the door is the receiving check.
                QcResult           = l.Rejected == 0m ? "PASS" : l.Rejected >= l.Quantity ? "FAIL" : "PARTIAL"
            });
        }

        // An order line delivered as several batches: the batches add up to it, and the last one carries what is still missing.
        foreach (var group in lines.Where(l => l.PoLineUuid != Guid.Empty).GroupBy(l => l.PoLineUuid))
        {
            var poLine = onOrder[group.Key];
            var last = group.Last();
            last.QtyOrdered = Math.Max(0m, poLine.Quantity - poLine.QtyReceived - group.Where(l => l != last).Sum(l => l.QtyReceived));
            last.HasVariance = last.QtyRejected > 0m || (last.QtyOrdered > 0m && Math.Abs(last.QtyReceived - last.QtyOrdered) / last.QtyOrdered > 0.05m);
        }
        return lines;
    }

    /// <summary>Everything that must be right before goods enter stock, all problems at once.</summary>
    private async Task CheckAsync(ReceiveStockRequest req, List<GrnLine> lines, CancellationToken ct)
    {
        var problems = new List<string>();
        var bill = req.BillNumber?.Trim();
        if (string.IsNullOrEmpty(bill)) problems.Add("Enter the supplier's bill number.");
        if (req.WarehouseUuid is null && req.PoUuid is null) problems.Add("Choose where the goods are received.");
        var received = lines.Where(l => l.QtyReceived > 0m || l.QtyFree > 0m).ToList();
        if (received.Count == 0) problems.Add("Nothing was received: enter at least one quantity.");

        var total = lines.Sum(l => l.QtyReceived * (l.UnitCost ?? 0m));
        if (req.BillTotal is not { } billTotal) problems.Add("Enter the total printed on the bill.");
        else if (Math.Abs(total - billTotal) >= RoundingAllowed)
            problems.Add($"The lines add up to {total:N2} but the bill says {billTotal:N2}.");

        foreach (var l in received)
        {
            if (l.VariantUuid is null) problems.Add($"'{l.ItemDescription}' is not linked to an item of yours.");
            if (l.QtyRejected > l.QtyReceived) problems.Add($"'{l.ItemDescription}': more rejected than received.");
            if (l.QtyRejected > 0m && l.RejectionReason is null) problems.Add($"'{l.ItemDescription}': say why {l.QtyRejected:0.##} was rejected.");
        }
        foreach (var group in received.Where(l => l.PoLineUuid != Guid.Empty).GroupBy(l => l.PoLineUuid))
        {
            var got = group.Sum(l => l.QtyReceived);
            var ordered = await _demand.PurchaseOrderLines.AsNoTracking().Where(p => p.UUID == group.Key).Select(p => p.Quantity - p.QtyReceived).FirstAsync(ct);
            if (got > ordered * OverReceiptTolerance)
                problems.Add($"'{group.First().ItemDescription}': {got:0.##} received but only {ordered:0.##} still on the order.");
        }

        var ids = received.Where(l => l.VariantUuid.HasValue).Select(l => l.VariantUuid!.Value).Distinct().ToList();
        var variants = await _inv.ProductVariants.AsNoTracking().Where(v => ids.Contains(v.Uuid)).Select(v => new { v.Uuid, v.Mrp }).ToDictionaryAsync(v => v.Uuid, ct);
        foreach (var l in received.Where(l => l.VariantUuid.HasValue))
        {
            if (!variants.TryGetValue(l.VariantUuid!.Value, out var v)) problems.Add($"'{l.ItemDescription}' was not found among your items.");
            else if (l.SalePrice is { } sale && v.Mrp is { } mrp && sale > mrp) problems.Add($"'{l.ItemDescription}': the sale price {sale:0.00} is above its MRP {mrp:0.00}.");
        }
        if (problems.Count > 0) throw new UnprocessableEntityException(string.Join(" ", problems));

        var medicines = await PharmacyReceipt.MedicineVariantsAsync(_inv, _modules, Org, received.Select(l => l.VariantUuid));
        if (medicines.Count > 0)
            PharmacyReceipt.Require(received, medicines, await ExpiryCalendar.ForOrganizationAsync(_zones, Org), l => l.QtyReceived + l.QtyFree);

        if (!req.SameBillAgain)
        {
            var upper = bill!.ToUpper();
            var earlier = await _wh.Grns.AsNoTracking().Where(g => !g.IsDelete && g.UUID != req.Uuid && g.SupplierId == req.SupplierId && g.Status != "DRAFT"
                && g.Status != "REJECTED" && g.InvoiceNo != null && g.InvoiceNo.ToUpper() == upper).Select(g => g.GrnNumber).FirstOrDefaultAsync(ct);
            if (earlier is not null) throw new ConflictException($"Bill {bill} of this supplier was already received as {earlier}.");
        }
    }

    /// <summary>Gives the lines without an order line one: a new order for the bill, or the order the goods came with.</summary>
    private async Task OrderForExtrasAsync(Grn grn, int userId, CancellationToken ct)
    {
        var extras = grn.Lines.Where(l => l.PoLineUuid == Guid.Empty).ToList();
        if (extras.Count == 0) return;
        // Nothing came of these: they were typed in and left at zero.
        foreach (var empty in extras.Where(l => l.QtyReceived == 0m && l.QtyFree == 0m).ToList())
        {
            extras.Remove(empty);
            grn.Lines.Remove(empty);
            _wh.GrnLines.Remove(empty);
        }
        var bill = grn.InvoiceNo ?? grn.GrnNumber;
        if (extras.Count > 0)
        {
            var poLines = extras.Select(l => (Grn: l, Po: new ReceiptPoLine(Guid.NewGuid(), l.VariantUuid!.Value, l.ItemDescription, l.UnitOfMeasure, l.QtyReceived, l.UnitCost ?? 0m))).ToList();
            var request = poLines.Select(x => x.Po).ToList();
            if (grn.PoUuid == Guid.Empty)
                (grn.PoUuid, grn.PoNumber) = await _orders.CreateAsync(grn.TraceId, grn.SupplierId, grn.SupplierName, bill, grn.ReceivedAt, grn.WarehouseUuid, request, userId);
            else
                await _orders.AddLinesAsync(grn.PoUuid, bill, request, userId);
            foreach (var (line, po) in poLines) line.PoLineUuid = po.LineUuid;
        }
        await _wh.SaveChangesAsync(ct);
    }

    private async Task UndoOrderAsync(Grn grn, int userId, CancellationToken ct)
    {
        var made = grn.Lines.Where(l => l.AddedOnReceipt && l.PoLineUuid != Guid.Empty).ToList();
        if (made.Count == 0) return;
        var direct = await IsDirectAsync(grn.PoUuid, ct);
        await _orders.UndoAsync(grn.PoUuid, made.Select(l => l.PoLineUuid).ToList(), userId);
        foreach (var line in made) line.PoLineUuid = Guid.Empty;
        if (direct) (grn.PoUuid, grn.PoNumber) = (Guid.Empty, string.Empty);
        await _wh.SaveChangesAsync(ct);
    }

    private static ReceiveStockResult Result(Grn grn) => new() { Uuid = grn.UUID, GrnNumber = grn.GrnNumber, Status = grn.Status };

    private static string? Clip(string? text, int max)
    {
        var t = text?.Trim();
        return string.IsNullOrEmpty(t) ? null : t.Length <= max ? t : t[..max];
    }
}
