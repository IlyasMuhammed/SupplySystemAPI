using System.Text.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Moq;
using SMS.Modules.Demand.Data;
using SMS.Modules.Finance.Data;
using SMS.Modules.Finance.Domain;
using SMS.Modules.Finance.Onboarding;
using SMS.Modules.Lookups.Models;
using SMS.Modules.Lookups.Services;
using SMS.Shared.Common;
using SMS.Shared.Exceptions;
using SMS.Shared.Onboarding;
using Xunit;

namespace SMS.Modules.Finance.Tests.Onboarding;

/// <summary>A50 SEED-FIN — one in-memory store, a global currency catalog and payment term list, per-org desks.</summary>
internal sealed class SeedWorld
{
    public string DbName { get; } = Guid.NewGuid().ToString();
    public static readonly Guid Pkr = Guid.NewGuid(), Usd = Guid.NewGuid(), Aed = Guid.NewGuid();

    public List<CurrencyModel> Catalog { get; } =
    [
        new() { Id = Pkr, Code = "PKR", Name = "Pakistani Rupee", Symbol = "Rs" },
        new() { Id = Usd, Code = "USD", Name = "US Dollar", Symbol = "$" },
        new() { Id = Aed, Code = "AED", Name = "UAE Dirham", Symbol = "AED" },
    ];
    public List<PaymentTermModel> GlobalTerms { get; } = [new() { Id = Guid.NewGuid(), Name = "Net 30", Days = 30 }];
    public FakeBaseSetter Bases { get; } = new();
    public List<ITaxCodeReferenceChecker> TaxCheckers { get; } = [];

    public FinanceDbContext Finance(Guid org) =>
        new(new DbContextOptionsBuilder<FinanceDbContext>().UseInMemoryDatabase(DbName).Options, new StaticTenantContext { OrganizationId = org });

    public DemandDbContext Demand(Guid org) =>
        new(new DbContextOptionsBuilder<DemandDbContext>().UseInMemoryDatabase(DbName).Options, new StaticTenantContext { OrganizationId = org });

    public ILookupsService Lookups()
    {
        var m = new Mock<ILookupsService>();
        m.Setup(l => l.GetCurrencies()).Returns(() => Catalog.ToList());
        m.Setup(l => l.CreateCurrency(It.IsAny<CreateCurrencyRequest>())).Returns((CreateCurrencyRequest r) =>
        {
            var id = Guid.NewGuid();
            Catalog.Add(new CurrencyModel { Id = id, Code = r.Code, Name = r.Name, Symbol = r.Symbol });
            return id;
        });
        m.Setup(l => l.GetPaymentTerms()).Returns(() => GlobalTerms.ToList());
        m.Setup(l => l.CreatePaymentTerms(It.IsAny<CreatePaymentTermRequest>())).Returns((CreatePaymentTermRequest r) =>
        {
            var id = Guid.NewGuid();
            GlobalTerms.Add(new PaymentTermModel { Id = id, Name = r.Name, Days = r.Days });
            return id;
        });
        return m.Object;
    }

    public CurrencySetupSeeder Currency(Guid org) => new(Finance(org), Lookups(), Bases);
    public TaxSetupSeeder Tax(Guid org) => new(Finance(org), Demand(org), checkers: TaxCheckers);
    public PaymentTermsSetupSeeder Terms(Guid org) => new(Finance(org), Lookups());

    public static JsonElement Json(string json) => JsonDocument.Parse(json).RootElement.Clone();

    public static SetupSeedContext Ctx(SetupApplyResult? previous = null, bool overrideOf = false, JsonElement? defaults = null) => new()
    {
        UserId = 7, Version = 1, AlreadySeeded = previous?.Seeded ?? [], PayloadIsOverride = overrideOf, DefaultPayload = defaults,
    };
}

internal sealed class FakeBaseSetter : IOrganizationBaseCurrencySetter
{
    public List<(Guid Org, Guid Currency)> Calls { get; } = [];
    public string? Refuse { get; set; }

