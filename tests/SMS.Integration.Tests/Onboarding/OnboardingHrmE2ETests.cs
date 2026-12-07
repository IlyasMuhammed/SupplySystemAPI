using System.Net;
using FluentAssertions;
using SMS.Integration.Tests.GeneralLedger;
using SMS.Integration.Tests.Hrm;
using SMS.Integration.Tests.SapAlignment;
using Xunit;

namespace SMS.Integration.Tests.Onboarding;

/// <summary>
/// A50 D-30 (the "after A49" round), real host on the throwaway LocalDB: the HRM category through the wizard, the expense approval rule,
/// the HR roles, the PayslipSent email and the HRM checklist steps. Statutory data is never verified by any of it.
/// Mail goes to the factory's capturing sender; nothing leaves the machine.
/// Run alone: dotnet test tests\SMS.Integration.Tests --filter FullyQualifiedName~OnboardingHrmE2ETests
/// </summary>
public sealed class OnboardingHrmE2ETests : IClassFixture<SapWebApplicationFactory>
{
    private readonly SapWebApplicationFactory _f;
    private readonly SapKit _root;

    public OnboardingHrmE2ETests(SapWebApplicationFactory f)
    {
        _f = f;
        f.ShouldBeOnLocalDb();
        _root = new SapKit(f, "A50H");
    }

    private Task<int> Count(string sql, Guid org) => _f.CountAsync(sql, ("@o", org));

    private static bool Done(System.Text.Json.JsonElement step) =>
        (step.Has("completed") && step.B("completed")) || (step.Has("completedAt") && !step.IsNull("completedAt"));

    // ── the category, the expense rule and the roles through the wizard ─────────

    [Fact]
    public async Task A_pk_organization_with_hrm_on_gets_hr_defaults_the_expense_rule_and_the_hr_roles_and_nothing_is_verified()
    {
        var o = await _root.ReadyOrgAsync("HWZ", gl: false, verifyStatutory: false, taxTable: false);
        var k = o.K;

        var preview = await k.PreviewOkAsync("PK", "Trading");
        preview["HRM"].Str("status").Should().Be("Ready", J.Short(preview["HRM"]));
        preview["HRM"].P("resolvedFrom").Str("country", "countryCode").Should().Be("PK");
        preview["HRM"].P("resolvedFrom").Str("industry", "industryType").Should().Be("GLOBAL", "HR defaults live in PK_GLOBAL (D-90)");
        preview["HRM"].B("verified").Should().BeFalse("the wizard shows the unverified warning");

        var applied = await k.ApplyOkAsync();
        applied["HRM"].Str("status").Should().Be("Applied", J.Short(applied["HRM"]));
        applied["APPROVAL_RULES"].Str("status").Should().Be("Applied", J.Short(applied["APPROVAL_RULES"]));
        (await _f.SetupRowAsync(o.OrgId))!["SetupStatus"].Should().Be("Completed");

        // HR defaults: HRM's own first-use rows are adopted (no duplicates) and recorded as seeded.
        (await Count("SELECT COUNT(*) FROM hrm.LeaveTypes WHERE OrganizationId = @o", o.OrgId)).Should().Be(6);
        (await Count("SELECT COUNT(*) FROM hrm.SalaryComponents WHERE OrganizationId = @o", o.OrgId)).Should().Be(19);
        (await Count("SELECT COUNT(*) FROM hrm.TaxSlabTables WHERE OrganizationId = @o", o.OrgId)).Should().Be(1);
        (await _f.SeededCountsAsync(o.OrgId))["HRM"].Should().Be(26);
        (await Count("SELECT COUNT(*) FROM hrm.TaxSlabTables WHERE OrganizationId = @o AND IsVerified = 1", o.OrgId)).Should().Be(0, "G-21: seeding never verifies");
        (await Count("SELECT COUNT(*) FROM hrm.StatutoryRates WHERE OrganizationId = @o AND IsVerified = 1", o.OrgId)).Should().Be(0);

        // The expense approval: the HRM named approver first, finance for the larger claims (D-91).
        var steps = await _f.QueryAsync("SELECT s.StepNumber, s.ApproverType, s.ApproverRole, s.SkipCondition FROM workflow_schema.workflow_steps s " +
            "JOIN workflow_schema.workflow_definitions d ON d.Id = s.DefinitionId WHERE d.OrganizationId = @o AND d.InterfaceCode = 'EXPENSE_CLAIM' AND d.IsActive = 1 ORDER BY s.StepNumber",
            ("@o", o.OrgId));
        steps.Select(s => ((int)s["StepNumber"]!, (string)s["ApproverType"]!, (string)s["ApproverRole"]!, s["SkipCondition"] as string)).Should().Equal(
            (1, "NAMED", "HR_APPROVER", (string?)null), (2, "ROLE", "FINANCE_MANAGER", "ConditionValue < 10000.01"));

        // The HR roles are the global ones, reused (D-20); no org copy is made.
        (await Count("SELECT COUNT(*) FROM onboarding.SeededRecords WHERE OrganizationId = @o AND Category = 'ROLES' AND NaturalKey IN ('HR_MANAGER','HR_OFFICER') AND Reused = 1", o.OrgId)).Should().Be(2);
        (await Count("SELECT COUNT(*) FROM auth.Roles WHERE OrganizationId = @o AND RoleCode IN ('HR_MANAGER','HR_OFFICER')", o.OrgId)).Should().Be(0);

        // Applying again changes nothing.
        var before = await _f.OwnedCountsAsync(o.OrgId);
        var again = await k.ApplyOkAsync();
        again["HRM"].Int("created").Should().Be(0);
        (await _f.OwnedCountsAsync(o.OrgId)).Should().BeEquivalentTo(before);
    }

