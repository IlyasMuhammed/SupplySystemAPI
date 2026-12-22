using SMS.Shared.Common;

namespace SMS.Modules.Finance.Domain;

// A29-P7-01 §9.1/§9.2 — what the company bills a customer for a sale order. The receivable side's
// counterpart to Invoice (a supplier's bill to us): the same shape of money columns and the same
// per-org numbering, but its own table, because the two are read, aged and paid by different
// people against different ledgers, and one table with a direction flag is how a payables report
// ends up quietly summing receivables.
//
// Cross-module references (SaleOrderUuid, PartnerId, SoLineUuid, VariantUuid) are bare UUIDs with
// no FK, as every other Finance entity does — Demand, Suppliers and Inventory own those rows.

/// <summary>The closed status vocabulary of §9.1, persisted as-is.</summary>
internal static class SalesInvoiceStatuses
{
    /// <summary>Being prepared; not yet in the customer's ledger.</summary>
    public const string Draft         = "DRAFT";
    /// <summary>Sent to the customer; the receivable is booked (§9.5 — CustomerLedger DEBIT).</summary>
    public const string Issued        = "ISSUED";
    public const string PartiallyPaid = "PARTIALLY_PAID";
    public const string Paid          = "PAID";
    /// <summary>Set by a Hangfire job once the due date has passed with a balance still owing.</summary>
    public const string Overdue       = "OVERDUE";
    public const string Cancelled     = "CANCELLED";
    /// <summary>A negative invoice — the customer is owed, not owing.</summary>
    public const string CreditNote    = "CREDIT_NOTE";

    public static readonly IReadOnlyList<string> All =
        [Draft, Issued, PartiallyPaid, Paid, Overdue, Cancelled, CreditNote];
}

/// <summary>
/// A38 (FIN, D-8) — what a sales invoice (or a customer credit note) was raised from. A sale-order invoice bills a delivery;
/// a POS one is a counter sale (no sale order, no delivery) and carries the POS order's uuid as <see cref="SalesInvoice.SourceUuid"/>.
/// </summary>
internal static class SalesInvoiceSources
{
    public const string SaleOrder = "SALE_ORDER";
    public const string Pos       = "POS";
    /// <summary>
    /// A40 (TFIN, D-5) — a customer's opening balance imported at go-live: an issued invoice of one non-stock line (no
    /// variant: <see cref="SalesInvoiceLine.VariantUuid"/> is <see cref="Guid.Empty"/>), booked on the customer ledger as
    /// OPENING_BAL, never on the product ledger and never sent to QuickBooks. <see cref="SalesInvoice.SourceNumber"/> = the
    /// legacy invoice reference; <see cref="SalesInvoice.SourceUuid"/> = a key derived from (organization, customer, reference),
    /// so the unique (organization, source uuid) index refuses a second opening invoice for the same reference.
    /// The same value marks an opening supplier bill (<see cref="Invoice.SourceType"/>).
    /// </summary>
    public const string Opening   = "OPENING";
    /// <summary>
    /// A49 E-13 — a manual service invoice (P2-S): no sale order, no delivery, non-stock lines with <see cref="SalesInvoiceLine.VariantUuid"/>
    /// = <see cref="Guid.Empty"/>. QuickBooks gets it as an ordinary invoice whose lines are the connection's default service item (D-POST-6).
    /// </summary>
    public const string ServiceManual = "SERVICE_MANUAL";
}

/// <summary>A38 (FIN) — the customer ledger / product ledger reference types of the counter-sale documents.</summary>
internal static class CounterSaleReferences
{
    /// <summary>A customer credit note (a <see cref="SalesInvoice"/> row whose status is CREDIT_NOTE).</summary>
    public const string CreditNote = "SalesCreditNote";
    /// <summary>Money paid back to a customer (<see cref="CustomerRefund"/>).</summary>
    public const string Refund     = "CustomerRefund";
}

internal class SalesInvoice : ITenantScopedEntity
{
    public int      Id             { get; set; }
    public Guid     UUID           { get; set; }
    public Guid     OrganizationId { get; set; }

