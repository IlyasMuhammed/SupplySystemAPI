using SMS.Shared.Common;

namespace SMS.Shared.Authorization;

/// <summary>
/// Canonical permission code constants used in JWT claims, role-permission seeds,
/// and [RequirePermission] attributes throughout the application.
/// </summary>
public static class PermissionCodes
{
    // ── System / Administration ───────────────────────────────────────────────
    public const string SYSTEM_CONFIGURE   = "SYSTEM_CONFIGURE";
    public const string USER_MANAGE        = "USER_MANAGE";
    public const string AUDIT_LOG_VIEW     = "AUDIT_LOG_VIEW";
    // Adding new Countries/Cities specifically — appends to the shared global catalog without the
    // ability to rename/delete existing entries (which stays SYSTEM_CONFIGURE-only, since that can
    // break every other organization relying on the current name/code).
    public const string LOCATION_MANAGE    = "LOCATION_MANAGE";
    // Reserved exclusively for the platform System Admin role — gates api/system/* (Organizations,
    // Feature Configuration). Distinct from SYSTEM_CONFIGURE, which other admin screens use and
    // which tenant-scoped admin roles may eventually also hold.
    public const string PLATFORM_SUPER_ADMIN = "PLATFORM_SUPER_ADMIN";

    // ── Suppliers ─────────────────────────────────────────────────────────────
    public const string SUPPLIER_VIEW      = "SUPPLIER_VIEW";
    public const string SUPPLIER_CREATE    = "SUPPLIER_CREATE";
    public const string SUPPLIER_EDIT      = "SUPPLIER_EDIT";
    public const string SUPPLIER_MANAGE    = "SUPPLIER_MANAGE";

    // ── RFQ ───────────────────────────────────────────────────────────────────
    public const string RFQ_VIEW           = "RFQ_VIEW";
    public const string RFQ_CREATE         = "RFQ_CREATE";
    public const string RFQ_MANAGE         = "RFQ_MANAGE";

    // ── Contracts ─────────────────────────────────────────────────────────────
    public const string CONTRACT_VIEW      = "CONTRACT_VIEW";
    public const string CONTRACT_MANAGE    = "CONTRACT_MANAGE";

    // ── Purchase Orders ───────────────────────────────────────────────────────
    public const string PO_VIEW            = "PO_VIEW";
    public const string PO_CREATE          = "PO_CREATE";
    public const string PO_EDIT            = "PO_EDIT";
    public const string PO_APPROVE         = "PO_APPROVE";
    public const string PO_CANCEL          = "PO_CANCEL";
    // Editing this org's own PO letterhead/branding — distinct from SYSTEM_CONFIGURE, which gates
    // genuinely global reference data (Lookup Types/Values) shared across every organization.
    public const string PO_TEMPLATE_MANAGE = "PO_TEMPLATE_MANAGE";

    // ── Requisitions ──────────────────────────────────────────────────────────
    public const string REQUISITION_CREATE    = "REQUISITION_CREATE";
    public const string REQUISITION_VIEW_OWN  = "REQUISITION_VIEW_OWN";
    public const string REQUISITION_VIEW_ALL  = "REQUISITION_VIEW_ALL";
    public const string REQUISITION_APPROVE   = "REQUISITION_APPROVE";

    // ── Budget ────────────────────────────────────────────────────────────────
    public const string BUDGET_VIEW        = "BUDGET_VIEW";
    public const string BUDGET_MANAGE      = "BUDGET_MANAGE";
    public const string BUDGET_MONITOR     = "BUDGET_MONITOR";

    // ── Inventory ─────────────────────────────────────────────────────────────
    public const string INVENTORY_VIEW     = "INVENTORY_VIEW";
    public const string STOCK_MANAGE       = "STOCK_MANAGE";
    public const string STOCK_ADJUST       = "STOCK_ADJUST";
    /// <summary>Posting a bulk stock entry sheet: puts stock into many catalog products at once and sets their selling price and reorder level. Owner / manager roles.</summary>
    public const string STOCK_BULK_ENTRY_POST = "STOCK_BULK_ENTRY_POST";
    public const string REORDER_MANAGE     = "REORDER_MANAGE";
    /// <summary>
    /// A34 D-24 — changing the organization's lead-time defaults (PUT api/lead-time/defaults: pick/pack, shipping,
    /// sales buffer, manufacturing buffer, QC, transfer days). Reading them accepts any of this, INVENTORY_VIEW,
    /// STOCK_MANAGE or SALE_ORDER_VIEW.
    /// </summary>
    public const string LEAD_TIME_DEFAULTS_MANAGE = "LEAD_TIME_DEFAULTS_MANAGE";

    // ── Warehouse ─────────────────────────────────────────────────────────────
    public const string WAREHOUSE_TRANSFER    = "WAREHOUSE_TRANSFER";
    public const string GOODS_RECEIVE         = "GOODS_RECEIVE";
    public const string PUTAWAY               = "PUTAWAY";
    public const string PICKING               = "PICKING";
    public const string DISPATCH              = "DISPATCH";
    public const string STOCK_LOCATION_UPDATE = "STOCK_LOCATION_UPDATE";

    // ── GRN Approvals ─────────────────────────────────────────────────────────
    public const string GRN_QC_CONFIRM      = "GRN_QC_CONFIRM";      // QC Officer
    public const string GRN_APPROVE         = "GRN_APPROVE";          // Inventory Manager
    public const string GRN_FINANCE_APPROVE = "GRN_FINANCE_APPROVE";  // Finance Officer

    // ── Material Management (Projects, MIR, MIV, Wastage, Returns, Cost Ledger) ─
    public const string MATERIAL_VIEW   = "MATERIAL_VIEW";
    public const string MATERIAL_MANAGE = "MATERIAL_MANAGE";

    // ── Finance ───────────────────────────────────────────────────────────────
    public const string INVOICE_VIEW       = "INVOICE_VIEW";
    public const string INVOICE_PROCESS    = "INVOICE_PROCESS";
    public const string PAYMENT_VIEW       = "PAYMENT_VIEW";
    public const string PAYMENT_PROCESS    = "PAYMENT_PROCESS";
    public const string PAYMENT_APPROVE    = "PAYMENT_APPROVE";  // Finance Manager
    public const string RECONCILIATION     = "RECONCILIATION";