    public Task<BaseCurrencySetResult> TrySetAllBasesAsync(Guid organizationId, Guid currencyId, int? userId, CancellationToken ct = default)
    {
        Calls.Add((organizationId, currencyId));
        return Task.FromResult(Refuse is null ? new BaseCurrencySetResult(true, null) : new BaseCurrencySetResult(false, Refuse));
    }
}

internal sealed class FakeTaxChecker : ITaxCodeReferenceChecker
{
    public HashSet<string> Codes { get; } = [];
    public Task<string?> FindCodeReferenceAsync(Guid organizationId, string code, CancellationToken ct = default) =>
        Task.FromResult(Codes.Contains(code) ? "POS orders" : null);
}

public sealed class CurrencySetupSeederTests
{
    private static readonly JsonElement Pack = SeedWorld.Json("""
        { "base": { "code": "PKR", "name": "Pakistani Rupee", "symbol": "Rs" },
          "additional": [ { "code": "USD", "name": "US Dollar", "symbol": "$" }, { "code": "AED", "name": "UAE Dirham" } ] }
        """);

    private static async Task<Guid> OrgWithAsync(SeedWorld w, params (Guid Id, string Code, bool Active)[] rows)
    {
        var org = Guid.NewGuid();
        await using var db = w.Finance(org);
        foreach (var (id, code, active) in rows)
            db.OrgCurrencies.Add(new OrgCurrency { OrganizationId = org, CurrencyId = id, Code = code, Name = code, Symbol = code, IsActive = active });
        await db.SaveChangesAsync();
        return org;
    }

    [Fact]
    public async Task First_apply_adds_and_activates_and_sets_the_base_then_a_second_apply_changes_nothing()
    {
        var w = new SeedWorld();
        var org = await OrgWithAsync(w, (SeedWorld.Pkr, "PKR", true), (SeedWorld.Usd, "USD", false));

        var preview = await w.Currency(org).PreviewAsync(Pack, SeedWorld.Ctx());
        preview.InPayload.Should().Be(3);
        preview.AlreadyPresent.Should().Be(1, "only active PKR counts");

        var first = await w.Currency(org).ApplyAsync(Pack, SeedWorld.Ctx());
        first.Created.Should().Be(1, "AED");
        first.Seeded.Should().HaveCount(3);
        first.Seeded.Single(s => s.NaturalKey == "AED").Reused.Should().BeFalse();
        w.Bases.Calls.Should().Equal((org, SeedWorld.Pkr));
        await using (var db = w.Finance(org))
            (await db.OrgCurrencies.Where(c => c.OrganizationId == org).ToListAsync()).Should().HaveCount(3).And.OnlyContain(c => c.IsActive);

        var second = await w.Currency(org).ApplyAsync(Pack, SeedWorld.Ctx(first));
        second.Created.Should().Be(0);
        second.Seeded.Should().BeEmpty();
        w.Bases.Calls.Should().HaveCount(1, "REV50-7: a re-apply never moves the base");
        second.Warnings.Should().Contain(x => x.Contains("base currency was left"));
    }

    [Fact]
    public async Task Merge_leaves_a_deactivated_currency_and_the_base_alone_while_overwrite_restores_them()
    {
        var w = new SeedWorld();
        var org = await OrgWithAsync(w, (SeedWorld.Pkr, "PKR", true));
        var first = await w.Currency(org).ApplyAsync(Pack, SeedWorld.Ctx());
        await using (var db = w.Finance(org))
        {
            (await db.OrgCurrencies.SingleAsync(c => c.OrganizationId == org && c.Code == "USD")).IsActive = false;
            await db.SaveChangesAsync();
        }

        var merge = await w.Currency(org).ResetAsync(Pack, SetupResetMode.Merge, SeedWorld.Ctx(first));
        merge.Warnings.Should().Contain(x => x.Contains("USD is inactive and was left inactive"));
        w.Bases.Calls.Should().HaveCount(1);
        (await w.Currency(org).GetStatusAsync(SeedWorld.Ctx(first))).MissingKeys.Should().Equal("USD");

        await w.Currency(org).ResetAsync(Pack, SetupResetMode.Overwrite, SeedWorld.Ctx(first));
        w.Bases.Calls.Should().HaveCount(2);
        await using var check = w.Finance(org);
        (await check.OrgCurrencies.SingleAsync(c => c.OrganizationId == org && c.Code == "USD")).IsActive.Should().BeTrue();
        (await w.Currency(org).CheckReferencesAsync(SeedWorld.Ctx(first))).ReferencedCount.Should().Be(0);
    }

