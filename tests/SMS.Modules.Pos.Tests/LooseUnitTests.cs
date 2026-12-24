using FluentAssertions;
using SMS.Modules.Pos.Models;
using SMS.Modules.Pos.Services;
using SMS.Shared.Common;
using SMS.Shared.Exceptions;
using Xunit;
using static SMS.Modules.Pos.Tests.PosHarness;

namespace SMS.Modules.Pos.Tests;

/// <summary>Loose-unit sales: a strip or a tablet out of a pack.</summary>
public class LooseUnitTests
{
    [Theory]
    [InlineData(150, 10, null, 15)]
    [InlineData(100, 14, null, 7.14)]
    [InlineData(100, 3, 35.00, 35.00)]
    public void Unit_price_is_override_else_pack_over_units_rounded(decimal pack, int units, double? over, double expected) =>
        PosLoose.UnitPrice(pack, units, over is null ? null : (decimal)over).Should().Be((decimal)expected);

    [Fact]
    public void Not_loose_has_no_unit_price() => PosLoose.UnitPrice(100m, null, null).Should().BeNull();

    [Fact]
    public void Fourteen_single_tablets_of_a_fourteen_pack_leave_no_residue()
    {
        PosLoose.Packs([(14m, (int?)14)]).Should().Be(1m);
        PosLoose.Packs([(1m, (int?)14), (13m, (int?)14)]).Should().Be(1m); // summed before the one rounding
        PosLoose.Packs([(2m, null), (3m, (int?)10)]).Should().Be(2.3m);
    }

    private static async Task SetLooseAsync(PosHarness h, PosCatalogVariant item, int units, decimal? price = null) =>
        await h.Settings.PutProductAsync(item.ProductUuid, new PosProductSettingsModel { LooseUnitsPerPack = units, LooseUnitLabel = "strip", LoosePrice = price }, AdminCaller.UserId);

    private static PosSyncOrderRequest LooseSale(PosHarness h, PosTerminalModel t, PosShiftModel s, PosCatalogVariant item, decimal qty, int units, decimal unitPrice)
    {
        var req = Sale(t, s, [(item, qty)], qty * unitPrice * 1.17m);
        req.Lines[0].UnitsPerPack = units; req.Lines[0].UnitPrice = unitPrice;
        return req;
    }

    [Fact]
    public async Task Loose_sale_prices_per_unit_and_takes_a_fraction_of_a_pack_from_stock()
    {
        var h = new PosHarness();
        var (_, terminal, shift, _) = await h.SellingSetupAsync();
        var item = h.Catalog.Add("LU1", 150m);
        await SetLooseAsync(h, item, 10);

        var r = await h.Orders.SyncAsync(LooseSale(h, terminal, shift, item, 3m, 10, 15m), CashierCaller);

        r.Success.Should().BeTrue();
        r.Flags.Should().NotContain("PRICE_CHANGED");
        var line = h.Stock.Posted.Single().Lines.Single();
        line.Quantity.Should().Be(0.3m);
        var order = await h.Orders.GetAsync(r.OrderUuid!.Value, AdminCaller);
        order.Lines[0].Should().Match<PosOrderLineModel>(l => l.Quantity == 3m && l.UnitsPerPack == 10 && l.UnitLabel == "strip" && l.UnitPrice == 15m);
    }

    [Fact]
    public async Task Loose_sale_of_a_product_not_set_up_for_it_is_refused()
    {
        var h = new PosHarness();
        var (_, terminal, shift, item) = await h.SellingSetupAsync();

        await FluentActions.Awaiting(() => h.Orders.SyncAsync(LooseSale(h, terminal, shift, item, 2m, 10, 1m), CashierCaller))
            .Should().ThrowAsync<BadRequestException>().WithMessage("*not sold loose*");
    }

    [Fact]
    public async Task Loose_quantity_must_be_whole_units()
    {
        var h = new PosHarness();
        var (_, terminal, shift, _) = await h.SellingSetupAsync();
        var item = h.Catalog.Add("LU2", 150m);
        await SetLooseAsync(h, item, 10);

        await FluentActions.Awaiting(() => h.Orders.SyncAsync(LooseSale(h, terminal, shift, item, 1.5m, 10, 15m), CashierCaller))
            .Should().ThrowAsync<BadRequestException>().WithMessage("*whole number*");
    }

