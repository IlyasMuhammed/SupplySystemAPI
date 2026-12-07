using System.Net;
using FluentAssertions;
using SMS.Integration.Tests.GeneralLedger;
using SMS.Integration.Tests.SapAlignment;
using Xunit;

namespace SMS.Integration.Tests.Onboarding;

/// <summary>
/// A50 (QA-50) — the default-data dashboard and the three reset modes (D-3, D-5 provenance). TS-50-005..010, BR-50-006..008.
/// Each test applies PK+Trading in its own new organization first.
/// <para>Run alone: <c>dotnet test tests\SMS.Integration.Tests --filter FullyQualifiedName~Onboarding.OnboardingResetE2ETests</c>.</para>
/// </summary>
public sealed class OnboardingResetE2ETests : IClassFixture<SapWebApplicationFactory>
{
    private readonly SapKit _root;
    private readonly SapWebApplicationFactory _f;

    public OnboardingResetE2ETests(SapWebApplicationFactory factory)
    {
        _f = factory;
        _f.ShouldBeOnLocalDb();
        _root = new SapKit(factory, "A50R");
    }

    // ── TS-50-005 ────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Editing_a_seeded_account_shows_it_as_modified()
    {
        var o = await _root.NewOrgAsync("MOD");
        var k = o.K;
        await k.ApplyOkAsync();
        (await k.DashboardAsync())["COA"].A("modifiedKeys").Should().BeEmpty("nothing edited yet");

        var leaf = (await k.AccountsAsync()).Values.First(a => !a.B("isGroup") && a.B("isActive"));
        await k.Ok(k.Put($"{Gl.Chart}/{leaf.G("uuid")}", new { accountName = leaf.S("accountName") + " (renamed)", accountType = leaf.S("accountType") }),
            "rename a seeded account");

        var coa = (await k.DashboardAsync())["COA"];
        coa.A("modifiedKeys").Select(x => x.GetString()).Should().Contain(leaf.S("accountCode"), "D-5: fingerprint differs → Modified");
        coa.Int("seededCount").Should().Be(coa.Int("currentCount"), "a rename adds nothing");
    }

    // ── TS-50-006 ────────────────────────────────────────────────────────────────

    [Fact]
    public async Task A_custom_tax_code_makes_current_greater_than_seeded()
    {
        var o = await _root.NewOrgAsync("CUS");
        var k = o.K;
        await k.ApplyOkAsync();
        await k.CreateTaxCodeAsync("QA-CUST", 2.5m, "SALES", false);

        var tax = (await k.DashboardAsync())["TAX"];
        tax.Int("seededCount").Should().Be(6);
        tax.Int("currentCount").Should().Be(7, "Current > Seeded");
        (await _f.CountAsync("SELECT COUNT(*) FROM onboarding.SeededRecords WHERE OrganizationId = @o AND Category = 'TAX' AND NaturalKey = 'QA-CUST'",
            ("@o", o.OrgId))).Should().Be(0, "a custom record has no provenance");
    }

    // ── TS-50-007 ────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Merge_restores_missing_defaults_and_keeps_custom_codes()
    {
        var o = await _root.NewOrgAsync("MRG");
        var k = o.K;
        await k.ApplyOkAsync();
        await k.CreateTaxCodeAsync("QA-KEEP", 1m, "SALES", false);
        var victim = (await k.TaxCodesAsync()).Values.First(t => !t.B("isDefault") && t.S("code") != "QA-KEEP");
        // Tax codes have no delete endpoint (deactivate only); the record "went missing" outside the app.
        (await _f.ExecuteAsync("DELETE FROM finance.tax_codes WHERE Uuid = @u", ("@u", victim.G("uuid")))).Should().Be(1);
        (await k.DashboardAsync())["TAX"].A("missingKeys").Select(x => x.GetString()).Should().Contain(victim.S("code"));

        await k.Ok(k.Reset("TAX", "Merge"), "merge reset");

        var after = await k.TaxCodesAsync();
        after.Should().ContainKey(victim.S("code")!, "BR-50-007: the missing default is back");
        after.Should().ContainKey("QA-KEEP", "custom codes are kept");
        after.Should().HaveCount(7);
        (await _f.SetupLogAsync(o.OrgId)).Should().Contain(l => (string)l["DataCategory"]! == "TAX" && (string)l["Action"]! == "Merge");
    }

    // ── TS-50-008 ────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Overwrite_reverts_seeded_codes_and_keeps_custom_codes()
    {
        var o = await _root.NewOrgAsync("OVR");
        var k = o.K;
        await k.ApplyOkAsync();
        await k.CreateTaxCodeAsync("QA-KEEP", 1m, "SALES", false);
        var gst = (await k.TaxCodesAsync()).Values.First(t => t.D("ratePercent") == 18m);
        await k.Ok(k.UpdateTaxCode(gst, rate: 21m, name: "Edited GST"), "edit the seeded GST");
        (await k.DashboardAsync())["TAX"].A("modifiedKeys").Select(x => x.GetString()).Should().Contain(gst.S("code"));

        await k.Ok(k.Reset("TAX", "Overwrite"), "overwrite reset");

        var after = await k.TaxCodesAsync();
        after[gst.S("code")!].D("ratePercent").Should().Be(18m, "the seeded record is reverted to the pack");
        after.Should().ContainKey("QA-KEEP", "custom codes are kept");
        (await k.DashboardAsync())["TAX"].A("modifiedKeys").Should().BeEmpty();
        (await _f.SetupLogAsync(o.OrgId)).Should().Contain(l => (string)l["DataCategory"]! == "TAX" && (string)l["Action"]! == "Overwrite");
    }

