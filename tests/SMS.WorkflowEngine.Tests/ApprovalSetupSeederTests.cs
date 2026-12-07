using System.Text.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using SMS.Shared.Common;
using SMS.Shared.Onboarding;
using SMS.WorkflowEngine.Data;
using SMS.WorkflowEngine.Domain;
using SMS.WorkflowEngine.Onboarding;
using Xunit;

namespace SMS.WorkflowEngine.Tests;

// A50 D-18 / D-58 — APPROVAL_RULES: the PO tiers from the pack, only while the seeded definition is unedited.
public class ApprovalSetupSeederTests
{
    private static JsonElement P(string json) => JsonDocument.Parse(json).RootElement;

    private static readonly JsonElement PkPack = P("""
        { "rules": [
            { "documentType": "PurchaseOrder", "interfaceCode": "PO", "levels": [
                { "level": 1, "minAmount": 0, "maxAmount": 49999.99, "approverRole": "PROCUREMENT_MANAGER", "label": "Procurement manager approval", "slaHours": 48 },
                { "level": 2, "minAmount": 50000, "maxAmount": 499999.99, "approverRole": "FINANCE_MANAGER", "label": "Finance manager approval", "slaHours": 72 },
                { "level": 3, "minAmount": 500000, "maxAmount": null, "approverRole": "GENERAL_MANAGER", "label": "Director approval", "slaHours": 72 } ] },
            { "documentType": "ExpenseClaim", "interfaceCode": "EXPENSE_CLAIM", "levels": [
                { "level": 1, "minAmount": 0, "maxAmount": 10000, "approverRole": "HR_MANAGER", "label": "Department head", "slaHours": 48 },
                { "level": 2, "minAmount": 10000.01, "maxAmount": null, "approverRole": "FINANCE_MANAGER", "label": "Finance approval", "slaHours": 72 } ] }
        ] }
        """);

    private static readonly JsonElement GlobalPack = P("""
        { "rules": [ { "documentType": "PurchaseOrder", "interfaceCode": "PO", "levels": [
            { "level": 1, "minAmount": 0, "approverRole": "PROCUREMENT_MANAGER", "label": "Procurement Manager Approval", "slaHours": 48 },
            { "level": 2, "minAmount": 10000, "approverRole": "FINANCE_MANAGER", "label": "Finance Manager Approval", "slaHours": 72 },
            { "level": 3, "minAmount": 50000, "approverRole": "GENERAL_MANAGER", "label": "General Manager Approval", "slaHours": 48 },
            { "level": 4, "minAmount": 200000, "approverRole": "BOARD_MEMBER", "label": "Executive / Board Approval", "slaHours": 72 } ] } ] }
        """);

    private static SetupSeedContext Ctx(IReadOnlyList<SeededRecordRef>? s = null) => new() { AlreadySeeded = s ?? [] };

    /// <summary>A database with the organization's default workflows seeded the way Tenancy does at org creation.</summary>
    private static async Task<(WorkflowDbContext Db, Guid Org, string Name)> SeededOrg(string? name = null)
    {
        name ??= Guid.NewGuid().ToString();
        var org = Guid.NewGuid();
        var db = new WorkflowDbContext(new DbContextOptionsBuilder<WorkflowDbContext>().UseInMemoryDatabase(name).Options,
            new StaticTenantContext { OrganizationId = org });
        await new WorkflowDefinitionSeeder(db).SeedDefaultWorkflowsAsync(org, null);
        return (db, org, name);
    }

    private static ApprovalSetupSeeder Seeder(WorkflowDbContext db, Guid org) => new(db, new StaticTenantContext { OrganizationId = org });

    private sealed class Gate(params string[] on) : IModuleGate
    {
        public Task<bool> IsEnabledAsync(Guid organizationId, string featureCode, CancellationToken ct = default) => Task.FromResult(on.Contains(featureCode));
    }

