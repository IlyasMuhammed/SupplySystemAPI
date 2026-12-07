using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Moq;
using SMS.Modules.Demand.Data;
using SMS.Modules.Demand.Domain;
using SMS.Modules.Demand.Models;
using SMS.Modules.Demand.Onboarding;
using SMS.Modules.Demand.Services;
using SMS.Modules.Inventory.Data;
using SMS.Shared.Common;
using SMS.Shared.Onboarding;
using Xunit;
using Inv = SMS.Modules.Inventory.Domain;

namespace SMS.Modules.Demand.Tests;

/// <summary>A50 D-27 / D-28: the demo sale orders and purchase order, their cleanup, and the CREATE_SO / CREATE_PO signal.</summary>
public sealed class DemandOnboardingTests
{
    private readonly Guid _org = Guid.NewGuid();
    private readonly DemandDbContext _db;
    private readonly InventoryDbContext _inventory;
    private readonly Mock<ISaleOrderService> _saleOrders = new();
    private readonly Mock<IPurchaseOrderService> _purchaseOrders = new();
    private readonly List<CreateSaleOrderRequest> _soRequests = new();
    private readonly List<CreatePoRequest> _poRequests = new();

    public DemandOnboardingTests()
    {
        var tenant = new StaticTenantContext { OrganizationId = _org };
        _db = new DemandDbContext(new DbContextOptionsBuilder<DemandDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options, tenant);
        _inventory = new InventoryDbContext(new DbContextOptionsBuilder<InventoryDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options, tenant);
        _saleOrders.Setup(s => s.GetDefaultsAsync()).ReturnsAsync(new SaleOrderDefaultsModel { DeliveryMode = "SHIP", SelfPickupEnabled = true });
        _saleOrders.Setup(s => s.CreateAsync(It.IsAny<CreateSaleOrderRequest>(), It.IsAny<int>()))
            .Callback((CreateSaleOrderRequest r, int _) => _soRequests.Add(r)).ReturnsAsync(() => Guid.NewGuid());
        _purchaseOrders.Setup(s => s.CreateAsync(It.IsAny<CreatePoRequest>(), It.IsAny<int>()))
            .Callback((CreatePoRequest r, int _) => _poRequests.Add(r)).ReturnsAsync(() => Guid.NewGuid());
    }

    private DemandSampleDataContributor Contributor() => new(_db, _inventory, _saleOrders.Object, _purchaseOrders.Object);

    /// <summary>What the Suppliers and Inventory contributors would have recorded: customers, vendors, product variants.</summary>
    private List<DemoRecordRef> Upstream(int customers = 2, int vendors = 1, int products = 6)
    {
        var refs = new List<DemoRecordRef>();
        for (var i = 0; i < customers; i++) refs.Add(new("Customer", Guid.NewGuid().ToString()));
        for (var i = 0; i < vendors; i++) refs.Add(new("Vendor", Guid.NewGuid().ToString()));
        for (var i = 0; i < products; i++)
        {
            var p = new Inv.Product { Uuid = Guid.NewGuid(), OrganizationId = _org, Sku = $"DEMO-{i}", Name = $"Product {i} (Demo)",
                ProductType = ProductType.FinishedGood, Status = "ACTIVE", IsActive = true, CreatedBy = 1 };
            var v = new Inv.ProductVariant { Uuid = Guid.NewGuid(), OrganizationId = _org, Sku = $"DEMO-{i}-1", VariantName = "Default",
                IsDefault = true, IsActive = true, PurchasePrice = 10m + i, CreatedBy = 1 };
            p.Variants.Add(v);
            _inventory.Products.Add(p);
            refs.Add(new("Product", p.Uuid.ToString()));
            refs.Add(new("ProductVariant", v.Uuid.ToString()));
        }
        _inventory.SaveChanges();
        return refs;
    }

