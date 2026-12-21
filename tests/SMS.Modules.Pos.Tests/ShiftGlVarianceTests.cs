using FluentAssertions;
using SMS.Modules.Pos.Models;
using SMS.Modules.Pos.Services;
using SMS.Shared.Finance.Posting;
using Xunit;
using static SMS.Modules.Pos.Tests.PosHarness;

namespace SMS.Modules.Pos.Tests;

/// <summary>A52 — a closed shift's cash variance goes to the general ledger once, on Cash Over and Short.</summary>
public class ShiftGlVarianceTests
{
    private sealed class FakeGateway : IFinancialPostingGateway
    {
        public List<FinancialTransaction> Posted { get; } = [];
        public Task<PostingResult> PostAsync(FinancialTransaction t, CancellationToken ct = default) { Posted.Add(t); return Task.FromResult(new PostingResult { Status = PostingStatus.Success }); }
        public Task<PostingResult> VoidAsync(VoidRequest r, CancellationToken ct = default) => Task.FromResult(new PostingResult());
        public Task<PostingResult> IssueCreditAsync(FinancialTransaction t, CancellationToken ct = default) => PostAsync(t, ct);
        public Task<PostingResult> ReverseAsync(VoidRequest r, CancellationToken ct = default) => Task.FromResult(new PostingResult());
    }

    private static async Task<(FakeGateway Gw, Guid Shift)> CloseWithAsync(decimal counted, bool useGateway = true)
    {
        var h = new PosHarness();
        var (_, _, shift) = await h.OpenShiftAsync(100m);
        var gw = new FakeGateway();
        var svc = new PosShiftService(h.Db, h.Tenant, h.Read, h.Numbers, h.Totals,
            useGateway ? new PosShiftGlPostings(gw) : new PosShiftGlPostings());
        await svc.CloseAsync(shift.Uuid, new PosCloseShiftRequest { ActualCashClosing = counted }, AdminCaller);
        return (gw, shift.Uuid);
    }

    [Fact]
    public async Task A_short_drawer_debits_cash_over_short_and_credits_cash()
    {
        var (gw, shift) = await CloseWithAsync(92m);
        var tx = gw.Posted.Should().ContainSingle().Subject;
        tx.DocumentType.Should().Be(FinDocType.PosCashVariance);
        tx.SourceDocumentId.Should().Be(shift);
        tx.Lines.Single(l => l.AccountRole == PosGlPostingSupport.CashOverShortRole).Debit.Should().Be(8m);
        tx.Lines.Single(l => l.AccountRole == "DEFAULT_CASH").Credit.Should().Be(8m);
    }

    [Fact]
    public async Task An_over_drawer_debits_cash_and_credits_cash_over_short()
    {
        var (gw, _) = await CloseWithAsync(103.5m);
        var tx = gw.Posted.Should().ContainSingle().Subject;
        tx.Lines.Single(l => l.AccountRole == "DEFAULT_CASH").Debit.Should().Be(3.5m);
        tx.Lines.Single(l => l.AccountRole == PosGlPostingSupport.CashOverShortRole).Credit.Should().Be(3.5m);
    }

    [Fact]
    public async Task A_balanced_drawer_and_a_host_without_the_gateway_post_nothing()
    {
        (await CloseWithAsync(100m)).Gw.Posted.Should().BeEmpty();
        (await CloseWithAsync(90m, useGateway: false)).Gw.Posted.Should().BeEmpty();
    }
}
