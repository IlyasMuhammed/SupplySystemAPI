using FluentAssertions;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using SMS.Modules.Auth.Data;
using SMS.Modules.Auth.Domain;
using SMS.Modules.Auth.Services;
using SMS.Shared.Common;
using SMS.Shared.Exceptions;
using Xunit;

namespace SMS.Modules.Auth.Tests;

/// <summary>
/// A51 P7 (A51-D12) — IOrgUserProvisioningService.SendInvitationAsync: the invitation goes through the CHECKED send path (a fake sender,
/// never a real mail), the result says whether it went out, the invite link comes back only when it did not, and nothing about the
/// token reaches the logs. Plus the e-mail health read (configured? last send?) without credentials.
/// </summary>
public class A51P7InvitationTests
{
    private const int OrgAdminRole = (int)EnumRole.OrgAdmin;
    private static readonly Guid Org = Guid.NewGuid();

    private sealed class FakeSender(EmailSendResult? result = null, Exception? throws = null) : IEmailSender
    {
        public List<(string To, string Subject, string Body)> Sent { get; } = new();
        public Task SendAsync(string to, string subject, string htmlBody, IReadOnlyList<EmailAttachment>? attachments = null) => Task.CompletedTask;
        public Task<EmailSendResult> SendWithResultAsync(string to, string subject, string htmlBody, IReadOnlyList<EmailAttachment>? attachments = null, CancellationToken ct = default)
        {
            Sent.Add((to, subject, htmlBody));
            if (throws is not null) throw throws;
            return Task.FromResult(result ?? EmailSendResult.Sent);
        }
    }

    private static AppSettings Configured() => new() { Environment = 0, SmtpHost = "smtp.test", SmtpUser = "u", SmtpPass = "p", SmtpFromEmail = "no@reply.test", BaseUrl = "https://app.test" };

    private static (OrgUserProvisioningService Svc, AuthDbContext Db, UserAccount User) Build(FakeSender sender, AppSettings? settings = null, bool invitePending = true, bool setUp = false)
    {
        var db = new AuthDbContext(new DbContextOptionsBuilder<AuthDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options, new StaticTenantContext { IsSuperAdmin = true });
        db.Roles.Add(new Role { RoleID = OrgAdminRole, Name = "Org Admin", RoleCode = "ORG_ADMIN", IsActive = true, IsGlobal = true });
        var user = new UserAccount
        {
            FirstName = "Ann", LastName = "Lee", Email = "ann@acme.test", Password = "x", RoleID = OrgAdminRole, OrganizationId = Org, CreatedDate = DateTime.UtcNow,
            IsActive = setUp, InviteToken = invitePending ? "oldtoken" : null, InviteTokenExpiresAt = invitePending ? DateTime.UtcNow.AddDays(3) : null,
            LastLoginAt = setUp ? DateTime.UtcNow : null
        };
        db.UserAccounts.Add(user);
        db.SaveChanges();
        var opts = Options.Create(settings ?? Configured());
        var status = new EmailStatusProvider(opts, new EmailSendTracker());
        return (new OrgUserProvisioningService(db, new PasswordHasher<UserAccount>(), Mock.Of<IEmailService>(), sender, opts, status), db, user);
    }

    [Fact]
    public async Task A_resend_issues_a_fresh_token_sends_the_mail_and_returns_no_link_when_it_went_out()
    {
        var sender = new FakeSender();
        var (svc, db, user) = Build(sender);

        var result = (await svc.SendInvitationAsync(Org, user.UserID, null, "Acme", issueNewToken: true))!;

        result.EmailSent.Should().BeTrue();
        result.InviteLink.Should().BeNull("the link is only handed back when the mail did not go out");
        var token = db.UserAccounts.IgnoreQueryFilters().Single().InviteToken;
        token.Should().NotBe("oldtoken").And.NotBeNullOrWhiteSpace();
        sender.Sent.Should().ContainSingle().Which.Body.Should().Contain($"https://app.test/auth/accept-invite?token={token}");
        sender.Sent[0].To.Should().Be("ann@acme.test");
    }

    [Fact]
    public async Task The_initial_invitation_keeps_the_token_the_account_was_created_with()
    {
        var sender = new FakeSender();
        var (svc, db, user) = Build(sender);

        await svc.SendInvitationAsync(Org, user.UserID, null, "Acme", issueNewToken: false);

        db.UserAccounts.IgnoreQueryFilters().Single().InviteToken.Should().Be("oldtoken");
        sender.Sent.Single().Body.Should().Contain("token=oldtoken");
    }

    [Fact]
    public async Task A_failed_send_reports_the_error_and_returns_the_link_for_the_super_admin()
    {
        var (svc, _, user) = Build(new FakeSender(EmailSendResult.Failed("SMTP send failed: refused")));

        var result = (await svc.SendInvitationAsync(Org, user.UserID, null, "Acme", true))!;

        result.EmailSent.Should().BeFalse();
        result.Error.Should().Contain("refused");
        result.InviteLink.Should().StartWith("https://app.test/auth/accept-invite?token=");
        result.EmailConfigured.Should().BeTrue();
    }