    // ── Logistics / Delivery ──────────────────────────────────────────────────
    public const string DELIVERY_TRACK     = "DELIVERY_TRACK";   // legacy shipment + carrier screens
    public const string DELIVERY_VIEW      = "DELIVERY_VIEW";
    public const string DELIVERY_CREATE    = "DELIVERY_CREATE";
    public const string DELIVERY_EDIT      = "DELIVERY_EDIT";
    public const string SHIPMENT_BOOK      = "SHIPMENT_BOOK";    // spending money with a carrier
    /// <summary>
    /// Configuring how a carrier is dealt with — its accounts, which contract bookings go out on,
    /// and what each account may be asked for. Separate from DELIVERY_TRACK, which is reading
    /// shipments: somebody who watches parcels has no business changing the contracts they ship on.
    /// </summary>
    public const string CARRIER_MANAGE     = "CARRIER_MANAGE";
    /// <summary>
    /// Setting the secrets a carrier authenticates with. Separate from CARRIER_MANAGE because
    /// configuring which contract a parcel ships on and holding the keys to a carrier account are
    /// different levels of trust — and because the smaller the group that can write a credential,
    /// the shorter the list of people who could have leaked one.
    /// </summary>
    public const string CARRIER_CREDENTIAL_MANAGE = "CARRIER_CREDENTIAL_MANAGE";
    /// <summary>
    /// Seeing what a consignment costs to carry — chargeable weight now, rates and rate shopping as
    /// Phase 3 continues. Separate from DELIVERY_VIEW because a picker needs to see the parcel and
    /// has no business seeing what the company pays to move it.
    /// </summary>
    public const string SHIPMENT_RATE_VIEW = "SHIPMENT_RATE_VIEW";
    /// <summary>
    /// Editing a negotiated tariff. Separate from viewing rates for the same reason
    /// <c>CARRIER_MANAGE</c> is separate from <c>DELIVERY_TRACK</c>: changing what the company is
    /// deemed to pay for carriage is a commercial act, and it flows straight into Phase 4's
    /// invoice reconciliation.
    /// </summary>
    public const string RATE_CARD_MANAGE   = "RATE_CARD_MANAGE";
    /// <summary>
    /// Editing the standing decisions that route goods automatically. A rule is applied without
    /// anybody looking at it, which is precisely why changing one is a larger act than choosing a
    /// carrier for a single consignment.
    /// </summary>
    public const string SHIPPING_RULE_MANAGE = "SHIPPING_RULE_MANAGE";
    /// <summary>Seeing carrier bills and what is accrued against them.</summary>
    public const string FREIGHT_INVOICE_VIEW = "FREIGHT_INVOICE_VIEW";
    /// <summary>
    /// Recording, correcting and settling a carrier's bill. Separate from viewing one because this
    /// is the permission that decides what the company accepts it owes.
    /// </summary>
    public const string FREIGHT_INVOICE_RECONCILE = "FREIGHT_INVOICE_RECONCILE";
    /// <summary>
    /// Recording that goods were handed over, and attaching the evidence. Separate from
    /// <c>DELIVERY_EDIT</c> because it is the act that closes a movement and, for a manual carrier,
    /// the only thing that ever marks one delivered — and because the people who capture a signature
    /// are drivers and gate staff, who have no business editing the delivery itself.
    /// </summary>
    public const string POD_CAPTURE = "POD_CAPTURE";
    /// <summary>
    /// A33 D-7 — "Approve dispatch" on a STAGED delivery whose fulfillment route has the APPROVAL step; goods
    /// issue is refused until it is approved. A manager's act, so separate from DELIVERY_EDIT.
    /// </summary>
    public const string DELIVERY_APPROVE = "DELIVERY_APPROVE";
    // Codes for work that does not exist yet — DELIVERY_RELEASE, DELIVERY_PACK,
    // DELIVERY_GOODS_ISSUE, SHIPMENT_CANCEL — are added with the features they gate.
    // Listing them early would put switches in the role editor that grant nothing.

    // ── Fulfillment routes (Addendum 33, D-9) ─────────────────────────────────
    /// <summary>Opening the routes settings screen. Reading routes (pickers) also accepts SALE_ORDER_VIEW, INVENTORY_VIEW or DELIVERY_VIEW.</summary>
    public const string FULFILLMENT_ROUTE_VIEW   = "FULFILLMENT_ROUTE_VIEW";
    /// <summary>Creating, editing, (de)activating and deleting routes, and choosing the organization's defaults.</summary>
    public const string FULFILLMENT_ROUTE_MANAGE = "FULFILLMENT_ROUTE_MANAGE";
    /// <summary>Setting a product variant's default route, one by one or in bulk by category. A sale order line's override needs only SALE_ORDER_EDIT.</summary>
    public const string FULFILLMENT_ROUTE_ASSIGN = "FULFILLMENT_ROUTE_ASSIGN";

    // ── Reports ───────────────────────────────────────────────────────────────
    public const string REPORT_VIEW        = "REPORT_VIEW";
    public const string REPORT_EXPORT      = "REPORT_EXPORT";

    // ── Workflow Engine ───────────────────────────────────────────────────────
    public const string WORKFLOW_ADMIN = "WORKFLOW_ADMIN";
    public const string WORKFLOW_VIEW  = "WORKFLOW_VIEW";

    // ── Sale Order Administration (Addendum 29 §3.1-3.2) ─────────────────────
    /// <summary>Read demand.SaleOrderConfig. Granted broadly — IT/Org Admin get this automatically.</summary>
    public const string SALE_ORDER_CONFIG_READ  = "SALE_ORDER_CONFIG_READ";
    /// <summary>
    /// Change demand.SaleOrderConfig. Deliberately excluded from System Admin's and Org Admin's
    /// otherwise-blanket grants (see AuthDataSeeder.RolePermissionSeed) — §3.1: "IT Admin / Super
    /// Admin may VIEW config, may CHANGE it only if they also hold [SUPPLY_DEPT_ADMIN]."
    /// </summary>
    public const string SALE_ORDER_CONFIG_WRITE = "SALE_ORDER_CONFIG_WRITE";

    // ── Sale Orders (Addendum 29 §4) ──────────────────────────────────────────
    public const string SALE_ORDER_VIEW    = "SALE_ORDER_VIEW";
    public const string SALE_ORDER_CREATE  = "SALE_ORDER_CREATE";
    public const string SALE_ORDER_EDIT    = "SALE_ORDER_EDIT";
    /// <summary>Confirming an order — the action that will trigger §4.3's availability check, once that exists.</summary>
    public const string SALE_ORDER_CONFIRM = "SALE_ORDER_CONFIRM";
    public const string SALE_ORDER_CANCEL  = "SALE_ORDER_CANCEL";
    /// <summary>A32 C4 — holding stock against a sale order line by hand (the spec's sales_reserve_inventory).</summary>
    public const string SALE_ORDER_RESERVE = "SALE_ORDER_RESERVE";
    /// <summary>A32 C4 — giving a sale order line's held stock back (the spec's sales_release_reservation).</summary>
    public const string SALE_ORDER_RELEASE_RESERVATION = "SALE_ORDER_RELEASE_RESERVATION";

    // ── Sales pre-order pipeline (Addendum 32) ────────────────────────────────
    public const string SALE_INQUIRY_VIEW   = "SALE_INQUIRY_VIEW";
    public const string SALE_INQUIRY_CREATE = "SALE_INQUIRY_CREATE";
    /// <summary>Editing lines, evaluating them and moving the inquiry through its states.</summary>
    public const string SALE_INQUIRY_EDIT   = "SALE_INQUIRY_EDIT";
    public const string SALE_QUOTATION_VIEW   = "SALE_QUOTATION_VIEW";
    /// <summary>Creating a quotation, on its own or from a reviewed inquiry.</summary>
    public const string SALE_QUOTATION_CREATE = "SALE_QUOTATION_CREATE";
    /// <summary>Editing a draft, recording the customer's responses, accepting or rejecting it.</summary>
    public const string SALE_QUOTATION_EDIT   = "SALE_QUOTATION_EDIT";
    /// <summary>Sending a quotation to the customer — it then can no longer change.</summary>
    public const string SALE_QUOTATION_SEND   = "SALE_QUOTATION_SEND";
    /// <summary>Adding, renaming, reordering and deactivating the organization's rejection reasons.</summary>
    public const string SALE_REJECTION_REASON_MANAGE = "SALE_REJECTION_REASON_MANAGE";

