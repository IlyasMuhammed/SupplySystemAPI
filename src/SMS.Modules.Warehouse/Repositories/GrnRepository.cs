using Microsoft.EntityFrameworkCore;
using SMS.Modules.Demand.Data;
using SMS.Modules.Demand.Domain;
using SMS.Modules.Inventory.Data;
using SMS.Modules.Warehouse.Data;
using SMS.Modules.Warehouse.Domain;
using SMS.Modules.Warehouse.Models;
using SMS.Modules.Warehouse.Services;
using SMS.Shared.Common;
using SMS.Shared.Exceptions;
using SMS.Shared.Pagination;

namespace SMS.Modules.Warehouse.Repositories;

internal sealed class GrnRepository : IGrnRepository
{
    private readonly WarehouseDbContext  _wh;
    private readonly DemandDbContext     _demand;
    private readonly InventoryDbContext? _inv;
    private readonly IAuditService       _audit;
    private const decimal OverReceiptTolerance = 1.03m;
    private const decimal VarianceThreshold    = 0.05m;

    private readonly IModuleGate? _modules;
    private readonly IOrganizationTimeZoneLookup? _zones;

    public GrnRepository(WarehouseDbContext wh, DemandDbContext demand, InventoryDbContext inv, IAuditService audit,
        IModuleGate? modules = null, IOrganizationTimeZoneLookup? zones = null)
    {
        _modules = modules;
        _zones   = zones;
        _wh     = wh;
        _demand = demand;
        _inv    = inv;
        _audit  = audit;
    }

    // Test-only convenience constructor — audit logging is a no-op; InventoryDbContext is
    // optional since most GRN tests don't touch product-name resolution.
    public GrnRepository(WarehouseDbContext wh, DemandDbContext demand, InventoryDbContext? inv = null)
    {
        _wh     = wh;
        _demand = demand;
        _inv    = inv;
        _audit  = new NoOpAuditService();
    }

    private sealed class NoOpAuditService : IAuditService
    {
        public Task LogAsync(
            int? userId, string? userName, string module, string action, string entityType, Guid? entityId,
            string ipAddress = "", string? fieldChanged = null, string? oldValue = null, string? newValue = null,
            string? notes = null) => Task.CompletedTask;
    }

    // ── Create GRN from a SENT/PARTIALLY_RECEIVED PO ─────────────────────────

