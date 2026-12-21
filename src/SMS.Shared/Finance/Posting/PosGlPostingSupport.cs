using SMS.Shared.Common;

namespace SMS.Shared.Finance.Posting;

/// <summary>
/// A52 — shared by the modules that post POS cost of sales (Inventory) and cash variances (POS) to the general ledger
/// through <see cref="IFinancialPostingGateway"/>.
/// </summary>
public static class PosGlPostingSupport
{
    /// <summary>A pseudo account role: the tenant's "Cash Over and Short" account (name match, else rounding). Never stored as a default row.</summary>
    public const string CashOverShortRole = "DEFAULT_CASH_OVER_SHORT";
    public const string CostOfGoodsSoldRole = "DEFAULT_COGS";
    public const string InventoryRole = "DEFAULT_INVENTORY";
    public const string CashRole = "DEFAULT_CASH";

    /// <summary>The organization's sale base currency code (D-7 fallback PKR when it cannot be resolved).</summary>
    public static async Task<string> BaseCurrencyCodeAsync(
        IOrganizationCurrencyService? orgCurrency, ICurrencyCodeLookup? codes, Guid organizationId, CancellationToken ct = default)
    {
        if (orgCurrency is null || codes is null) return "PKR";
        try
        {
            var id = await orgCurrency.GetBaseCurrencyIdAsync(organizationId, TransactionDomain.Sale, ct);
            if (id is not { } currencyId || currencyId == Guid.Empty) return "PKR";
            var code = await codes.GetCodeAsync(currencyId, ct);
            return string.IsNullOrWhiteSpace(code) ? "PKR" : code.Trim().ToUpperInvariant();
        }
        catch (Exception) when (!ct.IsCancellationRequested)
        {
            return "PKR";
        }
    }

    /// <summary>One balanced two-line posting (Dr <paramref name="debitRole"/> / Cr <paramref name="creditRole"/>).</summary>
    public static IReadOnlyList<FinancialTransactionLine> TwoLines(string debitRole, string creditRole, decimal amount, string label) =>
    [
        new FinancialTransactionLine { LineNumber = 1, AccountRole = debitRole, Debit = amount, Label = label },
        new FinancialTransactionLine { LineNumber = 2, AccountRole = creditRole, Credit = amount, Label = label }
    ];
}