    /// <summary>Copied from the sale order (§9.1), so one trace spans SO → delivery → invoice → payment.</summary>
    public Guid     TraceId        { get; set; }

    /// <summary>SINV-YYYYMMDD-NNNN.</summary>
    public string   InvoiceNumber  { get; set; } = string.Empty;

    /// <summary>The sale order this bills. Bare UUID — sale orders live in Demand. Null on a POS counter sale or a credit note (A38).</summary>
    public Guid?    SaleOrderUuid    { get; set; }
    /// <summary>Denormalised so the invoice reads and prints without a call into Demand. Empty when there is no sale order.</summary>
    public string   SaleOrderNumber  { get; set; } = string.Empty;

    // ── A38 (FIN, D-8/D-10): counter sales and customer credit notes ──
    /// <summary>See <see cref="SalesInvoiceSources"/>.</summary>
    public string   SourceType       { get; set; } = SalesInvoiceSources.SaleOrder;
    /// <summary>The POS order (or POS return / void) this document was posted for. Unique per organization: the idempotency key.</summary>
    public Guid?    SourceUuid       { get; set; }
    public string?  SourceNumber     { get; set; }
    /// <summary>On a credit note (Status CREDIT_NOTE): the invoice it credits.</summary>
    public Guid?    OriginalInvoiceUuid { get; set; }
    /// <summary>On an invoice: Σ GrandTotal of the credit notes raised against it (goods returned / voided).</summary>
    public decimal  ReturnedAmount   { get; set; }
    /// <summary>
    /// On an invoice: the part of its credit notes applied to its balance (what a return took off what the customer owes).
    /// On a credit note: the part of it applied to the original invoice (the rest was paid back as refunds).
    /// An invoice's <see cref="BalanceDue"/> = GrandTotal − AmountPaid − CreditedAmount.
    /// </summary>
    public decimal  CreditedAmount   { get; set; }

    /// <summary>
    /// The delivery this invoice bills (A29-P7-04). Bare UUID — deliveries live in Logistics. At most
    /// one live (not deleted, not cancelled) invoice may exist per delivery: a filtered unique index
    /// is what stops a double click or a retry billing the same goods twice. Several invoices per
    /// sale order (§9.5) are several deliveries, each invoiced once.
    /// </summary>
    public Guid?    DeliveryUuid   { get; set; }
    /// <summary>Denormalised so the invoice prints "against DLV-…" without a call into Logistics.</summary>
    public string?  DeliveryNumber { get; set; }

    /// <summary>The customer. Bare UUID onto suppliers.BusinessPartners.</summary>
    public Guid     PartnerId      { get; set; }
    public string   PartnerName    { get; set; } = string.Empty;

    public DateTime InvoiceDate    { get; set; }
    public DateTime DueDate        { get; set; }

    public decimal  Subtotal       { get; set; }
    public decimal  TaxAmount      { get; set; }
    public decimal  DiscountAmount { get; set; }
    public decimal  GrandTotal     { get; set; }
    /// <summary>Running total of allocated customer payments (§9.4).</summary>
    public decimal  AmountPaid     { get; set; }
    /// <summary>GrandTotal − AmountPaid. Stored, not computed, because it is what aging is indexed on.</summary>
    public decimal  BalanceDue     { get; set; }

    /// <summary>See <see cref="SalesInvoiceStatuses"/>.</summary>
    public string   Status         { get; set; } = SalesInvoiceStatuses.Draft;

    public string   CurrencyCode   { get; set; } = "PKR";
    public string?  Notes          { get; set; }

    // ── SAP alignment: currency snapshot at issue (docs/finance/SAP-ALIGNMENT-PLAN.md) ──
    /// <summary>1 unit of <see cref="CurrencyCode"/> in <see cref="BaseCurrencyCode"/>, as of the invoice date. 1 when they are the same; null when no rate was on file.</summary>
    public decimal? ExchangeRate     { get; set; }
    /// <summary>The organization's base currency when the invoice was issued.</summary>
    public string?  BaseCurrencyCode { get; set; }
    /// <summary><see cref="GrandTotal"/> × <see cref="ExchangeRate"/>, rounded to 2dp. Null when no rate.</summary>
    public decimal? BaseGrandTotal   { get; set; }

