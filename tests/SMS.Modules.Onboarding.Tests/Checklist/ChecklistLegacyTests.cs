using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using SMS.Modules.Onboarding.Checklist;
using SMS.Modules.Onboarding.Domain;
using SMS.Modules.Onboarding.Tests.Core;
using SMS.Shared.Onboarding;
using Xunit;

namespace SMS.Modules.Onboarding.Tests.Checklist;

/// <summary>REV50-4: an organization live before A50 (setup note LEGACY) gets its checklist already dismissed. A new one does not.</summary>
public sealed class ChecklistLegacyTests
{
    private readonly CoreTestHost _host = new();

    private async Task AddSetupAsync(Guid org, string? note)
    {
        await using var db = _host.Db(org);
        db.OrganizationSetups.Add(new OrganizationSetup { OrganizationId = org, SetupStatus = SetupStatuses.Completed, Note = note });
        await db.SaveChangesAsync();
    }

    private OnboardingChecklistService Service(Guid org) => new(_host.Db(org), Array.Empty<IOnboardingSignal>());

    [Fact]
    public async Task Legacy_org_gets_a_dismissed_checklist_on_first_read()
    {
        var org = Guid.NewGuid();
        await AddSetupAsync(org, SetupCodes.LegacyNote);

        var status = await Service(org).GetStatusAsync();

        status.Dismissed.Should().BeTrue();
        status.DismissedAt.Should().NotBeNull();
        status.Steps.Should().NotBeEmpty("the checklist is still kept, only hidden");
    }

    [Fact]
    public async Task New_org_gets_a_visible_checklist()
    {
        var org = Guid.NewGuid();
        await AddSetupAsync(org, null);

        var status = await Service(org).GetStatusAsync();

        status.Dismissed.Should().BeFalse();
    }

    [Fact]
    public async Task Existing_visible_checklist_is_not_dismissed_by_a_later_seed()
    {
        var org = Guid.NewGuid();
        await Service(org).SeedChecklistAsync(org);
        await AddSetupAsync(org, SetupCodes.LegacyNote);

        await Service(org).SeedChecklistAsync(org);

        await using var db = _host.Db(org);
        (await db.OnboardingChecklists.IgnoreQueryFilters().SingleAsync(c => c.OrganizationId == org)).Dismissed.Should().BeFalse();
    }
}
