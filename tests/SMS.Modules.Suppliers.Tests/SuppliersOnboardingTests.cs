using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Moq;
using SMS.Modules.Demand.Data;
using SMS.Modules.Demand.Domain;
using SMS.Modules.Suppliers.Data;
using SMS.Modules.Suppliers.Domain;
using SMS.Modules.Suppliers.Models;
using SMS.Modules.Suppliers.Onboarding;
using SMS.Modules.Suppliers.Services;
using SMS.Shared.Common;
using SMS.Shared.Onboarding;
using Xunit;

namespace SMS.Modules.Suppliers.Tests;

/// <summary>A50 D-27 / D-28: the demo customers and vendors, their cleanup, and the ADD_CUSTOMER / ADD_SUPPLIER signal.</summary>
public sealed class SuppliersOnboardingTests
{
    private readonly SuppliersDbContext _db;
    private readonly StaticTenantContext _tenant;
    private readonly DemandDbContext _demand;
    private readonly Mock<ICustomerService> _customers = new();
    private readonly Mock<ISuppliersService> _suppliers = new();
    private readonly Mock<IBusinessPartnerService> _partners = new();

    public SuppliersOnboardingTests()
    {
        (_db, _tenant, _) = SuppliersTestDb.New();
        _demand = new DemandDbContext(new DbContextOptionsBuilder<DemandDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options, _tenant);
        _customers.Setup(c => c.CreateAsync(It.IsAny<CustomerUpsert>(), It.IsAny<int>(), It.IsAny<CancellationToken>())).ReturnsAsync(() => Guid.NewGuid());
        _suppliers.Setup(s => s.CreateSupplierAsync(It.IsAny<CreateSupplierRequest>(), It.IsAny<int>())).ReturnsAsync(() => Guid.NewGuid());
        _suppliers.Setup(s => s.ApproveSupplierAsync(It.IsAny<Guid>(), It.IsAny<int>())).ReturnsAsync((true, Guid.Empty, 0));
        _partners.Setup(p => p.DeleteAsync(It.IsAny<Guid>(), It.IsAny<int>())).ReturnsAsync(true);
    }

    private SuppliersSampleDataContributor Contributor() =>
        new(_db, _customers.Object, _suppliers.Object, _partners.Object, _demand, finance: null);

    private async Task<Guid> AddPartnerAsync(string name, bool customer, bool vendor = false, bool system = false, bool deleted = false)
    {
        var uuid = Guid.NewGuid();
        _db.BusinessPartners.Add(new BusinessPartner
        {
            UUID = uuid, OrganizationId = _tenant.OrganizationId, SupplierName = name, SupplierCode = "C-" + name,
            IsCustomer = customer, IsVendor = vendor, IsSystem = system, IsDelete = deleted, IsActive = true, Status = "ACTIVE"
        });
        if (system) _db.BusinessPartners.Local.Single(p => p.UUID == uuid).CustomerType = "WALK_IN";
        await _db.SaveChangesAsync();
        return uuid;
    }

    [Fact]
    public async Task Load_creates_five_customers_and_three_approved_vendors_named_demo()
    {
        var refs = await Contributor().CreateAsync([]);

        refs.Count(r => r.EntityType == SuppliersSampleDataContributor.CustomerType).Should().Be(5);
        refs.Count(r => r.EntityType == SuppliersSampleDataContributor.VendorType).Should().Be(3);
        refs.Should().NotContain(r => r.EntityType == SuppliersSampleDataContributor.NoteType);
        _customers.Verify(c => c.CreateAsync(It.Is<CustomerUpsert>(u => u.Name!.EndsWith(" (Demo)")), It.IsAny<int>(), It.IsAny<CancellationToken>()), Times.Exactly(5));
        _suppliers.Verify(s => s.ApproveSupplierAsync(It.IsAny<Guid>(), It.IsAny<int>()), Times.Exactly(3));
        (await Contributor().PreviewAsync()).Counts.Should().BeEquivalentTo(new Dictionary<string, int> { ["Customer"] = 5, ["Vendor"] = 3 });
    }