    // ── Receivables (Addendum 29 §9–§10) ──────────────────────────────────────
    // Deliberately not INVOICE_* / PAYMENT_*: those are seeded and described as the supplier side —
    // approving and executing what the company pays out. Being allowed to pay a supplier is not the
    // same trust as being allowed to record that a customer has paid, and a receipt that is not real
    // is a way of making a debt disappear.
    /// <summary>Reading sales invoices and printing them.</summary>
    public const string SALES_INVOICE_VIEW    = "SALES_INVOICE_VIEW";
    /// <summary>Raising a sales invoice from a delivery, amending or deleting a draft, and issuing it — issuing books the receivable.</summary>
    public const string SALES_INVOICE_MANAGE  = "SALES_INVOICE_MANAGE";
    /// <summary>Reading customer payments and how they were applied.</summary>
    public const string CUSTOMER_PAYMENT_VIEW = "CUSTOMER_PAYMENT_VIEW";
    /// <summary>Recording money received from a customer and applying it to their invoices — which is what settles them.</summary>
    public const string CUSTOMER_PAYMENT_RECORD = "CUSTOMER_PAYMENT_RECORD";
    /// <summary>Reading a customer's receivables ledger — what they owe, entry by entry.</summary>
    public const string CUSTOMER_LEDGER_VIEW  = "CUSTOMER_LEDGER_VIEW";

    // ── Product ledger (Addendum 29 §11) ──────────────────────────────────────
    /// <summary>
    /// Reading a variant's cost history, its stock value and weighted-average cost, and the product
    /// profitability report. Cost and margin, not stock levels, so it is not <c>INVENTORY_VIEW</c>: being
    /// allowed to see what is on the shelf is not being allowed to see what it cost and what it earned.
    /// </summary>
    public const string PRODUCT_LEDGER_VIEW   = "PRODUCT_LEDGER_VIEW";

    // ── Allocation engine (Addendum 30 §14, §25) ──────────────────────────────
    // The rest of Addendum 30's codes (BOM_*, PROD_*, MI_*, QI_*, FGR_*, SUPPLY_*, PROD_LEDGER_VIEW)
    // arrive with the phases that build what they gate, as the delivery codes above did.
    /// <summary>Reading who holds which stock, open demands, incoming supply and availability.</summary>
    public const string ALLOCATION_VIEW  = "ALLOCATION_VIEW";
    /// <summary>Registering a demand or expected supply and running the engine by hand.</summary>
    public const string ALLOCATION_RUN   = "ALLOCATION_RUN";
    /// <summary>Releasing or moving a firm/reserved allocation from one demand to another, and editing the priority rules — this decides who gets scarce stock.</summary>
    public const string ALLOCATION_ADMIN = "ALLOCATION_ADMIN";

    // ── Bills of materials (Addendum 30 §9.2) ─────────────────────────────────
    public const string BOM_VIEW     = "BOM_VIEW";
    public const string BOM_CREATE   = "BOM_CREATE";
    /// <summary>Changing a DRAFT or REJECTED recipe in place, or deleting it.</summary>
    public const string BOM_EDIT     = "BOM_EDIT";
    public const string BOM_SUBMIT   = "BOM_SUBMIT";
    /// <summary>Approving or rejecting a submitted recipe. Never the person who submitted it (four eyes).</summary>
    public const string BOM_APPROVE  = "BOM_APPROVE";
    /// <summary>Making an approved recipe the one production uses — retires the previous one.</summary>
    public const string BOM_ACTIVATE = "BOM_ACTIVATE";
    public const string BOM_OBSOLETE = "BOM_OBSOLETE";
    /// <summary>Moving an unreleased production order onto a newer recipe (§8.3).</summary>
    public const string BOM_ADMIN    = "BOM_ADMIN";

    // ── Production orders, material issue and supply requirements (Addendum 30 §25) ──
    public const string PROD_VIEW     = "PROD_VIEW";
    public const string PROD_CREATE   = "PROD_CREATE";
    /// <summary>Planning (releasing) an order: exploding its recipe, holding materials, raising supply.</summary>
    public const string PROD_PLAN     = "PROD_PLAN";
    public const string PROD_START    = "PROD_START";
    /// <summary>Reporting output and marking production complete.</summary>
    public const string PROD_REPORT   = "PROD_REPORT";
    public const string PROD_CANCEL   = "PROD_CANCEL";
    /// <summary>The production manager: issues beyond the requirement and other calls a supervisor makes.</summary>
    public const string PROD_MANAGER  = "PROD_MANAGER";
    public const string MI_CREATE     = "MI_CREATE";
    /// <summary>Confirming an issue is what moves the stock.</summary>
    public const string MI_CONFIRM    = "MI_CONFIRM";
    public const string MI_REVERSE    = "MI_REVERSE";
    public const string SUPPLY_VIEW   = "SUPPLY_VIEW";
    public const string SUPPLY_CREATE = "SUPPLY_CREATE";
    public const string SUPPLY_CANCEL = "SUPPLY_CANCEL";

    // ── Quality inspection and finished goods receipt (Addendum 30 §18, §19, §25) ──
    /// <summary>Reading an inspection or a receipt, and creating one — recording a decision is the narrower QI_APPROVE.</summary>
    public const string QI_CREATE  = "QI_CREATE";
    /// <summary>Recording the pass/reject/hold/rework decision. Separate from creating one so the inspector need not be who logged it (§18.4 separation of duties).</summary>
    public const string QI_APPROVE = "QI_APPROVE";
    public const string FGR_CREATE  = "FGR_CREATE";
    /// <summary>Confirming a receipt is what credits inventory and completes the production order.</summary>
    public const string FGR_CONFIRM = "FGR_CONFIRM";

    // ── Production ledger (Addendum 30 §19A, §25) — a read of MI/FGR/SR history already gated by
    // PROD_VIEW; this is the narrower cross-order and summary view, kept apart from
    // PRODUCT_LEDGER_VIEW (Finance's cost/margin ledger — a different book entirely).
    public const string PROD_LEDGER_VIEW = "PROD_LEDGER_VIEW";

    // ── Accounting integration — QuickBooks Online (docs/quickbooks/QUICKBOOKS-INTEGRATION-PLAN.md) ──
    /// <summary>Seeing the connection, mappings, sync dashboard and each record's sync status.</summary>
    public const string INTEGRATION_VIEW   = "INTEGRATION_VIEW";
    /// <summary>Connecting and disconnecting a company, changing mappings and settings, issuing API keys, going live.</summary>
    public const string INTEGRATION_MANAGE = "INTEGRATION_MANAGE";
    /// <summary>Pushing a record now and retrying a failed one — operational, not configuration.</summary>
    public const string INTEGRATION_SYNC   = "INTEGRATION_SYNC";

    // ── Finance setup — tax codes and exchange rates (docs/finance/SAP-ALIGNMENT-PLAN.md) ──
    /// <summary>Creating and changing tax codes and exchange rates. Reading them (for pickers) needs only a sign-in.</summary>
    public const string FINANCE_SETUP_MANAGE = "FINANCE_SETUP_MANAGE";

