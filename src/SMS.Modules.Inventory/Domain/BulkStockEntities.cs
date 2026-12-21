using SMS.Shared.Common;

namespace SMS.Modules.Inventory.Domain;

/// <summary>Bulk stock entry: a draft sheet of stock to bring into one warehouse for products already in the catalog. Posting it moves the stock.</summary>
internal static class BulkStockStatus
{
    public const string Draft  = "DRAFT";
    public const string Posted = "POSTED";
}

internal class BulkStockEntry : ITenantScopedEntity
{
    public int      Id             { get; set; }
    public Guid     Uuid           { get; set; } = Guid.NewGuid();
    public Guid     OrganizationId { get; set; }
    /// <summary>BSE-YYYY-NNNNN, given when the draft is first saved.</summary>
    public string   EntryNumber    { get; set; } = string.Empty;
    public int      WarehouseId    { get; set; }
    public string   Status         { get; set; } = BulkStockStatus.Draft;
    public string?  Notes          { get; set; }
    public DateTime CreatedDate    { get; set; } = DateTime.UtcNow;
    public int      CreatedBy      { get; set; }
    public DateTime ModifiedDate   { get; set; } = DateTime.UtcNow;
    public int?     PostedBy       { get; set; }
    public DateTime? PostedAt      { get; set; }
    /// <summary>Concurrency token: of two simultaneous posts of one draft, only the first one's save succeeds.</summary>
    public int      Version        { get; set; }

    public Warehouse Warehouse { get; set; } = null!;
    public ICollection<BulkStockEntryLine> Lines { get; set; } = new List<BulkStockEntryLine>();
}

internal class BulkStockEntryLine
{
    public int      Id           { get; set; }
    public int      EntryId      { get; set; }
    public int      VariantId    { get; set; }
    public int      LineNo       { get; set; }
    /// <summary>Null or 0 = no stock in on this line (a price / reorder level only).</summary>
    public decimal? Quantity     { get; set; }
    public string?  BatchNumber  { get; set; }
    public DateTime? ExpiryDate  { get; set; }
    public decimal? UnitCost     { get; set; }
    public decimal? SellingPrice { get; set; }
    public decimal? ReorderLevel { get; set; }

    public BulkStockEntry Entry   { get; set; } = null!;
    public ProductVariant Variant { get; set; } = null!;
}