    [Fact]
    public async Task A_record_that_fails_is_skipped_with_a_note()
    {
        _customers.SetupSequence(c => c.CreateAsync(It.IsAny<CustomerUpsert>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("name taken"))
            .ReturnsAsync(Guid.NewGuid()).ReturnsAsync(Guid.NewGuid()).ReturnsAsync(Guid.NewGuid()).ReturnsAsync(Guid.NewGuid());

        var refs = await Contributor().CreateAsync([]);

        refs.Count(r => r.EntityType == SuppliersSampleDataContributor.CustomerType).Should().Be(4);
        refs.Should().ContainSingle(r => r.EntityType == SuppliersSampleDataContributor.NoteType).Which.EntityRef.Should().Contain("name taken");
    }

    [Fact]
    public async Task Cleanup_keeps_a_customer_a_sale_order_uses_and_deletes_the_rest()
    {
        var used = await AddPartnerAsync("Acme", customer: true);
        var free = await AddPartnerAsync("Cedar", customer: true);
        _demand.SaleOrders.Add(new SaleOrder { OrganizationId = _tenant.OrganizationId, SoNumber = "SO-2026-00001", PartnerId = used });
        await _demand.SaveChangesAsync();

        var kept = await Contributor().DeleteAsync([new("Customer", used.ToString()), new("Customer", free.ToString())]);

        kept.Should().Contain(new DemoRecordRef("Customer", used.ToString()));
        kept.Should().Contain(r => r.EntityType == "Note" && r.EntityRef.Contains("SO-2026-00001"));
        _partners.Verify(p => p.DeleteAsync(free, It.IsAny<int>()), Times.Once);
        _partners.Verify(p => p.DeleteAsync(used, It.IsAny<int>()), Times.Never);
    }

    [Fact]
    public async Task Cleanup_keeps_a_vendor_the_delete_refuses()
    {
        var vendor = await AddPartnerAsync("GlobalSupply", customer: false, vendor: true);
        _partners.Setup(p => p.DeleteAsync(vendor, It.IsAny<int>())).ThrowsAsync(new InvalidOperationException("it is used by a purchase order"));

        var kept = await Contributor().DeleteAsync([new("Vendor", vendor.ToString())]);

        kept.Should().Contain(new DemoRecordRef("Vendor", vendor.ToString()));
        kept.Should().Contain(r => r.EntityType == "Note" && r.EntityRef.Contains("purchase order"));
    }

    [Fact]
    public async Task Cleanup_skips_a_partner_that_is_already_gone()
    {
        var deleted = await AddPartnerAsync("Gone", customer: true, deleted: true);

        var kept = await Contributor().DeleteAsync([new("Customer", deleted.ToString()), new("Customer", Guid.NewGuid().ToString())]);

        kept.Should().BeEmpty();
        _partners.Verify(p => p.DeleteAsync(It.IsAny<Guid>(), It.IsAny<int>()), Times.Never);
    }

    [Fact]
    public async Task Signal_ignores_demo_records_the_walk_in_customer_and_deleted_partners()
    {
        var demoCustomer = await AddPartnerAsync("Demo customer", customer: true);
        var demoVendor = await AddPartnerAsync("Demo vendor", customer: false, vendor: true);
        await AddPartnerAsync("Walk-in", customer: true, system: true);
        await AddPartnerAsync("Deleted", customer: true, vendor: true, deleted: true);
        var signal = new SuppliersOnboardingSignal(_db);

        (await signal.CompletedAsync(new HashSet<Guid> { demoCustomer, demoVendor })).Should().BeEmpty();

        await AddPartnerAsync("Real customer", customer: true);
        (await signal.CompletedAsync(new HashSet<Guid> { demoCustomer, demoVendor })).Should().BeEquivalentTo([OnboardingStepCodes.AddCustomer]);

        await AddPartnerAsync("Real vendor", customer: false, vendor: true);
        (await signal.CompletedAsync(new HashSet<Guid> { demoCustomer, demoVendor }))
            .Should().BeEquivalentTo([OnboardingStepCodes.AddCustomer, OnboardingStepCodes.AddSupplier]);
    }
}
