namespace SMS.Modules.Accounting.Domain;

// A42 vocabularies (docs/general-ledger/API-CONTRACT.md "Codes"). Stored as strings; every list is also a CHECK constraint
// (Data/Maps/AccountingMaps.cs). Comparisons are ordinal: the API accepts and returns these exact spellings.

/// <summary>Level 1 of the chart: the five root types, with their fixed level-1 codes (D-8).</summary>
public static class RootTypes
{
    public const string Asset = "Asset", Liability = "Liability", Equity = "Equity", Revenue = "Revenue", Expense = "Expense";

    public static readonly IReadOnlyList<string> All = [Asset, Liability, Equity, Revenue, Expense];

    /// <summary>D-8 — level-1 code of each root type; every descendant's code starts with this digit.</summary>
    public static readonly IReadOnlyDictionary<string, string> RootCode = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        [Asset] = "1", [Liability] = "2", [Equity] = "3", [Revenue] = "4", [Expense] = "5",
    };

    /// <summary>Debit-normal roots (balance = debit − credit); the others are credit-normal.</summary>
    public static bool IsDebitNormal(string rootType) => rootType is Asset or Expense;

    public static bool IsValid(string? value) => value is not null && All.Contains(value);
}

/// <summary>FSD Appendix A — the level-4 sub-classification and the root types each is valid for (D-23).</summary>
public static class AccountTypes
{
    public const string Cash = "Cash", Bank = "Bank", Receivable = "Receivable", OtherCurrentAsset = "OtherCurrentAsset",
        FixedAsset = "FixedAsset", AccumulatedDepreciation = "AccumulatedDepreciation", Payable = "Payable",
        OtherCurrentLiability = "OtherCurrentLiability", LongTermLiability = "LongTermLiability", Equity = "Equity",
        Revenue = "Revenue", OtherIncome = "OtherIncome", CostOfGoodsSold = "CostOfGoodsSold", Expense = "Expense",
        OtherExpense = "OtherExpense", Tax = "Tax", Depreciation = "Depreciation";

    public static readonly IReadOnlyDictionary<string, string[]> ValidRootTypes = new Dictionary<string, string[]>(StringComparer.Ordinal)
    {
        [Cash]                    = [RootTypes.Asset],
        [Bank]                    = [RootTypes.Asset],
        [Receivable]              = [RootTypes.Asset],
        [OtherCurrentAsset]       = [RootTypes.Asset],
        [FixedAsset]              = [RootTypes.Asset],
        [AccumulatedDepreciation] = [RootTypes.Asset],
        [Payable]                 = [RootTypes.Liability],
        [OtherCurrentLiability]   = [RootTypes.Liability],
        [LongTermLiability]       = [RootTypes.Liability],
        [Equity]                  = [RootTypes.Equity],
        [Revenue]                 = [RootTypes.Revenue],
        [OtherIncome]             = [RootTypes.Revenue],
        [CostOfGoodsSold]         = [RootTypes.Expense],
        [Expense]                 = [RootTypes.Expense],
        [OtherExpense]            = [RootTypes.Expense],
        [Tax]                     = [RootTypes.Asset, RootTypes.Liability],
        [Depreciation]            = [RootTypes.Expense],
    };

    public static readonly IReadOnlyList<string> All = ValidRootTypes.Keys.ToList();

    public static bool IsValid(string? value) => value is not null && ValidRootTypes.ContainsKey(value);

    /// <summary>D-23 — the type exists and is allowed under that root type.</summary>
    public static bool IsValidFor(string accountType, string rootType) =>
        ValidRootTypes.TryGetValue(accountType, out var roots) && roots.Contains(rootType);
}

/// <summary>D-16 — the setup state machine, in order. The stored status is the furthest consecutive satisfied step.</summary>
public static class SetupStatuses
{
    public const string NotStarted = "NotStarted", AccountsCreated = "AccountsCreated", FiscalYearSet = "FiscalYearSet",
        DefaultsSet = "DefaultsSet", BalancesEntered = "BalancesEntered", Complete = "Complete";

