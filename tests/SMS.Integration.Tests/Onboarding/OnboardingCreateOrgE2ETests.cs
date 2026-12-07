using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using SMS.Integration.Tests.GeneralLedger;
using SMS.Integration.Tests.SapAlignment;
using SMS.Shared.Onboarding;
using Xunit;

namespace SMS.Integration.Tests.Onboarding;

/// <summary>
/// A51 P3 — the super admin's Create Organization with country / industry / plan / timezone, on the real host (LocalDB):
/// the A50 engine runs for the NEW organization (never the super admin's own), the wizard row is pre-filled, invalid choices are 400.
/// <para>Run alone: <c>dotnet test tests\SMS.Integration.Tests --filter FullyQualifiedName~Onboarding.OnboardingCreateOrgE2ETests</c>.</para>
/// </summary>
public sealed class OnboardingCreateOrgE2ETests : IClassFixture<SapWebApplicationFactory>
{
    private readonly SapKit _root;
    private readonly SapWebApplicationFactory _f;
    private readonly Xunit.Abstractions.ITestOutputHelper _out;

    public OnboardingCreateOrgE2ETests(SapWebApplicationFactory factory, Xunit.Abstractions.ITestOutputHelper output)
    {
        _out = output;
        _f = factory;
        _f.ShouldBeOnLocalDb();
        _root = new SapKit(factory, "A51C");
    }

    private Task<Api> Create(string plan = "ENTERPRISE", string? country = null, string? industry = null, string? timeZone = null, string? planCode = null)
    {
        var tag = Guid.NewGuid().ToString("N");
        return _root.Post("/api/system/organizations", new
        {
            OrgCode = $"C{tag}"[..10].ToUpperInvariant(), OrgName = $"{_root.Marker} {tag}"[..30], Plan = plan, PlanCode = planCode,
            CountryCode = country, IndustryType = industry, TimeZone = timeZone,
            AdminFirstName = "Create", AdminLastName = "Admin", AdminEmail = $"a51c-{tag}@a51-qa.test"
        });
    }

    /// <summary>A51 P7: the apply runs in the background; polls GET defaults-status until it leaves Running (or fails the test after the timeout).</summary>
    private async Task<JsonElement> WaitForDefaultsAsync(Guid orgId, SapKit? kit = null, int timeoutSeconds = 180)
    {
        var k = kit ?? _root;
        var sw = Stopwatch.StartNew();
        while (true)
        {
            var status = await k.Ok(k.Get($"/api/system/organizations/{orgId}/defaults-status"), "defaults status");
            if (status.S("status") != "Running") return status;
            sw.Elapsed.TotalSeconds.Should().BeLessThan(timeoutSeconds, "the background apply should finish");
            await Task.Delay(250);
        }
    }

    [Fact]
    public async Task Pakistan_and_trading_create_the_org_fill_the_timezone_and_apply_the_pack_to_the_new_org_only()
    {
        var rootBefore = await _f.OwnedCountsAsync(_f.OrganizationId);

        var created = await _root.Ok(Create(country: "PK", industry: "TRADING"), "create PK + TRADING");
        var orgId = created.G("organizationId");

        // A51 P7: the response comes back before the defaults are applied; the background worker finishes them.
        created.P("defaults").S("status").Should().Be("Running");
        created.P("defaults").B("attempted").Should().BeTrue();
        created.P("defaults").A("categories").Should().BeEmpty("nothing is applied inside the create request any more");
        var finished = await WaitForDefaultsAsync(orgId);
        finished.S("status").Should().Be("Completed", J.Short(finished));
        finished.S("setupStatus").Should().Be("Completed");
        finished.A("categories").Single(c => c.S("category") == "TAX").S("status").Should().Be("Applied");
        finished.IsNull("startedAt").Should().BeFalse();
        finished.IsNull("finishedAt").Should().BeFalse();

        created.S("country").Should().Be("Pakistan");
        created.S("countryCode").Should().Be("PK");
        created.S("timeZone").Should().Be("Asia/Karachi");
        created.B("timeZoneFromCountry").Should().BeTrue();
        var defaults = finished;
        var cats = defaults.A("categories").ToDictionary(c => c.S("category")!, c => c, StringComparer.OrdinalIgnoreCase);
        cats["TAX"].S("status").Should().Be("Applied", J.Short(defaults));
        cats["TAX"].S("packLevel").Should().NotBe("None");
        defaults.S("packLevel").Should().NotBe("None");

        var row = await _f.SetupRowAsync(orgId);
        row!["CountryCode"].Should().Be("PK");
        row["IndustryType"].Should().Be("TRADING");
        row["SetupStatus"].Should().Be(defaults.S("setupStatus"), "the status endpoint reports what the engine decided");

        var owned = await _f.OwnedCountsAsync(orgId);
        owned["TAX"].Should().Be(6, "the PK tax pack (D-13)");
        owned["COA"].Should().BeGreaterThanOrEqualTo(110);

        // Nothing leaked into the super admin's own organization.
        var rootAfter = await _f.OwnedCountsAsync(_f.OrganizationId);
        rootAfter.Should().BeEquivalentTo(rootBefore);

        // The applied rows belong to the new organization.
        (await _f.CountAsync("SELECT COUNT(*) FROM tenant.Organizations WHERE Id = @o AND Country = 'Pakistan' AND TimeZone = 'Asia/Karachi'", ("@o", orgId))).Should().Be(1);
    }