    [Fact]
    public async Task A_refused_base_is_a_warning()
    {
        var w = new SeedWorld { Bases = { Refuse = "the sale base currency is in use (3 confirmed sale orders)" } };
        var org = await OrgWithAsync(w);
        var result = await w.Currency(org).ApplyAsync(Pack, SeedWorld.Ctx());
        result.Created.Should().Be(3);
        result.Warnings.Should().Contain(x => x.Contains("3 confirmed sale orders"));
    }

    [Fact]
    public async Task An_override_only_code_never_reaches_the_global_catalog()
    {
        var w = new SeedWorld();
        var org = await OrgWithAsync(w);
        var withXyz = SeedWorld.Json("""{ "base": { "code": "PKR", "name": "Rupee" }, "additional": [ { "code": "XYZ", "name": "Fake" } ] }""");

        var result = await w.Currency(org).ApplyAsync(withXyz, SeedWorld.Ctx(overrideOf: true, defaults: Pack));
        result.Warnings.Should().Contain(x => x.StartsWith("XYZ is not in the currency catalog"));
        w.Catalog.Should().NotContain(c => c.Code == "XYZ");

        var org2 = await OrgWithAsync(w);
        await w.Currency(org2).ApplyAsync(withXyz, SeedWorld.Ctx());
        w.Catalog.Should().Contain(c => c.Code == "XYZ", "a Super Admin default may add to the catalog");
    }

    [Fact]
    public void Payload_rules()
    {
        var w = new SeedWorld();
        w.Currency(Guid.NewGuid()).ValidatePayload(Pack).Should().BeEmpty();
        w.Currency(Guid.NewGuid()).ValidatePayload(SeedWorld.Json("""{ "additional": [] }""")).Should().NotBeEmpty();
        w.Currency(Guid.NewGuid()).ValidatePayload(SeedWorld.Json("""{ "base": { "code": "pk", "name": "x" }, "additional": [] }""")).Should().NotBeEmpty();
    }
}

public sealed class TaxSetupSeederTests
{
    private static readonly JsonElement Pack = SeedWorld.Json("""
        { "verified": false, "verificationNote": "Check with your tax adviser.",
          "taxCodes": [
            { "code": "GST18", "name": "Sales Tax 18%", "rate": 18, "usage": "SALES", "type": "Output", "isDefault": true },
            { "code": "GST0", "name": "Exempt", "rate": 0, "usage": "SALES", "type": "Exempt" },
            { "code": "FED16", "name": "FED 16%", "rate": 16, "usage": "SALES", "type": "Excise" },
            { "code": "WHT_G", "name": "WHT goods", "rate": 4.5, "usage": "PURCHASE", "type": "Withholding" },
            { "code": "WHT_S", "name": "WHT services", "rate": 8, "usage": "PURCHASE", "type": "Withholding" },
            { "code": "INPUT18", "name": "Input 18%", "rate": 18, "usage": "PURCHASE", "type": "Input", "isDefault": true } ] }
        """);

    private static async Task AddCodeAsync(SeedWorld w, Guid org, string code, bool isDefault = false, string usage = "SALES")
    {
        await using var db = w.Finance(org);
        db.TaxCodes.Add(new TaxCode { OrganizationId = org, Code = code, Name = code, RatePercent = 5, Usage = usage, IsDefault = isDefault });
        await db.SaveChangesAsync();
    }

    private static async Task<List<TaxCode>> CodesAsync(SeedWorld w, Guid org)
    {
        await using var db = w.Finance(org);
        return await db.TaxCodes.Where(t => t.OrganizationId == org).ToListAsync();
    }