    public static readonly IReadOnlyList<string> All = [NotStarted, AccountsCreated, FiscalYearSet, DefaultsSet, BalancesEntered, Complete];

    /// <summary>Position in the state machine (NotStarted = 0 … Complete = 5); -1 for an unknown value.</summary>
    public static int Rank(string? status) => status is null ? -1 : All.ToList().IndexOf(status);

    /// <summary>BR-TPL-004 / D-16 — the chart may be replaced (apply/upload) only in these states.</summary>
    public static bool AllowsChartReplacement(string status) => status is NotStarted or AccountsCreated;
}

/// <summary>
/// D-18 — Open accepts postings; Locked is a reversible soft close; Closed is final. A47 D-11 — AdjustmentOnly accepts only
/// opening/closing (adjustment) entries.
/// </summary>
public static class PeriodStatuses
{
    public const string Open = "Open", AdjustmentOnly = "AdjustmentOnly", Locked = "Locked", Closed = "Closed";
    public static readonly IReadOnlyList<string> All = [Open, AdjustmentOnly, Locked, Closed];
}

/// <summary>§10.2 — an opening balance entry is Draft until posted.</summary>
public static class OpeningEntryStatuses
{
    public const string Draft = "Draft", Posted = "Posted";
    public static readonly IReadOnlyList<string> All = [Draft, Posted];
}

/// <summary>D-10 — journal entry types. A42 only ever writes OPENING_BALANCE; A44 adds one per FinDocType (upper snake).</summary>
public static class JournalEntryTypes
{
    public const string OpeningBalance = "OPENING_BALANCE";
    /// <summary>A47 — a journal entered by hand (api/finance/journal-entries).</summary>
    public const string ManualJournal = "MANUAL_JOURNAL";
    /// <summary>A47 C10 — the year-end closing entry (P&amp;L → retained earnings).</summary>
    public const string YearEndClose = "YEAR_END_CLOSE";

    /// <summary>A44 §3 — FinDocType name → upper snake: SalesInvoice → SALES_INVOICE, POSSale → POS_SALE.</summary>
    public static string For(string documentType) =>
        System.Text.RegularExpressions.Regex.Replace(documentType, "(?<=[a-z0-9])(?=[A-Z])|(?<=[A-Z])(?=[A-Z][a-z])", "_").ToUpperInvariant();
}

/// <summary>
/// D-10 / D-29 — journal entry status. A47 D-4 — Reversed: a posted entry that a reversal cancelled (its lines still count:
/// every balance, trial balance and ledger reads Posted <b>and</b> Reversed entries — see <see cref="IsPostedFamily"/>).
/// </summary>
public static class JournalStatuses
{
    public const string Draft = "Draft", Posted = "Posted", Reversed = "Reversed";
    public static readonly IReadOnlyList<string> All = [Draft, Posted, Reversed];

    /// <summary>A47 D-CORE-4 — the entry moved the balances (Posted, or Posted and later reversed).</summary>
    public static bool IsPostedFamily(string status) => status is Posted or Reversed;
}

/// <summary>A47 C1 — the kind of a journal type (spec §4.2 type 0–6, stored as strings like every A42 list).</summary>
public static class JournalTypeKinds
{
    public const string Sale = "Sale", Purchase = "Purchase", Cash = "Cash", Bank = "Bank", Miscellaneous = "Miscellaneous",
        Opening = "Opening", Closing = "Closing";
    public static readonly IReadOnlyList<string> All = [Sale, Purchase, Cash, Bank, Miscellaneous, Opening, Closing];
}

/// <summary>One of the 7 system journal types of §4.3.</summary>
public sealed record SystemJournalTypeDefinition(string Code, string Name, string Kind, string SequencePrefix, bool RequiresPartner, bool AutoPost, int SortOrder);

/// <summary>A47 §4.3 / D-6 — the system journal types seeded per organization, and their codes.</summary>
public static class SystemJournalTypes
{
    public const string Sale = "SALE", Purchase = "PURCH", Cash = "CASH", Bank = "BANK", Misc = "MISC", Opening = "OPEN", Closing = "CLOSE";

