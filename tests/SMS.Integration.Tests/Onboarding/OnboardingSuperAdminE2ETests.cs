using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using FluentAssertions;
using SMS.Integration.Tests.GeneralLedger;
using SMS.Integration.Tests.SapAlignment;
using Xunit;

namespace SMS.Integration.Tests.Onboarding;

/// <summary>
/// A50 (QA-50) — the Super Admin SetupDefaults store (D-4) and tenant isolation. TS-50-024 / BR-50-015, rows 353 and 354.
/// The seeded admin of the factory is the platform super admin (PLATFORM_SUPER_ADMIN).
/// <para>Run alone: <c>dotnet test tests\SMS.Integration.Tests --filter FullyQualifiedName~Onboarding.OnboardingSuperAdminE2ETests</c>.</para>
/// </summary>
public sealed class OnboardingSuperAdminE2ETests : IClassFixture<SapWebApplicationFactory>
{
    private readonly SapKit _root;
    private readonly SapWebApplicationFactory _f;

    public OnboardingSuperAdminE2ETests(SapWebApplicationFactory factory)
    {
        _f = factory;
        _f.ShouldBeOnLocalDb();
        _root = new SapKit(factory, "A50S");
    }

    private static object Body(JsonElement row, string payload) => new
    {
        displayName = row.S("displayName"), dataPayload = JsonDocument.Parse(payload).RootElement.Clone(), notes = "QA-50 edit",
        isActive = !row.Has("isActive") || row.B("isActive"),
        rowVersion = row.Has("rowVersion") ? row.S("rowVersion") : null
    };

    private async Task<JsonElement> PutPayloadAsync(JsonElement row, string payload) =>
        await _root.Ok(_root.Put($"{Ob.Defaults}/{row.G("uuid")}", Body(row, payload)), "super admin edits a default");

    // ── TS-50-024 / BR-50-015 / BR-50-013 ────────────────────────────────────────

    [Fact]
    public async Task Editing_the_pk_tax_default_reaches_only_new_organizations()
    {
        var early = await _root.NewOrgAsync("OLD");
        await early.K.ApplyOkAsync();
        var gstCode = (await early.K.TaxCodesAsync()).Values.First(t => t.D("ratePercent") == 18m).S("code")!;

        var row = await _root.DefaultAsync("PK", "Trading", "TAX");
        var v1 = row.I("version");
        var original = (await _root.PayloadAsync(row.G("uuid"))).GetRawText();
        var edited = JsonNode.Parse(original)!;
        foreach (var t in edited["taxCodes"]!.AsArray())
            if (t!["code"]!.GetValue<string>() == gstCode) t["rate"] = 17.5m;

        try
        {
            await PutPayloadAsync(row, edited.ToJsonString());
            var now = await _root.DefaultAsync("PK", "Trading", "TAX");
            now.I("version").Should().Be(v1 + 1, "a payload change bumps the version (D-4)");

            (await early.K.TaxCodesAsync())[gstCode].D("ratePercent").Should().Be(18m, "BR-50-015: an existing org keeps what it copied");

            var late = await _root.NewOrgAsync("NEWV");
            await late.K.ApplyOkAsync();
            (await late.K.TaxCodesAsync())[gstCode].D("ratePercent").Should().Be(17.5m, "a new org gets the new default");
            (await _f.SetupLogAsync(late.OrgId)).Single(l => (string)l["DataCategory"]! == "TAX" && (string)l["Action"]! == "Seed")
                ["DefaultsVersion"].Should().Be(v1 + 1, "the seed records the version it used (BR-50-013)");
            (await _f.SetupLogAsync(early.OrgId)).Single(l => (string)l["DataCategory"]! == "TAX" && (string)l["Action"]! == "Seed")
                ["DefaultsVersion"].Should().Be(v1);

            // An applied default cannot be deleted (task 033 → deactivate instead).
            var del = await _root.Delete($"{Ob.Defaults}/{now.G("uuid")}");
            del.Status.Should().Be(HttpStatusCode.Conflict, del.ToString());
        }
        finally
        {
            await PutPayloadAsync(await _root.DefaultAsync("PK", "Trading", "TAX"), original);
        }
    }

    [Fact]
    public async Task An_invalid_payload_is_refused()
    {
        var row = await _root.DefaultAsync("PK", "Trading", "TAX");
        var bad = await _root.Put($"{Ob.Defaults}/{row.G("uuid")}", Body(row, "{\"verified\":false,\"taxCodes\":[{\"code\":\"X\",\"rate\":500}]}"));
        bad.Status.Should().Be(HttpStatusCode.BadRequest, "payloads are validated against the category schema (D-4)");
        (await _root.DefaultAsync("PK", "Trading", "TAX")).I("version").Should().Be(row.I("version"));
    }