    public async Task<Guid> CreateAsync(CreateGrnRequest req, int createdBy)
    {
        var po = await _demand.PurchaseOrders
            .Include(p => p.Lines.OrderBy(l => l.LineNo))
            .FirstOrDefaultAsync(p => p.UUID == req.PoUuid && !p.IsDelete)
            ?? throw new NotFoundException("PurchaseOrder", req.PoUuid);

        // A29-P5-05 §4.3 scenario 4 — "no warehouse stock impact". A drop-ship PO's vendor ships
        // directly to the customer, so goods received against it would put stock on the shelf that
        // never arrived. Checked before status so the reason is the same whatever state the PO is in.
        if (po.Source == PurchaseOrderSources.DropShip)
            throw new UnprocessableEntityException(
                $"Purchase order {po.PoNumber} is a drop-ship order — its vendor ships directly to the customer, so it cannot be received into a warehouse.");

        if (po.Status != "SENT" && po.Status != "PARTIALLY_RECEIVED")
            throw new UnprocessableEntityException(
                $"Purchase order must be in SENT or PARTIALLY_RECEIVED status to receive goods. Current status: {po.Status}.");

        var now       = DateTime.UtcNow;
        var grnNumber = await GenerateGrnNumberAsync(now.Year);

        // Addendum 5A: if no warehouse specified, infer from line effective warehouses.
        // When all pending lines share a single effective warehouse, use it automatically.
        var effectiveWarehouseUuid = req.WarehouseUuid;
        if (effectiveWarehouseUuid is null)
        {
            var distinctEffective = po.Lines
                .Where(l => l.Quantity - l.QtyReceived > 0)
                .Select(l => l.WarehouseId ?? po.DeliveryWarehouseId)
                .Where(id => id.HasValue)
                .Select(id => id!.Value)
                .Distinct()
                .ToList();
            if (distinctEffective.Count == 1)
                effectiveWarehouseUuid = distinctEffective[0];
        }

        var lines = new List<GrnLine>();
        int lineNo = 1;
        foreach (var poLine in po.Lines)
        {
            var pending = poLine.Quantity - poLine.QtyReceived;
            if (pending <= 0) continue;

            var lineInput = req.Lines?.FirstOrDefault(l => l.PoLineUuid == poLine.UUID);

            if (lineInput is not null && lineInput.QtyReceived > pending * OverReceiptTolerance)
                throw new BadRequestException(
                    $"Line '{poLine.ItemDescription}': quantity received ({lineInput.QtyReceived}) exceeds " +
                    $"over-receipt tolerance of 3% above ordered quantity ({pending}).");

            var qtyReceived = lineInput?.QtyReceived ?? 0;
            var qtyOrdered  = pending;

            // Inspection requirement is decided at PO creation, not here — when the PO line
            // doesn't require it, the line is auto-accepted in full and never enters QC.
            var requiresInspection = poLine.RequiresInspection;
            var qtyAccepted = requiresInspection ? lineInput?.QtyAccepted ?? 0 : qtyReceived;
            var qtyRejected = requiresInspection ? lineInput?.QtyRejected ?? 0 : 0;

            lines.Add(new GrnLine
            {
                UUID               = Guid.NewGuid(),
                PoLineUuid         = poLine.UUID,
                RequiresInspection = requiresInspection,
                VariantUuid        = poLine.VariantUuid,
                LineNo             = lineNo++,
                ItemDescription    = poLine.ItemDescription,
                UnitOfMeasure      = poLine.UnitOfMeasure,
                QtyOrdered         = qtyOrdered,
                QtyReceived        = qtyReceived,
                QtyAccepted        = qtyAccepted,
                QtyRejected        = qtyRejected,
                RejectionReason    = requiresInspection ? lineInput?.RejectionReason : null,
                BatchNumber        = lineInput?.BatchNumber,
                ExpiryDate         = lineInput?.ExpiryDate,
                UnitCost           = poLine.UnitPrice,
                // Lines that skip inspection are trivially "complete" from the start — this keeps
                // them out of the QC officer's pending-inspection queue on GRNs that mix both kinds
                // of lines (see InspectLineAsync's allInspected check).
                InspectionResult   = requiresInspection ? null : "NotRequired",
                HasVariance        = qtyReceived > 0 && qtyOrdered > 0 &&
                                     Math.Abs(qtyReceived - qtyOrdered) / qtyOrdered > VarianceThreshold
            });
        }

        var grn = new Grn
        {
            UUID               = req.GrnUuid is { } gid && gid != Guid.Empty ? gid : Guid.NewGuid(),
            TraceId            = po.TraceId,
            GrnNumber          = grnNumber,
            PoUuid             = po.UUID,
            PoNumber           = po.PoNumber,
            SupplierId         = po.SupplierId,
            SupplierName       = po.SupplierName,
            WarehouseUuid      = effectiveWarehouseUuid,
            ReceivedAt         = req.ReceivedAt,
            DeliveryNoteNo     = req.DeliveryNoteNo,
            VehicleNo          = req.VehicleNo,
            DriverName         = req.DriverName,
            InvoiceNo          = req.InvoiceNo,
            Notes              = req.Notes,
            // Document-level flag derived from its lines — true if any line requires inspection —
            // so the workflow can route the whole GRN through QC when at least one line needs it.
            RequiresInspection = lines.Any(l => l.RequiresInspection),
            Status             = "DRAFT",
            ReceivedBy         = createdBy,
            IsActive           = true,
            CreatedBy          = createdBy,
            CreatedDate        = now,
            Lines              = lines
        };

        _wh.Grns.Add(grn);
        await _wh.SaveChangesAsync();
        await _audit.LogAsync(createdBy, null, "WAREHOUSE", "CREATE", "GRN", grn.UUID,
            notes: $"GRN {grn.GrnNumber} created from PO {po.PoNumber}");
        return grn.UUID;
    }

