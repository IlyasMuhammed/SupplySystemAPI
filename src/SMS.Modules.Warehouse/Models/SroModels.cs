namespace SMS.Modules.Warehouse.Models;

// ── Request models ────────────────────────────────────────────────────────────

public class CreateSroLineInput
{
    public Guid? GrnLineUuid { get; set; }
    public Guid? PoLineUuid { get; set; }
    public Guid? ProductUuid { get; set; }
    // Pharmacy — the variant and batch being returned, when the line has no goods receipt to take them from.
    public Guid? VariantUuid { get; set; }
    public string? BatchNumber { get; set; }
    public string ItemDescription { get; set; } = string.Empty;
    public string? UnitOfMeasure { get; set; }
    public decimal QtyToReturn { get; set; }
    public string ReturnReason { get; set; } = "DAMAGED";
    public string? ReturnReasonDetail { get; set; }
    public string? Condition { get; set; }
    public decimal? UnitCost { get; set; }
}

public class CreateSroRequest
{
    public Guid SupplierId { get; set; }
    public string SupplierName { get; set; } = string.Empty;
    // POST_RECEIPT_DEFECT | WRONG_ITEM | OVERDELIVERY
    public string SroType { get; set; } = "POST_RECEIPT_DEFECT";
    public Guid? OriginalGrnId { get; set; }
    public Guid? OriginalPoId { get; set; }
    // Which warehouse the items are being returned from.  Required for inventory deduction.
    // Auto-resolved from the linked GRN when OriginalGrnId is supplied; must be provided explicitly for manual SROs.
    public Guid? WarehouseUuid { get; set; }
    public string ReturnReason { get; set; } = "DAMAGED";
    public string? ReturnReasonDetail { get; set; }
    public string? Notes { get; set; }
    public List<CreateSroLineInput> Lines { get; set; } = new();
}

public class ApproveSroRequest
{
    public string? Notes { get; set; }
}

public class RejectSroRequest
{
    public string Reason { get; set; } = string.Empty;
}

public class DispatchSroRequest
{
    public string? RmaNumber { get; set; }
    public DateTime DispatchDate { get; set; }
    public string? DispatchCarrier { get; set; }
    public string? DispatchTrackingRef { get; set; }
}

public class ConfirmReceiptSroRequest
{
    public string? Notes { get; set; }
}

public class ResolveSroRequest
{
    // CREDIT | REPLACEMENT | DEBIT
    public string ResolutionType { get; set; } = string.Empty;
    public string? CreditNoteNumber { get; set; }
    public decimal? CreditAmount { get; set; }
    public string? DebitNoteNumber { get; set; }
    public decimal? DebitAmount { get; set; }
    public Guid? ReplacementPoUuid { get; set; }
    public string? Notes { get; set; }
}

public class EscalateSroRequest
{
    public string Reason { get; set; } = string.Empty;
}

// ── Filter ────────────────────────────────────────────────────────────────────

public class SroListFilter
{
    public string? Status { get; set; }
    public string? SroType { get; set; }
    public Guid? SupplierId { get; set; }
    public DateTime? DateFrom { get; set; }
    public DateTime? DateTo { get; set; }
    public string? Search { get; set; }
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 20;
}

// ── Response models ───────────────────────────────────────────────────────────

public class SroListItemModel
{
    public Guid UUID { get; set; }
    public string SroNumber { get; set; } = string.Empty;
    public string SroType { get; set; } = string.Empty;
    public Guid SupplierId { get; set; }
    public string SupplierName { get; set; } = string.Empty;
    public Guid? OriginalGrnId { get; set; }
    public string? OriginalGrnNumber { get; set; }
    public Guid? OriginalPoId { get; set; }
    public string? OriginalPoNumber { get; set; }
    public string Status { get; set; } = string.Empty;
    public string ReturnReason { get; set; } = string.Empty;
    public string? ReturnReasonDetail { get; set; }
    public string? RmaNumber { get; set; }
    public DateTime? DispatchDate { get; set; }
    public DateTime CreatedDate { get; set; }
    public int TotalLines { get; set; }
    // Comma-joined item descriptions from the first 3 lines (e.g. "Camera, Laptop +1 more")
    public string Products { get; set; } = string.Empty;
}