    /// <summary>With the workflow seeding service (creates the HRM definitions) and a module gate.</summary>
    private static ApprovalSetupSeeder SeederWithHrm(WorkflowDbContext db, Guid org, bool hrmOn = true, bool demandOn = true) =>
        new(db, new StaticTenantContext { OrganizationId = org }, new WorkflowDefinitionSeeder(db),
            new Gate([.. (hrmOn ? new[] { ModuleCodes.Hrm } : []), .. (demandOn ? new[] { ModuleCodes.Demand } : [])]));

    private static List<WorkflowStep> ExpenseSteps(WorkflowDbContext db, Guid org) =>
        db.WorkflowDefinitions.IgnoreQueryFilters().Include(d => d.Steps)
            .Single(d => d.OrganizationId == org && d.InterfaceCode == "EXPENSE_CLAIM" && d.IsActive).Steps.OrderBy(s => s.StepNumber).ToList();

    private static List<WorkflowStep> PoSteps(WorkflowDbContext db, Guid org) =>
        db.WorkflowDefinitions.IgnoreQueryFilters().Include(d => d.Steps)
            .Single(d => d.OrganizationId == org && d.InterfaceCode == "PO" && d.IsActive).Steps.OrderBy(s => s.StepNumber).ToList();

    [Fact]
    public async Task The_default_fingerprint_matches_what_a_new_organization_is_seeded_with()
    {
        var (db, org, _) = await SeededOrg();
        var steps = PoSteps(db, org);
        steps.Select(s => (s.StepNumber, s.ApproverRole, s.SkipCondition, s.SlaHoursOverride))
            .Should().Equal(ApprovalSetupSeeder.DefaultPoSteps.Select(s => (s.Number, s.Role, s.Skip, s.Sla)));

        // The GLOBAL pack repeats the seeded tiers: applying it to an untouched organization changes nothing.
        var result = await Seeder(db, org).ApplyAsync(GlobalPack, Ctx());
        result.Created.Should().Be(0);
        result.Seeded.Should().ContainSingle(s => s.NaturalKey == "PurchaseOrder");
    }

    [Fact]
    public async Task An_unedited_definition_gets_the_pack_tiers_and_an_expense_rule_without_a_definition_is_reported()
    {
        var (db, org, _) = await SeededOrg();
        var result = await Seeder(db, org).ApplyAsync(PkPack, Ctx());

        result.Created.Should().Be(1);
        result.Warnings.Should().Contain(w => w.StartsWith("ExpenseClaim") && w.Contains("EXPENSE_CLAIM"), "no HRM definition yet and no seeding service in this seeder");
        var steps = PoSteps(db, org);
        steps.Select(s => (s.ApproverRole, s.SkipCondition)).Should().Equal(
            ("PROCUREMENT_MANAGER", (string?)null), ("FINANCE_MANAGER", "ConditionValue < 50000"), ("GENERAL_MANAGER", "ConditionValue < 500000"));
        steps.Last().IsFinalStep.Should().BeTrue();

        var again = await Seeder(db, org).ApplyAsync(PkPack, Ctx(result.Seeded));
        again.Created.Should().Be(0, "idempotent");
    }

    [Fact]
    public async Task An_edited_definition_is_left_alone_on_merge_and_reported_modified()
    {
        var (db, org, _) = await SeededOrg();
        var applied = await Seeder(db, org).ApplyAsync(PkPack, Ctx());
        PoSteps(db, org)[1].SkipCondition = "ConditionValue < 75000";
        db.SaveChanges();

        (await Seeder(db, org).GetStatusAsync(Ctx(applied.Seeded))).ModifiedKeys.Should().Equal("PurchaseOrder");
        var merge = await Seeder(db, org).ApplyAsync(GlobalPack, Ctx(applied.Seeded));

        merge.Created.Should().Be(0);
        merge.Warnings.Should().Contain(w => w.Contains("edited"));
        PoSteps(db, org)[1].SkipCondition.Should().Be("ConditionValue < 75000");
    }