    // ── Multi-currency (Addendum 35, D-16; docs/multi-currency/ADDENDUM-35-ANALYSIS.md) ──
    /// <summary>Reading the organization's currencies (every role — document forms need the picker).</summary>
    public const string CURRENCY_VIEW                 = "CURRENCY_VIEW";
    /// <summary>Adding an org currency, changing its formatting, activating/deactivating it.</summary>
    public const string CURRENCY_MANAGE               = "CURRENCY_MANAGE";
    /// <summary>Reading exchange rates and converting amounts (every role).</summary>
    public const string CURRENCY_RATE_VIEW            = "CURRENCY_RATE_VIEW";
    /// <summary>Inserting and correcting exchange rates.</summary>
    public const string CURRENCY_RATE_MANAGE          = "CURRENCY_RATE_MANAGE";
    /// <summary>Changing the organization's sale/purchase/service base currencies and FX account codes.</summary>
    public const string ORG_CURRENCY_SETTINGS_MANAGE  = "ORG_CURRENCY_SETTINGS_MANAGE";
    /// <summary>Running the unrealized exchange revaluation by hand.</summary>
    public const string EXCHANGE_REVALUATION_RUN      = "EXCHANGE_REVALUATION_RUN";

    // ── Service orders (Addendum 36, D-12; docs/service-orders/ADDENDUM-36-ANALYSIS.md) ──
    /// <summary>Reading service orders, their materials, ledger and the dashboard.</summary>
    public const string SERVICE_ORDER_VIEW     = "SERVICE_ORDER_VIEW";
    public const string SERVICE_ORDER_CREATE   = "SERVICE_ORDER_CREATE";
    /// <summary>Updating, planning, starting, ad-hoc materials, reserving and closing a service order.</summary>
    public const string SERVICE_ORDER_EDIT     = "SERVICE_ORDER_EDIT";
    /// <summary>Recording completion: consumed materials, actual hours, signature.</summary>
    public const string SERVICE_ORDER_COMPLETE = "SERVICE_ORDER_COMPLETE";
    public const string SERVICE_ORDER_CANCEL   = "SERVICE_ORDER_CANCEL";

    // ── Customer master (Addendum 37, D-17; docs/module-registry/API-CONTRACT.md §5) — added by CUS, seeded by REG ──
    /// <summary>Reading customers (list, detail, search, balance, sync).</summary>
    public const string CUSTOMER_VIEW       = "CUSTOMER_VIEW";
    public const string CUSTOMER_CREATE     = "CUSTOMER_CREATE";
    public const string CUSTOMER_EDIT       = "CUSTOMER_EDIT";
    /// <summary>Deactivating and reactivating a customer.</summary>
    public const string CUSTOMER_DEACTIVATE = "CUSTOMER_DEACTIVATE";

    // ── Module registry (Addendum 37, D-17; docs/module-registry/API-CONTRACT.md §1.1) ──
    /// <summary>Seeing the organization's modules, their history and the impact of switching one off.</summary>
    public const string MODULES_VIEW   = "MODULES_VIEW";
    /// <summary>Switching licensed modules and their features on and off for the organization.</summary>
    public const string MODULES_MANAGE = "MODULES_MANAGE";

    // ── Point of Sale (Addendum 38, D-13; docs/pos/API-CONTRACT.md §9) ──
    public const string POS_STORE_VIEW        = "POS_STORE_VIEW";
    public const string POS_STORE_MANAGE      = "POS_STORE_MANAGE";
    public const string POS_TERMINAL_VIEW     = "POS_TERMINAL_VIEW";
    /// <summary>Terminals: create, bind/unbind devices, force sync / force logout.</summary>
    public const string POS_TERMINAL_MANAGE   = "POS_TERMINAL_MANAGE";
    public const string POS_SHIFT_OPEN        = "POS_SHIFT_OPEN";
    public const string POS_SHIFT_CLOSE       = "POS_SHIFT_CLOSE";
    /// <summary>Resolving a disputed shift and appending notes to reconciled ones.</summary>
    public const string POS_SHIFT_RECONCILE   = "POS_SHIFT_RECONCILE";
    public const string POS_SHIFT_VIEW        = "POS_SHIFT_VIEW";
    /// <summary>Selling at a terminal (the cashier's permission; also needed for PIN sign-in and sync).</summary>
    public const string POS_ORDER_CREATE      = "POS_ORDER_CREATE";
    public const string POS_ORDER_VIEW        = "POS_ORDER_VIEW";
    public const string POS_ORDER_VOID        = "POS_ORDER_VOID";
    public const string POS_ORDER_RETURN      = "POS_ORDER_RETURN";
    public const string POS_ORDER_DISCOUNT    = "POS_ORDER_DISCOUNT";
    public const string POS_CASH_MOVEMENT     = "POS_CASH_MOVEMENT";
    public const string POS_PRODUCT_SETTINGS  = "POS_PRODUCT_SETTINGS";
    public const string POS_CUSTOMER_SETTINGS = "POS_CUSTOMER_SETTINGS";
    public const string POS_REPORTS_VIEW      = "POS_REPORTS_VIEW";

    // ── POS returns, exchanges & store credit (Addendum 39, D-9; docs/pos-returns/API-CONTRACT.md) ──
    /// <summary>Processing a return of a sale made at another store of the organization.</summary>
    public const string POS_RETURN_CROSS_STORE    = "POS_RETURN_CROSS_STORE";
    /// <summary>Authorizing a return outside policy (manager PIN): window, amount, manager-only reasons.</summary>
    public const string POS_RETURN_OVERRIDE       = "POS_RETURN_OVERRIDE";
    public const string POS_RETURN_POLICY_MANAGE  = "POS_RETURN_POLICY_MANAGE";
    public const string POS_RETURN_REASON_MANAGE  = "POS_RETURN_REASON_MANAGE";
    public const string POS_RETURN_REPORTS        = "POS_RETURN_REPORTS";
    /// <summary>Issuing store credit (standalone, or as a return's refund).</summary>
    public const string POS_CREDIT_NOTE_ISSUE     = "POS_CREDIT_NOTE_ISSUE";
    public const string POS_CREDIT_NOTE_REDEEM    = "POS_CREDIT_NOTE_REDEEM";
    public const string POS_CREDIT_NOTE_CANCEL    = "POS_CREDIT_NOTE_CANCEL";
    public const string POS_CREDIT_NOTE_VIEW      = "POS_CREDIT_NOTE_VIEW";
    public const string POS_CREDIT_NOTE_REPORTS   = "POS_CREDIT_NOTE_REPORTS";

    // ── Data import (Addendum 40, D-9; docs/data-import/API-CONTRACT.md) ──
    /// <summary>Reading the import profiles (entity cards, field reference).</summary>
    public const string IMPORT_PROFILE_VIEW    = "IMPORT_PROFILE_VIEW";
    /// <summary>Changing an import profile's duplicate strategy and limits for the organization.</summary>
    public const string IMPORT_PROFILE_MANAGE  = "IMPORT_PROFILE_MANAGE";
    /// <summary>Downloading templates, uploading files, mapping columns and reading one's own import sessions.</summary>
    public const string IMPORT_UPLOAD          = "IMPORT_UPLOAD";
    /// <summary>Validating and executing an import — this writes the organization's master data.</summary>
    public const string IMPORT_EXECUTE         = "IMPORT_EXECUTE";
    /// <summary>Seeing and cancelling every user's import sessions.</summary>
    public const string IMPORT_MANAGE          = "IMPORT_MANAGE";
    /// <summary>Importing opening stock and customer/supplier opening balances.</summary>
    public const string IMPORT_OPENING_BALANCE = "IMPORT_OPENING_BALANCE";

