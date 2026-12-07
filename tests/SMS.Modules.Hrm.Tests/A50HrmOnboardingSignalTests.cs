using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using SMS.Modules.Hrm.Onboarding;
using SMS.Shared.Common;
using SMS.Shared.Onboarding;
using Xunit;

namespace SMS.Modules.Hrm.Tests;

/// <summary>A50 D-30 / D-94 — the HRM steps of the onboarding checklist, and the fact that the checklist only reads verification.</summary>
public sealed class A50HrmOnboardingSignalTests
{
    private static HrmOnboardingSignal SignalOf(HrmHarness h) => new(h.Db, new StaticTenantContext { OrganizationId = h.Org });

    [Fact]
    public async Task A_new_organization_has_done_nothing()
    {
        var h = new HrmHarness();
        await h.Seeder.EnsureAsync(h.Org);   // seeded tax tables are unverified, so the tax step stays open
        (await SignalOf(h).CompletedAsync(new HashSet<Guid>())).Should().BeEmpty();
    }

    [Fact]
    public async Task Each_step_is_done_by_its_own_action()
    {
        var h = new HrmHarness();
        await h.Seeder.EnsureAsync(h.Org);
        var b = await h.BaseAsync();

        await h.Settings.UpdateAsync(h.Admin(), new SMS.Modules.Hrm.Models.HrmSettingsUpdate { PayrollCostCenterUuid = b.CostCenter });
        (await SignalOf(h).CompletedAsync(new HashSet<Guid>())).Should().BeEquivalentTo(OnboardingStepCodes.HrmSetup);

        await h.EmployeeAsync(b);
        (await SignalOf(h).CompletedAsync(new HashSet<Guid>())).Should().BeEquivalentTo(OnboardingStepCodes.HrmSetup, OnboardingStepCodes.HrmAddEmployee);

        (await h.Db.TaxSlabTables.IgnoreQueryFilters().FirstAsync()).IsVerified = true;   // a reviewer's action, done here by hand
        await h.Db.SaveChangesAsync();
        (await SignalOf(h).CompletedAsync(new HashSet<Guid>())).Should().BeEquivalentTo(OnboardingStepCodes.HrmSetup, OnboardingStepCodes.HrmAddEmployee, OnboardingStepCodes.HrmVerifyTax);
    }

    [Fact]
    public async Task Another_organizations_work_does_not_count()
    {
        var a = new HrmHarness();
        var b = new HrmHarness(dbName: a.DbName);
        await a.EmployeeAsync(await a.BaseAsync());
        (await SignalOf(b).CompletedAsync(new HashSet<Guid>())).Should().BeEmpty();
    }

    [Fact]
    public void The_signal_covers_the_three_hrm_steps_and_no_other()
    {
        SignalOf(new HrmHarness()).StepCodes.Should().BeEquivalentTo(OnboardingStepCodes.HrmSetup, OnboardingStepCodes.HrmAddEmployee, OnboardingStepCodes.HrmVerifyTax);
    }
}
