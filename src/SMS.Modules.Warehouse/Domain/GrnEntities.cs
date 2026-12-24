using SMS.Shared.Common;

namespace SMS.Modules.Warehouse.Domain;

internal class Grn : ITenantScopedEntity
{
    public int Id { get; set; }
    public Guid UUID { get; set; }
    public Guid TraceId { get; set; }
    public Guid OrganizationId { get; set; }
    public string GrnNumber { get; set; } = string.Empty;
    public Guid PoUuid { get; set; }
    public string PoNumber { get; set; } = string.Empty;
    public Guid SupplierId { get; set; }
    public string SupplierName { get; set; } = string.Empty;
    public Guid? WarehouseUuid { get; set; }
    public DateTime ReceivedAt { get; set; }
    public string? DeliveryNoteNo { get; set; }
    public string? VehicleNo { get; set; }
    public string? DriverName { get; set; }
    // Status: DRAFT | PENDING_QC | PENDING_FINANCE | PENDING_APPROVAL | APPROVED | REJECTED
    public string Status { get; set; } = "DRAFT";

    // QC step (performed by QC Officer with GRN_QC_CONFIRM)
    public bool QcPassed { get; set; }
    public string? QcNotes { get; set; }
    public int? QcDoneBy { get; set; }
    public int? QcConfirmedBy { get; set; }
    public DateTime? QcConfirmedAt { get; set; }
    public int? QcRejectedBy { get; set; }
    public DateTime? QcRejectedAt { get; set; }

    // Finance step (optional, triggered when GRN value > 500,000 PKR)
    public bool FinanceApprovalRequired { get; set; }
    public int? FinanceApprovedBy { get; set; }
    public DateTime? FinanceApprovedAt { get; set; }
    public int? FinanceRejectedBy { get; set; }
    public DateTime? FinanceRejectedAt { get; set; }

    // Inventory Manager approval step
    public int ReceivedBy { get; set; }
    public int? ApprovedBy { get; set; }
    public DateTime? ApprovedAt { get; set; }
    public DateTime? ApprovalDeadline { get; set; }  // SLA: set to UtcNow+24h on PENDING_APPROVAL entry

    // Rejection
    public string? RejectionReason { get; set; }

    public string? InvoiceNo { get; set; }
    /// <summary>Receive Stock: the total printed on the supplier's bill, which the lines must add up to.</summary>
    public decimal? BillTotal { get; set; }
    public string? Notes { get; set; }
    public bool RequiresInspection { get; set; } = true;
    public DateTime? InspectionCompletedAt { get; set; }

    // Set the first time someone runs allocation from this GRN's page after it's APPROVED — a
    // pure UI marker (nothing downstream reads it) so "Run Allocation" only has to be clicked
    // once instead of staying up forever with no record of whether it was ever pressed.
    public DateTime? AllocationRunAt { get; set; }
    public int?      AllocationRunBy { get; set; }

    public bool IsPartialReceipt { get; set; }
    public bool IsActive { get; set; } = true;
    public bool IsDelete { get; set; }
    public int CreatedBy { get; set; }
    public DateTime CreatedDate { get; set; }
    public int? ModifiedBy { get; set; }
    public DateTime? ModifiedDate { get; set; }
    public ICollection<GrnLine> Lines { get; set; } = new List<GrnLine>();
    public ICollection<SupplierReturnOrder> ReturnOrders { get; set; } = new List<SupplierReturnOrder>();
}

internal class SupplierReturnOrder : ITenantScopedEntity
{
    public int Id { get; set; }
    public Guid UUID { get; set; }
    public Guid OrganizationId { get; set; }

    // SRO number (SRO-YYYY-NNNNN)
    public string ReturnNumber { get; set; } = string.Empty;

    // Type: GRN_REJECTION | POST_RECEIPT_DEFECT | WRONG_ITEM | OVERDELIVERY
    public string SroType { get; set; } = "POST_RECEIPT_DEFECT";

    // Supplier info (denormalised for standalone access)
    public Guid SupplierId { get; set; }
    public string SupplierName { get; set; } = string.Empty;

    // GRN reference (nullable — manual SROs have no GRN)
    public int? GrnId { get; set; }
    public Guid? GrnUuid { get; set; }
    public string? GrnNumber { get; set; }