    [Theory]
    [InlineData("MANUFACTURING")]
    [InlineData("SERVICES")]
    [InlineData("RETAIL")]
    public async Task An_industry_pack_answers_where_it_has_one_and_the_chain_answers_the_rest(string industry)
    {
        var created = await _root.Ok(Create(country: "PK", industry: industry), $"create PK + {industry}");

        var defaults = await WaitForDefaultsAsync(created.G("organizationId"));
        // A51 P5: PK_<industry> carries COA, PRODUCT_CATEGORIES and WAREHOUSE; the other categories still fall back.
        defaults.S("packLevel").Should().Be("Exact");
        var cats = defaults.A("categories").ToDictionary(c => c.S("category")!, c => c, StringComparer.OrdinalIgnoreCase);
        cats["TAX"].S("status").Should().Be("Applied", J.Short(defaults));
        cats["TAX"].S("packLevel").Should().Be("Country", "TAX has no industry pack, so PK + general answers");
        foreach (var own in new[] { "COA", "PRODUCT_CATEGORIES", "WAREHOUSE" })
            cats[own].S("packLevel").Should().Be("Exact", own);
        cats["ROLES"].S("packLevel").Should().Be("Global");
    }

    [Fact]
    public async Task Without_country_the_org_is_not_started_exactly_as_before()
    {
        var created = await _root.Ok(Create(), "create without country");
        var orgId = created.G("organizationId");

        created.Has("defaults").Should().BeTrue();
        created.P("defaults").ValueKind.Should().Be(JsonValueKind.Null);
        (await _f.SetupRowAsync(orgId))!["SetupStatus"].Should().Be("NotStarted");
        (await _f.SetupRowAsync(orgId))!["CountryCode"].Should().BeNull();
        (await _f.CountAsync("SELECT COUNT(*) FROM finance.tax_codes WHERE OrganizationId = @o", ("@o", orgId))).Should().Be(0);
    }

    [Fact]
    public async Task Country_only_prefills_the_wizard_and_applies_nothing()
    {
        var created = await _root.Ok(Create(country: "AE"), "create AE only");
        var orgId = created.G("organizationId");

        created.P("timeZone").GetString().Should().Be("Asia/Dubai");
        var row = await _f.SetupRowAsync(orgId);
        row!["SetupStatus"].Should().Be("NotStarted");
        row["CountryCode"].Should().Be("AE");
        (await _f.CountAsync("SELECT COUNT(*) FROM finance.tax_codes WHERE OrganizationId = @o", ("@o", orgId))).Should().Be(0);
    }

    [Fact]
    public async Task Applying_again_through_the_wizard_engine_adds_nothing()
    {
        var created = await _root.Ok(Create(country: "PK", industry: "TRADING"), "create PK + TRADING");
        var orgId = created.G("organizationId");
        (await WaitForDefaultsAsync(orgId)).S("status").Should().Be("Completed");
        var before = await _f.OwnedCountsAsync(orgId);
        var seededBefore = await _f.SeededCountsAsync(orgId);

        // The org admin's own wizard re-run (idempotent by natural key, BR-50-004).
        var email = await _f.QueryAsync("SELECT TOP 1 Email FROM auth.UserAccounts WHERE OrganizationId = @o", ("@o", orgId));
        var addr = (string)email[0]["Email"]!;
        await _f.SetPasswordAsync(addr, "A51Qa@12345!");
        await _f.ExecuteAsync("UPDATE auth.UserAccounts SET IsActive = 1 WHERE Email = @e", ("@e", addr));
        var k = new SapKit(_f, "A51R", _f.CreateBearerClient(await _f.LoginAsync(addr, "A51Qa@12345!")));
        var state = await k.StateAsync();
        state.Str("countryCode").Should().Be("PK", "the wizard opens pre-filled");
        state.Str("industryType").Should().Be("TRADING");
        await k.Ok(k.Apply("PK", "TRADING"), "re-apply");

        var after = await _f.OwnedCountsAsync(orgId);
        foreach (var cat in new[] { "TAX", "COA", "CURRENCY", "PRODUCT_CATEGORIES" })
            after[cat].Should().Be(before[cat], cat);
        (await _f.SeededCountsAsync(orgId))["TAX"].Should().Be(seededBefore["TAX"]);
    }