    // ── CRM (Addendum 41, D-3; docs/crm/API-CONTRACT.md) ──
    public const string CRM_VIEW_LEADS          = "CRM_VIEW_LEADS";
    public const string CRM_CREATE_LEAD         = "CRM_CREATE_LEAD";
    /// <summary>Editing a lead and changing its status/stage — reps only their own (D-5).</summary>
    public const string CRM_EDIT_LEAD           = "CRM_EDIT_LEAD";
    /// <summary>Assigning leads — also the "manager" marker that lifts the own-records rule (D-5).</summary>
    public const string CRM_ASSIGN_LEAD         = "CRM_ASSIGN_LEAD";
    public const string CRM_QUALIFY_LEAD        = "CRM_QUALIFY_LEAD";
    public const string CRM_CONVERT_LEAD        = "CRM_CONVERT_LEAD";
    public const string CRM_DISQUALIFY_LEAD     = "CRM_DISQUALIFY_LEAD";
    public const string CRM_REOPEN_LEAD         = "CRM_REOPEN_LEAD";
    public const string CRM_DELETE_LEAD         = "CRM_DELETE_LEAD";
    public const string CRM_VIEW_OPPORTUNITIES  = "CRM_VIEW_OPPORTUNITIES";
    public const string CRM_EDIT_OPPORTUNITY    = "CRM_EDIT_OPPORTUNITY";
    public const string CRM_CLOSE_OPPORTUNITY   = "CRM_CLOSE_OPPORTUNITY";
    public const string CRM_REOPEN_OPPORTUNITY  = "CRM_REOPEN_OPPORTUNITY";
    public const string CRM_VIEW_ACTIVITIES     = "CRM_VIEW_ACTIVITIES";
    public const string CRM_CREATE_ACTIVITY     = "CRM_CREATE_ACTIVITY";
    public const string CRM_EDIT_ACTIVITY       = "CRM_EDIT_ACTIVITY";
    public const string CRM_DELETE_ACTIVITY     = "CRM_DELETE_ACTIVITY";
    public const string CRM_EXPORT_TIMELINE     = "CRM_EXPORT_TIMELINE";
    public const string CRM_VIEW_CAMPAIGNS      = "CRM_VIEW_CAMPAIGNS";
    public const string CRM_MANAGE_CAMPAIGNS    = "CRM_MANAGE_CAMPAIGNS";
    /// <summary>CRM configuration: lead sources, pipeline stages, sales teams, public API keys.</summary>
    public const string CRM_ADMIN               = "CRM_ADMIN";

    // ── General ledger setup (Addendum 42, D-14; docs/general-ledger/API-CONTRACT.md) ──
    /// <summary>Reading the chart of accounts, templates, fiscal years, defaults, opening balances, mappings and setup status.</summary>
    public const string GL_VIEW            = AccountingCodes.GlView;
    /// <summary>Creating, editing and deleting accounts in the chart of accounts ("Finance.Write").</summary>
    public const string GL_ACCOUNT_MANAGE  = AccountingCodes.GlAccountManage;
    /// <summary>Applying/uploading a chart, fiscal years and periods, defaults, opening balances, complete/reset, mappings ("Finance.Admin").</summary>
    public const string GL_SETUP_MANAGE    = AccountingCodes.GlSetupManage;

    // ── General ledger journal engine (Addendum 47, D-15; docs/journal-engine/API-CONTRACT.md) ──
    /// <summary>Entering a manual journal entry (saved as a draft).</summary>
    public const string GL_JOURNAL_CREATE       = AccountingCodes.GlJournalCreate;
    /// <summary>Changing a draft manual journal entry.</summary>
    public const string GL_JOURNAL_EDIT         = AccountingCodes.GlJournalEdit;
    /// <summary>Deleting a draft manual journal entry.</summary>
    public const string GL_JOURNAL_DELETE       = AccountingCodes.GlJournalDelete;
    /// <summary>Posting a draft journal entry to the ledger (balances move).</summary>
    public const string GL_JOURNAL_POST         = AccountingCodes.GlJournalPost;
    /// <summary>Reversing a posted journal entry (a mirror entry is posted).</summary>
    public const string GL_JOURNAL_REVERSE      = AccountingCodes.GlJournalReverse;
    /// <summary>Seeing open (unreconciled) journal lines and reconciliation suggestions.</summary>
    public const string GL_RECONCILE_VIEW       = AccountingCodes.GlReconcileView;
    /// <summary>Reconciling and unreconciling journal lines.</summary>
    public const string GL_RECONCILE_EXECUTE    = AccountingCodes.GlReconcileExecute;
    /// <summary>The trial balance, account balances and account ledgers.</summary>
    public const string GL_REPORTS_VIEW         = AccountingCodes.GlReportsView;
    /// <summary>Seeing period close status and the year-end close preview.</summary>
    public const string GL_PERIOD_CLOSE_VIEW    = AccountingCodes.GlPeriodCloseView;
    /// <summary>Locking, adjustment-only and reopening periods.</summary>
    public const string GL_PERIOD_CLOSE_EXECUTE = AccountingCodes.GlPeriodCloseExecute;
    /// <summary>Final (irreversible) period close and the year-end close.</summary>
    public const string GL_PERIOD_CLOSE_ADMIN   = AccountingCodes.GlPeriodCloseAdmin;

    // ── AR & AP sub-ledgers (Addendum 48, D-14; docs/ar-ap-subledgers/API-CONTRACT.md §0.2) ──
    /// <summary>AR inquiry, aging, DSO, statements (view), credit exposure and history, dunning lists, customer profiles (read).</summary>
    public const string AR_VIEW              = "AR_VIEW";
    /// <summary>Emailing customer statements and batch statements.</summary>
    public const string AR_STATEMENT_SEND    = "AR_STATEMENT_SEND";
    /// <summary>Creating customer credit memos and applying them to open invoices.</summary>
    public const string AR_CREDIT_MEMO       = "AR_CREDIT_MEMO";
    /// <summary>Running a credit check on demand.</summary>
    public const string CREDIT_CHECK         = "CREDIT_CHECK";
    /// <summary>Credit holds and releases, temporary limits and risk tiers.</summary>
    public const string CREDIT_MANAGE        = "CREDIT_MANAGE";
    /// <summary>Confirming a sale order the credit check blocks, with a reason.</summary>
    public const string CREDIT_OVERRIDE      = "CREDIT_OVERRIDE";
    /// <summary>Previewing, executing and cancelling dunning runs.</summary>
    public const string DUNNING_EXECUTE      = "DUNNING_EXECUTE";
    /// <summary>Resetting a customer's dunning level by hand.</summary>
    public const string DUNNING_ADMIN        = "DUNNING_ADMIN";
    /// <summary>AP inquiry, aging, DPO, vendor statements, payment schedules, matches and payment runs (read), vendor profiles (read).</summary>
    public const string AP_VIEW              = "AP_VIEW";
    /// <summary>Blocking/unblocking payments, changing a schedule's priority/method/terms, vendor reconciliation.</summary>
    public const string AP_EXECUTE           = "AP_EXECUTE";
    /// <summary>Creating AP debit memos and applying them to supplier invoices.</summary>
    public const string AP_DEBIT_MEMO        = "AP_DEBIT_MEMO";
    /// <summary>Running the per-line 3-way match of a supplier invoice.</summary>
    public const string MATCH_EXECUTE        = "MATCH_EXECUTE";
    /// <summary>Accepting a match variance with a reason.</summary>
    public const string MATCH_OVERRIDE       = "MATCH_OVERRIDE";
    /// <summary>Approving a matched or overridden supplier invoice for payment.</summary>
    public const string MATCH_APPROVE        = "MATCH_APPROVE";
    public const string PAYMENT_RUN_PROPOSE  = "PAYMENT_RUN_PROPOSE";
    /// <summary>Removing/restoring payment-run items, changing an item's method, sending a run to review.</summary>
    public const string PAYMENT_RUN_EDIT     = "PAYMENT_RUN_EDIT";
    public const string PAYMENT_RUN_APPROVE  = "PAYMENT_RUN_APPROVE";
    /// <summary>Executing a payment run (supplier payments are created and posted) and exporting its payment file.</summary>
    public const string PAYMENT_RUN_EXECUTE  = "PAYMENT_RUN_EXECUTE";
    /// <summary>Cancelling a payment run.</summary>
    public const string PAYMENT_RUN_ADMIN    = "PAYMENT_RUN_ADMIN";
    /// <summary>A48 configuration: dunning procedures, tolerance rules, early-payment terms, partner profiles, credit control mode.</summary>
    public const string FINANCE_AR_AP_ADMIN  = "FINANCE_AR_AP_ADMIN";