    // Source warehouse (denormalised at creation; drives inventory deduction at dispatch)
    public Guid? WarehouseUuid { get; set; }

    // PO reference (optional)
    public Guid? OriginalPoUuid { get; set; }
    public string? OriginalPoNumber { get; set; }

    // Return reason header: DAMAGED | DEFECTIVE | WRONG_ITEM | WRONG_QTY | SHORT_EXPIRY | SPEC_MISMATCH | DUPLICATE | QUALITY_FAIL | OTHER
    public string ReturnReason { get; set; } = "DAMAGED";
    public string? ReturnReasonDetail { get; set; }

    // Dispatch info (filled when DISPATCHED)
    public string? RmaNumber { get; set; }
    public DateTime? DispatchDate { get; set; }
    public string? DispatchCarrier { get; set; }
    public string? DispatchTrackingRef { get; set; }

    // Resolution (filled when RESOLVED_*)
    public string? ResolutionType { get; set; }  // CREDIT | REPLACEMENT | DEBIT
    public DateTime? ResolvedAt { get; set; }

    // Status: DRAFT | APPROVED | REJECTED | DISPATCHED | SUPPLIER_RECEIVED | AWAITING_REPLACEMENT | RESOLVED_CREDIT | RESOLVED_REPLACEMENT | RESOLVED_DEBIT | ESCALATED
    public string Status { get; set; } = "DRAFT";

    // Approval
    public int? ApprovedBy { get; set; }
    public DateTime? ApprovedAt { get; set; }

    // Rejection of the SRO itself
    public string? RejectionReason { get; set; }

    // SLA tracking — set to DispatchDate + 14 days when dispatched
    public DateTime? SlaDeadline { get; set; }

    public string? Notes { get; set; }

    public bool IsActive { get; set; } = true;
    public int CreatedBy { get; set; }
    public DateTime CreatedDate { get; set; }
    public int? ModifiedBy { get; set; }
    public DateTime? ModifiedDate { get; set; }

    public Grn? Grn { get; set; }
    public ICollection<SupplierReturnOrderLine> Lines { get; set; } = new List<SupplierReturnOrderLine>();
}

internal class SupplierReturnOrderLine : ITenantScopedEntity
{
    public int Id { get; set; }
    public Guid UUID { get; set; }
    public Guid OrganizationId { get; set; }
    public int ReturnOrderId { get; set; }
    public SupplierReturnOrder ReturnOrder { get; set; } = null!;

    public int LineNo { get; set; }

    // Optional back-references
    public Guid? GrnLineUuid { get; set; }
    public Guid? PoLineUuid { get; set; }
    public Guid? ProductUuid { get; set; }

    // Pharmacy — the variant and batch the line takes back (null where the module is off).
    public Guid? VariantUuid { get; set; }
    public string? BatchNumber { get; set; }

    public string ItemDescription { get; set; } = string.Empty;
    public string? UnitOfMeasure { get; set; }
    public decimal QtyToReturn { get; set; }

    // Per-line reason: DAMAGED | DEFECTIVE | WRONG_ITEM | WRONG_QTY | SHORT_EXPIRY | SPEC_MISMATCH | DUPLICATE | QUALITY_FAIL | OTHER
    public string ReturnReason { get; set; } = "DAMAGED";
    public string? ReturnReasonDetail { get; set; }
    public string? Condition { get; set; }
    public decimal? UnitCost { get; set; }
}

// REQ-3.x — login-free supplier acknowledgment link, issued on dispatch. Modeled directly on
// SMS.Modules.Demand's RfqAccessLink (same proven token/expiry/single-use design for the same
// class of problem: a login-free, token-in-URL, single-use public flow for a supplier).
internal class SroAcknowledgmentLink : ITenantScopedEntity
{
    public int Id { get; set; }
    public Guid OrganizationId { get; set; }
    public int ReturnOrderId { get; set; }
    public SupplierReturnOrder ReturnOrder { get; set; } = null!;
    public Guid SupplierId { get; set; }   // cross-module ref — no FK, same as RfqAccessLink.SupplierId
    public string TokenHash { get; set; } = string.Empty;   // SHA-256 hex (64 chars), unique index
    public string Status { get; set; } = "PENDING";          // PENDING | ACCESSED | EXPIRED | CONSUMED
    public DateTime GeneratedAt { get; set; }
    public DateTime ExpiresAt { get; set; }
    public DateTime? FirstOpenedAt { get; set; }   // set once on first valid open; never overwritten
    public DateTime? ConsumedAt { get; set; }       // set when the supplier acknowledges receipt
    public string? ConsumedIp { get; set; }
    public int AccessCount { get; set; }
    public int CreatedBy { get; set; }              // staff who dispatched