    // ── Update GRN header (DRAFT only) ───────────────────────────────────────

    public async Task UpdateAsync(Guid uuid, PatchGrnRequest req, int modifiedBy)
    {
        var grn = await _wh.Grns
            .FirstOrDefaultAsync(g => g.UUID == uuid && !g.IsDelete)
            ?? throw new NotFoundException("GRN", uuid);

        if (grn.Status != "DRAFT")
            throw new UnprocessableEntityException(
                $"Only DRAFT GRNs can be edited. Current status: {grn.Status}.");

        if (req.WarehouseUuid.HasValue)      grn.WarehouseUuid      = req.WarehouseUuid.Value;
        if (req.ReceivedAt.HasValue)         grn.ReceivedAt         = req.ReceivedAt.Value;
        if (req.DeliveryNoteNo is not null)  grn.DeliveryNoteNo     = req.DeliveryNoteNo;
        if (req.VehicleNo      is not null)  grn.VehicleNo          = req.VehicleNo;
        if (req.DriverName     is not null)  grn.DriverName         = req.DriverName;
        if (req.InvoiceNo      is not null)  grn.InvoiceNo          = req.InvoiceNo;
        if (req.Notes          is not null)  grn.Notes              = req.Notes;

        grn.ModifiedBy   = modifiedBy;
        grn.ModifiedDate = DateTime.UtcNow;
        await _wh.SaveChangesAsync();
        await _audit.LogAsync(modifiedBy, null, "WAREHOUSE", "UPDATE", "GRN", grn.UUID,
            notes: $"GRN {grn.GrnNumber} header updated");
    }

    // ── Delete GRN (DRAFT only, soft-delete) ─────────────────────────────────

    public async Task DeleteAsync(Guid uuid, int deletedBy)
    {
        var grn = await _wh.Grns
            .FirstOrDefaultAsync(g => g.UUID == uuid && !g.IsDelete)
            ?? throw new NotFoundException("GRN", uuid);

        if (grn.Status != "DRAFT")
            throw new UnprocessableEntityException(
                $"Only DRAFT GRNs can be deleted. Current status: {grn.Status}.");

        grn.IsDelete     = true;
        grn.IsActive     = false;
        grn.ModifiedBy   = deletedBy;
        grn.ModifiedDate = DateTime.UtcNow;
        await _wh.SaveChangesAsync();
        await _audit.LogAsync(deletedBy, null, "WAREHOUSE", "DELETE", "GRN", grn.UUID,
            notes: $"GRN {grn.GrnNumber} deleted");
    }

    // ── Update a GRN line (record received, accepted, rejected quantities) ─────