    [Fact]
    public async Task Apply_seeds_six_with_one_default_per_usage_and_is_idempotent()
    {
        var w = new SeedWorld();
        var org = Guid.NewGuid();
        var preview = await w.Tax(org).PreviewAsync(Pack, SeedWorld.Ctx());
        preview.InPayload.Should().Be(6);
        preview.Warnings.Should().Contain("Check with your tax adviser.");

        var first = await w.Tax(org).ApplyAsync(Pack, SeedWorld.Ctx());
        first.Created.Should().Be(6);
        var codes = await CodesAsync(w, org);
        codes.Where(c => c.IsDefault).Select(c => c.Code).Should().BeEquivalentTo(["GST18", "INPUT18"]);
        codes.Single(c => c.Code == "WHT_G").RatePercent.Should().Be(4.5m);

        var second = await w.Tax(org).ApplyAsync(Pack, SeedWorld.Ctx(first));
        second.Created.Should().Be(0);
        second.Skipped.Should().Be(6);
        second.Seeded.Should().BeEmpty();
        (await CodesAsync(w, org)).Should().HaveCount(6);
    }

    [Fact]
    public async Task An_existing_default_is_kept_and_an_existing_code_is_reused_unchanged()
    {
        var w = new SeedWorld();
        var org = Guid.NewGuid();
        await AddCodeAsync(w, org, "MYVAT", isDefault: true, usage: "BOTH");
        await AddCodeAsync(w, org, "GST18");
        var result = await w.Tax(org).ApplyAsync(Pack, SeedWorld.Ctx());
        result.Created.Should().Be(5);
        result.Seeded.Single(s => s.NaturalKey == "GST18").Reused.Should().BeTrue();
        var codes = await CodesAsync(w, org);
        codes.Where(c => c.IsDefault).Select(c => c.Code).Should().Equal("MYVAT");
        codes.Single(c => c.Code == "GST18").RatePercent.Should().Be(5m, "never changed");
    }

    [Fact]
    public void Two_defaults_of_one_usage_are_invalid()
    {
        var bad = SeedWorld.Json("""
            { "verified": false, "taxCodes": [
              { "code": "A", "name": "A", "rate": 1, "usage": "SALES", "isDefault": true },
              { "code": "B", "name": "B", "rate": 2, "usage": "BOTH", "isDefault": true } ] }
            """);
        new SeedWorld().Tax(Guid.NewGuid()).ValidatePayload(bad).Should().Contain(e => e.Contains("one default per usage"));
    }

    [Fact]
    public async Task Overwrite_reverts_a_modified_seeded_code_and_keeps_custom_ones()
    {
        var w = new SeedWorld();
        var org = Guid.NewGuid();
        var first = await w.Tax(org).ApplyAsync(Pack, SeedWorld.Ctx());
        await AddCodeAsync(w, org, "CUSTOM");
        await using (var db = w.Finance(org))
        {
            (await db.TaxCodes.SingleAsync(t => t.OrganizationId == org && t.Code == "GST18")).RatePercent = 17;
            await db.SaveChangesAsync();
        }
        var status = await w.Tax(org).GetStatusAsync(SeedWorld.Ctx(first));
        status.ModifiedKeys.Should().Equal("GST18");
        status.CurrentCount.Should().Be(7);

        await w.Tax(org).ResetAsync(Pack, SetupResetMode.Overwrite, SeedWorld.Ctx(first));
        var codes = await CodesAsync(w, org);
        codes.Single(c => c.Code == "GST18").RatePercent.Should().Be(18);
        codes.Should().Contain(c => c.Code == "CUSTOM");
        (await w.Tax(org).GetStatusAsync(SeedWorld.Ctx(first))).ModifiedKeys.Should().BeEmpty();
    }

    [Fact]
    public async Task Full_on_an_unused_category_deletes_everything_and_reseeds()
    {
        var w = new SeedWorld();
        var org = Guid.NewGuid();
        var first = await w.Tax(org).ApplyAsync(Pack, SeedWorld.Ctx());
        await AddCodeAsync(w, org, "CUSTOM");
        (await w.Tax(org).CheckReferencesAsync(SeedWorld.Ctx(first))).ReferencedCount.Should().Be(0);

        var full = await w.Tax(org).ResetAsync(Pack, SetupResetMode.Full, SeedWorld.Ctx(first));
        full.Removed.Should().Be(7);
        full.Created.Should().Be(6);
        (await CodesAsync(w, org)).Select(c => c.Code).Should().NotContain("CUSTOM");
    }

