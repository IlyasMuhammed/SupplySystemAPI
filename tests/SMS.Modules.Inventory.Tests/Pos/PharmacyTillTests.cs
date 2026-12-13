using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using SMS.Modules.Finance.Services;
using SMS.Modules.Inventory.Domain;
using SMS.Modules.Inventory.Services;
using SMS.Shared.Common;
using Xunit;

namespace SMS.Modules.Inventory.Tests.Pos;

/// <summary>Pharmacy module — what the till is given (batches, medicine details) and returns going back to their batch.</summary>
public class PharmacyTillTests
{
    private sealed class Gate(bool pharmacy) : IModuleGate
    {
        public Task<bool> IsEnabledAsync(Guid organizationId, string featureCode, CancellationToken ct = default) =>
            Task.FromResult(pharmacy || featureCode != ModuleCodes.Pharmacy);
    }

    private static PosStockPoster Poster(PosHarness h, bool pharmacy) => new(h.Db,
        new InventoryLedgerService(h.Db, NullLogger<InventoryLedgerService>.Instance, new MasterProductLedgerService(h.Fin)),
        modules: new Gate(pharmacy));

    private static PosStockPosting Return(PosHarness h, Domain.Warehouse w, Guid sale, ProductVariant v, decimal qty) =>
        h.Inbound(PosStockTransactionType.Return, w, Guid.NewGuid(), (v, qty)) with { OriginalSourceUuid = sale };

    [Fact]
    public async Task A_pharmacy_return_goes_back_to_the_batches_the_sale_took_and_never_more_than_it_took()
    {
        var h = new PosHarness();
        var w = await h.WarehouseAsync();
        var v = await h.VariantAsync(batchTracked: true);
        var early = await h.RowAsync(v, w, 2m, batch: "B-EARLY", expiry: DateTime.UtcNow.AddDays(30));
        var late  = await h.RowAsync(v, w, 5m, batch: "B-LATE",  expiry: DateTime.UtcNow.AddDays(90));
        var poster = Poster(h, pharmacy: true);
        var sale = Guid.NewGuid();
        await poster.PostAsync(h.Sale(w, sale, (v, 3m)));

        await poster.PostAsync(Return(h, w, sale, v, 1m));
        await poster.PostAsync(Return(h, w, sale, v, 2m));

        var rows = await h.RowsAsync(v, w);
        rows.Single(r => r.Id == early.Id).QtyOnHand.Should().Be(2m, "both units taken from it came back");
        rows.Single(r => r.Id == late.Id).QtyOnHand.Should().Be(5m, "only the one unit taken from it came back to it");
        rows.Should().HaveCount(2, "nothing lands outside a batch");
    }

    [Fact]
    public async Task A_retail_return_stays_on_the_default_row()
    {
        var h = new PosHarness();
        var w = await h.WarehouseAsync();
        var v = await h.VariantAsync(batchTracked: true);
        var batch = await h.RowAsync(v, w, 2m, batch: "B1", expiry: DateTime.UtcNow.AddDays(30));
        var poster = Poster(h, pharmacy: false);
        var sale = Guid.NewGuid();
        await poster.PostAsync(h.Sale(w, sale, (v, 2m)));

        await poster.PostAsync(Return(h, w, sale, v, 1m));

        var rows = await h.RowsAsync(v, w);
        rows.Single(r => r.Id == batch.Id).QtyOnHand.Should().Be(0m);
        rows.Single(r => r.BatchNumber == null).QtyOnHand.Should().Be(1m);
    }

    [Fact]
    public async Task Stock_levels_carry_batches_only_for_a_pharmacy()
    {
        var h = new PosHarness();
        var w = await h.WarehouseAsync();
        var v = await h.VariantAsync(batchTracked: true);
        await h.RowAsync(v, w, 4m, batch: "B-OLD", expiry: DateTime.UtcNow.AddDays(-3));
        await h.RowAsync(v, w, 3m, batch: "B-NEW", expiry: DateTime.UtcNow.AddDays(30));
        await h.RowAsync(v, w, 2m);

        var level = (await Poster(h, pharmacy: true).GetLevelsAsync(h.Org, w.Uuid)).Single();
        var retail = (await Poster(h, pharmacy: false).GetLevelsAsync(h.Org, w.Uuid)).Single();

        level.Available.Should().Be(5m);
        level.Undated.Should().Be(2m);
        level.Batches!.Select(b => (b.BatchNumber, b.Quantity)).Should().Equal(("B-OLD", 4m), ("B-NEW", 3m));
        retail.Batches.Should().BeNull();
        retail.Available.Should().Be(5m);
    }

    [Fact]
    public async Task The_till_catalog_carries_medicine_details_for_a_pharmacy_only()
    {
        var h = new PosHarness();
        var v = await h.VariantAsync("Panadol 500mg");
        h.Db.ProductPharmaDetails.Add(new ProductPharmaDetail
        {
            ProductId = v.ProductId, GenericName = "Paracetamol", Strength = "500 mg", DosageForm = "Tablet"
        });
        await h.Db.SaveChangesAsync();

        var pharmacy = (await new PosCatalogSource(h.Db, new Gate(true)).GetChangedAsync(h.Org, null, 10)).Single();
        var retail = (await new PosCatalogSource(h.Db, new Gate(false)).GetChangedAsync(h.Org, null, 10)).Single();

        pharmacy.GenericName.Should().Be("Paracetamol");
        pharmacy.MatchKey.Should().NotBeNullOrEmpty();
        retail.GenericName.Should().BeNull();
        retail.MatchKey.Should().BeNull();
    }

    [Fact]
    public async Task A_change_to_medicine_details_reaches_the_tills_next_pull()
    {
        var h = new PosHarness();
        var v = await h.VariantAsync("Panadol");
        var details = new ProductPharmaDetail { ProductId = v.ProductId, GenericName = "Paracetamol", Strength = "500 mg", DosageForm = "Tablet" };
        h.Db.ProductPharmaDetails.Add(details);
        await h.Db.SaveChangesAsync();
        var since = DateTime.UtcNow;
        await Task.Delay(20);

        details.Strength = "650 mg";
        await h.Db.SaveChangesAsync();

        (await h.Catalog.GetChangedAsync(h.Org, since, 10)).Should().ContainSingle();
    }

    [Fact]
    public async Task The_expiry_report_lists_expired_and_soon_expiring_batches_with_their_value()
    {
        var h = new PosHarness();
        var w = await h.WarehouseAsync();
        var v = await h.VariantAsync("Panadol", batchTracked: true);
        await h.RowAsync(v, w, 4m, batch: "B-OLD",   expiry: DateTime.UtcNow.Date.AddDays(-5), unitCost: 2m);
        await h.RowAsync(v, w, 3m, batch: "B-SOON",  expiry: DateTime.UtcNow.Date.AddDays(20), unitCost: 2m);
        await h.RowAsync(v, w, 9m, batch: "B-LATER", expiry: DateTime.UtcNow.Date.AddDays(400));
        await h.RowAsync(v, w, 0m, batch: "B-GONE",  expiry: DateTime.UtcNow.Date.AddDays(-9));
        var report = await new ExpiryStockService(h.Db, new StaticTenantContext { OrganizationId = h.Org }).GetAsync(90);

        report.Rows.Select(r => r.BatchNumber).Should().Equal("B-OLD", "B-SOON");
        (report.ExpiredCount, report.ExpiredValue, report.ExpiringCount, report.ExpiringValue).Should().Be((1, 8m, 1, 6m));
        report.Rows[0].DaysLeft.Should().Be(-5);
    }
}
