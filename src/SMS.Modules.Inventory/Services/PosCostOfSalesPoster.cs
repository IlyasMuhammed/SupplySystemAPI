using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using SMS.Modules.Inventory.Data;
using SMS.Shared.Common;
using SMS.Shared.Finance.Posting;

namespace SMS.Modules.Inventory.Services;

/// <summary>
/// A52 — a POS stock posting's general-ledger side. After <see cref="PosStockPoster"/> has moved stock, the cost of what
/// moved (the ledger rows it wrote: quantity × the unit cost of the batch row it took from or returned to) goes through the
/// financial posting gateway as one PosCostOfSales document:
/// <list type="bullet">
/// <item>SALE: Dr DEFAULT_COGS / Cr DEFAULT_INVENTORY.</item>
/// <item>RETURN (also the return part of an exchange): the reverse, at the cost the return put back (the batches the sale took).</item>
/// <item>VOID: the sale's journal is voided (a reversing journal).</item>
/// </list>
/// Idempotent twice over: the gateway keys each document on (inventory, PosCostOfSales, source uuid) and ignores an identical
/// repeat, and the amount is read back from the ledger rows of this document, so a replay (retry job, offline sync) posts
/// nothing new. It never throws: with no GL (gateway absent, GL off, setup incomplete) the gateway answers NoTargetConfigured,
/// and a target failure (closed period, unmapped account) is kept and retried by the gateway.
/// </summary>
internal sealed class PosCostOfSalesPoster
{
    private readonly InventoryDbContext _db;
    private readonly IFinancialPostingGateway? _gateway;
    private readonly IOrganizationCurrencyService? _orgCurrency;
    private readonly ICurrencyCodeLookup? _codes;
    private readonly ILogger _log;

    public PosCostOfSalesPoster(InventoryDbContext db, IFinancialPostingGateway? gateway = null, IOrganizationCurrencyService? orgCurrency = null,
        ICurrencyCodeLookup? codes = null, ILogger<PosCostOfSalesPoster>? log = null)
    {
        _db = db;
        _gateway = gateway;
        _orgCurrency = orgCurrency;
        _codes = codes;
        _log = log ?? (ILogger)NullLogger.Instance;
    }

    /// <summary>The gateway key of a return's cost document (a return and a sale of one exchange share the order's uuid).</summary>
    internal static Guid ReturnDocumentUuid(Guid orderUuid) => Derived(orderUuid, "POS_COGS_RETURN");

    private static Guid Derived(Guid source, string label) =>
        new(MD5.HashData(source.ToByteArray().Concat(System.Text.Encoding.UTF8.GetBytes(label)).ToArray()));

    public async Task PostAsync(PosStockPosting posting, CancellationToken ct = default)
    {
        if (_gateway is null or NullFinancialPostingGateway) return;
        try
        {
            if (posting.TransactionType == PosStockTransactionType.Void)
            {
                await _gateway.VoidAsync(new VoidRequest
                {
                    SourceDocumentId = posting.SourceUuid, SourceModule = PostingSourceModules.Inventory, DocumentType = FinDocType.PosCostOfSales,
                    SourceDocumentNumber = posting.SourceNumber, Reason = "POS sale voided.", VoidedBy = posting.UserId, VoidDate = DateTime.UtcNow
                }, ct);
                return;
            }

            var cost = await CostAsync(posting, ct);
            if (cost == 0m) return;

            var sale = posting.TransactionType == PosStockTransactionType.Sale;
            var label = sale ? $"POS cost of sales {posting.SourceNumber}" : $"POS return cost {posting.SourceNumber}";
            var tx = new FinancialTransaction
            {
                DocumentType = FinDocType.PosCostOfSales,
                SourceDocumentId = sale ? posting.SourceUuid : ReturnDocumentUuid(posting.SourceUuid),
                SourceDocumentNumber = posting.SourceNumber,
                SourceModule = PostingSourceModules.Inventory,
                TransactionDate = posting.SoldAt ?? DateTime.UtcNow,
                CurrencyCode = await PosGlPostingSupport.BaseCurrencyCodeAsync(_orgCurrency, _codes, posting.OrganizationId, ct),
                Description = label,
                Lines = sale
                    ? PosGlPostingSupport.TwoLines(PosGlPostingSupport.CostOfGoodsSoldRole, PosGlPostingSupport.InventoryRole, cost, label)
                    : PosGlPostingSupport.TwoLines(PosGlPostingSupport.InventoryRole, PosGlPostingSupport.CostOfGoodsSoldRole, cost, label)
            };
            await _gateway.PostAsync(tx, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _log.LogWarning(ex, "POS {Type} {Order}: the cost of sales could not be handed to the posting gateway.", posting.TransactionType, posting.SourceNumber);
        }
    }

    /// <summary>Σ quantity × unit cost of the ledger rows this document wrote, to 2 dp.</summary>
    internal async Task<decimal> CostAsync(PosStockPosting posting, CancellationToken ct)
    {
        var rows = await _db.InventoryLedgerEntries.IgnoreQueryFilters().AsNoTracking()
            .Where(e => e.OrganizationId == posting.OrganizationId && e.ReferenceId == posting.SourceUuid && e.TransactionType == posting.TransactionType)
            .Select(e => new { e.QuantityIn, e.QuantityOut, e.UnitCost }).ToListAsync(ct);
        return Math.Round(rows.Sum(r => ((r.QuantityOut ?? 0m) + (r.QuantityIn ?? 0m)) * r.UnitCost), 2, MidpointRounding.AwayFromZero);
    }
}