    [Fact]
    public async Task Full_is_blocked_when_a_custom_code_is_on_a_document_or_held_by_POS()
    {
        var w = new SeedWorld();
        var org = Guid.NewGuid();
        var first = await w.Tax(org).ApplyAsync(Pack, SeedWorld.Ctx());
        await AddCodeAsync(w, org, "CUSTOM");
        var custom = (await CodesAsync(w, org)).Single(c => c.Code == "CUSTOM");
        await using (var db = w.Finance(org))
        {
            db.Invoices.Add(new Invoice { OrganizationId = org, InvoiceNumber = "SI-1", SupplierName = "S", TaxCodeUuid = custom.Uuid, TaxCode = "CUSTOM" });
            await db.SaveChangesAsync();
        }

        var refs = await w.Tax(org).CheckReferencesAsync(SeedWorld.Ctx(first));
        refs.ReferencedKeys.Should().Equal("CUSTOM"); // REV50-6: what Full would delete, not only seeded rows
        await FluentActions.Awaiting(() => w.Tax(org).ResetAsync(Pack, SetupResetMode.Full, SeedWorld.Ctx(first)))
            .Should().ThrowAsync<ConflictException>();

        var pos = new FakeTaxChecker { Codes = { "GST18" } };
        w.TaxCheckers.Add(pos);
        (await w.Tax(org).CheckReferencesAsync(SeedWorld.Ctx(first))).ReferencedKeys.Should().Equal("CUSTOM", "GST18"); // REV50-1
        (await CodesAsync(w, org)).Should().HaveCount(7, "nothing was deleted");
    }

    [Fact]
    public async Task Another_organization_is_untouched()
    {
        var w = new SeedWorld();
        var a = Guid.NewGuid();
        var b = Guid.NewGuid();
        await AddCodeAsync(w, b, "GST18");
        await w.Tax(a).ApplyAsync(Pack, SeedWorld.Ctx());
        (await CodesAsync(w, b)).Should().ContainSingle().Which.RatePercent.Should().Be(5m);
        (await CodesAsync(w, a)).Should().HaveCount(6);
    }
}

public sealed class PaymentTermsSetupSeederTests
{
    private static readonly JsonElement Pack = SeedWorld.Json("""
        { "terms": [
            { "code": "COD", "name": "Cash on Delivery", "netDays": 0, "discountPercent": 0, "discountDays": 0 },
            { "code": "NET15", "name": "Net 15", "netDays": 15, "discountPercent": 0, "discountDays": 0 },
            { "code": "NET30", "name": "Net 30", "netDays": 30, "discountPercent": 0, "discountDays": 0, "isDefault": true },
            { "code": "NET60", "name": "Net 60", "netDays": 60, "discountPercent": 0, "discountDays": 0 },
            { "code": "2_10_30", "name": "2/10 Net 30", "netDays": 30, "discountPercent": 2, "discountDays": 10 } ] }
        """);

    private static async Task<List<EarlyPaymentTerm>> TermsAsync(SeedWorld w, Guid org)
    {
        await using var db = w.Finance(org);
        return await db.EarlyPaymentTerms.Where(t => t.OrganizationId == org).ToListAsync();
    }

    [Fact]
    public async Task Discount_terms_become_early_payment_terms_and_every_name_is_ensured_globally_once()
    {
        var w = new SeedWorld();
        var org = Guid.NewGuid();
        var preview = await w.Terms(org).PreviewAsync(Pack, SeedWorld.Ctx());
        preview.InPayload.Should().Be(1);

        var first = await w.Terms(org).ApplyAsync(Pack, SeedWorld.Ctx());
        first.Created.Should().Be(1);
        first.Seeded.Should().ContainSingle(s => s.NaturalKey == "2_10_30");
        (await TermsAsync(w, org)).Should().ContainSingle(t => t.DiscountPercent == 2 && t.DiscountDays == 10 && t.NetDays == 30);
        w.GlobalTerms.Select(t => t.Name).Should().BeEquivalentTo(["Net 30", "Cash on Delivery", "Net 15", "Net 60", "2/10 Net 30"]);

        var second = await w.Terms(org).ApplyAsync(Pack, SeedWorld.Ctx(first));
        second.Created.Should().Be(0);
        w.GlobalTerms.Should().HaveCount(5, "insert-if-missing by name");
    }