    public static readonly IReadOnlyList<SystemJournalTypeDefinition> Definitions =
    [
        new(Sale,     "Sales Journal",         JournalTypeKinds.Sale,          "SALE",  true,  false, 10),
        new(Purchase, "Purchase Journal",      JournalTypeKinds.Purchase,      "PURCH", true,  false, 20),
        new(Cash,     "Cash Journal",          JournalTypeKinds.Cash,          "CASH",  false, false, 30),
        new(Bank,     "Bank Journal",          JournalTypeKinds.Bank,          "BANK",  false, false, 40),
        new(Misc,     "Miscellaneous Journal", JournalTypeKinds.Miscellaneous, "JV",    false, false, 50),
        new(Opening,  "Opening Journal",       JournalTypeKinds.Opening,       "OPEN",  false, true,  60),
        new(Closing,  "Closing Journal",       JournalTypeKinds.Closing,       "CLOSE", false, true,  70),
    ];

    public static readonly IReadOnlyList<string> Codes = Definitions.Select(d => d.Code).ToList();

    /// <summary>
    /// D-12 — the system journal type of a journal by its EntryType (FinDocType upper snake, A44): sales documents → SALE,
    /// purchase documents → PURCH, money movements → CASH when a line is on DEFAULT_CASH else BANK, opening → OPEN, the
    /// year-end close → CLOSE, everything else (inventory, production, manual) → MISC. The migration backfill uses the same map.
    /// </summary>
    public static string ForEntryType(string? entryType, bool usesDefaultCash) => entryType switch
    {
        "SALES_INVOICE" or "CREDIT_NOTE" or "SALES_RETURN" or "POS_SALE" or "POS_RETURN" or "SALES_RECEIPT" or "REFUND_RECEIPT" => Sale,
        "PURCHASE_BILL" or "VENDOR_CREDIT" or "PURCHASE_RETURN" or "EXPENSE" => Purchase,
        "PAYMENT" or "BILL_PAYMENT" or "DEPOSIT_SLIP" or "BANK_FEE"
            or "PAYROLL_PAYMENT" or "LOAN_DISBURSEMENT" or "EXPENSE_PAYMENT" or "STATUTORY_REMITTANCE" => usesDefaultCash ? Cash : Bank, // A49 G-2
        JournalEntryTypes.OpeningBalance => Opening,
        JournalEntryTypes.YearEndClose => Closing,
        _ => Misc,
    };

    /// <summary>EntryTypes resolved by D-12 to CASH/BANK (the migration backfill needs the list).</summary>
    public static readonly IReadOnlyList<string> MoneyEntryTypes = ["PAYMENT", "BILL_PAYMENT", "DEPOSIT_SLIP", "BANK_FEE", "PAYROLL_PAYMENT", "LOAN_DISBURSEMENT", "EXPENSE_PAYMENT", "STATUTORY_REMITTANCE"];
    public static readonly IReadOnlyList<string> SaleEntryTypes = ["SALES_INVOICE", "CREDIT_NOTE", "SALES_RETURN", "POS_SALE", "POS_RETURN", "SALES_RECEIPT", "REFUND_RECEIPT"];
    public static readonly IReadOnlyList<string> PurchaseEntryTypes = ["PURCHASE_BILL", "VENDOR_CREDIT", "PURCHASE_RETURN", "EXPENSE"];
}

/// <summary>A47 D-5 — idempotency key prefixes that are unique per organization (filtered unique indexes); A44 keys are not.</summary>
public static class JournalKeys
{
    public const string ManualPrefix = "manual:", ReversalPrefix = "reversal:", YearClosePrefix = "yearclose:";
    public static readonly IReadOnlyList<string> UniquePrefixes = [ManualPrefix, ReversalPrefix, YearClosePrefix];

    public static bool IsUnique(string? key) => key is not null && UniquePrefixes.Any(p => key.StartsWith(p, StringComparison.Ordinal));
    public static string Manual(Guid id) => ManualPrefix + id.ToString("D");
    public static string Reversal(Guid originalUuid) => ReversalPrefix + originalUuid.ToString("D");
    public static string YearClose(Guid fiscalYearUuid) => YearClosePrefix + fiscalYearUuid.ToString("D");
}

