using System.Net;
using System.Text.Json;
using FluentAssertions;
using SMS.Integration.Tests.GeneralLedger;
using SMS.Integration.Tests.ModuleRegistry;
using SMS.Integration.Tests.SapAlignment;
using Xunit;

namespace SMS.Integration.Tests.Onboarding;

/// <summary>
/// A51 P7 — on the real host (LocalDB): applying a plan to the organizations on it, Coming Soon features not licensed to new organizations,
/// country / industry / setup status on the organization list and detail, and the invitation e-mail result + e-mail health. No real mail is
/// ever sent (the e-mail senders are disarmed assembly-wide; in this host SMTP is simply not configured).
/// <para>Run alone: <c>dotnet test tests\SMS.Integration.Tests --filter FullyQualifiedName~Onboarding.A51P7TenantManagementE2ETests</c>.</para>
/// </summary>
public sealed class A51P7TenantManagementE2ETests : IClassFixture<SapWebApplicationFactory>
{
    private readonly SapKit _root;
    private readonly SapWebApplicationFactory _f;

    public A51P7TenantManagementE2ETests(SapWebApplicationFactory factory)
    {
        _f = factory;
        _f.ShouldBeOnLocalDb();
        _root = new SapKit(factory, "A51Z");
    }

    private static string Tag() => Guid.NewGuid().ToString("N");

    private Task<Api> Create(string plan = "ENTERPRISE", string? country = null, string? industry = null, string? tag = null)
    {
        tag ??= Tag();
        return _root.Post("/api/system/organizations", new
        {
            OrgCode = $"Z{tag}"[..10].ToUpperInvariant(), OrgName = $"A51Z {tag}"[..20], Plan = plan, CountryCode = country, IndustryType = industry,
            AdminFirstName = "Z", AdminLastName = "Admin", AdminEmail = $"a51z-{tag}@a51-qa.test"
        });
    }

    private async Task<List<JsonElement>> FeaturesOfAsync(Guid org) => (await _root.Ok(_root.Get($"/api/system/organizations/{org}/features"), "org features")).Items();

    private static bool Licensed(List<JsonElement> features, string code) => features.Single(f => f.S("featureCode") == code).B("isLicensed");

    // ── plans -> organizations ───────────────────────────────────────────────────

    [Fact]
    public async Task Applying_a_plan_edit_to_its_organizations_previews_then_licenses_and_writes_history_and_is_super_admin_only()
    {
        var a = await _root.OrgAsync("P7A", plan: "BASIC", currency: false);
        var other = await _root.OrgAsync("P7B", plan: "STANDARD", currency: false);
        Licensed(await FeaturesOfAsync(a.OrgId), "MODULE_FINANCE").Should().BeFalse("Basic excludes Finance");

        await _root.Ok(_root.Put("/api/system/plans/BASIC/features", new { features = new[] { new { featureCode = "MODULE_FINANCE", isIncluded = true } } }), "plan edit");
        // The edit alone changes no existing organization.
        Licensed(await FeaturesOfAsync(a.OrgId), "MODULE_FINANCE").Should().BeFalse();

        var preview = await _root.Ok(_root.Post("/api/system/plans/BASIC/apply-to-organizations", new { mode = "addOnly", dryRun = true }), "dry run");
        preview.B("dryRun").Should().BeTrue();
        var mine = preview.A("organizations").Single(o => o.G("organizationId") == a.OrgId);
        mine.A("added").Select(x => x.S("featureCode")).Should().Contain("MODULE_FINANCE");
        mine.A("removed").Should().BeEmpty();
        preview.A("organizations").Should().NotContain(o => o.G("organizationId") == other.OrgId, "only organizations on the plan");
        Licensed(await FeaturesOfAsync(a.OrgId), "MODULE_FINANCE").Should().BeFalse("a dry run writes nothing");

        var applied = await _root.Ok(_root.Post("/api/system/plans/BASIC/apply-to-organizations", new { }), "apply (addOnly is the default)");
        applied.S("mode").Should().Be("addOnly");
        applied.I("totalAdded").Should().BeGreaterThan(0);
        Licensed(await FeaturesOfAsync(a.OrgId), "MODULE_FINANCE").Should().BeTrue();
        (await _root.SuperHistoryAsync(a.OrgId)).Where(h => h.S("featureCode") == "MODULE_FINANCE").Select(h => h.S("action")).Should().Contain("LICENSED");
        Licensed(await FeaturesOfAsync(other.OrgId), "MODULE_FINANCE").Should().BeTrue("Standard already included it; it was never part of the run");

        // Super admin only; bad input.
        (await a.K.Post("/api/system/plans/BASIC/apply-to-organizations", new { })).Status.Should().BeOneOf(HttpStatusCode.Forbidden, HttpStatusCode.Unauthorized);
        (await _root.Post("/api/system/plans/NOPE/apply-to-organizations", new { })).Status.Should().Be(HttpStatusCode.NotFound);
        (await _root.Post("/api/system/plans/BASIC/apply-to-organizations", new { mode = "bogus" })).Status.Should().Be(HttpStatusCode.BadRequest);

        // Full = the organization's own "Reset to Plan Defaults": taking Finance out of the plan and applying full removes it again.
        await _root.Ok(_root.Put("/api/system/plans/BASIC/features", new { features = new[] { new { featureCode = "MODULE_FINANCE", isIncluded = false } } }), "plan edit back");
        (await _root.Ok(_root.Post("/api/system/plans/BASIC/apply-to-organizations", new { mode = "addOnly" }), "addOnly")).I("totalRemoved").Should().Be(0);
        Licensed(await FeaturesOfAsync(a.OrgId), "MODULE_FINANCE").Should().BeTrue("addOnly never removes");
        var full = await _root.Ok(_root.Post("/api/system/plans/BASIC/apply-to-organizations", new { mode = "full" }), "full");
        full.A("organizations").Single(o => o.G("organizationId") == a.OrgId).A("removed").Select(x => x.S("featureCode")).Should().Contain("MODULE_FINANCE");
        Licensed(await FeaturesOfAsync(a.OrgId), "MODULE_FINANCE").Should().BeFalse();
    }

