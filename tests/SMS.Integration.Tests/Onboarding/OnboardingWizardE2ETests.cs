using System.Net;
using System.Text.Json;
using FluentAssertions;
using SMS.Integration.Tests.GeneralLedger;
using SMS.Integration.Tests.SapAlignment;
using Xunit;

namespace SMS.Integration.Tests.Onboarding;

/// <summary>
/// A50 (QA-50) — the setup wizard end to end on the real host (LocalDB). Each test runs in a new ENTERPRISE organization of its own,
/// created by the platform admin's real create path and driven by its org admin (ORG_ADMIN holds SETUP_WIZARD_RUN, D-8).
/// TS-50-001..004, 011..013, 025 → tests (docs/onboarding/ADDENDUM-50-ANALYSIS.md, "QA").
/// <para>Run alone: <c>dotnet test tests\SMS.Integration.Tests --filter FullyQualifiedName~Onboarding.OnboardingWizardE2ETests</c>.</para>
/// </summary>
public sealed class OnboardingWizardE2ETests : IClassFixture<SapWebApplicationFactory>
{
    private readonly SapKit _root;
    private readonly SapWebApplicationFactory _f;

    public OnboardingWizardE2ETests(SapWebApplicationFactory factory)
    {
        _f = factory;
        _f.ShouldBeOnLocalDb();
        _root = new SapKit(factory, "A50W");
    }

    // ── TS-50-001 ────────────────────────────────────────────────────────────────

    [Fact]
    public async Task New_org_starts_NotStarted_and_existing_orgs_read_Completed()
    {
        var o = await _root.NewOrgAsync("NEW");
        var state = await o.K.StateAsync();
        state.Str("setupStatus", "status").Should().Be("NotStarted", J.Short(state));
        (await _f.SetupRowAsync(o.OrgId))!["SetupStatus"].Should().Be("NotStarted", "the provisioned handler writes the row (D-6)");

        // The factory's default organization existed before A50: never redirected (D-6 backfill → Completed / LEGACY).
        var legacy = await _root.StateAsync();
        legacy.Str("setupStatus", "status").Should().Be("Completed", $"a pre-A50 organization is not sent to the wizard — {J.Short(legacy)}");
        // Every organization the host seeded at startup (the default org, SCM-DEMO, …) — i.e. all but the ones these tests create.
        foreach (var org in await _f.QueryAsync("SELECT Id, OrgCode FROM tenant.Organizations WHERE Id <> @o AND OrgName NOT LIKE 'A50W%'", ("@o", o.OrgId)))
        {
            var row = await _f.SetupRowAsync((Guid)org["Id"]!);
            if (row is not null) row["SetupStatus"].Should().Be("Completed", $"seeded organization {org["OrgCode"]} is LEGACY");
        }
        var status = await _root.Ok(_root.Get($"{Ob.Setup}/status"), "setup status");
        status.Str("setupStatus").Should().Be("Completed", "the first-login guard reads this (D-7)");
        (await o.K.Ok(o.K.Get($"{Ob.Setup}/status"), "new org status")).Str("setupStatus").Should().Be("NotStarted");
    }

    // ── TS-50-002 ────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Preview_pk_trading_shows_the_real_pack_counts()
    {
        var o = await _root.NewOrgAsync("PRV");
        var p = await o.K.PreviewOkAsync("PK", "Trading");

        p.Keys.Should().Contain(["CURRENCY", "COA", "TAX", "FISCAL", "PAYMENT_TERMS", "UOM", "PRODUCT_CATEGORIES"], "every pack category is previewed");
        var coa = p["COA"].P("preview");
        coa.Int("inPayload").Should().Be(110, "PK+Trading COA = the PK_GENERAL items (110), not the FSD's 45 (D-12)");
        coa.Int("alreadyPresent").Should().Be(0, "a new organization has no chart yet");
        p["TAX"].P("preview").Int("inPayload").Should().Be(6, "D-13: GST 18, FED 16, WHT goods, WHT services, input tax, exempt");

        foreach (var (cat, row) in p)
        {
            row.Int("version").Should().BeGreaterThanOrEqualTo(1, cat);
            row.P("resolvedFrom").Str("country", "countryCode").Should().BeOneOf(["PK", "GLOBAL"], cat);
            row.Has("payload").Should().BeTrue($"{cat}: the wizard edits the payload client-side (D-12)");
        }
        p["TAX"].P("resolvedFrom").Str("country", "countryCode").Should().Be("PK");
        p["TAX"].P("payload").B("verified").Should().BeFalse("tax packs are Unverified (D-13)");
    }

    // ── TS-50-003 / TS-50-004 ────────────────────────────────────────────────────