/// <summary>A47 C4 / A-12 — the partner a journal line is about.</summary>
public static class JournalPartnerTypes
{
    public const string Customer = "Customer", Vendor = "Vendor";
    public static readonly IReadOnlyList<string> All = [Customer, Vendor];
}

/// <summary>A47 C8 — a reconciliation group nets to zero (Full) or leaves a residual (Partial).</summary>
public static class ReconcileTypes
{
    public const string Full = "Full", Partial = "Partial";
    public static readonly IReadOnlyList<string> All = [Full, Partial];
}

/// <summary>A47 — journal engine limits.</summary>
public static class JournalLimits
{
    /// <summary>A person's entry (manual journal, import, the UI).</summary>
    public const int MaxLines = 500;
    /// <summary>
    /// QA49C-2: an entry a source module writes through the posting gateway (or its reversal): generated, balanced and one per
    /// source document, so it is never split here. A payroll is one line per role × cost center and passes 500 at about 170 cost
    /// centers. A sanity ceiling only; QuickBooks' own cap is handled by its builder's split (G-16).
    /// </summary>
    public const int MaxSourceLines = 20_000;

    public static int MaxLinesFor(bool isManual, string? sourceModule) =>
        !isManual && !string.IsNullOrWhiteSpace(sourceModule) ? MaxSourceLines : MaxLines;
    public const int MaxCodeLength = 10, MaxPrefixLength = 10, MaxTypeNameLength = 100;
    /// <summary>BR-JE-001 — |Σ debit − Σ credit| must stay below this (CK_JournalEntries_Balanced).</summary>
    public const decimal BalanceTolerance = 0.01m;
}

/// <summary>§12.3 — external financial systems an account can be mapped to (D-21).</summary>
public static class ExternalSystemTypes
{
    public const string QuickBooksOnline = "QUICKBOOKS_ONLINE", QuickBooksDesktop = "QUICKBOOKS_DESKTOP", Xero = "XERO",
        ErpNext = "ERPNEXT", Tally = "TALLY", Sage = "SAGE", SapB1 = "SAP_B1", DynamicsBc = "DYNAMICS_BC",
        ZohoBooks = "ZOHO_BOOKS", Wave = "WAVE", Odoo = "ODOO", Custom = "CUSTOM";

    public static readonly IReadOnlyDictionary<string, string> DisplayNames = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        [QuickBooksOnline]  = "QuickBooks Online",
        [QuickBooksDesktop] = "QuickBooks Desktop",
        [Xero]              = "Xero",
        [ErpNext]           = "ERPNext",
        [Tally]             = "Tally Prime",
        [Sage]              = "Sage",
        [SapB1]             = "SAP Business One",
        [DynamicsBc]        = "Microsoft Dynamics 365 Business Central",
        [ZohoBooks]         = "Zoho Books",
        [Wave]              = "Wave Accounting",
        [Odoo]              = "Odoo Accounting",
        [Custom]            = "Custom",
    };

    public static readonly IReadOnlyList<string> All = DisplayNames.Keys.ToList();
}

public static class SyncDirections
{
    public const string None = "None", Inbound = "Inbound", Outbound = "Outbound", Bidirectional = "Bidirectional";
    public static readonly IReadOnlyList<string> All = [None, Inbound, Outbound, Bidirectional];
}

public static class SyncStatuses
{
    public const string Success = "Success", Error = "Error", Pending = "Pending";
    public static readonly IReadOnlyList<string> All = [Success, Error, Pending];
}

/// <summary>§8.2 — the groups the accounting defaults are shown in.</summary>
public static class DefaultCategories
{
    public const string Receivables = "Receivables", Payables = "Payables", Banking = "Banking", Tax = "Tax", Revenue = "Revenue",
        CostOfSales = "CostOfSales", Inventory = "Inventory", Equity = "Equity", Payroll = "Payroll";

    /// <summary>Display order of the categories.</summary>
    public static readonly IReadOnlyList<string> All = [Receivables, Payables, Banking, Revenue, CostOfSales, Inventory, Tax, Equity];