    [Fact]
    public async Task Resets_keep_a_table_a_person_verified_and_what_hr_data_is_in_use()
    {
        var o = await _root.ReadyOrgAsync("HRS", gl: false, verifyStatutory: false, taxTable: false);
        var k = o.K;
        await k.ApplyOkAsync();
        var table = (await k.Ok(k.Get("/api/hrm/tax-tables"), "tables")).Items().Single();
        await k.Ok(k.Post($"/api/hrm/tax-tables/{table.G("uuid")}/verify", new { note = "A50 test: reviewed by a person" }), "verify");

        await k.Ok(k.Reset("HRM", "Merge"), "merge");
        await k.Ok(k.Reset("HRM", "Overwrite"), "overwrite");
        var full = await k.Reset("HRM", "Full");
        full.Status.Should().BeOneOf(HttpStatusCode.OK, HttpStatusCode.Conflict);

        (await Count("SELECT COUNT(*) FROM hrm.TaxSlabTables WHERE OrganizationId = @o AND IsVerified = 1", o.OrgId)).Should().Be(1, "the reviewer's verification survives every reset");
        (await Count("SELECT COUNT(*) FROM hrm.TaxSlabs s JOIN hrm.TaxSlabTables t ON t.Id = s.TableId WHERE t.OrganizationId = @o", o.OrgId)).Should().Be(6);
        (await Count("SELECT COUNT(*) FROM hrm.LeaveTypes WHERE OrganizationId = @o", o.OrgId)).Should().Be(6);
    }

    [Fact]
    public async Task Without_hrm_the_category_is_module_disabled_and_setup_still_completes()
    {
        var o = await _root.NewOrgAsync("HNO");
        var applied = await o.K.ApplyOkAsync();

        applied["HRM"].Str("status").Should().Be("ModuleDisabled", J.Short(applied["HRM"]));
        (await _f.SetupRowAsync(o.OrgId))!["SetupStatus"].Should().Be("Completed");
        (await Count("SELECT COUNT(*) FROM hrm.LeaveTypes WHERE OrganizationId = @o", o.OrgId)).Should().Be(0, "nothing is seeded for a module that is off");
        (await Count("SELECT COUNT(*) FROM workflow_schema.workflow_definitions WHERE OrganizationId = @o AND InterfaceCode = 'EXPENSE_CLAIM'", o.OrgId)).Should().Be(0);
        applied["APPROVAL_RULES"].Str("status").Should().Be("Applied", "the PO tiers still apply");
    }