    [Fact]
    public async Task The_create_call_returns_fast_and_the_status_endpoint_shows_per_category_progress_until_completed()
    {
        var rootBefore = await _f.OwnedCountsAsync(_f.OrganizationId);
        var sw = Stopwatch.StartNew();
        var created = await _root.Ok(Create(country: "PK", industry: "TRADING"), "create PK + TRADING");
        var createTime = sw.Elapsed;
        var orgId = created.G("organizationId");
        created.P("defaults").S("status").Should().Be("Running");

        // Poll the way the dialog does; every poll is one cheap read. Categories turn from Pending to a result one by one.
        var seenStates = new HashSet<string>();
        JsonElement last;
        var polls = 0;
        do
        {
            last = await _root.Ok(_root.Get($"/api/system/organizations/{orgId}/defaults-status"), "defaults status");
            polls++;
            foreach (var c in last.A("categories")) seenStates.Add(c.S("status")!);
            if (last.S("status") == "Running") await Task.Delay(100);
        } while (last.S("status") == "Running" && polls < 2000);

        last.S("status").Should().Be("Completed", J.Short(last));
        last.A("categories").Select(c => c.S("category")).Should().Contain(["CURRENCY", "COA", "TAX"]);
        last.A("categories").Should().OnlyContain(c => c.S("status") != "Pending");
        seenStates.Should().Contain("Applied");
        _out.WriteLine($"create returned in {createTime.TotalMilliseconds:0} ms; {polls} poll(s) to completion");

        // The super admin's own organization was never touched by the background apply.
        (await _f.OwnedCountsAsync(_f.OrganizationId)).Should().BeEquivalentTo(rootBefore);
    }