    /// <summary>A49 G-4 — plus the HR roles' category (only organizations with HRM on have rows in it).</summary>
    public static readonly IReadOnlyList<string> AllWithHr = [.. All, Payroll];
}

/// <summary>One of the 16 accounting defaults of §8.3 (seeded per organization, D-15).</summary>
public sealed record DefaultDefinition(string Key, string Label, string Category, bool IsRequired, string ExpectedAccountType, string HelpText, int SortOrder);

/// <summary>§8.3 — the 16 accounting default keys.</summary>
public static class DefaultKeys
{
    public const string Receivable = "DEFAULT_RECEIVABLE", Payable = "DEFAULT_PAYABLE", Cash = "DEFAULT_CASH", Bank = "DEFAULT_BANK",
        Revenue = "DEFAULT_REVENUE", Cogs = "DEFAULT_COGS", TaxReceivable = "DEFAULT_TAX_RECEIVABLE", TaxPayable = "DEFAULT_TAX_PAYABLE",
        Inventory = "DEFAULT_INVENTORY", Purchase = "DEFAULT_PURCHASE", DiscountGiven = "DEFAULT_DISCOUNT_GIVEN",
        DiscountReceived = "DEFAULT_DISCOUNT_RECEIVED", RetainedEarnings = "DEFAULT_RETAINED_EARNINGS",
        OpeningBalance = "DEFAULT_OPENING_BALANCE", ExchangeGainLoss = "DEFAULT_EXCHANGE_GAIN_LOSS", Rounding = "DEFAULT_ROUNDING";

    public static readonly IReadOnlyList<DefaultDefinition> Definitions =
    [
        new(Receivable,       "Accounts Receivable",         DefaultCategories.Receivables, true,  AccountTypes.Receivable,
            "Customer balances for unpaid invoices. Sales invoices are debited here until the customer pays.", 10),
        new(Payable,          "Accounts Payable",            DefaultCategories.Payables,    true,  AccountTypes.Payable,
            "Supplier balances for unpaid bills. Supplier invoices are credited here until they are paid.", 20),
        new(Cash,             "Cash Account",                DefaultCategories.Banking,     true,  AccountTypes.Cash,
            "Primary cash account: cash sales and cash payments are recorded here.", 30),
        new(Bank,             "Bank Account",                DefaultCategories.Banking,     true,  AccountTypes.Bank,
            "Primary bank account: bank receipts and payments are recorded here.", 40),
        new(Revenue,          "Sales Revenue",               DefaultCategories.Revenue,     true,  AccountTypes.Revenue,
            "Default revenue account for sales.", 50),
        new(DiscountGiven,    "Discount Given",              DefaultCategories.Revenue,     false, AccountTypes.Revenue,
            "Discounts given to customers.", 60),
        new(ExchangeGainLoss, "Exchange Gain/Loss",          DefaultCategories.Revenue,     false, AccountTypes.OtherIncome,
            "Realized foreign exchange differences.", 70),
        new(Rounding,         "Rounding Adjustment",         DefaultCategories.Revenue,     false, AccountTypes.OtherExpense,
            "Rounding differences in payments.", 80),
        new(Cogs,             "Cost of Goods Sold",          DefaultCategories.CostOfSales, true,  AccountTypes.CostOfGoodsSold,
            "Default cost of goods sold account: the cost of stock that was sold.", 90),
        new(Purchase,         "Purchase Account",            DefaultCategories.CostOfSales, false, AccountTypes.Expense,
            "Default account for purchase transactions.", 100),
        new(DiscountReceived, "Discount Received",           DefaultCategories.CostOfSales, false, AccountTypes.OtherIncome,
            "Discounts received from suppliers.", 110),
        new(Inventory,        "Inventory",                   DefaultCategories.Inventory,   false, AccountTypes.OtherCurrentAsset,
            "Default inventory holding account: the value of stock on hand.", 120),
        new(TaxReceivable,    "Tax Receivable (Input VAT)",  DefaultCategories.Tax,         false, AccountTypes.Tax,
            "Input tax / VAT paid on purchases.", 130),
        new(TaxPayable,       "Tax Payable (Output VAT)",    DefaultCategories.Tax,         false, AccountTypes.Tax,
            "Output tax / VAT collected on sales.", 140),
        new(RetainedEarnings, "Retained Earnings",           DefaultCategories.Equity,      true,  AccountTypes.Equity,
            "Year-end profit/loss closing account.", 150),
        new(OpeningBalance,   "Opening Balance Equity",      DefaultCategories.Equity,      true,  AccountTypes.Equity,
            "Assigned automatically to account 3900 Opening Balance Equity, which absorbs any difference in the opening balances. It cannot be changed.", 160),
    ];

