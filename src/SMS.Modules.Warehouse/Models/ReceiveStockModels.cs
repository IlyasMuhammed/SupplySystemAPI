namespace SMS.Modules.Warehouse.Models;

// Receive Stock — api/receive-stock. The wording is generic (item, quantity, unit): what a business calls them is the screen's.

public class ReceiveSettingsModel
{
    /// <summary>Goods wait for a check and an approval before they enter stock.</summary>
    public bool AuditOn { get; set; }
}

public class ReceiveAuditRequest
{
    public bool On { get; set; }
}

public class ReceiveBarcodeRequest
{
    public string Barcode { get; set; } = string.Empty;
}

/// <summary>An item as the receiving screen needs it.</summary>
public class ReceiveItemModel
{
    public Guid     VariantUuid   { get; set; }
    public Guid     ProductUuid   { get; set; }
    public string   Name          { get; set; } = string.Empty;
    public string   Sku           { get; set; } = string.Empty;
    public string?  Barcode       { get; set; }
    public string?  Unit          { get; set; }
    public string?  PackSize      { get; set; }
    /// <summary>Batch number and expiry date are required.</summary>
    public bool     BatchRequired { get; set; }
    public bool     ToReview      { get; set; }
    public decimal? LastPrice     { get; set; }
    public decimal? SalePrice     { get; set; }
    public decimal? Mrp           { get; set; }
}

public class ReceiveOrderModel
{
    public Guid     Uuid          { get; set; }
    public string   PoNumber      { get; set; } = string.Empty;
    public string   Status        { get; set; } = string.Empty;
    public DateTime OrderDate     { get; set; }
    public decimal  Total         { get; set; }
    public decimal  QtyWaiting    { get; set; }
    public Guid?    WarehouseUuid { get; set; }
    public List<ReceiveOrderLineModel> Lines { get; set; } = [];
}

public class ReceiveOrderLineModel
{
    public Guid     PoLineUuid         { get; set; }
    public string   Description        { get; set; } = string.Empty;
    public string?  Specification      { get; set; }
    public string?  Unit               { get; set; }
    public decimal  Waiting            { get; set; }
    public decimal  Price              { get; set; }
    public bool     RequiresInspection { get; set; }
    public ReceiveItemModel? Item      { get; set; }
}

public class ReceiveStockRequest
{
    /// <summary>Chosen by the screen, so documents attached before saving belong to the receipt; also how a saved one is opened again.</summary>
    public Guid      Uuid           { get; set; }
    /// <summary>False saves it for later: nothing enters stock and nothing is checked but the supplier.</summary>
    public bool      Finish         { get; set; }
    public Guid      SupplierId     { get; set; }
    public string    SupplierName   { get; set; } = string.Empty;
    public string?   BillNumber     { get; set; }
    public decimal?  BillTotal      { get; set; }
    /// <summary>The order the delivery is for; null when it came with the bill alone.</summary>
    public Guid?     PoUuid         { get; set; }
    public Guid?     WarehouseUuid  { get; set; }
    public DateTime  ReceivedAt     { get; set; }
    public string?   DeliveryNoteNo { get; set; }
    public string?   VehicleNo      { get; set; }
    public string?   DriverName     { get; set; }
    public string?   Notes          { get; set; }
    /// <summary>The user was told this bill number was received before and says it is right.</summary>
    public bool      SameBillAgain  { get; set; }
    public List<ReceiveStockLine> Lines { get; set; } = [];
}

public class ReceiveStockLine
{
    /// <summary>Null for an item that is not on the order.</summary>
    public Guid?     PoLineUuid      { get; set; }
    public Guid?     VariantUuid     { get; set; }
    public string    Description     { get; set; } = string.Empty;
    public string?   Unit            { get; set; }
    public string?   BatchNumber     { get; set; }
    public DateTime? ExpiryDate      { get; set; }
    /// <summary>What the bill charges for.</summary>
    public decimal   Quantity        { get; set; }
    public decimal   Free            { get; set; }
    public decimal   Rejected        { get; set; }
    public string?   RejectionReason { get; set; }
    public decimal   Price           { get; set; }
    public decimal?  SalePrice       { get; set; }
}

public class ReceiveStockResult
{
    public Guid   Uuid      { get; set; }
    public string GrnNumber { get; set; } = string.Empty;
    /// <summary>DRAFT (saved for later), PENDING_QC / PENDING_APPROVAL (waiting for the audit) or APPROVED (in stock).</summary>
    public string Status    { get; set; } = string.Empty;
}

/// <summary>A receipt saved for later, as the screen left it.</summary>
public class SavedReceiptModel : ReceiveStockRequest
{
    public string GrnNumber { get; set; } = string.Empty;
    public string Status    { get; set; } = string.Empty;
    public List<ReceiveItemModel> Items { get; set; } = [];
}