    public async Task UpdateLineAsync(Guid grnUuid, Guid lineUuid, UpdateGrnLineRequest req, int modifiedBy)
    {
        var grn = await _wh.Grns
            .Include(g => g.Lines)
            .FirstOrDefaultAsync(g => g.UUID == grnUuid && !g.IsDelete)
            ?? throw new NotFoundException("GRN", grnUuid);

        if (grn.Status != "DRAFT")
            throw new UnprocessableEntityException(
                $"GRN lines can only be updated while in DRAFT status. Current status: {grn.Status}.");

        var line = grn.Lines.FirstOrDefault(l => l.UUID == lineUuid)
            ?? throw new NotFoundException("GrnLine", lineUuid);

        if (req.QtyReceived > line.QtyOrdered * OverReceiptTolerance)
            throw new BadRequestException(
                $"Quantity received ({req.QtyReceived}) exceeds over-receipt tolerance of 3% above ordered quantity ({line.QtyOrdered}).");

        if (req.VariantUuid.HasValue) line.VariantUuid = req.VariantUuid.Value;
        line.QtyReceived     = req.QtyReceived;
        line.QtyAccepted     = req.QtyAccepted;
        line.QtyRejected     = req.QtyRejected;
        line.RejectionReason = req.RejectionReason;
        line.BinUuid         = req.BinUuid;
        line.BatchNumber     = req.BatchNumber;
        line.ExpiryDate      = req.ExpiryDate;
        line.UnitCost        = req.UnitCost;
        line.QcResult        = req.QcResult;
        line.HasVariance     = line.QtyOrdered > 0 &&
            Math.Abs(req.QtyReceived - line.QtyOrdered) / line.QtyOrdered > VarianceThreshold;

        grn.ModifiedBy   = modifiedBy;
        grn.ModifiedDate = DateTime.UtcNow;

        await _wh.SaveChangesAsync();
        await _audit.LogAsync(modifiedBy, null, "WAREHOUSE", "UPDATE", "GRN", grn.UUID,
            notes: $"GRN {grn.GrnNumber} line updated: {line.ItemDescription} qty={line.QtyReceived}");
    }

    // Narrow, single-purpose alternative to UpdateLineAsync: only ever touches VariantUuid, nothing
    // else on the line. Linking a line to its catalogue variant doesn't affect quantities, cost, or
    // any already-recorded QC outcome, so — unlike UpdateLineAsync — this is allowed at any point
    // before the GRN reaches a terminal state, not just while still DRAFT. This exists because
    // "Cannot post stock: line not linked to a catalogue product variant" was otherwise only
    // fixable by rejecting and recreating the whole GRN once past DRAFT.
    public async Task LinkLineVariantAsync(Guid grnUuid, Guid lineUuid, Guid variantUuid, int modifiedBy)
    {
        var grn = await _wh.Grns
            .Include(g => g.Lines)
            .FirstOrDefaultAsync(g => g.UUID == grnUuid && !g.IsDelete)
            ?? throw new NotFoundException("GRN", grnUuid);

        if (grn.Status is "APPROVED" or "REJECTED")
            throw new UnprocessableEntityException(
                $"GRN lines can no longer be edited once the GRN is {grn.Status}.");

        var line = grn.Lines.FirstOrDefault(l => l.UUID == lineUuid)
            ?? throw new NotFoundException("GrnLine", lineUuid);

        line.VariantUuid = variantUuid;
        grn.ModifiedBy   = modifiedBy;
        grn.ModifiedDate = DateTime.UtcNow;

        await _wh.SaveChangesAsync();
        await _audit.LogAsync(modifiedBy, null, "WAREHOUSE", "UPDATE", "GRN", grn.UUID,
            notes: $"GRN {grn.GrnNumber} line '{line.ItemDescription}' linked to catalogue variant {variantUuid}.");
    }

    // ── Record formal inspection result per line (PENDING_QC only) ───────────