    [Fact]
    public async Task Apply_seeds_every_category_into_the_owning_modules_and_a_second_apply_adds_nothing()
    {
        var o = await _root.NewOrgAsync("APL");
        var k = o.K;
        var preview = await k.PreviewOkAsync("PK", "Trading");
        var before = await _f.OwnedCountsAsync(o.OrgId);

        var results = await k.ApplyOkAsync();
        foreach (var (cat, r) in results)
            r.B("ok").Should().BeTrue($"{cat} — {J.Short(r)}");

        var state = await k.StateAsync();
        state.Str("setupStatus", "status").Should().Be("Completed", J.Short(state));

        var after = await _f.OwnedCountsAsync(o.OrgId);
        var seeded = await _f.SeededCountsAsync(o.OrgId);

        // Into the owners' own tables (D-2/D-3).
        (after["TAX"] - before["TAX"]).Should().Be(preview["TAX"].P("preview").Int("inPayload"), "every PK tax code is in finance.tax_codes");
        var tax = await k.TaxCodesAsync();
        tax.Values.Should().Contain(t => t.D("ratePercent") == 18m, "GST 18% (D-13)");
        (after["COA"] - before["COA"]).Should().BeGreaterThanOrEqualTo(110, "PK_GENERAL's 110 accounts in the chart");
        (await k.AccountsAsync()).Count.Should().BeGreaterThanOrEqualTo(110);
        after["CURRENCY"].Should().BeGreaterThan(0);
        (await k.Ok(k.Get("/api/currencies"), "org currencies")).Items().Should().Contain(c => c.S("code") == "PKR" && c.B("isActive"));
        (after["PAYMENT_TERMS"] - before["PAYMENT_TERMS"]).Should().BeGreaterThanOrEqualTo(1, "the discount term 2/10 NET 30 is an EarlyPaymentTerm (D-15, D-SEED-FIN)");
        (after["PRODUCT_CATEGORIES"] - before["PRODUCT_CATEGORIES"]).Should().BeGreaterThan(0, "Inventory categories (D-17)");
        (after["DOC_NUMBERING"] - before["DOC_NUMBERING"]).Should().BeGreaterThan(0, "logistics.document_number_formats (D-19)");
        (after["WAREHOUSE"] - before["WAREHOUSE"]).Should().Be(5, "one warehouse + its four zones (D-21)");
        (await _f.CountAsync("SELECT COUNT(*) FROM inventory.Warehouses WHERE OrganizationId = @o AND Code = 'MAIN'", ("@o", o.OrgId))).Should().Be(1);
        after["DOC_TEMPLATES"].Should().BeGreaterThanOrEqualTo(6, "the six document types (D-25)");
        after["EMAIL_TEMPLATES"].Should().BeGreaterThanOrEqualTo(7, "the seven email types (D-26)");
        seeded.Should().ContainKeys("TAX", "COA", "PAYMENT_TERMS", "UOM", "PRODUCT_CATEGORIES", "DOC_NUMBERING", "ROLES", "WAREHOUSE");
        seeded["TAX"].Should().Be(6, "one provenance row per seeded tax code (D-5)");

        // One TenantSetupLog row per category, with the defaults version (BR-50-013).
        var log = await _f.SetupLogAsync(o.OrgId);
        foreach (var cat in results.Keys)
            log.Should().Contain(l => (string)l["DataCategory"]! == cat, $"{cat} logged");
        log.Where(l => (string)l["Action"]! == "Seed").Should().OnlyContain(l => Convert.ToInt32(l["DefaultsVersion"]) >= 1);

        // TS-50-004 / BR-50-004 — the same apply again changes nothing.
        await k.ApplyOkAsync();
        (await _f.OwnedCountsAsync(o.OrgId)).Should().BeEquivalentTo(after, "a second apply never duplicates");
        (await _f.SeededCountsAsync(o.OrgId)).Should().BeEquivalentTo(seeded, "no extra provenance");
    }

    // ── TS-50-011 / BR-50-005 ────────────────────────────────────────────────────

    [Fact]
    public async Task Org_a_edits_never_reach_org_b()
    {
        var a = await _root.NewOrgAsync("ISA");
        var b = await _root.NewOrgAsync("ISB");
        await a.K.ApplyOkAsync();
        await b.K.ApplyOkAsync();

        var aTax = await a.K.TaxCodesAsync();
        var gst = aTax.Values.First(t => t.D("ratePercent") == 18m);
        await a.K.Ok(a.K.UpdateTaxCode(gst, rate: 19m), "A edits GST");
        await a.K.CreateTaxCodeAsync("QA-CUSTOM", 3m, "SALES", false);

        var bTax = await b.K.TaxCodesAsync();
        bTax.Should().HaveCount(6, "B still has exactly the pack");
        bTax.Should().NotContainKey("QA-CUSTOM");
        bTax[gst.S("code")!].D("ratePercent").Should().Be(18m, "B keeps the seeded rate");

        var aDash = await a.K.DashboardAsync();
        var bDash = await b.K.DashboardAsync();
        aDash["TAX"].Int("currentCount").Should().Be(7);
        bDash["TAX"].Int("currentCount").Should().Be(6);
        bDash["TAX"].A("modifiedKeys").Should().BeEmpty("B edited nothing");
    }

    // ── TS-50-012 / BR-50-003 ────────────────────────────────────────────────────

