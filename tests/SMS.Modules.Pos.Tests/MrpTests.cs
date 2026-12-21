using FluentAssertions;
using SMS.Modules.Pos.Models;
using SMS.Modules.Pos.Services;
using SMS.Shared.Common;
using SMS.Shared.Exceptions;
using Xunit;
using static SMS.Modules.Pos.Tests.PosHarness;

namespace SMS.Modules.Pos.Tests;

/// <summary>DRAP maximum retail price: sold at or below it, never above.</summary>
public class MrpTests
{
    private static PosCatalogVariant WithMrp(PosHarness h, PosCatalogVariant v, decimal mrp)
    {
        var withMrp = v with { Mrp = mrp };
        h.Catalog.Set(withMrp);
        return withMrp;
    }

    private static PosSyncLineRequest Line(PosCatalogVariant v, decimal price, int? units = null, decimal qty = 1m) =>
        new() { VariantUuid = v.VariantUuid, Quantity = qty, UnitPrice = price, UnitsPerPack = units };

    private static Dictionary<Guid, PosCatalogVariant> Map(PosCatalogVariant v) => new() { [v.VariantUuid] = v };

    [Theory]
    [InlineData(52, true)]
    [InlineData(51.99, true)]
    [InlineData(52.01, false)]
    public void Tax_inclusive_price_is_compared_as_it_is(double price, bool allowed)
    {
        var v = new PosCatalogVariant(Guid.NewGuid(), Guid.NewGuid(), "M1", "Panadol", null, null, null, null, null, 52m, null, true, true, true, DateTime.UtcNow, Mrp: 52m);
        List<string> flags = [], warnings = [];
        var act = () => PosOrderService.EnforceMrp([Line(v, (decimal)price)], Map(v), 17m, true, false, flags, warnings);
        if (allowed) act.Should().NotThrow(); else act.Should().Throw<BadRequestException>().WithMessage("*Panadol*above MRP 52.00*");
    }

    [Fact]
    public void Tax_exclusive_price_is_grossed_up_before_comparing()
    {
        var v = new PosCatalogVariant(Guid.NewGuid(), Guid.NewGuid(), "M2", "Brufen", null, null, null, null, null, 44m, null, true, true, true, DateTime.UtcNow, Mrp: 52m);
        List<string> flags = [], warnings = [];
        // 44.00 + 17% = 51.48 <= 52; 45.00 + 17% = 52.65 > 52
        PosOrderService.EnforceMrp([Line(v, 44m)], Map(v), 17m, false, false, flags, warnings);
        FluentActions.Invoking(() => PosOrderService.EnforceMrp([Line(v, 45m)], Map(v), 17m, false, false, flags, warnings))
            .Should().Throw<BadRequestException>().WithMessage("*52.65*");
    }

    [Fact]
    public void Loose_unit_is_compared_with_its_share_of_the_pack_mrp()
    {
        var v = new PosCatalogVariant(Guid.NewGuid(), Guid.NewGuid(), "M3", "Disprin", null, null, null, null, null, 52m, null, true, true, true, DateTime.UtcNow, Mrp: 52m);
        List<string> flags = [], warnings = [];
        PosOrderService.EnforceMrp([Line(v, 5.20m, 10, 3m)], Map(v), 0m, true, false, flags, warnings);
        FluentActions.Invoking(() => PosOrderService.EnforceMrp([Line(v, 5.21m, 10, 3m)], Map(v), 0m, true, false, flags, warnings))
            .Should().Throw<BadRequestException>().WithMessage("*5.21*5.20 per unit*");
    }

    [Fact]
    public void No_mrp_means_no_limit()
    {
        var v = new PosCatalogVariant(Guid.NewGuid(), Guid.NewGuid(), "M4", "Plain", null, null, null, null, null, 52m, null, true, true, true, DateTime.UtcNow);
        List<string> flags = [], warnings = [];
        PosOrderService.EnforceMrp([Line(v, 9999m)], Map(v), 17m, false, false, flags, warnings);
        flags.Should().BeEmpty();
    }

    [Fact]
    public void Offline_order_above_mrp_is_flagged_not_refused()
    {
        var v = new PosCatalogVariant(Guid.NewGuid(), Guid.NewGuid(), "M5", "Panadol", null, null, null, null, null, 52m, null, true, true, true, DateTime.UtcNow, Mrp: 52m);
        List<string> flags = [], warnings = [];
        PosOrderService.EnforceMrp([Line(v, 60m)], Map(v), 0m, true, true, flags, warnings);
        flags.Should().ContainSingle().Which.Should().Be("PRICE_ABOVE_MRP");
        warnings.Should().ContainSingle().Which.Should().Contain("above MRP 52.00");
    }

    [Fact]
    public async Task Online_sync_above_mrp_is_refused_and_at_mrp_is_sold()
    {
        var h = new PosHarness();
        var (_, terminal, shift, item) = await h.SellingSetupAsync();
        var v = WithMrp(h, item, item.Price + 10m);

        var over = Sale(terminal, shift, [(v, 1m)], 500m);
        over.Lines[0].UnitPrice = 17.10m; // the harness store is tax-exclusive at 17%: 17.10 + tax = 20.01 > MRP 20.00
        await FluentActions.Awaiting(() => h.Orders.SyncAsync(over, CashierCaller))
            .Should().ThrowAsync<BadRequestException>().WithMessage("*above MRP*");

        var atMrp = Sale(terminal, shift, [(v, 1m)], 20m);
        atMrp.Lines[0].UnitPrice = 17.09m; // 17.09 + 17% = 19.99
        (await h.Orders.SyncAsync(atMrp, CashierCaller)).Success.Should().BeTrue();
    }

    [Fact]
    public async Task Loose_price_above_the_mrp_share_is_refused_in_settings()
    {
        var h = new PosHarness();
        var item = WithMrp(h, h.Catalog.Add("MR6", 50m), 52m);
        await FluentActions.Awaiting(() => h.Settings.PutProductAsync(item.ProductUuid,
                new PosProductSettingsModel { LooseUnitsPerPack = 10, LooseUnitLabel = "strip", LoosePrice = 5.21m }, AdminCaller.UserId))
            .Should().ThrowAsync<BadRequestException>().WithMessage("*MRP share*");
        await h.Settings.PutProductAsync(item.ProductUuid,
            new PosProductSettingsModel { LooseUnitsPerPack = 10, LooseUnitLabel = "strip", LoosePrice = 5.20m }, AdminCaller.UserId);
    }

    [Fact]
    public async Task Catalog_carries_the_mrp()
    {
        var h = new PosHarness();
        var (_, terminal, _, _) = await h.SellingSetupAsync();
        var item = WithMrp(h, h.Catalog.Add("MR7", 50m), 52m);
        var page = await h.Sync.CatalogAsync(terminal.Uuid, null, 50);
        page.Items.Single(i => i.VariantUuid == item.VariantUuid).Mrp.Should().Be(52m);
    }
}