    [Fact]
    public async Task Catalog_offers_the_effective_loose_price()
    {
        var h = new PosHarness();
        var (_, terminal, _, _) = await h.SellingSetupAsync();
        var a = h.Catalog.Add("LU3", 100m);
        var b = h.Catalog.Add("LU4", 100m);
        await SetLooseAsync(h, a, 14);
        await SetLooseAsync(h, b, 3, 40m);

        var page = await h.Sync.CatalogAsync(terminal.Uuid, null, 50);

        page.Items.Single(i => i.VariantUuid == a.VariantUuid).Should().Match<PosCatalogItemModel>(i => i.LooseUnitsPerPack == 14 && i.LoosePrice == 7.14m && i.LooseUnitLabel == "strip");
        page.Items.Single(i => i.VariantUuid == b.VariantUuid).LoosePrice.Should().Be(40m);
    }

    [Fact]
    public async Task Units_per_pack_must_be_at_least_two()
    {
        var h = new PosHarness();
        var item = h.Catalog.Add("LU5", 10m);
        await FluentActions.Awaiting(() => SetLooseAsync(h, item, 1)).Should().ThrowAsync<BadRequestException>();
    }

    [Fact]
    public async Task Finance_is_told_a_loose_line_counts_units_and_stock_gets_the_rounding_slack()
    {
        var line = new Domain.PosOrderLine { ProductName = "Panadol", Quantity = 5m, UnitsPerPack = 24, UnitLabel = "tablet" };
        PosPostingService.Describe(line).Should().Be("Panadol (loose tablet, 24 per pack)");
        PosPostingService.Describe(new Domain.PosOrderLine { ProductName = "Panadol", Quantity = 5m }).Should().Be("Panadol");

        var h = new PosHarness();
        var (_, terminal, shift, _) = await h.SellingSetupAsync();
        var item = h.Catalog.Add("LU9", 480m);
        await SetLooseAsync(h, item, 24);
        await h.Orders.SyncAsync(LooseSale(h, terminal, shift, item, 5m, 24, 20m), CashierCaller);
        h.Stock.Posted.Single().Lines.Single().Should().Match<PosStockLine>(l => l.Quantity == 0.2083m && l.Tolerance > 0.02m && l.Tolerance < 0.021m);
    }

    [Fact]
    public void Slack_is_half_a_loose_unit_and_nothing_for_packs()
    {
        PosLoose.Slack((int?)null).Should().Be(0m);
        PosLoose.Slack(10).Should().Be(0.05m);
        PosLoose.Slack([null, 10, 100]).Should().Be(0.005m, "the smallest unit sold decides");
        PosLoose.Slack(new int?[] { null }).Should().Be(0m);
    }

    [Fact]
    public void A_medicine_without_a_price_is_refused_online_and_only_warned_about_offline()
    {
        var med = new PosCatalogVariant(Guid.NewGuid(), Guid.NewGuid(), "M0", "Panadol", null, null, null, null, null, 0m, null, true, true, true, DateTime.UtcNow, GenericName: "Paracetamol");
        var bag = med with { VariantUuid = Guid.NewGuid(), ProductName = "Carry bag", GenericName = null };
        var map = new Dictionary<Guid, PosCatalogVariant> { [med.VariantUuid] = med, [bag.VariantUuid] = bag };
        PosSyncLineRequest Line(PosCatalogVariant v, decimal price) => new() { VariantUuid = v.VariantUuid, Quantity = 1m, UnitPrice = price };
        List<string> warnings = [];

        FluentActions.Invoking(() => PosOrderService.EnforcePriced([Line(med, 0m)], map, false, warnings)).Should().Throw<BadRequestException>().WithMessage("*Panadol*no selling price*");
        PosOrderService.EnforcePriced([Line(bag, 0m), Line(med, 5m)], map, false, warnings);
        warnings.Should().BeEmpty();
        PosOrderService.EnforcePriced([Line(med, 0m)], map, true, warnings);
        warnings.Should().ContainSingle();
    }
}