    [Fact]
    public async Task Skip_sets_Skipped_and_applies_the_global_defaults()
    {
        var o = await _root.NewOrgAsync("SKP");
        var k = o.K;
        await k.Ok(k.Skip(), "skip the wizard");

        var state = await k.StateAsync();
        state.Str("setupStatus", "status").Should().Be("Skipped", J.Short(state));

        var tax = await k.TaxCodesAsync();
        tax.Should().ContainSingle("GLOBAL TAX = one NO TAX 0% (D-13)").Which.Value.D("ratePercent").Should().Be(0m);
        (await k.AccountsAsync()).Count.Should().Be(104, "GLOBAL COA = GLOBAL_GENERAL (104 accounts, D-12)");
        var log = await _f.SetupLogAsync(o.OrgId);
        log.Where(l => l["ResolvedCountryCode"] is string).Should()
            .OnlyContain(l => (string)l["ResolvedCountryCode"]! == "GLOBAL" && (string)l["ResolvedIndustryType"]! == "GLOBAL", "skip = GLOBAL+GLOBAL");
    }

    // ── TS-50-013 / BR-50-002 ────────────────────────────────────────────────────

    [Fact]
    public async Task Leaving_at_step_3_resumes_at_step_3()
    {
        var o = await _root.NewOrgAsync("RES");
        var k = o.K;
        await k.Ok(k.SaveStep(1, new { countryCode = "PK", industryType = "Trading" }), "step 1");
        await k.Ok(k.SaveStep(3, new { removedAccounts = new[] { "1190" }, note = "half done" }), "step 3");

        // A new session of the same admin (the admin "left and came back").
        using var again = _f.CreateBearerClient(await _f.LoginAsync(o.Email, "A37Qa@12345!"));
        var state = await k.StateAsync(again);
        state.Str("setupStatus", "status").Should().Be("InProgress", J.Short(state));
        state.Int("setupStep", "step").Should().Be(3);
        J.Short(state).Should().Contain("half done", "the step 3 draft is kept");
        J.Short(state).Should().Contain("Trading", "earlier steps' drafts are kept");
    }

    // ── TS-50-025 ────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Ae_manufacturing_resolves_through_the_fallback_chain()
    {
        var o = await _root.NewOrgAsync("FBK");
        var defaults = await _root.DefaultsAsync();
        var p = await o.K.PreviewOkAsync("AE", "Manufacturing");

        foreach (var (cat, row) in p)
        {
            var expected = Ob.ExpectedSource(defaults, "AE", "Manufacturing", cat);
            if (cat == "HRM")
            {
                // D-90: HR defaults exist for Pakistan only, so an AE organization has none — and that holds nothing back.
                expected.Should().BeNull("no HRM pack outside PK_GLOBAL");
                row.Str("status").Should().Be("NoDefaults");
                continue;
            }
            expected.Should().NotBeNull($"{cat} resolves at least to GLOBAL+GLOBAL");
            var from = row.P("resolvedFrom");
            (from.Str("country", "countryCode"), from.Str("industry", "industryType"))
                .Should().Be(expected!.Value, $"{cat}: exact → country+GLOBAL → GLOBAL+industry → GLOBAL+GLOBAL (D-4)");
        }
        // The FSD's own example: TAX from AE (country level), CoA without an AE+Manufacturing pack falls past AE+Trading.
        p["TAX"].P("resolvedFrom").Str("country", "countryCode").Should().Be("AE");
        p["TAX"].P("resolvedFrom").Str("industry", "industryType").Should().Be("GLOBAL");
        p["COA"].P("resolvedFrom").Str("industry", "industryType").Should().NotBe("Trading", "AE+Trading is never a fallback for Manufacturing");
    }

    [Fact]
    public async Task Countries_and_industries_lists()
    {
        var o = await _root.NewOrgAsync("LST");
        var countries = J.Short(await o.K.Ok(o.K.Get($"{Ob.Setup}/countries"), "countries"));
        countries.Should().Contain("PK").And.Contain("AE").And.Contain("SA");
        J.Short(await o.K.Ok(o.K.Get($"{Ob.Setup}/industries?country=PK"), "industries")).Should().Contain("Trading");
    }

    [Fact]
    public async Task A_user_without_SETUP_WIZARD_RUN_cannot_run_the_wizard()
    {
        var o = await _root.NewOrgAsync("PRM");
        var clerk = await SalesPreOrder.PreOrder.LoginWithPermissionsAsync(o.K, "clerk", "INVENTORY_VIEW");
        (await o.K.Apply("PK", "Trading", c: clerk)).ShouldBeForbidden("apply needs SETUP_WIZARD_RUN");
        (await o.K.Skip(clerk)).ShouldBeForbidden("skip needs SETUP_WIZARD_RUN");
        (await o.K.Reset("TAX", "Full", c: clerk)).ShouldBeForbidden("reset needs SETUP_WIZARD_RUN");
        (await _f.SetupRowAsync(o.OrgId))!["SetupStatus"].Should().Be("NotStarted");
    }
}