    // ── the checklist ───────────────────────────────────────────────────────────

    [Fact]
    public async Task The_checklist_shows_the_hrm_steps_only_with_hrm_on_and_ticks_them_from_real_work()
    {
        var plain = await _root.NewOrgAsync("HCP");
        var plainSteps = Ob.Rows(await plain.K.Ok(plain.K.Get(Ob.Checklist), "checklist")).Select(s => s.S("stepCode")).ToList();
        plainSteps.Should().NotContain(c => c!.StartsWith("HRM_"));

        var o = await _root.ReadyOrgAsync("HCK", gl: false, verifyStatutory: false, taxTable: false);
        var steps = Ob.Rows(await o.K.Ok(o.K.Get(Ob.Checklist), "checklist"));
        steps.Select(s => s.S("stepCode")).Should().Contain(["HRM_SETUP", "HRM_ADD_EMPLOYEE", "HRM_VERIFY_TAX"]);
        Done(steps.Single(s => s.S("stepCode") == "HRM_SETUP")).Should().BeTrue("the payroll cost center was chosen to enable HRM");
        Done(steps.Single(s => s.S("stepCode") == "HRM_VERIFY_TAX")).Should().BeFalse("seeded tax data is unverified");
    }

    // ── PayslipSent ─────────────────────────────────────────────────────────────

