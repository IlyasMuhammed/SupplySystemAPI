using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using SMS.Modules.Finance.Services;
using SMS.Modules.Inventory.Domain;
using SMS.Modules.Inventory.Services;
using SMS.Shared.Common;
using SMS.Shared.Finance.Posting;
using Xunit;

namespace SMS.Modules.Inventory.Tests.Pos;

/// <summary>A52 — a POS stock posting's cost reaches the general ledger as Dr COGS / Cr Inventory at batch cost, once.</summary>
public class PosCostOfSalesTests
{
    private sealed class Gate(bool pharmacy) : IModuleGate
    {
        public Task<bool> IsEnabledAsync(Guid organizationId, string featureCode, CancellationToken ct = default) =>
            Task.FromResult(pharmacy || featureCode != ModuleCodes.Pharmacy);
    }

    private sealed class FakeGateway : IFinancialPostingGateway
    {
        public List<FinancialTransaction> Posted { get; } = [];
        public List<VoidRequest> Voided { get; } = [];
        public Task<PostingResult> PostAsync(FinancialTransaction t, CancellationToken ct = default) { Posted.Add(t); return Task.FromResult(new PostingResult { Status = PostingStatus.Success }); }
        public Task<PostingResult> VoidAsync(VoidRequest r, CancellationToken ct = default) { Voided.Add(r); return Task.FromResult(new PostingResult { Status = PostingStatus.Success }); }
        public Task<PostingResult> IssueCreditAsync(FinancialTransaction t, CancellationToken ct = default) => PostAsync(t, ct);
        public Task<PostingResult> ReverseAsync(VoidRequest r, CancellationToken ct = default) => VoidAsync(r, ct);
    }

    private static PosStockPoster Poster(PosHarness h, IFinancialPostingGateway? gateway) => new(h.Db,
        new InventoryLedgerService(h.Db, NullLogger<InventoryLedgerService>.Instance, new MasterProductLedgerService(h.Fin)),
        modules: new Gate(true), cogs: new PosCostOfSalesPoster(h.Db, gateway));

    [Fact]
    public async Task A_sale_posts_cost_at_the_cost_of_the_batches_it_took_fefo()
    {
        var h = new PosHarness();
        var w = await h.WarehouseAsync();
        var v = await h.VariantAsync(batchTracked: true);
        await h.RowAsync(v, w, 2m, batch: "B-EARLY", expiry: DateTime.UtcNow.AddDays(30), unitCost: 4m);
        await h.RowAsync(v, w, 5m, batch: "B-LATE", expiry: DateTime.UtcNow.AddDays(90), unitCost: 6m);
        var gw = new FakeGateway();
        var sale = Guid.NewGuid();

        await Poster(h, gw).PostAsync(h.Sale(w, sale, (v, 3m)));

        var tx = gw.Posted.Should().ContainSingle().Subject;
        tx.DocumentType.Should().Be(FinDocType.PosCostOfSales);
        tx.SourceDocumentId.Should().Be(sale);
        tx.SourceModule.Should().Be(PostingSourceModules.Inventory);
        // 2 x 4 (early batch) + 1 x 6 (late batch) = 14
        tx.Lines.Single(l => l.AccountRole == "DEFAULT_COGS").Debit.Should().Be(14m);
        tx.Lines.Single(l => l.AccountRole == "DEFAULT_INVENTORY").Credit.Should().Be(14m);
        tx.Lines.Sum(l => l.Debit).Should().Be(tx.Lines.Sum(l => l.Credit));
    }

    [Fact]
    public async Task A_replay_posts_the_same_document_not_a_second_cost()
    {
        var h = new PosHarness();
        var w = await h.WarehouseAsync();
        var v = await h.VariantAsync(batchTracked: true);
        await h.RowAsync(v, w, 5m, batch: "B1", expiry: DateTime.UtcNow.AddDays(30), unitCost: 3m);
        var gw = new FakeGateway();
        var poster = Poster(h, gw);
        var sale = Guid.NewGuid();
        var posting = h.Sale(w, sale, (v, 2m));

        await poster.PostAsync(posting);
        await poster.PostAsync(posting);

        gw.Posted.Should().HaveCount(2, "the gateway is offered it again and dedupes on the idempotency key");
        gw.Posted.Select(t => t.IdempotencyKey).Distinct().Should().ContainSingle();
        gw.Posted.Select(t => t.Lines.Sum(l => l.Debit)).Should().OnlyContain(d => d == 6m, "the stock moved once, so the cost is not doubled");
    }

    [Fact]
    public async Task A_pharmacy_return_reverses_the_cost_of_the_batch_the_units_came_from()
    {
        var h = new PosHarness();
        var w = await h.WarehouseAsync();
        var v = await h.VariantAsync(batchTracked: true);
        await h.RowAsync(v, w, 5m, batch: "B-EARLY", expiry: DateTime.UtcNow.AddDays(30), unitCost: 4m);
        await h.RowAsync(v, w, 5m, batch: "B-LATE", expiry: DateTime.UtcNow.AddDays(90), unitCost: 6m);
        var gw = new FakeGateway();
        var poster = Poster(h, gw);
        var sale = Guid.NewGuid();
        await poster.PostAsync(h.Sale(w, sale, (v, 2m)));
        var ret = Guid.NewGuid();

        await poster.PostAsync(h.Inbound(PosStockTransactionType.Return, w, ret, (v, 1m)) with { OriginalSourceUuid = sale });

        var tx = gw.Posted.Last();
        tx.SourceDocumentId.Should().Be(PosCostOfSalesPoster.ReturnDocumentUuid(ret)).And.NotBe(ret);
        tx.Lines.Single(l => l.AccountRole == "DEFAULT_INVENTORY").Debit.Should().Be(4m);
        tx.Lines.Single(l => l.AccountRole == "DEFAULT_COGS").Credit.Should().Be(4m);
    }

    [Fact]
    public async Task A_void_reverses_the_sales_cost_journal()
    {
        var h = new PosHarness();
        var w = await h.WarehouseAsync();
        var v = await h.VariantAsync(batchTracked: true);
        await h.RowAsync(v, w, 5m, batch: "B1", expiry: DateTime.UtcNow.AddDays(30), unitCost: 3m);
        var gw = new FakeGateway();
        var poster = Poster(h, gw);
        var sale = Guid.NewGuid();
        await poster.PostAsync(h.Sale(w, sale, (v, 1m)));

        await poster.PostAsync(h.Inbound(PosStockTransactionType.Void, w, sale, (v, 1m)) with { OriginalSourceUuid = sale });

        var v1 = gw.Voided.Should().ContainSingle().Subject;
        v1.DocumentType.Should().Be(FinDocType.PosCostOfSales);
        v1.SourceDocumentId.Should().Be(sale);
    }

    [Fact]
    public async Task Without_a_gateway_or_with_the_null_one_stock_still_posts_and_nothing_is_sent()
    {
        var h = new PosHarness();
        var w = await h.WarehouseAsync();
        var v = await h.VariantAsync(batchTracked: true);
        var row = await h.RowAsync(v, w, 5m, batch: "B1", expiry: DateTime.UtcNow.AddDays(30), unitCost: 3m);

        await Poster(h, null).PostAsync(h.Sale(w, Guid.NewGuid(), (v, 1m)));
        await Poster(h, new NullFinancialPostingGateway()).PostAsync(h.Sale(w, Guid.NewGuid(), (v, 1m)));

        (await h.RowsAsync(v, w)).Single(r => r.Id == row.Id).QtyOnHand.Should().Be(3m);
    }
}