    // A49 G-4 (docs/hrm/ADDENDUM-49-ANALYSIS.md D-7) — the HR account roles. Separate from the 16 of §8.3: a row exists only for an
    // organization with MODULE_HRM on (AccountingInitializer), they are never required for "setup Complete" (that would stop every
    // posting of a live organization the day it enabled HRM) and payroll Finalize checks them itself (G-3).
    public const string SalaryExpense = "DEFAULT_SALARY_EXPENSE", OvertimeExpense = "DEFAULT_OVERTIME_EXPENSE", BonusExpense = "DEFAULT_BONUS_EXPENSE",
        EmployerContribExpense = "DEFAULT_EMPLOYER_CONTRIB_EXPENSE", SalaryPayable = "DEFAULT_SALARY_PAYABLE", EmployeeTaxPayable = "DEFAULT_EMPLOYEE_TAX_PAYABLE",
        EobiPayable = "DEFAULT_EOBI_PAYABLE", PfPayable = "DEFAULT_PF_PAYABLE", SocialSecurityPayable = "DEFAULT_SOCIAL_SECURITY_PAYABLE",
        OtherDeductionPayable = "DEFAULT_OTHER_DEDUCTION_PAYABLE", EmployeeLoanReceivable = "DEFAULT_EMPLOYEE_LOAN_RECEIVABLE",
        EmployeeAdvance = "DEFAULT_EMPLOYEE_ADVANCE", ExpenseClaimPayable = "DEFAULT_EXPENSE_CLAIM_PAYABLE", GratuityExpense = "DEFAULT_GRATUITY_EXPENSE",
        GratuityProvision = "DEFAULT_GRATUITY_PROVISION", LeaveEncashmentExpense = "DEFAULT_LEAVE_ENCASHMENT_EXPENSE";

    public static readonly IReadOnlyList<DefaultDefinition> HrDefinitions =
    [
        new(SalaryExpense,          "Salary Expense",                DefaultCategories.Payroll, false, AccountTypes.Expense,           "Gross salaries and allowances.", 200),
        new(OvertimeExpense,        "Overtime Expense",              DefaultCategories.Payroll, false, AccountTypes.Expense,           "Overtime paid through payroll.", 210),
        new(BonusExpense,           "Bonus Expense",                 DefaultCategories.Payroll, false, AccountTypes.Expense,           "Bonuses paid through payroll.", 220),
        new(EmployerContribExpense, "Employer Contribution Expense", DefaultCategories.Payroll, false, AccountTypes.Expense,           "Employer EOBI, provident fund and social security.", 230),
        new(GratuityExpense,        "Gratuity Expense",              DefaultCategories.Payroll, false, AccountTypes.Expense,           "Gratuity charged on final settlement or accrual.", 240),
        new(LeaveEncashmentExpense, "Leave Encashment Expense",      DefaultCategories.Payroll, false, AccountTypes.Expense,           "Unused leave paid out.", 250),
        new(SalaryPayable,          "Salaries Payable",              DefaultCategories.Payroll, false, AccountTypes.OtherCurrentLiability, "Net pay until the salaries are paid.", 260),
        new(EmployeeTaxPayable,     "Employee Tax Payable",          DefaultCategories.Payroll, false, AccountTypes.OtherCurrentLiability, "Income tax withheld until remitted.", 270),
        new(EobiPayable,            "EOBI Payable",                  DefaultCategories.Payroll, false, AccountTypes.OtherCurrentLiability, "EOBI, both shares, until remitted.", 280),
        new(PfPayable,              "Provident Fund Payable",        DefaultCategories.Payroll, false, AccountTypes.OtherCurrentLiability, "Provident fund, both shares, until remitted.", 290),
        new(SocialSecurityPayable,  "Social Security Payable",       DefaultCategories.Payroll, false, AccountTypes.OtherCurrentLiability, "Provincial social security, both shares, until remitted.", 300),
        new(OtherDeductionPayable,  "Other Deductions Payable",      DefaultCategories.Payroll, false, AccountTypes.OtherCurrentLiability, "Other amounts deducted from pay.", 310),
        new(ExpenseClaimPayable,    "Expense Claims Payable",        DefaultCategories.Payroll, false, AccountTypes.OtherCurrentLiability, "Approved expense claims until reimbursed.", 320),
        new(GratuityProvision,      "Gratuity Provision",            DefaultCategories.Payroll, false, AccountTypes.OtherCurrentLiability, "Gratuity accrued but not yet paid.", 330),
        new(EmployeeLoanReceivable, "Employee Loans Receivable",     DefaultCategories.Payroll, false, AccountTypes.OtherCurrentAsset, "Loans to employees, reduced by payroll recovery.", 340),
        new(EmployeeAdvance,        "Employee Advances",             DefaultCategories.Payroll, false, AccountTypes.OtherCurrentAsset, "Salary advances, reduced by payroll recovery.", 350),
    ];