    [Fact]
    public async Task Overwrite_replaces_tiers_this_seeder_wrote_even_after_an_edit()
    {
        var (db, org, _) = await SeededOrg();
        var applied = await Seeder(db, org).ApplyAsync(PkPack, Ctx());
        PoSteps(db, org)[1].SkipCondition = "ConditionValue < 75000";
        db.SaveChanges();

        var reset = await Seeder(db, org).ResetAsync(PkPack, SetupResetMode.Overwrite, Ctx(applied.Seeded));

        reset.Created.Should().Be(1);
        PoSteps(db, org)[1].SkipCondition.Should().Be("ConditionValue < 50000");
    }

    [Fact]
    public async Task Merge_never_touches_a_definition_edited_before_the_wizard_but_full_does()
    {
        var (db, org, _) = await SeededOrg();
        PoSteps(db, org)[0].SlaHoursOverride = 12;
        db.SaveChanges();

        (await Seeder(db, org).ApplyAsync(PkPack, Ctx())).Created.Should().Be(0);
        (await Seeder(db, org).ResetAsync(PkPack, SetupResetMode.Overwrite, Ctx())).Created.Should().Be(0);
        (await Seeder(db, org).ResetAsync(PkPack, SetupResetMode.Full, Ctx())).Created.Should().Be(1);
        PoSteps(db, org).Should().HaveCount(3);
    }

    [Fact]
    public async Task Another_organizations_definition_is_never_touched()
    {
        var a = await SeededOrg();
        var b = await SeededOrg(a.Name);
        await Seeder(a.Db, a.Org).ApplyAsync(PkPack, Ctx());

        PoSteps(b.Db, b.Org).Should().HaveCount(4);
        PoSteps(a.Db, a.Org).Should().HaveCount(3);
    }

    [Fact]
    public async Task A_role_the_engine_cannot_resolve_refuses_the_rule()
    {
        var (db, org, _) = await SeededOrg();
        var bad = P("""{ "rules": [ { "documentType": "PurchaseOrder", "levels": [ { "level": 1, "minAmount": 0, "approverRole": "DIRECTOR" } ] } ] }""");

        Seeder(db, org).ValidatePayload(bad).Should().ContainSingle(e => e.Contains("DIRECTOR"));
        var result = await Seeder(db, org).ApplyAsync(bad, Ctx());
        result.Created.Should().Be(0);
        PoSteps(db, org).Should().HaveCount(4);
        Seeder(db, org).ValidatePayload(PkPack).Should().BeEmpty();
    }

    [Fact]
    public async Task Preview_and_references()
    {
        var (db, org, _) = await SeededOrg();
        var preview = await Seeder(db, org).PreviewAsync(PkPack, Ctx());
        preview.InPayload.Should().Be(2, "the PO rule and the expense rule");
        preview.AlreadyPresent.Should().Be(0);
        (await Seeder(db, org).PreviewAsync(GlobalPack, Ctx())).AlreadyPresent.Should().Be(1);
        (await Seeder(db, org).CheckReferencesAsync(Ctx())).ReferencedCount.Should().Be(0);
        Seeder(db, org).RequiresModule.Should().BeNull("D-96: each rule carries its own module");
    }

    // ── D-91: the expense claim rule (after A49) ────────────────────────────────

    [Fact]
    public async Task The_default_expense_fingerprint_matches_what_HRM_seeds()
    {
        var (db, org, _) = await SeededOrg();
        await new WorkflowDefinitionSeeder(db).SeedHrmWorkflowsAsync(org);
        var steps = ExpenseSteps(db, org);
        steps.Select(s => (s.StepNumber, s.StepName, s.ApproverType, s.ApproverRole, s.SkipCondition, s.SlaHoursOverride))
            .Should().Equal(ApprovalSetupSeeder.DefaultExpenseSteps.Select(s => (s.Number, s.Name, s.ApproverType, s.Role, s.Skip, s.Sla)));
    }

