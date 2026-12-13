using FluentAssertions;
using SMS.Shared.Common;
using SMS.Shared.Exceptions;
using Xunit;
using static SMS.Modules.Pos.Tests.PosHarness;

namespace SMS.Modules.Pos.Tests;

/// <summary>Pharmacy module — expired stock is never sold at the counter, and nobody can override it.</summary>
public class PharmacyExpiryTests
{
    private static readonly DateOnly Past = new(2020, 1, 1), Future = new(2099, 1, 1);

    private static void Shelf(PosHarness h, PosCatalogVariant v, decimal undated, params (DateOnly Expiry, decimal Qty)[] batches) =>
        h.Stock.Dated[v.VariantUuid] = new PosStockLevel(v.VariantUuid, undated + batches.Where(b => b.Expiry == Future).Sum(b => b.Qty))
        {
            Undated = undated,
            Batches = batches.Select((b, i) => new PosStockBatch($"B{i}", b.Expiry, b.Qty)).ToList()
        };

    [Fact]
    public async Task An_online_sale_that_needs_expired_stock_is_refused_even_for_the_administrator()
    {
        var h = new PosHarness();
        var (_, terminal, shift, item) = await h.SellingSetupAsync();
        Shelf(h, item, 0m, (Past, 10m));

        await h.Awaiting(x => x.Orders.SyncAsync(Sale(terminal, shift, [(item, 1m)], cash: 11.70m), AdminCaller))
            .Should().ThrowAsync<BadRequestException>().WithMessage("*cannot be sold*expired*B0*");
        h.Db.Orders.Should().BeEmpty();
    }

    [Fact]
    public async Task Only_the_unexpired_quantity_can_be_sold()
    {
        var h = new PosHarness();
        var (_, terminal, shift, item) = await h.SellingSetupAsync();
        Shelf(h, item, 1m, (Past, 10m), (Future, 2m));

        await h.Awaiting(x => x.Orders.SyncAsync(Sale(terminal, shift, [(item, 4m)], cash: 46.80m), CashierCaller))
            .Should().ThrowAsync<BadRequestException>().WithMessage("*only 3 can be sold*");

        (await h.Orders.SyncAsync(Sale(terminal, shift, [(item, 3m)], cash: 35.10m), CashierCaller)).Success.Should().BeTrue();
    }

    [Fact]
    public async Task An_offline_sale_already_happened_and_is_accepted()
    {
        var h = new PosHarness();
        var (_, terminal, shift, item) = await h.SellingSetupAsync();
        Shelf(h, item, 0m, (Past, 10m));

        var result = await h.Orders.SyncAsync(Sale(terminal, shift, [(item, 1m)], cash: 11.70m, offline: true), CashierCaller);

        result.Success.Should().BeTrue();
    }
}
