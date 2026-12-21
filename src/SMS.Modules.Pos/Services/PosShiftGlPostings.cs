using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using SMS.Modules.Pos.Domain;
using SMS.Shared.Common;
using SMS.Shared.Finance.Posting;

namespace SMS.Modules.Pos.Services;

/// <summary>
/// A52 — a closed shift's cash variance in the general ledger. Counted cash short of expected: Dr Cash Over and Short /
/// Cr DEFAULT_CASH (the missing cash leaves the books); over: Dr DEFAULT_CASH / Cr Cash Over and Short. One document per
/// shift (key: pos / PosCashVariance / shift uuid), so a re-close or a replay posts nothing twice; a zero variance posts
/// nothing. Cash movements (float top-up, safe drop, change run) only move cash between the drawer and the safe — both are
/// cash in hand — so they have no ledger effect; a petty-cash payout has no expense account to name here and is left to a
/// journal. Never throws; with no GL the gateway answers NoTargetConfigured.
/// </summary>
internal interface IPosShiftGlPostings
{
    Task PostCloseVarianceAsync(PosShift shift, int userId, CancellationToken ct = default);
}

internal sealed class PosShiftGlPostings : IPosShiftGlPostings
{
    private readonly IFinancialPostingGateway? _gateway;
    private readonly IOrganizationCurrencyService? _orgCurrency;
    private readonly ICurrencyCodeLookup? _codes;
    private readonly ILogger _log;

    public PosShiftGlPostings(IFinancialPostingGateway? gateway = null, IOrganizationCurrencyService? orgCurrency = null,
        ICurrencyCodeLookup? codes = null, ILogger<PosShiftGlPostings>? log = null)
    {
        _gateway = gateway;
        _orgCurrency = orgCurrency;
        _codes = codes;
        _log = log ?? (ILogger)NullLogger.Instance;
    }

    public async Task PostCloseVarianceAsync(PosShift shift, int userId, CancellationToken ct = default)
    {
        if (_gateway is null or NullFinancialPostingGateway) return;
        var variance = Math.Round(shift.CashVariance ?? 0m, 2, MidpointRounding.AwayFromZero);
        if (variance == 0m) return;
        try
        {
            var amount = Math.Abs(variance);
            var label = $"Cash {(variance < 0m ? "short" : "over")} at close of shift {shift.ShiftNumber}";
            await _gateway.PostAsync(new FinancialTransaction
            {
                DocumentType = FinDocType.PosCashVariance,
                SourceDocumentId = shift.Uuid,
                SourceDocumentNumber = shift.ShiftNumber,
                SourceModule = PostingSourceModules.Pos,
                TransactionDate = shift.ClosedAt ?? DateTime.UtcNow,
                CurrencyCode = await PosGlPostingSupport.BaseCurrencyCodeAsync(_orgCurrency, _codes, shift.OrganizationId, ct),
                Description = label,
                Lines = variance < 0m
                    ? PosGlPostingSupport.TwoLines(PosGlPostingSupport.CashOverShortRole, PosGlPostingSupport.CashRole, amount, label)
                    : PosGlPostingSupport.TwoLines(PosGlPostingSupport.CashRole, PosGlPostingSupport.CashOverShortRole, amount, label)
            }, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _log.LogWarning(ex, "Shift {Shift}: the cash variance could not be handed to the posting gateway.", shift.ShiftNumber);
        }
    }
}