    [Fact]
    public async Task An_unedited_expense_definition_becomes_two_levels_named_approver_then_finance()
    {
        var (db, org, _) = await SeededOrg();
        await new WorkflowDefinitionSeeder(db).SeedHrmWorkflowsAsync(org);

        var result = await SeederWithHrm(db, org).ApplyAsync(PkPack, Ctx());

        result.Created.Should().Be(2, "PO and expense");
        result.Seeded.Select(s => s.NaturalKey).Should().BeEquivalentTo("PurchaseOrder", "ExpenseClaim");
        var steps = ExpenseSteps(db, org);
        steps.Select(s => (s.StepNumber, s.ApproverType, s.ApproverRole, s.SkipCondition, s.SlaHoursOverride, s.IsFinalStep)).Should().Equal(
            (1, "NAMED", HrmWorkflowCodes.NamedApprover, (string?)null, (int?)48, false),
            (2, "ROLE", "FINANCE_MANAGER", "ConditionValue < 10000.01", (int?)72, true));

        var again = await SeederWithHrm(db, org).ApplyAsync(PkPack, Ctx(result.Seeded));
        again.Created.Should().Be(0, "idempotent");
        ExpenseSteps(db, org).Should().HaveCount(2);
    }

    [Fact]
    public async Task A_missing_expense_definition_is_created_through_the_seeding_service()
    {
        var (db, org, _) = await SeededOrg();
        db.WorkflowDefinitions.IgnoreQueryFilters().Any(d => d.OrganizationId == org && d.InterfaceCode == "EXPENSE_CLAIM").Should().BeFalse();

        var result = await SeederWithHrm(db, org).ApplyAsync(PkPack, Ctx());

        result.Seeded.Should().Contain(s => s.NaturalKey == "ExpenseClaim");
        ExpenseSteps(db, org).Should().HaveCount(2);
        db.WorkflowDefinitions.IgnoreQueryFilters().Count(d => d.OrganizationId == org && d.InterfaceCode == "EXPENSE_CLAIM").Should().Be(1);
    }

    [Fact]
    public async Task With_HRM_off_the_expense_rule_is_skipped_and_the_PO_rule_still_applies()
    {
        var (db, org, _) = await SeededOrg();

        var result = await SeederWithHrm(db, org, hrmOn: false).ApplyAsync(PkPack, Ctx());

        result.Warnings.Should().Contain(w => w.StartsWith("ExpenseClaim") && w.Contains("not enabled"));
        result.Seeded.Select(s => s.NaturalKey).Should().Equal("PurchaseOrder");
        db.WorkflowDefinitions.IgnoreQueryFilters().Any(d => d.OrganizationId == org && d.InterfaceCode == "EXPENSE_CLAIM").Should().BeFalse("nothing was created for a module that is off");
        PoSteps(db, org).Should().HaveCount(3);
    }

    [Fact]
    public async Task An_edited_expense_workflow_is_left_alone_on_merge_and_replaced_by_full()
    {
        var (db, org, _) = await SeededOrg();
        await new WorkflowDefinitionSeeder(db).SeedHrmWorkflowsAsync(org);
        ExpenseSteps(db, org)[0].SlaHoursOverride = 12;   // the organization edited its approval
        db.SaveChanges();

        var merge = await SeederWithHrm(db, org).ApplyAsync(PkPack, Ctx());
        merge.Warnings.Should().Contain(w => w.StartsWith("ExpenseClaim") && w.Contains("edited"));
        merge.Seeded.Should().NotContain(s => s.NaturalKey == "ExpenseClaim");
        ExpenseSteps(db, org).Should().HaveCount(1);
        ExpenseSteps(db, org)[0].SlaHoursOverride.Should().Be(12);

        (await SeederWithHrm(db, org).ResetAsync(PkPack, SetupResetMode.Overwrite, Ctx())).Seeded.Should().NotContain(s => s.NaturalKey == "ExpenseClaim");
        (await SeederWithHrm(db, org).ResetAsync(PkPack, SetupResetMode.Full, Ctx())).Seeded.Should().Contain(s => s.NaturalKey == "ExpenseClaim");
        ExpenseSteps(db, org).Should().HaveCount(2);
    }