    /// <summary>Every A48 code (D-14).</summary>
    public static readonly IReadOnlyList<string> ArApCodes =
    [
        AR_VIEW, AR_STATEMENT_SEND, AR_CREDIT_MEMO, CREDIT_CHECK, CREDIT_MANAGE, CREDIT_OVERRIDE, DUNNING_EXECUTE, DUNNING_ADMIN,
        AP_VIEW, AP_EXECUTE, AP_DEBIT_MEMO, MATCH_EXECUTE, MATCH_OVERRIDE, MATCH_APPROVE,
        PAYMENT_RUN_PROPOSE, PAYMENT_RUN_EDIT, PAYMENT_RUN_APPROVE, PAYMENT_RUN_EXECUTE, PAYMENT_RUN_ADMIN,
        FINANCE_AR_AP_ADMIN,
    ];

    // ── A49 — HRM (docs/hrm/API-CONTRACT.md §0.2; module MODULE_HRM via the HRM_ prefix) ──────
    public const string HRM_SETTINGS_MANAGE        = "HRM_SETTINGS_MANAGE";
    public const string HRM_ACCOUNT_MAPPING_VIEW   = "HRM_ACCOUNT_MAPPING_VIEW";
    public const string HRM_ACCOUNT_MAPPING_EDIT   = "HRM_ACCOUNT_MAPPING_EDIT";
    public const string HRM_ORG_VIEW               = "HRM_ORG_VIEW";
    public const string HRM_ORG_MANAGE             = "HRM_ORG_MANAGE";
    public const string HRM_EMPLOYEE_VIEW          = "HRM_EMPLOYEE_VIEW";
    public const string HRM_EMPLOYEE_EDIT          = "HRM_EMPLOYEE_EDIT";
    /// <summary>S3 — unmasked CNIC / NTN; every read is logged.</summary>
    public const string HRM_EMPLOYEE_SENSITIVE_VIEW = "HRM_EMPLOYEE_SENSITIVE_VIEW";
    public const string HRM_EMPLOYMENT_MANAGE      = "HRM_EMPLOYMENT_MANAGE";
    /// <summary>S3 — unmasked bank account number / IBAN; every read is logged.</summary>
    public const string HRM_BANK_VIEW              = "HRM_BANK_VIEW";
    public const string HRM_BANK_EDIT              = "HRM_BANK_EDIT";
    public const string HRM_SCOPE_ALL              = "HRM_SCOPE_ALL";
    public const string HRM_SCOPE_BRANCH           = "HRM_SCOPE_BRANCH";
    public const string HRM_SCOPE_DEPARTMENT       = "HRM_SCOPE_DEPARTMENT";
    public const string HRM_SELF_SERVICE           = "HRM_SELF_SERVICE";
    public const string HRM_SHIFT_MANAGE           = "HRM_SHIFT_MANAGE";
    public const string HRM_ATTENDANCE_VIEW        = "HRM_ATTENDANCE_VIEW";
    public const string HRM_ATTENDANCE_MANAGE      = "HRM_ATTENDANCE_MANAGE";
    public const string HRM_OVERTIME_APPROVE       = "HRM_OVERTIME_APPROVE";
    public const string HRM_LEAVE_VIEW             = "HRM_LEAVE_VIEW";
    public const string HRM_LEAVE_APPROVE          = "HRM_LEAVE_APPROVE";
    public const string HRM_LEAVE_MANAGE           = "HRM_LEAVE_MANAGE";
    /// <summary>S2 — salary amounts: assignments, grade bands, offered salaries.</summary>
    public const string HRM_SALARY_VIEW            = "HRM_SALARY_VIEW";
    public const string HRM_SALARY_EDIT            = "HRM_SALARY_EDIT";
    public const string HRM_SALARY_APPROVE         = "HRM_SALARY_APPROVE";
    public const string HRM_PAYROLL_CONFIG         = "HRM_PAYROLL_CONFIG";
    /// <summary>G-21 — marking a tax table or statutory rate reviewed (needs a qualified reviewer).</summary>
    public const string HRM_STATUTORY_VERIFY       = "HRM_STATUTORY_VERIFY";
    public const string HRM_PAYROLL_VIEW           = "HRM_PAYROLL_VIEW";
    public const string HRM_PAYROLL_RUN            = "HRM_PAYROLL_RUN";
    public const string HRM_PAYROLL_APPROVE        = "HRM_PAYROLL_APPROVE";
    public const string HRM_PAYROLL_FINALIZE       = "HRM_PAYROLL_FINALIZE";
    public const string HRM_PAYROLL_PAY            = "HRM_PAYROLL_PAY";
    public const string HRM_PAYROLL_REVERSE        = "HRM_PAYROLL_REVERSE";
    public const string HRM_RECRUITMENT_VIEW       = "HRM_RECRUITMENT_VIEW";
    public const string HRM_RECRUITMENT_MANAGE     = "HRM_RECRUITMENT_MANAGE";
    public const string HRM_PERFORMANCE_VIEW       = "HRM_PERFORMANCE_VIEW";
    public const string HRM_PERFORMANCE_MANAGE     = "HRM_PERFORMANCE_MANAGE";
    public const string HRM_TRAINING_VIEW          = "HRM_TRAINING_VIEW";
    public const string HRM_TRAINING_MANAGE        = "HRM_TRAINING_MANAGE";
    public const string HRM_LOAN_VIEW              = "HRM_LOAN_VIEW";
    public const string HRM_LOAN_MANAGE            = "HRM_LOAN_MANAGE";
    public const string HRM_LOAN_APPROVE           = "HRM_LOAN_APPROVE";
    public const string HRM_SETTLEMENT_VIEW        = "HRM_SETTLEMENT_VIEW";
    public const string HRM_SETTLEMENT_MANAGE      = "HRM_SETTLEMENT_MANAGE";
    public const string HRM_INCREMENT_MANAGE       = "HRM_INCREMENT_MANAGE";
    public const string HRM_INCREMENT_APPROVE      = "HRM_INCREMENT_APPROVE";
    public const string HRM_LETTER_ISSUE           = "HRM_LETTER_ISSUE";
    public const string HRM_TAX_CERT_VIEW          = "HRM_TAX_CERT_VIEW";
    public const string HRM_EXPENSE_VIEW           = "HRM_EXPENSE_VIEW";
    public const string HRM_EXPENSE_APPROVE        = "HRM_EXPENSE_APPROVE";
    public const string HRM_EXPENSE_PAY            = "HRM_EXPENSE_PAY";
    public const string HRM_REMITTANCE_VIEW        = "HRM_REMITTANCE_VIEW";
    public const string HRM_REMITTANCE_MANAGE      = "HRM_REMITTANCE_MANAGE";
    public const string HRM_REPORTS_VIEW           = "HRM_REPORTS_VIEW";
    /// <summary>A50 D-98 — emailing a whole payroll run's payslips (one payslip keeps payroll-view or self-service).</summary>
    public const string HRM_PAYSLIP_EMAIL          = "HRM_PAYSLIP_EMAIL";

