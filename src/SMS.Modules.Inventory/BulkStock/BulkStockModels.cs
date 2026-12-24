namespace SMS.Modules.Inventory.BulkStock;

/// <summary>Filters of the bulk stock grid. Pharmacy filters (salt, form, manufacturer) match only where the product has those details.</summary>
public sealed class BulkGridFilter
{
    public string? Search { get; set; }
    public int? CategoryId { get; set; }
    public string? Salt { get; set; }
    public string? Form { get; set; }
    public string? Manufacturer { get; set; }
    /// <summary>The product's brand, for any product (not only medicines).</summary>
    public string? Brand { get; set; }
    /// <summary>Products this supplier supplies (a rate card or the default supplier).</summary>
    public Guid? SupplierUuid { get; set; }
    /// <summary>Only products with nothing on hand with nothing on hand (in the warehouse when one is given, else anywhere).</summary>
    public bool ZeroStockOnly { get; set; }
    public Guid? WarehouseUuid { get; set; }
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 50;
}

public sealed class BulkGridRow
{
    public Guid VariantUuid { get; set; }
    public Guid ProductUuid { get; set; }
    public string Sku { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? CategoryName { get; set; }
    public string? GenericName { get; set; }
    public string? Strength { get; set; }
    public string? DosageForm { get; set; }
    public string? Manufacturer { get; set; }
    public string? Brand { get; set; }
    public bool IsMedicine { get; set; }
    /// <summary>The line must name a batch (medicines and batch-tracked products).</summary>
    public bool BatchRequired { get; set; }
    /// <summary>The line must give an expiry date (medicines).</summary>
    public bool ExpiryRequired { get; set; }
    public decimal OnHand { get; set; }
    public decimal PurchasePrice { get; set; }
    public decimal? SellingPrice { get; set; }
    public decimal? Mrp { get; set; }
    public decimal? ReorderLevel { get; set; }
}

public sealed class BulkGridPage
{
    public List<BulkGridRow> Items { get; set; } = [];
    public int Total { get; set; }
    public int Page { get; set; }
    public int PageSize { get; set; }
}

public sealed class BulkGridFacets
{
    public List<BulkFacetCategory> Categories { get; set; } = [];
    public List<string> Salts { get; set; } = [];
    public List<string> Forms { get; set; } = [];
    public List<string> Manufacturers { get; set; } = [];
    public List<string> Brands { get; set; } = [];
    public List<BulkFacetSupplier> Suppliers { get; set; } = [];
}

public sealed record BulkFacetSupplier(Guid Id, string Name);

public sealed record BulkFacetCategory(int Id, string Name);

public sealed class BulkLineModel
{
    public Guid VariantUuid { get; set; }
    public decimal? Quantity { get; set; }
    public string? BatchNumber { get; set; }
    /// <summary>A calendar day (yyyy-MM-dd); any time part is dropped.</summary>
    public DateTime? ExpiryDate { get; set; }
    public decimal? UnitCost { get; set; }
    public decimal? SellingPrice { get; set; }
    public decimal? ReorderLevel { get; set; }

    // Filled in on the way out.
    public string? Sku { get; set; }
    public string? ProductName { get; set; }
    public bool IsMedicine { get; set; }
}

public sealed class BulkSaveRequest
{
    public Guid WarehouseUuid { get; set; }
    public string? Notes { get; set; }
    public List<BulkLineModel> Lines { get; set; } = [];
    /// <summary>The version the draft was opened at. When given, a save over someone else's change is refused.</summary>
    public int? Version { get; set; }
}

public sealed class BulkIssue
{
    /// <summary>1-based position in the draft (or the sheet row number for an Excel import).</summary>
    public int Row { get; set; }
    public string? Sku { get; set; }
    public string Field { get; set; } = string.Empty;
    public string Code { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
}

public sealed class BulkEntryModel
{
    public Guid Uuid { get; set; }
    public string EntryNumber { get; set; } = string.Empty;
    public Guid WarehouseUuid { get; set; }
    public string WarehouseName { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public string? Notes { get; set; }
    public DateTime CreatedDate { get; set; }
    public DateTime? PostedAt { get; set; }
    public List<BulkLineModel> Lines { get; set; } = [];
    /// <summary>Goes up with every save and with the post.</summary>
    public int Version { get; set; }
    /// <summary>What would stop the draft being posted. Empty = ready.</summary>
    public List<BulkIssue> Issues { get; set; } = [];
}

public sealed class BulkEntryListItem
{
    public Guid Uuid { get; set; }
    public string EntryNumber { get; set; } = string.Empty;
    public string WarehouseName { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public int LineCount { get; set; }
    /// <summary>Started by the person asking.</summary>
    public bool IsMine { get; set; }
    public DateTime CreatedDate { get; set; }
    public DateTime? PostedAt { get; set; }
}

public sealed class BulkPostResult
{
    public Guid Uuid { get; set; }
    public string EntryNumber { get; set; } = string.Empty;
    /// <summary>Lines that put stock in.</summary>
    public int StockLines { get; set; }
    /// <summary>Products whose selling price or reorder level changed.</summary>
    public int ProductsUpdated { get; set; }
}