    public async Task InspectLineAsync(Guid grnUuid, Guid lineUuid, InspectGrnLineRequest req, int inspectedBy)
    {
        var grn = await _wh.Grns
            .Include(g => g.Lines)
            .FirstOrDefaultAsync(g => g.UUID == grnUuid && !g.IsDelete)
            ?? throw new NotFoundException("GRN", grnUuid);

        if (grn.Status != "PENDING_QC")
            throw new UnprocessableEntityException(
                $"Inspection can only be recorded while GRN is in PENDING_QC status. Current status: {grn.Status}.");

        var line = grn.Lines.FirstOrDefault(l => l.UUID == lineUuid)
            ?? throw new NotFoundException("GrnLine", lineUuid);

        if (!line.RequiresInspection)
            throw new UnprocessableEntityException(
                $"'{line.ItemDescription}' does not require inspection (decided at PO creation) and cannot be formally inspected.");

        // Resolve accepted/rejected quantities based on result, then validate.
        decimal accepted;
        decimal rejected;
        switch (req.InspectionResult)
        {
            case "Pass":
                accepted = line.QtyReceived;
                rejected = 0m;
                break;
            case "Fail":
                accepted = 0m;
                rejected = line.QtyReceived;
                break;
            case "PartialPass":
                accepted = req.QtyAccepted;
                rejected = req.QtyRejected;
                if (Math.Abs(accepted + rejected - line.QtyReceived) > 0.0001m)
                    throw new UnprocessableEntityException(
                        $"Partial Pass: Qty Accepted ({accepted}) + Qty Rejected ({rejected}) must equal Qty Received ({line.QtyReceived}).");
                break;
            default:
                throw new BadRequestException(
                    $"Invalid InspectionResult '{req.InspectionResult}'. Allowed values: Pass, Fail, PartialPass.");
        }

        if (rejected > 0 && string.IsNullOrWhiteSpace(req.RejectionReason))
            throw new UnprocessableEntityException(
                "Rejection Reason is required when any quantity is rejected.");

        line.QtyAccepted      = accepted;
        line.QtyRejected      = rejected;
        line.RejectionReason  = req.RejectionReason;
        line.InspectionResult = req.InspectionResult;
        line.InspectorRemarks = req.InspectorRemarks;
        line.InspectedBy      = inspectedBy;
        line.InspectedAt      = DateTime.UtcNow;

        // HasVariance was only ever set at receiving time (QtyReceived vs QtyOrdered) and never
        // recomputed here — a line received exactly as ordered but then partially/fully rejected
        // at QC showed no variance at all, even though the accepted quantity now genuinely differs
        // from what was ordered. A rejection is a variance in its own right, independent of the
        // receiving-time percentage threshold.
        line.HasVariance = rejected > 0 ||
            (line.QtyOrdered > 0 && Math.Abs(line.QtyReceived - line.QtyOrdered) / line.QtyOrdered > VarianceThreshold);

        // Transition InspectionCompletedAt when the last uninspected line is recorded
        var allInspected = grn.Lines.All(l => l.InspectionResult is not null);
        if (allInspected && grn.InspectionCompletedAt is null)
            grn.InspectionCompletedAt = DateTime.UtcNow;
        else if (!allInspected)
            grn.InspectionCompletedAt = null;

        grn.ModifiedBy   = inspectedBy;
        grn.ModifiedDate = DateTime.UtcNow;
        await _wh.SaveChangesAsync();
        await _audit.LogAsync(inspectedBy, null, "WAREHOUSE", "INSPECT", "GRN", grn.UUID,
            notes: $"GRN {grn.GrnNumber} line inspected: {line.ItemDescription} result={line.InspectionResult}");
    }

    // ── Submit GRN (validates DRAFT, sets IsPartialReceipt; status driven by workflow engine) ─