    /// <summary>Every A49 code.</summary>
    public static readonly IReadOnlyList<string> HrmCodes =
    [
        HRM_SETTINGS_MANAGE, HRM_ACCOUNT_MAPPING_VIEW, HRM_ACCOUNT_MAPPING_EDIT, HRM_ORG_VIEW, HRM_ORG_MANAGE,
        HRM_EMPLOYEE_VIEW, HRM_EMPLOYEE_EDIT, HRM_EMPLOYEE_SENSITIVE_VIEW, HRM_EMPLOYMENT_MANAGE, HRM_BANK_VIEW, HRM_BANK_EDIT,
        HRM_SCOPE_ALL, HRM_SCOPE_BRANCH, HRM_SCOPE_DEPARTMENT, HRM_SELF_SERVICE,
        HRM_SHIFT_MANAGE, HRM_ATTENDANCE_VIEW, HRM_ATTENDANCE_MANAGE, HRM_OVERTIME_APPROVE, HRM_LEAVE_VIEW, HRM_LEAVE_APPROVE, HRM_LEAVE_MANAGE,
        HRM_SALARY_VIEW, HRM_SALARY_EDIT, HRM_SALARY_APPROVE, HRM_PAYROLL_CONFIG, HRM_STATUTORY_VERIFY,
        HRM_PAYROLL_VIEW, HRM_PAYROLL_RUN, HRM_PAYROLL_APPROVE, HRM_PAYROLL_FINALIZE, HRM_PAYROLL_PAY, HRM_PAYROLL_REVERSE,
        HRM_RECRUITMENT_VIEW, HRM_RECRUITMENT_MANAGE, HRM_PERFORMANCE_VIEW, HRM_PERFORMANCE_MANAGE, HRM_TRAINING_VIEW, HRM_TRAINING_MANAGE,
        HRM_LOAN_VIEW, HRM_LOAN_MANAGE, HRM_LOAN_APPROVE, HRM_SETTLEMENT_VIEW, HRM_SETTLEMENT_MANAGE, HRM_INCREMENT_MANAGE, HRM_INCREMENT_APPROVE,
        HRM_LETTER_ISSUE, HRM_TAX_CERT_VIEW, HRM_EXPENSE_VIEW, HRM_EXPENSE_APPROVE, HRM_EXPENSE_PAY, HRM_REMITTANCE_VIEW, HRM_REMITTANCE_MANAGE,
        HRM_REPORTS_VIEW, HRM_PAYSLIP_EMAIL,
    ];

    /// <summary>
    /// A49 §3.3 — the codes that reveal personal money and identity data. The platform-wide System Admin role does NOT get them
    /// (super admin / platform support have no automatic HR data access); an Organization Admin, who owns the tenant, does.
    /// </summary>
    public static readonly IReadOnlyList<string> HrmSensitiveCodes =
    [
        HRM_EMPLOYEE_SENSITIVE_VIEW, HRM_BANK_VIEW, HRM_BANK_EDIT, HRM_SALARY_VIEW, HRM_SALARY_EDIT, HRM_SALARY_APPROVE,
        HRM_PAYROLL_VIEW, HRM_PAYROLL_RUN, HRM_PAYROLL_APPROVE, HRM_PAYROLL_FINALIZE, HRM_PAYROLL_PAY, HRM_PAYROLL_REVERSE,
        HRM_LOAN_VIEW, HRM_LOAN_MANAGE, HRM_LOAN_APPROVE, HRM_SETTLEMENT_VIEW, HRM_SETTLEMENT_MANAGE, HRM_INCREMENT_MANAGE, HRM_INCREMENT_APPROVE,
        HRM_TAX_CERT_VIEW, HRM_SCOPE_ALL, HRM_PAYSLIP_EMAIL,
    ];

    // ── A50 — Tenant onboarding (docs/onboarding/ADDENDUM-50-ANALYSIS.md D-8; module MODULE_ONBOARDING via ModuleCodeMap) ──
    /// <summary>The setup wizard, the default data dashboard and category resets.</summary>
    public const string SETUP_WIZARD_RUN      = "SETUP_WIZARD_RUN";
    /// <summary>Document (PDF) templates and branding.</summary>
    public const string DOC_TEMPLATE_MANAGE   = "DOC_TEMPLATE_MANAGE";
    /// <summary>Email templates and send-test.</summary>
    public const string EMAIL_TEMPLATE_MANAGE = "EMAIL_TEMPLATE_MANAGE";
    /// <summary>Loading and removing sample (demo) data.</summary>
    public const string SAMPLE_DATA_MANAGE    = "SAMPLE_DATA_MANAGE";
    /// <summary>The onboarding checklist.</summary>
    public const string ONBOARDING_VIEW       = "ONBOARDING_VIEW";

    /// <summary>Every A50 code (D-8) — granted to ORG_ADMIN and SYSTEM_ADMIN.</summary>
    public static readonly IReadOnlyList<string> OnboardingCodes =
    [
        SETUP_WIZARD_RUN, DOC_TEMPLATE_MANAGE, EMAIL_TEMPLATE_MANAGE, SAMPLE_DATA_MANAGE, ONBOARDING_VIEW,
    ];