public class SroLineModel
{
    public Guid UUID { get; set; }
    public int LineNo { get; set; }
    public Guid? GrnLineUuid { get; set; }
    public Guid? ProductUuid { get; set; }
    public Guid? VariantUuid { get; set; }
    public string? BatchNumber { get; set; }
    public string ItemDescription { get; set; } = string.Empty;
    public string? UnitOfMeasure { get; set; }
    public decimal QtyToReturn { get; set; }
    public string ReturnReason { get; set; } = string.Empty;
    public string? ReturnReasonDetail { get; set; }
    public string? Condition { get; set; }
    public decimal? UnitCost { get; set; }
}

public class SroDetailModel
{
    public Guid UUID { get; set; }
    public string SroNumber { get; set; } = string.Empty;
    public string SroType { get; set; } = string.Empty;
    public Guid SupplierId { get; set; }
    public string SupplierName { get; set; } = string.Empty;
    public Guid? OriginalGrnId { get; set; }
    public string? OriginalGrnNumber { get; set; }
    public Guid? OriginalPoId { get; set; }
    public string? OriginalPoNumber { get; set; }
    public string Status { get; set; } = string.Empty;
    public string ReturnReason { get; set; } = string.Empty;
    public string? ReturnReasonDetail { get; set; }
    public string? RmaNumber { get; set; }
    public DateTime? DispatchDate { get; set; }
    public string? DispatchCarrier { get; set; }
    public string? DispatchTrackingRef { get; set; }
    public string? ResolutionType { get; set; }
    public DateTime? ResolvedAt { get; set; }
    public int? ApprovedBy { get; set; }
    public DateTime? ApprovedAt { get; set; }
    public string? RejectionReason { get; set; }
    public DateTime? SlaDeadline { get; set; }
    public string? Notes { get; set; }
    public int CreatedBy { get; set; }
    public DateTime CreatedDate { get; set; }
    public List<SroLineModel> Lines { get; set; } = new();

    // REQ-3.x — populated from the latest sro_acknowledgment_links row for this SRO, if any.
    public DateTime? AcknowledgedAt { get; set; }
    public string? AcknowledgmentRemarks { get; set; }
    public DateTime? AckReceivedDate { get; set; }
}

// ── Supplier acknowledgment portal (REQ-3.x, public/no-auth) ──────────────────

public class SroAckLineModel
{
    public Guid Uuid { get; set; }
    public int LineNo { get; set; }
    public string ItemDescription { get; set; } = string.Empty;
    public string? UnitOfMeasure { get; set; }
    public decimal QtyToReturn { get; set; }
    public string? Condition { get; set; }
}

// Deliberately excludes cost/pricing and anything about other suppliers/documents — this is
// rendered on a public, unauthenticated page (T3.10: no data leakage beyond the one order).
public class SroAckPublicPayload
{
    public string SroNumber { get; set; } = string.Empty;
    public string SupplierName { get; set; } = string.Empty;
    public string? RmaNumber { get; set; }
    public DateTime? DispatchDate { get; set; }
    public string? DispatchCarrier { get; set; }
    public string? DispatchTrackingRef { get; set; }
    public DateTime ExpiresAt { get; set; }
    public List<SroAckLineModel> Lines { get; set; } = new();
}

public class SroPortalResponse
{
    // VALID | CONSUMED | EXPIRED | INVALID
    public string Status { get; set; } = string.Empty;
    public SroAckPublicPayload? Payload { get; set; }
}

public class SroAcknowledgeRequest
{
    public string? Remarks { get; set; }
    public DateTime? ReceivedDate { get; set; }
}

public class SroAcknowledgeResult
{
    // ACKNOWLEDGED | CONSUMED | EXPIRED | INVALID
    public string Status { get; set; } = string.Empty;
    public string? SroNumber { get; set; }
    public DateTime? AcknowledgedAt { get; set; }
}