    [Fact]
    public async Task The_defaults_status_is_for_the_super_admin_only_and_404_for_an_unknown_organization()
    {
        (await _root.Get($"/api/system/organizations/{Guid.NewGuid()}/defaults-status")).Status.Should().Be(HttpStatusCode.NotFound);
        var created = await _root.Ok(Create(country: "PK", industry: "TRADING"), "create");
        var orgId = created.G("organizationId");
        (await _f.CreateAnonymousClient().GetAsync($"/api/system/organizations/{orgId}/defaults-status")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        await WaitForDefaultsAsync(orgId);
    }

    [Fact]
    public async Task One_category_failing_in_the_background_leaves_the_setup_InProgress_and_the_wizard_finishes_it_after_a_restart()
    {
        // A second host over the same database with the UOM seeder replaced by one that throws (the last registration of a category wins).
        await using var failing = _f.WithWebHostBuilder(b => b.ConfigureTestServices(s => s.AddScoped<ISetupCategorySeeder>(_ => new ThrowingSeeder("UOM"))));
        var client = failing.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", _f.AdminAccessToken);
        var kit = new SapKit(_f, "A51F", client);

        var tag = Guid.NewGuid().ToString("N");
        var created = await kit.Ok(kit.Post("/api/system/organizations", new
        {
            OrgCode = $"F{tag}"[..10].ToUpperInvariant(), OrgName = $"A51F {tag}"[..20], Plan = "ENTERPRISE", CountryCode = "PK", IndustryType = "TRADING",
            AdminFirstName = "Fail", AdminLastName = "Admin", AdminEmail = $"a51f-{tag}@a51-qa.test"
        }), "create with a failing UOM seeder");
        var orgId = created.G("organizationId");
        created.P("defaults").S("status").Should().Be("Running");

        var status = await WaitForDefaultsAsync(orgId, kit);
        status.S("status").Should().Be("InProgress", J.Short(status));
        status.S("setupStatus").Should().Be("InProgress");
        var cats = status.A("categories").ToDictionary(c => c.S("category")!, c => c, StringComparer.OrdinalIgnoreCase);
        cats["UOM"].S("status").Should().Be("Failed");
        cats["UOM"].S("message").Should().Contain("seeder down");
        cats["CURRENCY"].S("status").Should().Be("Applied", "categories before the failure were applied and logged one by one");
        (await _f.OwnedCountsAsync(orgId))["TAX"].Should().Be(6, "TAX comes before UOM in the apply order");

        // "Restart": the main host has never heard of this job (no tracker entry). Its status is rebuilt from the durable rows,
        // then the org admin's own wizard run finishes the work; applying again is idempotent (BR-50-004).
        (await WaitForDefaultsAsync(orgId)).S("status").Should().Be("InProgress");
        var taxBefore = (await _f.OwnedCountsAsync(orgId))["TAX"];
        var email = (string)(await _f.QueryAsync("SELECT TOP 1 Email FROM auth.UserAccounts WHERE OrganizationId = @o", ("@o", orgId)))[0]["Email"]!;
        await _f.SetPasswordAsync(email, "A51Qa@12345!");
        await _f.ExecuteAsync("UPDATE auth.UserAccounts SET IsActive = 1 WHERE Email = @e", ("@e", email));
        var admin = new SapKit(_f, "A51W", _f.CreateBearerClient(await _f.LoginAsync(email, "A51Qa@12345!")));
        (await admin.StateAsync()).Str("setupStatus").Should().Be("InProgress");
        await admin.Ok(admin.Apply("PK", "TRADING"), "wizard re-apply finishes the setup");

        (await _f.OwnedCountsAsync(orgId))["TAX"].Should().Be(taxBefore);
        var done = await WaitForDefaultsAsync(orgId);
        done.S("status").Should().Be("Completed", J.Short(done));
        (await _f.OwnedCountsAsync(orgId))["UOM"].Should().BeGreaterThan(0, "the wizard seeded the category that failed in the background");
    }

    private sealed class ThrowingSeeder(string category) : ISetupCategorySeeder
    {
        public string Category => category;
        public string? RequiresModule => null;
        public IReadOnlyList<string> ValidatePayload(JsonElement payload) => [];
        public Task<SetupPreview> PreviewAsync(JsonElement payload, SetupSeedContext context, CancellationToken ct = default) => throw new InvalidOperationException("seeder down");
        public Task<SetupApplyResult> ApplyAsync(JsonElement payload, SetupSeedContext context, CancellationToken ct = default) => throw new InvalidOperationException("seeder down");
        public Task<SetupCategoryStatus> GetStatusAsync(SetupSeedContext context, CancellationToken ct = default) => throw new InvalidOperationException("seeder down");
        public Task<SetupReferenceCheck> CheckReferencesAsync(SetupSeedContext context, CancellationToken ct = default) => throw new InvalidOperationException("seeder down");
        public Task<SetupApplyResult> ResetAsync(JsonElement payload, SetupResetMode mode, SetupSeedContext context, CancellationToken ct = default) => throw new InvalidOperationException("seeder down");
    }

    [Theory]
    [InlineData("ZZ", null)]            // not in the countries master
    [InlineData("AE", "MANUFACTURING")] // AE does not offer it
    [InlineData("PK", "MINING")]        // no such industry
    [InlineData(null, "TRADING")]       // industry needs a country
    public async Task Invalid_country_or_industry_is_a_400_and_creates_nothing(string? country, string? industry)
    {
        var before = await _f.CountAsync("SELECT COUNT(*) FROM tenant.Organizations");

        var api = await Create(country: country, industry: industry);

        api.Status.Should().Be(HttpStatusCode.BadRequest, api.ToString());
        (await _f.CountAsync("SELECT COUNT(*) FROM tenant.Organizations")).Should().Be(before);
    }

    [Fact]
    public async Task An_unknown_timezone_and_an_unknown_plan_are_400()
    {
        (await Create(country: "PK", timeZone: "Mars/Olympus")).Status.Should().Be(HttpStatusCode.BadRequest);
        (await Create(plan: "GOLD")).Status.Should().Be(HttpStatusCode.BadRequest);
        var ok = await _root.Ok(Create(planCode: "standard", country: "PK", timeZone: "Asia/Dubai"), "plan code alias + explicit timezone");
        ok.S("plan").Should().Be("STANDARD");
        ok.S("timeZone").Should().Be("Asia/Dubai");
        ok.B("timeZoneFromCountry").Should().BeFalse();
    }
}