    private sealed class SlowSender(TimeSpan delay) : IEmailSender
    {
        public Task SendAsync(string to, string subject, string htmlBody, IReadOnlyList<EmailAttachment>? attachments = null) => Task.CompletedTask;
        public async Task<EmailSendResult> SendWithResultAsync(string to, string subject, string htmlBody, IReadOnlyList<EmailAttachment>? attachments = null, CancellationToken ct = default)
        {
            await Task.Delay(delay, CancellationToken.None);
            return EmailSendResult.Failed("SMTP send failed: Failure sending mail.");
        }
    }

    [Fact]
    public async Task A51P8_a_slow_mail_host_does_not_hold_the_request_and_the_link_is_returned()
    {
        var db = new AuthDbContext(new DbContextOptionsBuilder<AuthDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options, new StaticTenantContext { IsSuperAdmin = true });
        db.Roles.Add(new Role { RoleID = OrgAdminRole, Name = "Org Admin", RoleCode = "ORG_ADMIN", IsActive = true, IsGlobal = true });
        var user = new UserAccount { FirstName = "Ann", LastName = "Lee", Email = "ann@acme.test", Password = "x", RoleID = OrgAdminRole, OrganizationId = Org,
            CreatedDate = DateTime.UtcNow, IsActive = false, InviteToken = "tok", InviteTokenExpiresAt = DateTime.UtcNow.AddDays(3) };
        db.UserAccounts.Add(user);
        db.SaveChanges();
        var opts = Options.Create(Configured());
        var svc = new OrgUserProvisioningService(db, new PasswordHasher<UserAccount>(), Mock.Of<IEmailService>(), new SlowSender(TimeSpan.FromSeconds(20)), opts,
            new EmailStatusProvider(opts, new EmailSendTracker())) { InvitationWaitBudget = TimeSpan.FromMilliseconds(300) };

        var clock = System.Diagnostics.Stopwatch.StartNew();
        var result = (await svc.SendInvitationAsync(Org, user.UserID, null, "Acme", issueNewToken: false))!;
        clock.Stop();

        clock.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(5), "the 20 s send is not awaited");
        result.EmailSent.Should().BeFalse();
        result.Error.Should().Contain("still being sent");
        result.InviteLink.Should().Contain("token=tok");
    }

    [Fact]
    public async Task A_throwing_sender_is_a_failed_send_not_an_exception()
    {
        var (svc, _, user) = Build(new FakeSender(throws: new InvalidOperationException("socket closed")));

        var result = (await svc.SendInvitationAsync(Org, user.UserID, null, "Acme", true))!;

        result.EmailSent.Should().BeFalse();
        result.Error.Should().Contain("socket closed");
        result.InviteLink.Should().NotBeNull();
    }

    [Fact]
    public async Task Unconfigured_email_sends_nothing_and_says_so_with_the_link()
    {
        var sender = new FakeSender();
        var (svc, _, user) = Build(sender, new AppSettings { Environment = 0, BaseUrl = "https://app.test" });

        var result = (await svc.SendInvitationAsync(Org, user.UserID, null, "Acme", true))!;

        sender.Sent.Should().BeEmpty("nothing is attempted without configuration");
        result.EmailSent.Should().BeFalse();
        result.EmailConfigured.Should().BeFalse();
        result.Error.Should().Contain("not configured");
        result.InviteLink.Should().NotBeNull();
    }

    [Fact]
    public async Task A_corrected_address_is_saved_gets_its_own_link_and_a_duplicate_or_invalid_one_is_refused()
    {
        var sender = new FakeSender();
        var (svc, db, user) = Build(sender);
        db.UserAccounts.Add(new UserAccount { FirstName = "B", Email = "taken@acme.test", Password = "x", RoleID = OrgAdminRole, OrganizationId = Org, CreatedDate = DateTime.UtcNow });
        db.SaveChanges();

        await svc.Invoking(s => s.SendInvitationAsync(Org, user.UserID, "taken@acme.test", "Acme", true)).Should().ThrowAsync<BadRequestException>();
        await svc.Invoking(s => s.SendInvitationAsync(Org, user.UserID, "not an address", "Acme", true)).Should().ThrowAsync<BadRequestException>();

        var result = (await svc.SendInvitationAsync(Org, user.UserID, " New@Acme.Test ", "Acme", issueNewToken: false))!;

        result.Email.Should().Be("new@acme.test");
        sender.Sent.Single().To.Should().Be("new@acme.test");
        db.UserAccounts.IgnoreQueryFilters().Single(u => u.UserID == user.UserID).InviteToken.Should().NotBe("oldtoken", "a corrected address never reuses the old link");
    }

    [Fact]
    public async Task An_account_that_is_already_set_up_or_belongs_to_another_organization_is_refused()
    {
        var (svc, _, setUp) = Build(new FakeSender(), invitePending: false, setUp: true);
        await svc.Invoking(s => s.SendInvitationAsync(Org, setUp.UserID, null, "Acme", true)).Should().ThrowAsync<BadRequestException>().WithMessage("*already set up*");
        await svc.Invoking(s => s.SendInvitationAsync(Guid.NewGuid(), setUp.UserID, null, "Acme", true)).Should().ThrowAsync<BadRequestException>();
    }

    [Fact]
    public async Task The_token_and_the_link_never_reach_the_logs()
    {
        var log = new CapturingLogger();
        var sender = new FakeSender(EmailSendResult.Failed("refused"));
        var (_, db, user) = Build(sender);
        // The provisioning service itself never logs; the sender (EmailSender) logs only the recipient. Prove the real sender's log lines carry no link.
        var real = new EmailSender(Options.Create(Configured()), log) { SmtpTransport = _ => throw new InvalidOperationException("refused") };
        var token = "secret-token-123";
        var result = await real.SendWithResultAsync("ann@acme.test", "Invite", $"<a href='https://app.test/auth/accept-invite?token={token}'>x</a>");

        result.Success.Should().BeFalse();
        log.Lines.Should().NotBeEmpty();
        log.Lines.Should().OnlyContain(l => !l.Contains(token) && !l.Contains("accept-invite"));
        _ = db; _ = user;
    }

    // ── e-mail health ────────────────────────────────────────────────────────

    [Fact]
    public void The_email_status_reports_configuration_and_the_last_send_without_any_credential()
    {
        var tracker = new EmailSendTracker();
        var provider = new EmailStatusProvider(Options.Create(Configured()), tracker);

        var before = provider.GetStatus();
        before.Should().Match<EmailStatusModel>(s => s.Provider == "SMTP" && s.Configured && s.LastSend == null && s.Hint == null);

        tracker.Record(false, "SMTP send failed: refused");
        provider.GetStatus().LastSend.Should().Match<EmailLastSend>(l => !l.Succeeded && l.Error!.Contains("refused"));
        tracker.Record(true, null);
        provider.GetStatus().LastSend.Should().Match<EmailLastSend>(l => l.Succeeded && l.Error == null);

        var json = System.Text.Json.JsonSerializer.Serialize(provider.GetStatus());
        foreach (var secret in new[] { "smtp.test", "\"u\"", "\"p\"", "no@reply.test" })
            json.Should().NotContain(secret, "the status never shows the host, user, password or sender address");
    }

    [Theory]
    [InlineData(0, "", "", "", "", false)]
    [InlineData(0, "smtp.test", "u", "p", "from@x.test", true)]
    [InlineData(0, "smtp.test", "u", "", "from@x.test", false)]
    [InlineData(1, "", "", "", "from@x.test", false)]
    public void Configured_means_the_channel_has_what_it_needs(int env, string host, string user, string pass, string from, bool expected)
    {
        var provider = new EmailStatusProvider(Options.Create(new AppSettings { Environment = env, SmtpHost = host, SmtpUser = user, SmtpPass = pass, SmtpFromEmail = from }), new EmailSendTracker());
        provider.IsConfigured.Should().Be(expected);
        provider.GetStatus().Provider.Should().Be(env == 0 ? "SMTP" : "SendGrid");
    }

    [Fact]
    public void SendGrid_is_configured_by_its_api_key()
    {
        new EmailStatusProvider(Options.Create(new AppSettings { Environment = 1, SendGridApiKey = "SG.x", SmtpFromEmail = "a@b.test" }), new EmailSendTracker()).IsConfigured.Should().BeTrue();
    }

    [Fact]
    public async Task The_real_sender_records_every_send_result_in_the_tracker_for_the_status_endpoint()
    {
        var tracker = new EmailSendTracker();
        var ok = new EmailSender(Options.Create(Configured()), NullLogger<EmailSender>.Instance, tracker) { SmtpTransport = _ => Task.CompletedTask };
        await ok.SendWithResultAsync("a@b.test", "s", "b");
        tracker.Last!.Succeeded.Should().BeTrue();

        var bad = new EmailSender(Options.Create(Configured()), NullLogger<EmailSender>.Instance, tracker) { SmtpTransport = _ => throw new InvalidOperationException("nope") };
        await bad.SendWithResultAsync("a@b.test", "s", "b");
        tracker.Last!.Should().Match<EmailLastSend>(l => !l.Succeeded && l.Error!.Contains("nope"));
    }

    private sealed class CapturingLogger : Microsoft.Extensions.Logging.ILogger<EmailSender>
    {
        public List<string> Lines { get; } = new();
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(Microsoft.Extensions.Logging.LogLevel logLevel) => true;
        public void Log<TState>(Microsoft.Extensions.Logging.LogLevel logLevel, Microsoft.Extensions.Logging.EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter) => Lines.Add(formatter(state, exception) + (exception?.ToString() ?? ""));
    }
}