    [Fact]
    public async Task A_payslip_goes_only_to_the_employees_own_address_with_the_permission_and_never_in_bulk_without_it()
    {
        var o = await _root.ReadyOrgAsync("PSE");
        var k = o.K;
        await k.ApplyOkAsync(skip: [.. Ob.Categories.Where(c => c != "EMAIL_TEMPLATES")]);   // the PayslipSent template, as an organization has it

        var aliLogin = await o.UserAsync("pseali", "HRM_SELF_SERVICE");
        var zubairLogin = await o.UserAsync("psezub", "HRM_SELF_SERVICE");
        var ali = await Staff(o, "Ali", "ali.pse@example.test", aliLogin);
        var zubair = await Staff(o, "Zubair", null, zubairLogin);

        var run = await o.ApprovedRunAsync();
        await k.Ok(k.Post($"/api/hrm/payroll-runs/{run}/finalize"), "finalize");
        await k.Ok(k.Post($"/api/hrm/payroll-runs/{run}/payslips"), "generate payslips");
        var aliSlip = await SlipOf(o, ali);
        var zubairSlip = await SlipOf(o, zubair);

        var viewer = await o.UserAsync("psev", "HRM_PAYROLL_VIEW", "HRM_SCOPE_ALL");
        var payer = await o.UserAsync("psep", "HRM_PAYSLIP_EMAIL", "HRM_PAYROLL_VIEW", "HRM_SCOPE_ALL");
        var cashier = await o.UserAsync("psec", "HRM_PAYROLL_PAY", "HRM_PAYROLL_VIEW", "HRM_SCOPE_ALL");
        _f.Mail.Accept = true;
        var mailBefore = _f.Mail.Items.Count;

        // Bulk needs its own permission: payroll view with all-employee scope is not enough.
        (await k.Post($"/api/hrm/payroll-runs/{run}/payslips/email", new { }, viewer)).Status.Should().Be(HttpStatusCode.Forbidden, "bulk needs HRM_PAYROLL_PAY");
        (await k.Post($"/api/hrm/payroll-runs/{run}/payslips/email", new { }, cashier)).Status.Should().Be(HttpStatusCode.Forbidden, "D-98: paying payroll is not the permission to mail payslips");
        (await k.Post($"/api/hrm/payroll-runs/{run}/payslips/email", new { }, aliLogin)).Status.Should().Be(HttpStatusCode.Forbidden, "self service cannot mail a run");
        _f.Mail.Items.Count.Should().Be(mailBefore, "a refused request sends nothing");

        // One payslip, by HR: to the employee's own address, with the PDF.
        var one = await k.Ok(k.Post($"/api/hrm/payslips/{aliSlip}/email", null, viewer), "email one payslip");
        one.B("sent").Should().BeTrue(one.GetRawText());
        one.S("sentTo").Should().Be("a***@example.test", "the address is masked in the answer");
        var mail = _f.Mail.To("ali.pse@example.test").Should().ContainSingle().Subject;
        mail.Subject.Should().Be("Your payslip for October 2026");
        mail.Body.Should().Contain("PKR 108,600.00");
        mail.Attachments.Should().ContainSingle().Which.Should().StartWith("Payslip-").And.EndWith(".pdf");

        // An employee without an address: a clear 422, nothing sent.
        var none = await k.Post($"/api/hrm/payslips/{zubairSlip}/email", null, viewer);
        none.Status.Should().Be((HttpStatusCode)422, none.Raw);
        none.Raw.Should().Contain("PAYSLIP_NO_EMAIL");

        // A colleague's payslip is not reachable by self service (404), one's own is.
        (await k.Post($"/api/hrm/payslips/{zubairSlip}/email", null, aliLogin)).Status.Should().Be(HttpStatusCode.NotFound);
        _f.Mail.To("ali.pse@example.test").Should().ContainSingle("only the one HR send so far");

        // The run: one sent (already did Ali by hand), one without an address; nobody else is mailed.
        var bulk = await k.Ok(k.Post($"/api/hrm/payroll-runs/{run}/payslips/email", new { }, payer), "email the run");
        (bulk.I("sent"), bulk.I("alreadySent"), bulk.I("noAddress"), bulk.I("failed")).Should().Be((0, 1, 1, 0), bulk.GetRawText());
        var resend = await k.Ok(k.Post($"/api/hrm/payroll-runs/{run}/payslips/email", new { resend = true }, payer), "resend the run");
        resend.I("sent").Should().Be(1);
        _f.Mail.To("ali.pse@example.test").Should().HaveCount(2);

        var payslipMail = _f.Mail.Items.Skip(mailBefore).Where(m => m.Subject.StartsWith("Your payslip")).ToList();
        payslipMail.Select(m => m.To).Distinct().Should().Equal(["ali.pse@example.test"], "no payslip email went to anyone else");
        (await Count("SELECT COUNT(*) FROM hrm.SensitiveAccessLogs WHERE OrganizationId = @o AND Field = 'PAYSLIP_EMAIL'", o.OrgId)).Should().Be(2, "every send is on the sensitive-access record");
    }

    private static async Task<Guid> Staff(HrOrg o, string first, string? email, HttpClient login)
    {
        var e = await o.K.Ok(o.K.Post("/api/hrm/employees", new
        {
            firstName = first, lastName = "Tester", workEmail = email, joinDate = "2026-01-01",
            userId = SMS.Integration.Tests.ServiceOrders.ServiceKit.AdminUserId(login), employment = o.Hire()
        }), $"employee {first}");
        await o.BankAsync(e.G("uuid"));
        await o.SalaryAsync(e.G("uuid"), 100_000m, 20_000m);
        return e.G("uuid");
    }

    private async Task<Guid> SlipOf(HrOrg o, Guid employee) =>
        (Guid)(await _f.QueryAsync("SELECT p.Uuid FROM hrm.Payslips p JOIN hrm.PayrollRunLines l ON l.Id = p.RunLineId JOIN hrm.Employees e ON e.Id = l.EmployeeId " +
            "WHERE p.OrganizationId = @o AND e.Uuid = @e", ("@o", o.OrgId), ("@e", employee))).Single()["Uuid"]!;
}