    // ── All codes (used by System Admin seed) ─────────────────────────────────
    public static readonly IReadOnlyList<string> All =
    [
        SYSTEM_CONFIGURE, USER_MANAGE, AUDIT_LOG_VIEW, PLATFORM_SUPER_ADMIN, LOCATION_MANAGE,
        SUPPLIER_VIEW, SUPPLIER_CREATE, SUPPLIER_EDIT, SUPPLIER_MANAGE,
        RFQ_VIEW, RFQ_CREATE, RFQ_MANAGE,
        CONTRACT_VIEW, CONTRACT_MANAGE,
        PO_VIEW, PO_CREATE, PO_EDIT, PO_APPROVE, PO_CANCEL, PO_TEMPLATE_MANAGE,
        REQUISITION_CREATE, REQUISITION_VIEW_OWN, REQUISITION_VIEW_ALL, REQUISITION_APPROVE,
        BUDGET_VIEW, BUDGET_MANAGE, BUDGET_MONITOR,
        INVENTORY_VIEW, STOCK_MANAGE, STOCK_ADJUST, STOCK_BULK_ENTRY_POST, REORDER_MANAGE, LEAD_TIME_DEFAULTS_MANAGE,
        WAREHOUSE_TRANSFER, GOODS_RECEIVE, PUTAWAY, PICKING, DISPATCH, STOCK_LOCATION_UPDATE,
        GRN_QC_CONFIRM, GRN_APPROVE, GRN_FINANCE_APPROVE,
        MATERIAL_VIEW, MATERIAL_MANAGE,
        INVOICE_VIEW, INVOICE_PROCESS, PAYMENT_VIEW, PAYMENT_PROCESS, PAYMENT_APPROVE, RECONCILIATION,
        DELIVERY_TRACK, DELIVERY_VIEW, DELIVERY_CREATE, DELIVERY_EDIT, SHIPMENT_BOOK,
        CARRIER_MANAGE, CARRIER_CREDENTIAL_MANAGE, SHIPMENT_RATE_VIEW, RATE_CARD_MANAGE,
        SHIPPING_RULE_MANAGE, FREIGHT_INVOICE_VIEW, FREIGHT_INVOICE_RECONCILE, POD_CAPTURE,
        DELIVERY_APPROVE, FULFILLMENT_ROUTE_VIEW, FULFILLMENT_ROUTE_MANAGE, FULFILLMENT_ROUTE_ASSIGN,
        REPORT_VIEW, REPORT_EXPORT,
        WORKFLOW_ADMIN, WORKFLOW_VIEW,
        SALE_ORDER_CONFIG_READ, SALE_ORDER_CONFIG_WRITE,
        SALE_ORDER_VIEW, SALE_ORDER_CREATE, SALE_ORDER_EDIT, SALE_ORDER_CONFIRM, SALE_ORDER_CANCEL,
        SALE_ORDER_RESERVE, SALE_ORDER_RELEASE_RESERVATION,
        SALE_INQUIRY_VIEW, SALE_INQUIRY_CREATE, SALE_INQUIRY_EDIT,
        SALE_QUOTATION_VIEW, SALE_QUOTATION_CREATE, SALE_QUOTATION_EDIT, SALE_QUOTATION_SEND,
        SALE_REJECTION_REASON_MANAGE,
        SALES_INVOICE_VIEW, SALES_INVOICE_MANAGE, CUSTOMER_PAYMENT_VIEW, CUSTOMER_PAYMENT_RECORD, CUSTOMER_LEDGER_VIEW,
        PRODUCT_LEDGER_VIEW,
        ALLOCATION_VIEW, ALLOCATION_RUN, ALLOCATION_ADMIN,
        BOM_VIEW, BOM_CREATE, BOM_EDIT, BOM_SUBMIT, BOM_APPROVE, BOM_ACTIVATE, BOM_OBSOLETE, BOM_ADMIN,
        PROD_VIEW, PROD_CREATE, PROD_PLAN, PROD_START, PROD_REPORT, PROD_CANCEL, PROD_MANAGER,
        MI_CREATE, MI_CONFIRM, MI_REVERSE, SUPPLY_VIEW, SUPPLY_CREATE, SUPPLY_CANCEL,
        QI_CREATE, QI_APPROVE, FGR_CREATE, FGR_CONFIRM, PROD_LEDGER_VIEW,
        INTEGRATION_VIEW, INTEGRATION_MANAGE, INTEGRATION_SYNC,
        FINANCE_SETUP_MANAGE,
        CURRENCY_VIEW, CURRENCY_MANAGE, CURRENCY_RATE_VIEW, CURRENCY_RATE_MANAGE,
        .. HrmCodes,
        ORG_CURRENCY_SETTINGS_MANAGE, EXCHANGE_REVALUATION_RUN,
        SERVICE_ORDER_VIEW, SERVICE_ORDER_CREATE, SERVICE_ORDER_EDIT, SERVICE_ORDER_COMPLETE, SERVICE_ORDER_CANCEL,
        CUSTOMER_VIEW, CUSTOMER_CREATE, CUSTOMER_EDIT, CUSTOMER_DEACTIVATE,
        MODULES_VIEW, MODULES_MANAGE,
        POS_STORE_VIEW, POS_STORE_MANAGE, POS_TERMINAL_VIEW, POS_TERMINAL_MANAGE,
        POS_SHIFT_OPEN, POS_SHIFT_CLOSE, POS_SHIFT_RECONCILE, POS_SHIFT_VIEW,
        POS_ORDER_CREATE, POS_ORDER_VIEW, POS_ORDER_VOID, POS_ORDER_RETURN, POS_ORDER_DISCOUNT,
        POS_CASH_MOVEMENT, POS_PRODUCT_SETTINGS, POS_CUSTOMER_SETTINGS, POS_REPORTS_VIEW,
        POS_RETURN_CROSS_STORE, POS_RETURN_OVERRIDE, POS_RETURN_POLICY_MANAGE, POS_RETURN_REASON_MANAGE, POS_RETURN_REPORTS,
        POS_CREDIT_NOTE_ISSUE, POS_CREDIT_NOTE_REDEEM, POS_CREDIT_NOTE_CANCEL, POS_CREDIT_NOTE_VIEW, POS_CREDIT_NOTE_REPORTS,
        IMPORT_PROFILE_VIEW, IMPORT_PROFILE_MANAGE, IMPORT_UPLOAD, IMPORT_EXECUTE, IMPORT_MANAGE, IMPORT_OPENING_BALANCE,
        CRM_VIEW_LEADS, CRM_CREATE_LEAD, CRM_EDIT_LEAD, CRM_ASSIGN_LEAD, CRM_QUALIFY_LEAD, CRM_CONVERT_LEAD,
        CRM_DISQUALIFY_LEAD, CRM_REOPEN_LEAD, CRM_DELETE_LEAD,
        CRM_VIEW_OPPORTUNITIES, CRM_EDIT_OPPORTUNITY, CRM_CLOSE_OPPORTUNITY, CRM_REOPEN_OPPORTUNITY,
        CRM_VIEW_ACTIVITIES, CRM_CREATE_ACTIVITY, CRM_EDIT_ACTIVITY, CRM_DELETE_ACTIVITY, CRM_EXPORT_TIMELINE,
        CRM_VIEW_CAMPAIGNS, CRM_MANAGE_CAMPAIGNS, CRM_ADMIN,
        GL_VIEW, GL_ACCOUNT_MANAGE, GL_SETUP_MANAGE,
        GL_JOURNAL_CREATE, GL_JOURNAL_EDIT, GL_JOURNAL_DELETE, GL_JOURNAL_POST, GL_JOURNAL_REVERSE,
        GL_RECONCILE_VIEW, GL_RECONCILE_EXECUTE, GL_REPORTS_VIEW,
        GL_PERIOD_CLOSE_VIEW, GL_PERIOD_CLOSE_EXECUTE, GL_PERIOD_CLOSE_ADMIN,
        AR_VIEW, AR_STATEMENT_SEND, AR_CREDIT_MEMO, CREDIT_CHECK, CREDIT_MANAGE, CREDIT_OVERRIDE, DUNNING_EXECUTE, DUNNING_ADMIN,
        AP_VIEW, AP_EXECUTE, AP_DEBIT_MEMO, MATCH_EXECUTE, MATCH_OVERRIDE, MATCH_APPROVE,
        PAYMENT_RUN_PROPOSE, PAYMENT_RUN_EDIT, PAYMENT_RUN_APPROVE, PAYMENT_RUN_EXECUTE, PAYMENT_RUN_ADMIN,
        FINANCE_AR_AP_ADMIN,
        .. OnboardingCodes,
    ];
}
