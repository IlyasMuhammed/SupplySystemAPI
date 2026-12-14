namespace SMS.Modules.Inventory.Models;

public class StockAdjustmentModel
{
    public int Id { get; set; }
    public Guid Uuid { get; set; }
    public string? AdjNumber { get; set; }
    public int InventoryItemId { get; set; }
    public int VariantId { get; set; }
    public string VariantSku { get; set; } = string.Empty;
    public string VariantName { get; set; } = string.Empty;
    public string ProductName { get; set; } = string.Empty;
    public string? BatchNumber { get; set; }
    public DateTime? ExpiryDate { get; set; }
    public int WarehouseId { get; set; }
    public string WarehouseName { get; set; } = string.Empty;
    public string? AdjType { get; set; }
    public string? Reason { get; set; }
    public string? ReferenceDoc { get; set; }
    public decimal QtyBefore { get; set; }
    public decimal QtyAdjusted { get; set; }
    public decimal QtyAfter { get; set; }
    public decimal? UnitCost { get; set; }
    public string? Notes { get; set; }
    public string Status { get; set; } = string.Empty;
    public string? RejectionReason { get; set; }
    public DateTime CreatedDate { get; set; }
    public int CreatedBy { get; set; }
    public int? ReviewedBy { get; set; }
    public DateTime? ReviewedDate { get; set; }
}

public class AdjustmentListFilter
{
    public int? VariantId { get; set; }
    public int? WarehouseId { get; set; }
    public string? Status { get; set; }
    public string? AdjType { get; set; }
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 20;
}

public class CreateAdjustmentRequest
{
    public int VariantId { get; set; }
    public int WarehouseId { get; set; }
    public string? AdjType { get; set; }
    public string? Reason { get; set; }
    public string? ReferenceDoc { get; set; }
    public decimal QtyAdjusted { get; set; }
    public decimal? UnitCost { get; set; }
    public string? Notes { get; set; }

    /// <summary>Pharmacy: the batch a medicine is adjusted on; the expiry date is needed for a batch not held yet.</summary>
    public string? BatchNumber { get; set; }
    public DateTime? ExpiryDate { get; set; }
}

public class RejectAdjustmentRequest
{
    public string Reason { get; set; } = string.Empty;
}

public class StockAdjustmentResult
{
    public int Id { get; set; }
    public Guid Uuid { get; set; }
    public string? AdjNumber { get; set; }
    public string Status { get; set; } = string.Empty;
    public bool StockUpdated { get; set; }
}