    public async Task SubmitAsync(Guid grnUuid, int modifiedBy)
    {
        var grn = await _wh.Grns
            .Include(g => g.Lines)
            .FirstOrDefaultAsync(g => g.UUID == grnUuid && !g.IsDelete)
            ?? throw new NotFoundException("GRN", grnUuid);

        if (grn.Status != "DRAFT")
            throw new UnprocessableEntityException(
                $"Only DRAFT GRNs can be submitted. Current status: {grn.Status}.");
        if (grn.Lines.Any(l => l.PoLineUuid == Guid.Empty))
            throw new UnprocessableEntityException($"{grn.GrnNumber} was saved for later. Open it in Receive Stock and finish it there.");

        // The formal Inspection Results grid only exists once the GRN reaches PENDING_QC, so it
        // can't gate this transition — but nothing else did either, letting a GRN go to QC with
        // every line still at its untouched receiving default (QtyAccepted == QtyReceived,
        // QcResult null) and no one having actually looked at what came off the truck. Require a
        // receiving-time Pass/Fail/Partial on every line first, mirroring QcConfirmAsync's own
        // "block on what's unrecorded" check for the later formal QC step.
        var uncheckedLines = grn.Lines.Where(l => string.IsNullOrEmpty(l.QcResult)).ToList();
        if (uncheckedLines.Count > 0)
            throw new UnprocessableEntityException(
                "Cannot submit for QC — a receiving check has not been recorded for: " +
                string.Join(", ", uncheckedLines.Select(l => l.ItemDescription)) +
                ". Record Pass/Fail/Partial for each line before submitting.");

        if (_inv is not null)
        {
            var medicines = await PharmacyReceipt.MedicineVariantsAsync(_inv, _modules, grn.OrganizationId, grn.Lines.Select(l => l.VariantUuid));
            if (medicines.Count > 0)
                PharmacyReceipt.Require(grn.Lines, medicines,
                    await ExpiryCalendar.ForOrganizationAsync(_zones, grn.OrganizationId), l => l.QtyReceived + l.QtyFree);
        }

        // An order line may arrive as several batches, one receipt line each.
        grn.IsPartialReceipt = grn.Lines.GroupBy(l => l.PoLineUuid).Any(g => g.Sum(l => l.QtyReceived) < g.Sum(l => l.QtyOrdered));
        grn.ModifiedBy       = modifiedBy;
        grn.ModifiedDate     = DateTime.UtcNow;

        await _wh.SaveChangesAsync();
        await _audit.LogAsync(modifiedBy, null, "WAREHOUSE", "SUBMIT", "GRN", grn.UUID,
            fieldChanged: "Status", oldValue: "DRAFT", newValue: "SUBMITTED",
            notes: $"GRN {grn.GrnNumber} submitted for approval");
    }

    // Records that allocation has been run from this GRN's page at least once, so the button
    // stops reappearing on every reload once it's actually been used — it's a UI marker only,
    // not a gate on the allocation engine itself (which stays safe to call again from anywhere).
    public async Task MarkAllocationRunAsync(Guid grnUuid, int runBy)
    {
        var grn = await _wh.Grns.FirstOrDefaultAsync(g => g.UUID == grnUuid && !g.IsDelete)
            ?? throw new NotFoundException("GRN", grnUuid);

        grn.AllocationRunAt = DateTime.UtcNow;
        grn.AllocationRunBy = runBy;
        await _wh.SaveChangesAsync();
    }

    public async Task RecordRejectionAsync(Guid grnUuid, string? reason, int rejectedBy, bool atQc)
    {
        var grn = await _wh.Grns.FirstOrDefaultAsync(g => g.UUID == grnUuid && !g.IsDelete)
            ?? throw new NotFoundException("GRN", grnUuid);

        var text = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
        if (text is { Length: > 500 }) text = text[..500];
        grn.RejectionReason = text;
        if (atQc)
        {
            grn.QcRejectedBy = rejectedBy;
            grn.QcRejectedAt = DateTime.UtcNow;
            grn.QcNotes = text is { Length: > 300 } ? text[..300] : text;
        }
        await _wh.SaveChangesAsync();
    }

    // ── Queries ───────────────────────────────────────────────────────────────

    public async Task<PaginatedResponse<GrnListItemModel>> GetListAsync(GrnListFilter filter)
    {
        var query = _wh.Grns.Where(g => !g.IsDelete).AsQueryable();

        if (!string.IsNullOrWhiteSpace(filter.Status))
            query = query.Where(g => g.Status == filter.Status);
        if (filter.SupplierId.HasValue)
            query = query.Where(g => g.SupplierId == filter.SupplierId.Value);
        if (filter.PoUuid.HasValue)
            query = query.Where(g => g.PoUuid == filter.PoUuid.Value);
        if (filter.DateFrom.HasValue)
            query = query.Where(g => g.ReceivedAt >= filter.DateFrom.Value);
        if (filter.DateTo.HasValue)
            query = query.Where(g => g.ReceivedAt <= filter.DateTo.Value);
        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            var term = filter.Search.ToLower();
            query = query.Where(g => g.GrnNumber.ToLower().Contains(term)
                                  || g.PoNumber.ToLower().Contains(term)
                                  || g.SupplierName.ToLower().Contains(term));
        }