    /// <summary>Every default key a posting line may name: the 16 of §8.3 and the HR roles (the gateway validates against this).</summary>
    public static readonly IReadOnlyDictionary<string, DefaultDefinition> ByKey =
        Definitions.Concat(HrDefinitions).ToDictionary(d => d.Key, StringComparer.Ordinal);

    /// <summary>
    /// A52 — a derived role (no stored row, so no CHECK-constraint change): the POS shift's cash over/short goes to the
    /// leaf account named "Cash Over and Short" when the chart has one, else to DEFAULT_ROUNDING (InternalGlPostingTarget).
    /// </summary>
    public const string CashOverShort = "DEFAULT_CASH_OVER_SHORT";

    /// <summary>The 16 of §8.3 (every organization has them).</summary>
    public static readonly IReadOnlyList<string> All = Definitions.Select(d => d.Key).ToList();

    public static readonly IReadOnlyList<string> AllHr = HrDefinitions.Select(d => d.Key).ToList();

    /// <summary>What the CHECK constraint allows: <see cref="All"/> + <see cref="AllHr"/>.</summary>
    public static readonly IReadOnlyList<string> AllWithHr = [.. All, .. AllHr];

    /// <summary>D-24 — DEFAULT_OPENING_BALANCE is auto-assigned to 3900 and cannot be changed by a user.</summary>
    public static bool IsLocked(string key) => key == OpeningBalance;
}

/// <summary>D-9 — the system accounts every chart has.</summary>
public static class SystemAccounts
{
    public const string OpeningBalanceEquityCode = "3900";
    public const string OpeningBalanceEquityName = "Opening Balance Equity";
    /// <summary>Created when 3900 is missing (L2 / L3 parents, both Equity).</summary>
    public const string OpeningBalancesGroupCode = "39", OpeningBalancesGroupName = "Opening Balances";
    public const string OpeningBalanceEquityGroupCode = "390", OpeningBalanceEquityGroupName = "Opening Balance Equity";

    public static readonly IReadOnlyDictionary<string, string> RootNames = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        [RootTypes.Asset] = "Assets", [RootTypes.Liability] = "Liabilities", [RootTypes.Equity] = "Equity",
        [RootTypes.Revenue] = "Revenue", [RootTypes.Expense] = "Expenses",
    };
}

/// <summary>D-25 — size limits.</summary>
public static class GlLimits
{
    public const int MaxAccounts = 2000;
    public const long MaxUploadBytes = 5 * 1024 * 1024;
    public const int MaxCodeLength = 20;
}