    // ── TS-50-009 ────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Full_reset_of_an_unused_category_deletes_and_reseeds()
    {
        var o = await _root.NewOrgAsync("FUL");
        var k = o.K;
        await k.ApplyOkAsync();
        var before = await _f.QueryAsync("SELECT NaturalKey, EntityRef FROM onboarding.SeededRecords WHERE OrganizationId = @o AND Category = 'PRODUCT_CATEGORIES'",
            ("@o", o.OrgId));
        before.Should().NotBeEmpty();
        var count = (await _f.OwnedCountsAsync(o.OrgId))["PRODUCT_CATEGORIES"];

        var r = await k.Reset("PRODUCT_CATEGORIES", "Full");
        r.Status.Should().Be(HttpStatusCode.OK, r.ToString());

        (await _f.OwnedCountsAsync(o.OrgId))["PRODUCT_CATEGORIES"].Should().Be(count, "fresh data: the same pack again");
        var after = await _f.QueryAsync("SELECT NaturalKey, EntityRef, ResetCount FROM onboarding.SeededRecords WHERE OrganizationId = @o AND Category = 'PRODUCT_CATEGORIES'",
            ("@o", o.OrgId));
        after.Select(x => x["NaturalKey"]).Should().BeEquivalentTo(before.Select(x => x["NaturalKey"]));
        after.Select(x => (string)x["EntityRef"]!).Should().NotIntersectWith(before.Select(x => (string)x["EntityRef"]!), "deleted and re-created");
        (await _f.SetupLogAsync(o.OrgId)).Should().Contain(l => (string)l["DataCategory"]! == "PRODUCT_CATEGORIES" && (string)l["Action"]! == "FullReset");
    }

    // ── TS-50-010 / BR-50-006 / BR-50-008 ────────────────────────────────────────

    [Fact]
    public async Task Full_reset_of_a_used_category_is_refused_and_deletes_nothing()
    {
        var o = await _root.NewOrgAsync("USE");
        var k = o.K;
        await k.ApplyOkAsync();
        var cat = (await _f.QueryAsync("SELECT TOP 1 Id, Code FROM inventory.ProductCategories WHERE OrganizationId = @o ORDER BY Id", ("@o", o.OrgId))).Single();
        var product = await k.CreateProductAsync("Seeded-category product", 10m, 15m);
        await _f.ExecuteAsync("UPDATE inventory.Products SET CategoryId = @c WHERE Id = @p", ("@c", cat["Id"]!), ("@p", product.ProductId));
        var count = (await _f.OwnedCountsAsync(o.OrgId))["PRODUCT_CATEGORIES"];

        var refused = await k.Reset("PRODUCT_CATEGORIES", "Full");
        refused.Status.Should().Be(HttpStatusCode.Conflict, refused.ToString());
        refused.Result.Int("referencedCount").Should().BeGreaterThanOrEqualTo(1, $"the refusal names the referenced records (TS-50-010) — {refused}");
        refused.Message.Should().NotBeNullOrWhiteSpace();
        (await _f.OwnedCountsAsync(o.OrgId))["PRODUCT_CATEGORIES"].Should().Be(count, "nothing deleted");

        // Overwrite on the same category keeps the referenced record (BR-50-006: referenced data is never deleted).
        (await k.Reset("PRODUCT_CATEGORIES", "Overwrite")).Status.Should().Be(HttpStatusCode.OK);
        (await _f.CountAsync("SELECT COUNT(*) FROM inventory.ProductCategories WHERE Id = @c", ("@c", cat["Id"]!))).Should().Be(1);
    }

    [Fact]
    public async Task Full_reset_needs_confirm_and_a_valid_mode()
    {
        var o = await _root.NewOrgAsync("CNF");
        var k = o.K;
        await k.ApplyOkAsync();
        var count = (await _f.OwnedCountsAsync(o.OrgId))["UOM"];
        (await k.Reset("UOM", "Full", confirm: false)).Status.Should().Be(HttpStatusCode.BadRequest, "a Full reset must be confirmed");
        (await k.Reset("UOM", "Wipe")).Status.Should().Be(HttpStatusCode.BadRequest);
        (await k.Reset("NOPE", "Merge")).Status.Should().BeOneOf([HttpStatusCode.BadRequest, HttpStatusCode.NotFound]);
        (await _f.OwnedCountsAsync(o.OrgId))["UOM"].Should().Be(count);
    }
}
