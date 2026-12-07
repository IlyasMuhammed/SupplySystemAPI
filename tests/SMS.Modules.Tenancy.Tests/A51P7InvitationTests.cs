using FluentAssertions;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Moq;
using SMS.Modules.Tenancy.Data;
using SMS.Modules.Tenancy.Models;
using SMS.Modules.Tenancy.Repositories;
using SMS.Modules.Tenancy.Services;
using SMS.Shared.Common;
using Xunit;

namespace SMS.Modules.Tenancy.Tests;

/// <summary>A51 P7 (A51-D12) — creating an organization sends the initial admin's invitation through the checked path and reports the outcome; the link is returned only on failure.</summary>
public sealed class A51P7InvitationTests : IDisposable
{
    private readonly SqliteConnection _conn = new("DataSource=:memory:");
    private readonly DbContextOptions<TenancyDbContext> _options;
    private readonly Mock<IOrgUserProvisioningService> _users = new();

    public A51P7InvitationTests()
    {
        _conn.Open();
        _options = new DbContextOptionsBuilder<TenancyDbContext>().UseSqlite(_conn).Options;
        using var db = new TenancyDbContext(_options);
        db.Database.EnsureCreated();
        new TenancyDataSeeder(db, Mock.Of<IUserQueryService>(u => u.GetFirstSystemAdminUserIdAsync() == Task.FromResult<int?>(null))).SeedAsync().GetAwaiter().GetResult();
        _users.Setup(x => x.CreateOrgAdminUserAsync(It.IsAny<CreateOrgAdminUserRequest>(), It.IsAny<System.Data.Common.DbTransaction>())).ReturnsAsync(42);
    }

    public void Dispose() => _conn.Dispose();

    private Task<CreateOrganizationResult> CreateAsync(string code)
    {
        var db = new TenancyDbContext(_options);
        var workflows = new Mock<IWorkflowSeedingService>();
        workflows.Setup(x => x.SeedDefaultWorkflowsAsync(It.IsAny<Guid>(), It.IsAny<System.Data.Common.DbTransaction?>())).Returns(Task.CompletedTask);
        var service = new TenancyService(new TenancyRepository(db, _users.Object, workflows.Object), _users.Object, Mock.Of<ITenantSnapshotProvider>());
        return service.CreateOrganizationWithAdminAsync(new CreateOrganizationRequest
        {
            OrgCode = code, OrgName = $"{code} Corp", Plan = "BASIC", AdminFirstName = "A", AdminLastName = "B", AdminEmail = $"admin@{code.ToLowerInvariant()}.test"
        }, 1);
    }

    private void Sends(bool sent, string? error = null, bool configured = true, string link = "http://x/auth/accept-invite?token=abc") =>
        _users.Setup(u => u.SendInvitationAsync(It.IsAny<Guid>(), 42, null, It.IsAny<string>(), false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new OrgInviteSendResult(42, "admin@x.test", sent, error, configured, link, DateTime.UtcNow.AddDays(7)));

    [Fact]
    public async Task A_sent_invitation_is_reported_without_a_link_and_the_account_creation_no_longer_enqueues_its_own_mail()
    {
        Sends(sent: true);

        var result = await CreateAsync("INV1");

        result.Invitation.Should().Match<OrganizationInvitationOutcome>(i => i.EmailSent && i.InviteLink == null && i.Error == null && i.AdminEmail == "admin@x.test");
        _users.Verify(u => u.CreateOrgAdminUserAsync(It.Is<CreateOrgAdminUserRequest>(r => !r.SendInviteEmail), It.IsAny<System.Data.Common.DbTransaction>()), Times.Once);
        _users.Verify(u => u.SendInvitationAsync(result.OrganizationId, 42, null, "INV1 Corp", false, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task A_failed_send_returns_the_link_and_the_error_for_the_super_admin()
    {
        Sends(sent: false, error: "SMTP send failed: nope", configured: true);

        var result = await CreateAsync("INV2");

        result.Invitation.Should().Match<OrganizationInvitationOutcome>(i => !i.EmailSent && i.InviteLink != null && i.Error!.Contains("nope"));
    }

    [Fact]
    public async Task A_throwing_sender_never_fails_the_creation()
    {
        _users.Setup(u => u.SendInvitationAsync(It.IsAny<Guid>(), It.IsAny<int>(), It.IsAny<string?>(), It.IsAny<string>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("boom"));

        var result = await CreateAsync("INV3");

        result.OrganizationId.Should().NotBeEmpty();
        result.Invitation.Should().Match<OrganizationInvitationOutcome>(i => !i.EmailSent && i.InviteLink == null);
    }
}