    [Fact]
    public async Task A_new_organization_is_not_licensed_for_coming_soon_features_and_the_create_result_and_reset_say_so()
    {
        // A fresh install seeds POS and HRM as Coming Soon + hidden (A51 P2).
        var created = await _root.Ok(Create("ENTERPRISE"), "create enterprise org");
        var org = created.G("organizationId");

        var skipped = created.A("skippedFeatures").ToList();
        skipped.Should().Contain(s => s.S("featureCode") == "MODULE_POS" && s.S("reason") == "ComingSoon");
        Licensed(await FeaturesOfAsync(org), "MODULE_POS").Should().BeFalse("no licensed-but-hidden POS any more");
        Licensed(await FeaturesOfAsync(org), "MODULE_INVENTORY").Should().BeTrue();

        // Reset to plan defaults: the same rule, and the answer lists what was skipped.
        var reset = await _root.Ok(_root.Post($"/api/system/organizations/{org}/apply-plan-template"), "reset to plan defaults");
        reset.A("skipped").Should().Contain(s => s.S("featureCode") == "MODULE_POS" && s.S("reason") == "ComingSoon");
        Licensed(await FeaturesOfAsync(org), "MODULE_POS").Should().BeFalse();

        // A super admin may still license it by hand (Coming Soon only governs plan application).
        await _root.Ok(_root.Put($"/api/system/organizations/{org}/features", new { features = new[] { new { featureCode = "MODULE_POS", isEnabled = true } } }), "manual licence");
        Licensed(await FeaturesOfAsync(org), "MODULE_POS").Should().BeTrue();
        await _root.Ok(_root.Post($"/api/system/organizations/{org}/apply-plan-template"), "reset again");
        Licensed(await FeaturesOfAsync(org), "MODULE_POS").Should().BeTrue("the plan includes it and the organization holds it now, so the reset leaves it");
    }

    [Fact]
    public async Task A51P8_ticking_a_coming_soon_module_at_creation_does_not_license_it_and_the_result_reports_it()
    {
        var tag = Tag();
        var created = await _root.Ok(_root.Post("/api/system/organizations", new
        {
            OrgCode = $"Z{tag}"[..10].ToUpperInvariant(), OrgName = $"A51Z {tag}"[..20], Plan = "STANDARD",
            ModuleCodes = new[] { "MODULE_POS", "MODULE_INVENTORY" },
            AdminFirstName = "Z", AdminLastName = "Admin", AdminEmail = $"a51z-{tag}@a51-qa.test"
        }), "create with ticked POS");
        var org = created.G("organizationId");

        created.A("skippedFeatures").Should().Contain(s => s.S("featureCode") == "MODULE_POS" && s.S("reason") == "ComingSoon");
        var feats = await FeaturesOfAsync(org);
        Licensed(feats, "MODULE_POS").Should().BeFalse();
        Licensed(feats, "MODULE_INVENTORY").Should().BeTrue();
        // The manual route still works.
        await _root.Ok(_root.Put($"/api/system/organizations/{org}/features", new { features = new[] { new { featureCode = "MODULE_POS", isEnabled = true } } }), "manual licence");
        Licensed(await FeaturesOfAsync(org), "MODULE_POS").Should().BeTrue();
    }