    [Fact]
    public async Task Load_creates_two_pickup_sale_orders_and_one_priced_purchase_order_from_the_demo_records()
    {
        var upstream = Upstream();
        var customers = upstream.Where(r => r.EntityType == "Customer").Select(r => Guid.Parse(r.EntityRef)).ToList();
        var vendor = Guid.Parse(upstream.Single(r => r.EntityType == "Vendor").EntityRef);

        var refs = await Contributor().CreateAsync(upstream);

        refs.Count(r => r.EntityType == DemandSampleDataContributor.SaleOrderType).Should().Be(2);
        refs.Count(r => r.EntityType == DemandSampleDataContributor.PurchaseOrderType).Should().Be(1);
        refs.Should().NotContain(r => r.EntityType == DemandSampleDataContributor.NoteType);

        _soRequests.Select(r => r.PartnerId).Should().BeEquivalentTo(customers);
        _soRequests.Should().OnlyContain(r => r.DeliveryMode == "SELF_PICKUP" && r.Lines.Count > 0);
        _soRequests.Sum(r => r.Lines.Count).Should().Be(5);

        var po = _poRequests.Should().ContainSingle().Subject;
        po.SupplierId.Should().Be(vendor);
        po.Lines.Should().HaveCount(3).And.OnlyContain(l => l.UnitPrice > 0 && l.VariantUuid != null && l.ItemDescription.EndsWith("(Demo)"));
        (await Contributor().PreviewAsync()).Counts.Should().BeEquivalentTo(new Dictionary<string, int> { ["SaleOrder"] = 2, ["PurchaseOrder"] = 1 });
    }

    [Fact]
    public async Task Sale_orders_are_skipped_with_a_note_when_customer_pickup_is_off()
    {
        _saleOrders.Setup(s => s.GetDefaultsAsync()).ReturnsAsync(new SaleOrderDefaultsModel { DeliveryMode = "SHIP", SelfPickupEnabled = false });

        var refs = await Contributor().CreateAsync(Upstream());

        refs.Should().NotContain(r => r.EntityType == DemandSampleDataContributor.SaleOrderType);
        refs.Should().Contain(r => r.EntityType == DemandSampleDataContributor.NoteType && r.EntityRef.Contains("pickup"));
        refs.Count(r => r.EntityType == DemandSampleDataContributor.PurchaseOrderType).Should().Be(1);
    }

    [Fact]
    public async Task Nothing_is_created_without_demo_products()
    {
        var refs = await Contributor().CreateAsync(Upstream(products: 0));

        refs.Should().ContainSingle().Which.EntityType.Should().Be(DemandSampleDataContributor.NoteType);
        _saleOrders.Verify(s => s.CreateAsync(It.IsAny<CreateSaleOrderRequest>(), It.IsAny<int>()), Times.Never);
        _purchaseOrders.Verify(s => s.CreateAsync(It.IsAny<CreatePoRequest>(), It.IsAny<int>()), Times.Never);
    }

    [Fact]
    public async Task A_failing_document_is_skipped_with_a_note()
    {
        _purchaseOrders.Setup(s => s.CreateAsync(It.IsAny<CreatePoRequest>(), It.IsAny<int>())).ThrowsAsync(new InvalidOperationException("supplier not approved"));

        var refs = await Contributor().CreateAsync(Upstream());

        refs.Count(r => r.EntityType == DemandSampleDataContributor.SaleOrderType).Should().Be(2);
        refs.Should().Contain(r => r.EntityType == DemandSampleDataContributor.NoteType && r.EntityRef.Contains("supplier not approved"));
    }

    private async Task<SaleOrder> AddSaleOrderAsync(string status)
    {
        var so = new SaleOrder { OrganizationId = _org, SoNumber = "SO-" + Guid.NewGuid().ToString("N")[..6], PartnerId = Guid.NewGuid(), Status = status };
        so.Lines.Add(new SaleOrderLine { OrganizationId = _org, VariantUuid = Guid.NewGuid(), Quantity = 1m });
        _db.SaleOrders.Add(so);
        await _db.SaveChangesAsync();
        return so;
    }