        var total    = await query.CountAsync();
        var page     = Math.Max(1, filter.Page);
        var pageSize = Math.Clamp(filter.PageSize, 1, 100);

        var items = await query
            .OrderByDescending(g => g.CreatedDate)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(g => new GrnListItemModel
            {
                UUID                  = g.UUID,
                TraceId               = g.TraceId,
                GrnNumber             = g.GrnNumber,
                PoUuid                = g.PoUuid,
                PoNumber              = g.PoNumber,
                SupplierId            = g.SupplierId,
                SupplierName          = g.SupplierName,
                Status                = g.Status,
                IsPartialReceipt      = g.IsPartialReceipt,
                FinanceApprovalRequired = g.FinanceApprovalRequired,
                ReceivedAt          = g.ReceivedAt,
                CreatedDate           = g.CreatedDate
            })
            .ToListAsync();

        return new PaginatedResponse<GrnListItemModel>
        {
            Data         = items,
            TotalRecords = total,
            Page         = page,
            PageSize     = pageSize,
            TotalPages   = (int)Math.Ceiling(total / (double)pageSize)
        };
    }

    public async Task<GrnDetailModel?> GetByIdAsync(Guid uuid)
    {
        var grn = await _wh.Grns
            .Include(g => g.Lines.OrderBy(l => l.LineNo))
            .FirstOrDefaultAsync(g => g.UUID == uuid && !g.IsDelete);

        if (grn is null) return null;

        var variantUuids = grn.Lines.Where(l => l.VariantUuid.HasValue)
            .Select(l => l.VariantUuid!.Value).Distinct().ToList();
        var variantInfo = new Dictionary<Guid, (string Sku, string VariantName, string ProductName, Guid ProductUuid, string? ImageUrl)>();
        if (variantUuids.Count > 0 && _inv is not null)
        {
            var rows = await _inv.ProductVariants.Where(v => variantUuids.Contains(v.Uuid))
                .Select(v => new { v.Uuid, v.Sku, v.VariantName, ProductName = v.Product.Name, ProductUuid = v.Product.Uuid, ImageUrl = v.Product.ImageUrl })
                .ToListAsync();
            foreach (var r in rows)
                variantInfo[r.Uuid] = (r.Sku, r.VariantName, r.ProductName, r.ProductUuid, r.ImageUrl);
        }

        var medicines = _inv is null ? new HashSet<Guid>()
            : await PharmacyReceipt.MedicineVariantsAsync(_inv, _modules, grn.OrganizationId, grn.Lines.Select(l => l.VariantUuid));

        return new GrnDetailModel
        {
            UUID                  = grn.UUID,
            TraceId               = grn.TraceId,
            GrnNumber             = grn.GrnNumber,
            PoUuid                = grn.PoUuid,
            PoNumber              = grn.PoNumber,
            SupplierId            = grn.SupplierId,
            SupplierName          = grn.SupplierName,
            WarehouseUuid         = grn.WarehouseUuid,
            ReceivedAt          = grn.ReceivedAt,
            DeliveryNoteNo        = grn.DeliveryNoteNo,
            VehicleNo             = grn.VehicleNo,
            DriverName            = grn.DriverName,
            Status                = grn.Status,
            QcPassed              = grn.QcPassed
                                    || (grn.RequiresInspection
                                        && (grn.Status == "PENDING_APPROVAL" || grn.Status == "APPROVED")),
            QcNotes               = grn.QcNotes,
            QcDoneBy              = grn.QcDoneBy,
            QcConfirmedBy         = grn.QcConfirmedBy,
            QcConfirmedAt         = grn.QcConfirmedAt,
            FinanceApprovalRequired = grn.FinanceApprovalRequired,
            FinanceApprovedBy     = grn.FinanceApprovedBy,
            FinanceApprovedAt     = grn.FinanceApprovedAt,
            ReceivedBy            = grn.ReceivedBy,
            ApprovedBy            = grn.ApprovedBy,
            ApprovedAt            = grn.ApprovedAt,
            ApprovalDeadline      = grn.ApprovalDeadline,
            RejectionReason        = grn.RejectionReason,
            InvoiceNo              = grn.InvoiceNo,
            BillTotal              = grn.BillTotal,
            FromReceiveStock       = grn.PoUuid == Guid.Empty || grn.Lines.Any(l => l.BillPrice.HasValue),
            Notes                  = grn.Notes,
            RequiresInspection     = grn.RequiresInspection,
            InspectionCompletedAt  = grn.InspectionCompletedAt,
            InspectionComplete     = grn.Lines.Any() && grn.Lines.All(l => l.InspectionResult is not null),
            InspectedLineCount     = grn.Lines.Count(l => l.InspectionResult is not null),
            TotalLineCount         = grn.Lines.Count,
            AllocationRunAt        = grn.AllocationRunAt,
            AllocationRunBy        = grn.AllocationRunBy,
            IsPartialReceipt       = grn.IsPartialReceipt,
            CreatedBy              = grn.CreatedBy,
            CreatedDate            = grn.CreatedDate,
            Lines = grn.Lines.Select(l =>
            {
                var vi = l.VariantUuid.HasValue && variantInfo.TryGetValue(l.VariantUuid.Value, out var info) ? info : ((string, string, string, Guid, string?)?)null;
                return new GrnLineModel
                {
                UUID             = l.UUID,
                PoLineUuid       = l.PoLineUuid,
                RequiresInspection = l.RequiresInspection,
                VariantUuid      = l.VariantUuid,
                ProductUuid      = vi?.Item4,
                VariantSku       = vi?.Item1,
                VariantName      = vi?.Item2,
                ProductName      = vi?.Item3,
                ProductImageUrl  = vi?.Item5,
                LineNo           = l.LineNo,
                ItemDescription  = l.ItemDescription,
                UnitOfMeasure    = l.UnitOfMeasure,
                QtyOrdered       = l.QtyOrdered,
                QtyReceived      = l.QtyReceived,
                QtyAccepted      = l.QtyAccepted,
                QtyRejected      = l.QtyRejected,
                RejectionReason  = l.RejectionReason,
                BinUuid          = l.BinUuid,
                BatchNumber      = l.BatchNumber,
                ExpiryDate       = l.ExpiryDate,
                RequiresBatch    = l.VariantUuid is { } v && medicines.Contains(v),
                UnitCost         = l.UnitCost,
                QtyFree          = l.QtyFree,
                SalePrice        = l.SalePrice,
                HasVariance      = l.HasVariance,
                QcResult         = l.QcResult,
                InspectionResult = l.InspectionResult,
                InspectorRemarks = l.InspectorRemarks,
                InspectedBy      = l.InspectedBy,
                InspectedAt      = l.InspectedAt
                };
            }).ToList()
        };
    }

    // ── Number generators ─────────────────────────────────────────────────────

    private Task<string> GenerateGrnNumberAsync(int year) => NextNumberAsync(_wh, year);

    internal static async Task<string> NextNumberAsync(WarehouseDbContext wh, int year)
    {
        var yearStart = new DateTime(year, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var yearEnd   = yearStart.AddYears(1);
        var count     = await wh.Grns
            .CountAsync(g => g.CreatedDate >= yearStart && g.CreatedDate < yearEnd);
        return $"GRN-{year}-{(count + 1):D5}";
    }

}
