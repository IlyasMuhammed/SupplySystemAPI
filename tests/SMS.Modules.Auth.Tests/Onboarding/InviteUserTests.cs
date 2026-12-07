using FluentAssertions;
using Hangfire;
using Hangfire.InMemory;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Moq;
using SMS.Modules.Auth.Data;
using SMS.Modules.Auth.Domain;
using SMS.Modules.Auth.Repositories;
using SMS.Modules.Auth.Services;
using SMS.Shared.Common;
using Xunit;

namespace SMS.Modules.Auth.Tests.Onboarding;

// A50 D-22 — IOrgUserProvisioningService.InviteUserAsync, and the accept-invite hook point (D-26).
public class InviteUserTests
{
    private const int PlatformRoleId = 77;

    static InviteUserTests() => GlobalConfiguration.Configuration.UseInMemoryStorage();

    private static (OrgUserProvisioningService Svc, AuthDbContext Db) Build()
    {
        var db = new AuthDbContext(new DbContextOptionsBuilder<AuthDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options,
            new StaticTenantContext { IsSuperAdmin = true });
        db.Roles.AddRange(
            new Role { RoleID = (int)EnumRole.Requester, Name = "Requester", RoleCode = "REQUESTER", IsGlobal = true },
            new Role { RoleID = PlatformRoleId, Name = "Platform", RoleCode = "PLATFORM", IsGlobal = true });
        db.Permissions.Add(new Permission { PermissionID = 1, Code = "PLATFORM_SUPER_ADMIN", Name = "Platform" });
        db.RolePermissions.Add(new RolePermission { RoleID = PlatformRoleId, PermissionID = 1, IsAllowed = true });
        db.SaveChanges();
        return (new OrgUserProvisioningService(db, new PasswordHasher<UserAccount>(), Mock.Of<IEmailService>()), db);
    }

    private static OrgUserInviteRequest Req(Guid org, string email, int roleId = (int)EnumRole.Requester, string? first = "Ann") =>
        new(org, email, first, "Lee", roleId, "Acme", InvitedBy: 9);

    [Fact]
    public async Task Creates_an_inactive_user_with_a_seven_day_invite_token()
    {
        var (svc, db) = Build();
        var org = Guid.NewGuid();

        var result = await svc.InviteUserAsync(Req(org, "  Ann@Acme.Test "));

        result.Outcome.Should().Be(OrgUserInviteOutcomes.Invited);
        var user = db.UserAccounts.IgnoreQueryFilters().Single();
        user.UserID.Should().Be(result.UserId);
        user.Email.Should().Be("ann@acme.test");
        user.IsActive.Should().BeFalse();
        user.OrganizationId.Should().Be(org);
        user.RoleID.Should().Be((int)EnumRole.Requester);
        user.CreatedBy.Should().Be(9);
        user.InviteToken.Should().NotBeNullOrWhiteSpace();
        user.InviteTokenExpiresAt.Should().BeCloseTo(DateTime.UtcNow.AddDays(7), TimeSpan.FromMinutes(1));
    }

    [Fact]
    public async Task An_existing_email_is_reported_and_left_unchanged()
    {
        var (svc, db) = Build();
        var org = Guid.NewGuid();
        db.UserAccounts.Add(new UserAccount { Email = "ann@acme.test", FirstName = "Old", RoleID = (int)EnumRole.Requester, OrganizationId = org, IsActive = true, Password = "x" });
        db.SaveChanges();

        var result = await svc.InviteUserAsync(Req(org, "ann@acme.test", first: "New"));

        result.Outcome.Should().Be(OrgUserInviteOutcomes.Exists);
        var user = db.UserAccounts.IgnoreQueryFilters().Single();
        user.FirstName.Should().Be("Old");
        user.InviteToken.Should().BeNull();
    }

    [Fact]
    public async Task An_email_used_in_another_organization_is_reported_without_revealing_its_id()
    {
        var (svc, db) = Build();
        db.UserAccounts.Add(new UserAccount { Email = "ann@acme.test", FirstName = "Other", RoleID = 7, OrganizationId = Guid.NewGuid(), Password = "x" });
        db.SaveChanges();

        var result = await svc.InviteUserAsync(Req(Guid.NewGuid(), "ann@acme.test"));

        result.Outcome.Should().Be(OrgUserInviteOutcomes.Exists);
        result.UserId.Should().BeNull();
    }

