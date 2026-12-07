using FluentAssertions;
using SMS.Integration.Tests.GeneralLedger;
using SMS.Integration.Tests.SapAlignment;
using Xunit;

namespace SMS.Integration.Tests.Onboarding;

/// <summary>
/// A51 P5 — the MANUFACTURING / SERVICES / RETAIL packs on the real host (LocalDB): creating an organization for PK + the industry
/// seeds exactly the pack's accounts, categories and warehouse zones, the industry-specific accounts exist, and applying again adds nothing.
/// <para>Run alone: <c>dotnet test tests\SMS.Integration.Tests --filter FullyQualifiedName~Onboarding.OnboardingIndustryPacksE2ETests</c>.</para>
/// </summary>
public sealed class OnboardingIndustryPacksE2ETests : IClassFixture<SapWebApplicationFactory>
{
    private readonly SapKit _root;
    private readonly SapWebApplicationFactory _f;

    public OnboardingIndustryPacksE2ETests(SapWebApplicationFactory factory)
    {
        _f = factory;
        _f.ShouldBeOnLocalDb();
        _root = new SapKit(factory, "A51I");
    }

    private Task<Api> Create(string industry)
    {
        var tag = Guid.NewGuid().ToString("N");
        return _root.Post("/api/system/organizations", new
        {
            OrgCode = $"I{tag}"[..10].ToUpperInvariant(), OrgName = $"{_root.Marker} {tag}"[..30], Plan = "ENTERPRISE",
            CountryCode = "PK", IndustryType = industry,
            AdminFirstName = "Industry", AdminLastName = "Admin", AdminEmail = $"a51i-{tag}@a51-qa.test"
        });
    }

    [Fact]
    public async Task Export_all_then_import_it_back_is_a_clean_no_op_and_an_invalid_record_is_refused_per_record()
    {
        var export = await _root.Get($"{Ob.Defaults}/export");
        export.Status.Should().Be(System.Net.HttpStatusCode.OK, export.ToString());
        var defaults = export.Body.GetProperty("defaults");
        var items = defaults.EnumerateArray().ToList();
        items.Should().Contain(d => d.S("countryCode") == "PK" && d.S("industryType") == "MANUFACTURING" && d.S("dataCategory") == "COA");
        items.Should().OnlyContain(d => d.S("industryType") == d.S("industryType")!.ToUpperInvariant(), "exported in the master's upper-case form");

        // Dry run of the whole export: nothing created, nothing changed, and nothing written.
        var dry = await _root.Ok(_root.Post($"{Ob.Defaults}/import?dryRun=true", new { format = "sms-setup-defaults", defaults }), "dry-run import of the export");
        dry.B("dryRun").Should().BeTrue();
        (dry.I("created"), dry.I("updated"), dry.I("invalid")).Should().Be((0, 0, 0));
        dry.I("unchanged").Should().Be(items.Count);

        // A new key is created on a real import, with a dry run first writing nothing.
        var one = new[] { new { countryCode = "PK", industryType = "qa_p5", dataCategory = "PRODUCT_CATEGORIES", displayName = "P5 QA",
                                payload = new { categories = new[] { new { code = "A", name = "Alpha" } } } } };
        var before = (await _root.Get($"{Ob.Defaults}?industry=QA_P5")).Result.GetArrayLength();
        await _root.Ok(_root.Post($"{Ob.Defaults}/import?dryRun=true", new { defaults = one }), "dry run");
        (await _root.Get($"{Ob.Defaults}?industry=QA_P5")).Result.GetArrayLength().Should().Be(before);
        var real = await _root.Ok(_root.Post($"{Ob.Defaults}/import", new { defaults = one }), "import");
        real.I("created").Should().Be(1);
        var row = (await _root.Get($"{Ob.Defaults}?industry=qa_p5")).Result.EnumerateArray().Single();
        row.S("industryType").Should().Be("QA_P5", "stored in the normalised form");

        // One invalid record: 400, the per-record report, and the valid record next to it is not written either.
        var mixed = new object[]
        {
            new { countryCode = "PK", industryType = "QA_P5B", dataCategory = "PRODUCT_CATEGORIES", payload = new { categories = new[] { new { code = "B", name = "Beta" } } } },
            new { countryCode = "PK", industryType = "QA_P5C", dataCategory = "PRODUCT_CATEGORIES", payload = new { categories = new object[0] } }
        };
        var bad = await _root.Post($"{Ob.Defaults}/import", new { defaults = mixed });
        bad.Status.Should().Be(System.Net.HttpStatusCode.BadRequest, bad.ToString());
        bad.Result.GetProperty("errors").EnumerateArray().Single().I("index").Should().Be(1);
        (await _root.Get($"{Ob.Defaults}?industry=QA_P5B")).Result.GetArrayLength().Should().Be(0);
    }

    // accounts (groups + leaves) / categories + sub-categories / warehouse + zones, as authored in Packs/PK_<industry>.
    [Theory]
    [InlineData("MANUFACTURING", 121, 10, 5, "1134", "5115")]
    [InlineData("SERVICES", 113, 9, 2, "1125", "5115")]
    [InlineData("RETAIL", 119, 11, 4, "1116", "5239")]
    public async Task Creating_an_org_seeds_the_industry_pack_once(string industry, int accounts, int categories, int warehouseRows, string specialAccount, string specialAccount2)
    {
        var created = await _root.Ok(Create(industry), $"create PK + {industry}");
        var orgId = created.G("organizationId");
        created.P("defaults").B("attempted").Should().BeTrue(J.Short(created.P("defaults")));
        var defaults = await _root.WaitForDefaultsAsync(orgId); // A51 P7: the apply runs in the background
        defaults.S("status").Should().Be("Completed", J.Short(defaults));

        var owned = await _f.OwnedCountsAsync(orgId);
        owned["COA"].Should().Be(accounts, J.Short(defaults));
        owned["PRODUCT_CATEGORIES"].Should().Be(categories);
        owned["WAREHOUSE"].Should().Be(warehouseRows);
        foreach (var code in new[] { specialAccount, specialAccount2 })
            (await _f.CountAsync("SELECT COUNT(*) FROM finance.ChartOfAccounts WHERE OrganizationId = @o AND AccountCode = @c", ("@o", orgId), ("@c", code)))
                .Should().Be(1, $"account {code} of the {industry} chart");

        // The 16 accounting defaults are assigned in every industry chart.
        (await _f.CountAsync("SELECT COUNT(*) FROM finance.AccountingDefaults WHERE OrganizationId = @o AND AccountId IS NOT NULL", ("@o", orgId))).Should().Be(16);

        // Applying again through the engine (the org admin's wizard re-run) adds nothing.
        var email = await _f.QueryAsync("SELECT TOP 1 Email FROM auth.UserAccounts WHERE OrganizationId = @o", ("@o", orgId));
        var addr = (string)email[0]["Email"]!;
        await _f.SetPasswordAsync(addr, "A51Qa@12345!");
        await _f.ExecuteAsync("UPDATE auth.UserAccounts SET IsActive = 1 WHERE Email = @e", ("@e", addr));
        var k = new SapKit(_f, "A51J", _f.CreateBearerClient(await _f.LoginAsync(addr, "A51Qa@12345!")));
        await k.Ok(k.Apply("PK", industry, wizardInputs: new Dictionary<string, object>()), "re-apply with no wizard input (the pack's own default warehouse)");
        var after = await _f.OwnedCountsAsync(orgId);
        foreach (var cat in new[] { "COA", "PRODUCT_CATEGORIES", "WAREHOUSE", "TAX" })
            after[cat].Should().Be(owned[cat], cat);
    }
}