    // ── A35 (D-10, D-12): currency identity and the lock. GrandTotal is the amount in the currency, BaseGrandTotal in the base ──
    /// <summary>The invoice currency (global lookups.Currencies id), inherited from the sale order.</summary>
    public Guid?     CurrencyId           { get; set; }
    /// <summary>The organization's sale base when the invoice was issued.</summary>
    public Guid?     BaseCurrencyId       { get; set; }
    /// <summary>When <see cref="ExchangeRate"/> was locked (issue). Null = not locked yet (D-11).</summary>
    public DateTime? ExchangeRateLockedAt { get; set; }

    // ── Reverse, don't edit: cancelling an issued invoice posts the opposite entries ──
    public DateTime? CancelledAt        { get; set; }
    public int?      CancelledBy        { get; set; }
    public string?   CancellationReason { get; set; }

    public bool      IsActive     { get; set; } = true;
    public bool      IsDelete     { get; set; }
    public int       CreatedBy    { get; set; }
    public DateTime  CreatedDate  { get; set; }
    public int?      ModifiedBy   { get; set; }
    public DateTime? ModifiedDate { get; set; }

    public ICollection<SalesInvoiceLine> Lines { get; set; } = new List<SalesInvoiceLine>();

    /// <summary>The customer payments applied to this invoice (§9.4). Their sum is <see cref="AmountPaid"/>.</summary>
    public ICollection<PaymentAllocation> Allocations { get; set; } = new List<PaymentAllocation>();
}

internal class SalesInvoiceLine : ITenantScopedEntity
{
    public int  Id             { get; set; }
    public Guid UUID           { get; set; }
    public Guid OrganizationId { get; set; }

    public int          SalesInvoiceId { get; set; }
    public SalesInvoice SalesInvoice   { get; set; } = null!;

    public int LineNo { get; set; }

    /// <summary>The sale order line billed. What "invoiced qty ≤ delivered qty" (§9.5) is checked against. Null on POS / credit-note lines (A38).</summary>
    public Guid? SoLineUuid  { get; set; }
    /// <summary>A38 — the POS order line (or return line) this line was posted for.</summary>
    public Guid? SourceLineUuid   { get; set; }
    /// <summary>A38 — on a credit-note line: the original invoice line it credits.</summary>
    public Guid? OriginalLineUuid { get; set; }
    /// <summary>A38 — absolute amounts as the POS calculator gave them (null on sale-order lines, which carry percentages).</summary>
    public decimal? DiscountAmount { get; set; }
    public decimal? TaxAmount      { get; set; }
    /// <summary>Bare UUID onto the Inventory variant.</summary>
    public Guid VariantUuid { get; set; }

    public string  Description     { get; set; } = string.Empty;
    public decimal Quantity        { get; set; }
    /// <summary>A loose POS line: Quantity counts units, this many to a pack. Null = Quantity is in stock units (packs).</summary>
    public int?    UnitsPerPack    { get; set; }
    public decimal UnitPrice       { get; set; }
    public decimal DiscountPercent { get; set; }
    public decimal TaxPercent      { get; set; }
    public decimal LineTotal       { get; set; }

    /// <summary>The tax code the sale-order line used (snapshot). Null on lines from before tax codes.</summary>
    public Guid?   TaxCodeUuid     { get; set; }
    /// <summary>The code's text as it was — what prints, even if the code is later renamed.</summary>
    public string? TaxCode         { get; set; }

    /// <summary>A49 E-13: a service line's own income account (leaf code). Null: the GL line goes to DEFAULT_REVENUE.</summary>
    public string? IncomeAccountCode { get; set; }

    /// <summary>A quantity of this line in stock units: 5 tablets of a 24-pack are 0.2083 packs. What stock and cost are kept in.</summary>
    internal decimal InPacks(decimal quantity) =>
        UnitsPerPack is > 1 ? Math.Round(quantity / UnitsPerPack.Value, 4, MidpointRounding.AwayFromZero) : quantity;
}