    [Theory]
    [InlineData("not-an-email")]
    [InlineData("")]
    public async Task A_bad_address_is_invalid(string email)
    {
        var (svc, db) = Build();
        (await svc.InviteUserAsync(Req(Guid.NewGuid(), email))).Outcome.Should().Be(OrgUserInviteOutcomes.Invalid);
        db.UserAccounts.IgnoreQueryFilters().Should().BeEmpty();
    }

    [Fact]
    public async Task Another_organizations_custom_role_or_a_platform_role_cannot_be_assigned()
    {
        var (svc, db) = Build();
        var org = Guid.NewGuid();
        db.Roles.Add(new Role { RoleID = 60, Name = "Theirs", RoleCode = "THEIRS", IsGlobal = false, OrganizationId = Guid.NewGuid() });
        db.Roles.Add(new Role { RoleID = 61, Name = "Ours", RoleCode = "OURS", IsGlobal = false, OrganizationId = org });
        db.SaveChanges();

        (await svc.InviteUserAsync(Req(org, "a@x.test", 60))).Outcome.Should().Be(OrgUserInviteOutcomes.Invalid);
        (await svc.InviteUserAsync(Req(org, "b@x.test", PlatformRoleId))).Outcome.Should().Be(OrgUserInviteOutcomes.Invalid);
        (await svc.InviteUserAsync(Req(org, "c@x.test", 999))).Outcome.Should().Be(OrgUserInviteOutcomes.Invalid);
        (await svc.InviteUserAsync(Req(org, "d@x.test", 61))).Outcome.Should().Be(OrgUserInviteOutcomes.Invited);
    }

    [Fact]
    public async Task No_first_name_falls_back_to_the_email_local_part()
    {
        var (svc, db) = Build();
        await svc.InviteUserAsync(Req(Guid.NewGuid(), "sam.k@x.test", first: null));
        db.UserAccounts.IgnoreQueryFilters().Single().FirstName.Should().Be("sam.k");
    }

    // ── D-26 — the welcome hook after accept-invite ─────────────────────────────

    private sealed class Recorder : IUserInviteAcceptedHandler
    {
        public readonly List<InviteAcceptedContext> Calls = new();
        public Task OnInviteAcceptedAsync(InviteAcceptedContext context, CancellationToken ct = default) { Calls.Add(context); return Task.CompletedTask; }
    }

    private sealed class Thrower : IUserInviteAcceptedHandler
    {
        public Task OnInviteAcceptedAsync(InviteAcceptedContext context, CancellationToken ct = default) => throw new InvalidOperationException("smtp down");
    }

    private static AuthService AuthWith(AuthDbContext db, params IUserInviteAcceptedHandler[] handlers)
    {
        var hasher = new PasswordHasher<UserAccount>();
        var settings = Options.Create(new AppSettings { Secret = "test-secret-key-must-be-at-least-32-bytes!", BaseUrl = "https://app.test/" });
        return new AuthService(new AuthRepository(db, hasher), Mock.Of<IEmailService>(), settings, new TokenService(settings), hasher,
            Mock.Of<IOrganizationStatusService>(), Mock.Of<ISuperAdminService>(), inviteAcceptedHandlers: handlers);
    }

    [Fact]
    public async Task Accepting_an_invite_calls_every_handler_after_activation_and_a_failing_one_does_not_fail_the_accept()
    {
        var (svc, db) = Build();
        var org = Guid.NewGuid();
        await svc.InviteUserAsync(Req(org, "ann@acme.test"));
        var token = db.UserAccounts.IgnoreQueryFilters().Single().InviteToken!;
        var recorder = new Recorder();

        await AuthWith(db, new Thrower(), recorder).AcceptInviteAsync(token, "NewP@ssword1");

        db.UserAccounts.IgnoreQueryFilters().Single().IsActive.Should().BeTrue();
        var call = recorder.Calls.Should().ContainSingle().Subject;
        call.OrganizationId.Should().Be(org);
        call.Email.Should().Be("ann@acme.test");
        call.RoleName.Should().Be("Requester");
        call.LoginUrl.Should().Be("https://app.test/auth/login");
    }
}