    [Fact]
    public async Task An_override_only_name_is_not_written_to_the_global_list()
    {
        var w = new SeedWorld();
        var spam = SeedWorld.Json("""{ "terms": [ { "code": "X", "name": "Call 0300 for discount", "netDays": 5, "discountPercent": 0, "discountDays": 0 } ] }""");
        var result = await w.Terms(Guid.NewGuid()).ApplyAsync(spam, SeedWorld.Ctx(overrideOf: true, defaults: Pack));
        result.Warnings.Should().Contain(x => x.Contains("Call 0300"));
        w.GlobalTerms.Should().NotContain(t => t.Name == "Call 0300 for discount"); // REV50-8
    }

    [Fact]
    public async Task Overwrite_reverts_and_Full_is_blocked_by_a_vendor_using_the_term()
    {
        var w = new SeedWorld();
        var org = Guid.NewGuid();
        var first = await w.Terms(org).ApplyAsync(Pack, SeedWorld.Ctx());
        await using (var db = w.Finance(org))
        {
            (await db.EarlyPaymentTerms.SingleAsync(t => t.OrganizationId == org)).DiscountPercent = 3;
            await db.SaveChangesAsync();
        }
        (await w.Terms(org).GetStatusAsync(SeedWorld.Ctx(first))).ModifiedKeys.Should().Equal("2_10_30");
        await w.Terms(org).ResetAsync(Pack, SetupResetMode.Overwrite, SeedWorld.Ctx(first));
        (await TermsAsync(w, org)).Single().DiscountPercent.Should().Be(2);

        (await w.Terms(org).CheckReferencesAsync(SeedWorld.Ctx(first))).ReferencedCount.Should().Be(0);
        var term = (await TermsAsync(w, org)).Single();
        await using (var db = w.Finance(org))
        {
            db.PartnerFinancialProfiles.Add(new PartnerFinancialProfile
            {
                OrganizationId = org, PartnerUuid = Guid.NewGuid(), PartnerRole = ArApEnums.PartnerRole.Vendor, EarlyPaymentTermId = term.Id,
            });
            await db.SaveChangesAsync();
        }
        (await w.Terms(org).CheckReferencesAsync(SeedWorld.Ctx(first))).ReferencedKeys.Should().Equal("2_10_30");
        await FluentActions.Awaiting(() => w.Terms(org).ResetAsync(Pack, SetupResetMode.Full, SeedWorld.Ctx(first)))
            .Should().ThrowAsync<ConflictException>();
    }

    [Fact]
    public async Task Full_on_unused_terms_reseeds_and_other_orgs_are_untouched()
    {
        var w = new SeedWorld();
        var a = Guid.NewGuid();
        var b = Guid.NewGuid();
        var first = await w.Terms(a).ApplyAsync(Pack, SeedWorld.Ctx());
        await w.Terms(b).ApplyAsync(Pack, SeedWorld.Ctx());
        var full = await w.Terms(a).ResetAsync(Pack, SetupResetMode.Full, SeedWorld.Ctx(first));
        full.Removed.Should().Be(1);
        full.Created.Should().Be(1);
        (await TermsAsync(w, b)).Should().ContainSingle();
    }

    [Fact]
    public void Payload_rules()
    {
        var s = new SeedWorld().Terms(Guid.NewGuid());
        s.ValidatePayload(Pack).Should().BeEmpty();
        s.ValidatePayload(SeedWorld.Json("""{ "terms": [ { "code": "B", "name": "Bad", "netDays": 10, "discountPercent": 2, "discountDays": 10 } ] }"""))
            .Should().Contain(e => e.Contains("discountDays"));
    }
}