    private async Task<PurchaseOrder> AddPurchaseOrderAsync(string status)
    {
        var po = new PurchaseOrder { UUID = Guid.NewGuid(), OrganizationId = _org, PoNumber = "PO-" + Guid.NewGuid().ToString("N")[..6],
            SupplierId = Guid.NewGuid(), SupplierName = "Demo vendor", Status = status };
        _db.PurchaseOrders.Add(po);
        await _db.SaveChangesAsync();
        _db.PurchaseOrderLines.Add(new PurchaseOrderLine { UUID = Guid.NewGuid(), OrganizationId = _org, PurchaseOrderId = po.Id,
            VariantUuid = Guid.NewGuid(), ItemDescription = "Line", Quantity = 1m, UnitPrice = 5m });
        await _db.SaveChangesAsync();
        return po;
    }

    [Fact]
    public async Task Cleanup_removes_draft_documents_outright_and_keeps_ones_that_moved_on()
    {
        var draftSo = await AddSaleOrderAsync("DRAFT");
        var confirmedSo = await AddSaleOrderAsync("CONFIRMED");
        var draftPo = await AddPurchaseOrderAsync("DRAFT");
        var sentPo = await AddPurchaseOrderAsync("SENT");

        var kept = await Contributor().DeleteAsync(
        [
            new("SaleOrder", draftSo.UUID.ToString()), new("SaleOrder", confirmedSo.UUID.ToString()),
            new("PurchaseOrder", draftPo.UUID.ToString()), new("PurchaseOrder", sentPo.UUID.ToString()),
        ]);

        kept.Where(r => r.EntityType != "Note").Should().BeEquivalentTo(new[]
        {
            new DemoRecordRef("SaleOrder", confirmedSo.UUID.ToString()), new DemoRecordRef("PurchaseOrder", sentPo.UUID.ToString())
        });
        kept.Count(r => r.EntityType == "Note").Should().Be(2);

        // Hard-deleted, lines included: the supplier and variant reference checkers count soft-deleted POs too.
        (await _db.SaleOrders.IgnoreQueryFilters().AnyAsync(o => o.UUID == draftSo.UUID)).Should().BeFalse();
        (await _db.SaleOrderLines.IgnoreQueryFilters().AnyAsync(l => l.SaleOrderId == draftSo.Id)).Should().BeFalse();
        (await _db.PurchaseOrders.IgnoreQueryFilters().AnyAsync(p => p.UUID == draftPo.UUID)).Should().BeFalse();
        (await _db.PurchaseOrderLines.IgnoreQueryFilters().AnyAsync(l => l.PurchaseOrderId == draftPo.Id)).Should().BeFalse();
        (await _db.PurchaseOrderLines.IgnoreQueryFilters().AnyAsync(l => l.PurchaseOrderId == sentPo.Id)).Should().BeTrue();
    }

    [Fact]
    public async Task Signal_ignores_demo_and_deleted_documents()
    {
        var demoSo = await AddSaleOrderAsync("DRAFT");
        var demoPo = await AddPurchaseOrderAsync("DRAFT");
        var deletedSo = await AddSaleOrderAsync("DRAFT");
        deletedSo.IsDeleted = true;
        var deletedPo = await AddPurchaseOrderAsync("DRAFT");
        deletedPo.IsDelete = true;
        await _db.SaveChangesAsync();
        var signal = new DemandOnboardingSignal(_db);
        var demo = new HashSet<Guid> { demoSo.UUID, demoPo.UUID };

        (await signal.CompletedAsync(demo)).Should().BeEmpty();

        await AddSaleOrderAsync("DRAFT");
        (await signal.CompletedAsync(demo)).Should().BeEquivalentTo([OnboardingStepCodes.CreateSo]);

        await AddPurchaseOrderAsync("DRAFT");
        (await signal.CompletedAsync(demo)).Should().BeEquivalentTo([OnboardingStepCodes.CreateSo, OnboardingStepCodes.CreatePo]);
    }
}