    [Fact]
    public async Task Level_one_of_an_expense_rule_may_name_an_HR_role_but_later_levels_must_resolve()
    {
        var (db, org, _) = await SeededOrg();
        var seeder = SeederWithHrm(db, org);
        seeder.ValidatePayload(PkPack).Should().BeEmpty("HR_MANAGER is informational on level 1");

        var bad = P("""{ "rules": [ { "documentType": "ExpenseClaim", "levels": [ { "level": 1, "minAmount": 0, "approverRole": "HR_MANAGER" }, { "level": 2, "minAmount": 5000, "approverRole": "HR_MANAGER" } ] } ] }""");
        seeder.ValidatePayload(bad).Should().ContainSingle(e => e.Contains("HR_MANAGER") && e.Contains("level 2"));
    }

    [Fact]
    public async Task Another_organizations_expense_workflow_is_never_touched()
    {
        var a = await SeededOrg();
        var b = await SeededOrg(a.Name);
        await new WorkflowDefinitionSeeder(a.Db).SeedHrmWorkflowsAsync(a.Org);
        await new WorkflowDefinitionSeeder(b.Db).SeedHrmWorkflowsAsync(b.Org);

        await SeederWithHrm(a.Db, a.Org).ApplyAsync(PkPack, Ctx());

        ExpenseSteps(a.Db, a.Org).Should().HaveCount(2);
        ExpenseSteps(b.Db, b.Org).Should().HaveCount(1);
    }

    // ── D-96: per-rule modules ──────────────────────────────────────────────────

    [Fact]
    public async Task HRM_on_and_Demand_off_still_gets_the_expense_rule_and_not_the_PO_tiers()
    {
        var (db, org, _) = await SeededOrg();
        await new WorkflowDefinitionSeeder(db).SeedHrmWorkflowsAsync(org);

        var result = await SeederWithHrm(db, org, hrmOn: true, demandOn: false).ApplyAsync(PkPack, Ctx());

        result.Seeded.Select(s => s.NaturalKey).Should().Equal("ExpenseClaim");
        result.Warnings.Should().Contain(w => w.StartsWith("PurchaseOrder") && w.Contains("Demand"));
        ExpenseSteps(db, org).Should().HaveCount(2);
        PoSteps(db, org).Should().HaveCount(4, "the PO definition keeps its seeded tiers");
    }

    [Fact]
    public async Task Demand_on_and_HRM_off_gets_the_PO_tiers_and_no_expense_rule()
    {
        var (db, org, _) = await SeededOrg();
        var result = await SeederWithHrm(db, org, hrmOn: false, demandOn: true).ApplyAsync(PkPack, Ctx());

        result.Seeded.Select(s => s.NaturalKey).Should().Equal("PurchaseOrder");
        result.Warnings.Should().Contain(w => w.StartsWith("ExpenseClaim") && w.Contains("not enabled"));
        PoSteps(db, org).Should().HaveCount(3);
        db.WorkflowDefinitions.IgnoreQueryFilters().Any(d => d.OrganizationId == org && d.InterfaceCode == "EXPENSE_CLAIM").Should().BeFalse();
    }

    [Fact]
    public async Task With_both_modules_off_nothing_is_applied_and_the_edited_expense_workflow_stays_merge_safe()
    {
        var (db, org, _) = await SeededOrg();
        (await SeederWithHrm(db, org, hrmOn: false, demandOn: false).ApplyAsync(PkPack, Ctx())).Seeded.Should().BeEmpty();
        PoSteps(db, org).Should().HaveCount(4);

        await new WorkflowDefinitionSeeder(db).SeedHrmWorkflowsAsync(org);
        ExpenseSteps(db, org)[0].SlaHoursOverride = 12;
        db.SaveChanges();
        var merge = await SeederWithHrm(db, org, hrmOn: true, demandOn: false).ApplyAsync(PkPack, Ctx());
        merge.Warnings.Should().Contain(w => w.StartsWith("ExpenseClaim") && w.Contains("edited"));
        ExpenseSteps(db, org).Should().HaveCount(1);
    }
}