    [Fact]
    public async Task A51P8_a_slow_mail_host_does_not_hold_the_create_call_and_the_link_is_returned()
    {
        _f.Mail.Accept = false;
        _f.Mail.Delay = TimeSpan.FromSeconds(15); // a dead SMTP host
        try
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var created = await _root.Ok(Create("BASIC"), "create with a slow mail host");
            clock.Stop();
            Console.WriteLine($"A51P8 create call with a 15 s mail delay returned in {clock.Elapsed.TotalSeconds:0.00} s");

            clock.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(8), "the call waits for the mail only up to its budget");
            var invitation = created.P("invitation");
            invitation.B("emailSent").Should().BeFalse();
            invitation.S("error").Should().Contain("still being sent");
            invitation.S("inviteLink").Should().Contain("/auth/accept-invite?token=");
        }
        finally { _f.Mail.Delay = TimeSpan.Zero; }
    }

    // ── list / detail ────────────────────────────────────────────────────────────

    [Fact]
    public async Task The_organization_list_and_detail_show_country_industry_and_setup_status_and_a_country_edit_syncs_the_code()
    {
        var created = await _root.Ok(Create("ENTERPRISE", "PK", "TRADING"), "create PK + TRADING");
        var org = created.G("organizationId");
        for (var i = 0; i < 200 && (await _root.Ok(_root.Get($"/api/system/organizations/{org}/defaults-status"), "status")).S("status") == "Running"; i++) await Task.Delay(100);
        var plain = (await _root.Ok(Create("BASIC"), "create plain")).G("organizationId");

        var list = await _root.Ok(_root.Get("/api/system/organizations?pageSize=100"), "list");
        var rows = list.A("data");
        var row = rows.Single(r => r.G("id") == org);
        (row.S("countryCode"), row.S("industryType"), row.S("setupStatus")).Should().Be(("PK", "TRADING", "Completed"));
        var plainRow = rows.Single(r => r.G("id") == plain);
        (plainRow.S("countryCode"), plainRow.S("industryType"), plainRow.S("setupStatus")).Should().Be((null, null, "NotStarted"));

        var detail = await _root.Ok(_root.Get($"/api/system/organizations/{org}"), "detail");
        (detail.S("countryCode"), detail.S("industryType"), detail.S("setupStatus"), detail.S("country")).Should().Be(("PK", "TRADING", "Completed", "Pakistan"));

        // Editing the country NAME keeps the stored code in sync through the countries master and re-runs nothing.
        var seededBefore = await _f.SeededCountsAsync(org);
        await _root.Ok(_root.Put($"/api/system/organizations/{org}", new { orgName = detail.S("orgName"), country = "United Arab Emirates", timeZone = "Asia/Dubai" }), "edit country");
        var after = await _root.Ok(_root.Get($"/api/system/organizations/{org}"), "detail after");
        (after.S("countryCode"), after.S("industryType"), after.S("setupStatus"), after.S("country")).Should().Be(("AE", "TRADING", "Completed", "United Arab Emirates"));
        (await _f.SeededCountsAsync(org)).Should().BeEquivalentTo(seededBefore, "changing the country later does not re-run default data");
    }

    // ── invitation e-mail ────────────────────────────────────────────────────────

    [Fact]
    public async Task The_create_result_says_the_invitation_was_not_sent_and_hands_the_link_to_the_super_admin_only()
    {
        var tag = Tag();
        var created = await _root.Ok(Create("BASIC", tag: tag), "create");

        // The test host's mail is disarmed (the sender address is not an address, see NoRealMail): the send FAILS, the Super Admin is
        // told so, and gets the link to hand over. Nothing leaves the machine.
        var invitation = created.P("invitation");
        invitation.B("emailSent").Should().BeFalse(J.Short(invitation));
        invitation.S("error").Should().NotBeNullOrWhiteSpace();
        invitation.S("adminEmail").Should().Be($"a51z-{tag}@a51-qa.test");
        var link = invitation.S("inviteLink")!;
        link.Should().Contain("/auth/accept-invite?token=");
        var token = link[(link.IndexOf("token=", StringComparison.Ordinal) + 6)..];
        (await _f.CountAsync("SELECT COUNT(*) FROM auth.UserAccounts WHERE InviteToken = @t AND InviteTokenExpiresAt > SYSUTCDATETIME()", ("@t", token))).Should().Be(1, "the link carries the account's real token");
        _f.Mail.To($"a51z-{tag}@a51-qa.test").Should().ContainSingle("the invitation was sent once, through the checked path").Which.Body.Should().Contain(token);
    }

    [Fact]
    public async Task Resend_invitation_issues_a_fresh_token_reports_the_result_and_refuses_set_up_accounts_and_non_super_admins()
    {
        var o = await _root.OrgAsync("P7R", currency: false);
        var tag = Tag();
        var created = await _root.Ok(Create("BASIC", tag: tag), "create");
        var org = created.G("organizationId");
        var users = await _root.Ok(_root.Get($"/api/system/organizations/{org}/users"), "org users");
        var admin = users.Items().Single(u => u.S("email") == $"a51z-{tag}@a51-qa.test");
        admin.B("invitePending").Should().BeTrue();
        var oldToken = await _f.QueryAsync("SELECT InviteToken FROM auth.UserAccounts WHERE UserID = @u", ("@u", admin.I("userId")));

        var resent = await _root.Ok(_root.Post($"/api/system/organizations/{org}/users/{admin.I("userId")}/resend-invitation", new { }), "resend");

        resent.B("emailSent").Should().BeFalse(J.Short(resent));
        resent.S("error").Should().NotBeNullOrWhiteSpace();
        var link = resent.S("inviteLink")!;
        link.Should().Contain("/auth/accept-invite?token=");
        link.Should().NotContain((string)oldToken[0]["InviteToken"]!, "the old link stops working");
        resent.P("user").B("invitePending").Should().BeTrue();

        // A corrected address is saved and gets its own link; a bad or taken one is a 400.
        (await _root.Post($"/api/system/organizations/{org}/users/{admin.I("userId")}/resend-invitation", new { email = "nope" })).Status.Should().Be(HttpStatusCode.BadRequest);
        var fixedAddr = $"fixed-{tag}@a51-qa.test";
        (await _root.Ok(_root.Post($"/api/system/organizations/{org}/users/{admin.I("userId")}/resend-invitation", new { email = fixedAddr }), "resend corrected")).P("user").S("email").Should().Be(fixedAddr);

        // The organization's own admin (not a super admin) cannot use it; neither can anonymous callers.
        (await o.K.Post($"/api/system/organizations/{org}/users/{admin.I("userId")}/resend-invitation", new { })).Status.Should().BeOneOf(HttpStatusCode.Forbidden, HttpStatusCode.Unauthorized);
        (await _f.CreateAnonymousClient().PostAsync($"/api/system/organizations/{org}/users/{admin.I("userId")}/resend-invitation", new StringContent("{}", System.Text.Encoding.UTF8, "application/json")))
            .StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        // An account that already set its password is refused.
        await _f.SetPasswordAsync(fixedAddr, "A51Qa@12345!");
        await _f.ExecuteAsync("UPDATE auth.UserAccounts SET IsActive = 1, InviteToken = NULL WHERE Email = @e", ("@e", fixedAddr));
        (await _root.Post($"/api/system/organizations/{org}/users/{admin.I("userId")}/resend-invitation", new { })).Status.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task The_email_status_endpoint_is_super_admin_only_and_never_shows_credentials()
    {
        var status = await _root.Ok(_root.Get("/api/system/email/status"), "email status");

        status.S("provider").Should().BeOneOf("SMTP", "SendGrid");
        status.B("configured").Should().BeTrue("the test host names an SMTP server (smtp.invalid) with a sender; the sender is what makes every send fail");
        var raw = status.GetRawText().ToLowerInvariant();
        foreach (var forbidden in new[] { "password", "pass\"", "secret", "apikey", "smtpuser", "smtphost", "token" })
            raw.Should().NotContain(forbidden);

        var o = await _root.OrgAsync("P7E", currency: false);
        (await o.K.Get("/api/system/email/status")).Status.Should().BeOneOf(HttpStatusCode.Forbidden, HttpStatusCode.Unauthorized);
        (await _f.CreateAnonymousClient().GetAsync("/api/system/email/status")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }
}