    public string? SupplierEmail { get; set; }
    public string? PortalLinkUrl { get; set; }
    public DateTime? EmailSentAt { get; set; }

    // Recorded on acknowledgment (T3.1's "ack remarks/received date")
    public string? AckRemarks { get; set; }
    public DateTime? AckReceivedDate { get; set; }
}

internal class GrnLine : ITenantScopedEntity
{
    public int Id { get; set; }
    public Guid UUID { get; set; }
    public Guid OrganizationId { get; set; }
    public int GrnId { get; set; }
    public Guid PoLineUuid { get; set; }   // UUID ref to purchase_order_lines — no FK (cross-module safe)
    // Inherited from the source PO line at GRN creation — decided at PO time, not editable here.
    public bool RequiresInspection { get; set; } = true;
    // PV-004 — inherited from the source PO line's VariantUuid at GRN creation; manual/recovery
    // linking (LinkLineVariantAsync) can also set it directly on unlinked lines.
    public Guid? VariantUuid { get; set; }
    public int LineNo { get; set; }
    public string ItemDescription { get; set; } = string.Empty;
    public string? UnitOfMeasure { get; set; }
    public decimal QtyOrdered { get; set; }   // pending qty from PO line at time of GRN creation
    public decimal QtyReceived { get; set; }
    public decimal QtyAccepted { get; set; }
    public decimal QtyRejected { get; set; }
    public string? RejectionReason { get; set; }
    public Guid? BinUuid { get; set; }
    public string? BatchNumber  { get; set; }
    public string? SerialNumber { get; set; }
    public DateTime? ExpiryDate { get; set; }
    public decimal? UnitCost { get; set; }
    /// <summary>Came free with the delivery: goes into stock, never on the supplier's invoice.</summary>
    public decimal QtyFree { get; set; }
    /// <summary>Receive Stock: the unit price on the supplier's bill (UnitCost holds the same). Null on a receipt priced by its order.</summary>
    public decimal? BillPrice { get; set; }
    /// <summary>The selling price to put on the item when the stock arrives; null leaves it.</summary>
    public decimal? SalePrice { get; set; }
    /// <summary>Not on the order: Receive Stock makes the purchase order line when the receipt is finished.</summary>
    public bool AddedOnReceipt { get; set; }
    public bool HasVariance { get; set; }
    public string? QcResult { get; set; }  // PASS | FAIL | PARTIAL

    // The quantity that actually reaches stock when the GRN is approved: what QC accepted for a line
    // that needs inspection, otherwise what was delivered less what was rejected. EfGrnInventoryPoster
    // posts exactly this, and A29-P5-06's auto-reservation reserves exactly this — one definition, so
    // the two can never disagree about how much stock a receipt created.
    [System.ComponentModel.DataAnnotations.Schema.NotMapped]
    public decimal PostedQty => RequiresInspection ? QtyAccepted : Math.Max(0m, QtyReceived - QtyRejected);

    /// <summary>What reaches the shelf: the accepted goods and what came free with them.</summary>
    [System.ComponentModel.DataAnnotations.Schema.NotMapped]
    public decimal StockQty => PostedQty + QtyFree;

    /// <summary>What one unit on the shelf cost: the goods paid for, spread over the free ones too.</summary>
    [System.ComponentModel.DataAnnotations.Schema.NotMapped]
    public decimal? LandedCost => UnitCost is { } cost && QtyFree > 0m && StockQty > 0m
        ? Math.Round(cost * PostedQty / StockQty, 4, MidpointRounding.AwayFromZero) : UnitCost;

    // Formal inspection fields (set during PENDING_QC by QC officer)
    public string? InspectionResult { get; set; }  // Pass | Fail | PartialPass
    public string? InspectorRemarks { get; set; }
    public int? InspectedBy { get; set; }
    public DateTime? InspectedAt { get; set; }
    public Grn Grn { get; set; } = null!;
}