    [Fact]
    public async Task Export_lists_the_packs_and_the_seeded_packs_exist()
    {
        var all = await _root.DefaultsAsync();
        foreach (var (c, i) in new[] { ("PK", "Trading"), ("AE", "Trading"), ("SA", "Trading"), ("GLOBAL", "GLOBAL") })
            all.Should().Contain(d => d.S("countryCode") == c && string.Equals(d.S("industryType"), i, StringComparison.OrdinalIgnoreCase), $"pack {c}_{i} seeded at startup (D-4)");
        foreach (var c in new[] { "PK", "AE", "SA" })
            all.Should().Contain(d => d.S("countryCode") == c && d.S("dataCategory") == "TAX", $"{c} TAX pack");
        var export = await _root.Get($"{Ob.Defaults}/export");
        export.Status.Should().Be(HttpStatusCode.OK, export.ToString());
    }

    // ── Row 353 ──────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Org_admin_gets_403_on_every_super_admin_route()
    {
        var o = await _root.NewOrgAsync("SEC");
        var k = o.K;
        var any = (await _root.DefaultsAsync()).First();
        var u = any.G("uuid");

        (await k.Get(Ob.Defaults)).ShouldBeForbidden("list");
        (await k.Get($"{Ob.Defaults}/{u}")).ShouldBeForbidden("get");
        (await k.Post(Ob.Defaults, new { countryCode = "PK", industryType = "QA", dataCategory = "TAX", displayName = "x", dataPayload = new { } })).ShouldBeForbidden("create");
        (await k.Put($"{Ob.Defaults}/{u}", Body(any, "{}"))).ShouldBeForbidden("update");
        (await k.Delete($"{Ob.Defaults}/{u}")).ShouldBeForbidden("delete");
        (await k.Post($"{Ob.Defaults}/import", new { })).ShouldBeForbidden("import");
        (await k.Get($"{Ob.Defaults}/export")).ShouldBeForbidden("export");
        (await k.Post($"{Ob.Defaults}/{u}/publish")).ShouldBeForbidden("publish");
        (await k.Post($"{Ob.Defaults}/{u}/unpublish")).ShouldBeForbidden("unpublish");
        (await _root.Get($"{Ob.Defaults}/{u}")).Status.Should().Be(HttpStatusCode.OK, "the super admin can");
    }

    // ── Row 354 / BR-50-005 ──────────────────────────────────────────────────────

    [Fact]
    public async Task Another_orgs_setup_data_is_invisible()
    {
        var a = await _root.NewOrgAsync("VIA");
        var b = await _root.NewOrgAsync("VIB");
        await a.K.ApplyOkAsync();
        await a.K.Ok(a.K.SaveStep(2, new { secret = "only-A-knows" }), "A saves a draft");

        J.Short(await b.K.StateAsync()).Should().NotContain("only-A-knows");
        (await b.K.StateAsync()).Str("setupStatus", "status").Should().Be("NotStarted");
        var bDash = await b.K.DashboardAsync();
        bDash.Values.Should().OnlyContain(r => r.Int("seededCount") == 0, "B has applied nothing");

        var aSeeded = J.Short(await a.K.Ok(a.K.Get("/api/onboarding/seeded?category=TAX"), "A seeded"));
        var bSeeded = await b.K.Ok(b.K.Get("/api/onboarding/seeded?category=TAX"), "B seeded");
        Ob.Rows(bSeeded).Should().BeEmpty($"B never sees A's provenance — A has {aSeeded}");

        var aTemplates = Ob.Rows(await a.K.Ok(a.K.Get(Ob.DocTemplates), "A templates"));
        aTemplates.Should().NotBeEmpty();
        var bTemplates = Ob.Rows(await b.K.Ok(b.K.Get(Ob.DocTemplates), "B templates"));
        bTemplates.Select(t => t.G("uuid")).Should().NotIntersectWith(aTemplates.Select(t => t.G("uuid")));
        (await b.K.Get($"{Ob.DocTemplates}/{aTemplates[0].G("uuid")}")).Status.Should().Be(HttpStatusCode.NotFound, "A's template is not B's");
        (await b.K.Put($"{Ob.DocTemplates}/{aTemplates[0].G("uuid")}", new { name = "hijack" })).Status
            .Should().BeOneOf([HttpStatusCode.NotFound, HttpStatusCode.BadRequest]);

        var aEmails = Ob.Rows(await a.K.Ok(a.K.Get(Ob.EmailTemplates), "A emails"));
        (await b.K.Get($"{Ob.EmailTemplates}/{aEmails[0].G("uuid")}")).Status.Should().Be(HttpStatusCode.NotFound);

        // B resetting does not touch A.
        var aTax = (await _f.OwnedCountsAsync(a.OrgId))["TAX"];
        await b.K.Reset("TAX", "Full");
        (await _f.OwnedCountsAsync(a.OrgId))["TAX"].Should().Be(aTax);
    }
}
