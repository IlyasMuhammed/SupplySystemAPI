using FluentAssertions;
using SMS.Modules.Suppliers.Data;
using SMS.Modules.Suppliers.Domain;
using SMS.Modules.Suppliers.Services;
using SMS.Shared.Exceptions;
using Xunit;

namespace SMS.Modules.Suppliers.Tests;

/// <summary>Till quick-add: phone matching ignores formatting and country prefix; one phone never makes two customers.</summary>
public class PosCustomerQuickAddTests
{
    private static (PosCustomerQuickAdd Svc, SuppliersDbContext Db, Guid Org) New()
    {
        WalkInCustomerSeeder.ResetCache();
        var (db, tenant, _) = SuppliersTestDb.New();
        var customers = new CustomerService(db, new WalkInCustomerSeeder(db));
        return (new PosCustomerQuickAdd(db, customers), db, tenant.OrganizationId);
    }

    private static async Task<BusinessPartner> AddAsync(SuppliersDbContext db, Guid org, string code, string? mobile, string? phone = null,
        bool active = true, bool customer = true)
    {
        var p = new BusinessPartner
        {
            UUID = Guid.NewGuid(), OrganizationId = org, SupplierCode = code, SupplierName = "Name " + code,
            IsCustomer = customer, IsVendor = !customer, PartnerType = customer ? "CUSTOMER" : "VENDOR",
            CustomerType = customer ? CustomerTypes.Individual : null, Mobile = mobile, Phone = phone,
            Status = "ACTIVE", IsActive = active, CreatedDate = DateTime.UtcNow
        };
        db.BusinessPartners.Add(p);
        await db.SaveChangesAsync();
        return p;
    }

    [Theory]
    [InlineData("0300-5551001", "3005551001")]
    [InlineData("03005551001", "3005551001")]
    [InlineData("+92 300 5551001", "3005551001")]
    [InlineData("0092-300-5551001", "3005551001")]
    [InlineData("123456", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void Key_keeps_the_last_ten_digits_and_refuses_short_numbers(string? input, string? expected) =>
        PosCustomerQuickAdd.Key(input).Should().Be(expected);

    [Fact]
    public async Task Finds_the_customer_whatever_the_phone_formatting()
    {
        var (svc, db, org) = New();
        var c = await AddAsync(db, org, "C-1", "0300-5551001");

        foreach (var typed in new[] { "03005551001", "+92 300 5551001", "0300 555 1001", "3005551001" })
            (await svc.FindByPhoneAsync(org, typed))!.Uuid.Should().Be(c.UUID, typed);
    }

    [Fact]
    public async Task Matches_on_the_landline_field_too()
    {
        var (svc, db, org) = New();
        var c = await AddAsync(db, org, "C-1", mobile: null, phone: "042-3555-1002");
        (await svc.FindByPhoneAsync(org, "0423 5551002"))!.Uuid.Should().Be(c.UUID);
    }

    [Fact]
    public async Task Does_not_find_inactive_vendor_only_or_other_organization_records_or_a_different_number()
    {
        var (svc, db, org) = New();
        await AddAsync(db, org, "C-OFF", "0300-5551001", active: false);
        await AddAsync(db, org, "V-1", "0300-5551002", customer: false);
        await AddAsync(db, Guid.NewGuid(), "C-OTHER", "0300-5551003");
        await AddAsync(db, org, "C-2", "0300-5559999");

        (await svc.FindByPhoneAsync(org, "0300-5551001")).Should().BeNull();
        (await svc.FindByPhoneAsync(org, "0300-5551002")).Should().BeNull();
        (await svc.FindByPhoneAsync(org, "0300-5551003")).Should().BeNull();
        (await svc.FindByPhoneAsync(org, "0300-5551000")).Should().BeNull();
    }

    [Fact]
    public async Task Creates_an_individual_with_no_credit_when_the_phone_is_new()
    {
        var (svc, db, org) = New();
        var r = await svc.FindOrCreateAsync(org, "  Bilal Ahmed ", "0301-2223334", userId: 7);

        r.Created.Should().BeTrue();
        r.Customer.Name.Should().Be("Bilal Ahmed");
        r.Customer.CustomerType.Should().Be(CustomerTypes.Individual);
        r.Customer.CreditLimit.Should().Be(0m);
        r.Customer.IsActive.Should().BeTrue();
        (await svc.FindByPhoneAsync(org, "+92 301 2223334"))!.Uuid.Should().Be(r.Customer.Uuid, "the next visit finds the same customer");
    }

    [Fact]
    public async Task An_existing_phone_returns_that_customer_instead_of_a_duplicate()
    {
        var (svc, db, org) = New();
        var first = await svc.FindOrCreateAsync(org, "Bilal Ahmed", "0301-2223334", 7);
        var again = await svc.FindOrCreateAsync(org, "Somebody Else", "03012223334", 8);

        again.Created.Should().BeFalse();
        again.Customer.Uuid.Should().Be(first.Customer.Uuid);
        again.Customer.Name.Should().Be("Bilal Ahmed", "the stored name is not overwritten by a till entry");
        db.BusinessPartners.Count(p => p.IsCustomer && p.Mobile != null && p.Mobile.Contains("2223334")).Should().Be(1);
    }

    [Theory]
    [InlineData("", "0301-2223334", "Name is required")]
    [InlineData("Bilal", "12-34", "at least 7 digits")]
    [InlineData("Bilal", "", "at least 7 digits")]
    public async Task Refuses_a_missing_name_or_a_too_short_phone(string name, string phone, string message)
    {
        var (svc, _, org) = New();
        var act = () => svc.FindOrCreateAsync(org, name, phone, 7);
        (await act.Should().ThrowAsync<BadRequestException>()).WithMessage($"*{message}*");
    }
}
