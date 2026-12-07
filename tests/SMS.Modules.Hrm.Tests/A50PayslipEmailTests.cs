using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SMS.Modules.Hrm.Domain;
using SMS.Modules.Hrm.Models;
using SMS.Modules.Hrm.Services.Pay;
using SMS.Shared.Common;
using SMS.Shared.Exceptions;
using SMS.Shared.Onboarding;
using Xunit;
using P = SMS.Shared.Authorization.PermissionCodes;

namespace SMS.Modules.Hrm.Tests;

/// <summary>The capturing sender: no network, ever. Every message it was asked to send is kept.</summary>
internal sealed class CapturingSender : IEmailSender
{
    public sealed record Sent(string To, string Subject, string Body, IReadOnlyList<EmailAttachment>? Attachments);
    public List<Sent> Messages { get; } = [];
    public bool Fail { get; set; }

    public Task SendAsync(string to, string subject, string htmlBody, IReadOnlyList<EmailAttachment>? attachments = null)
    {
        Messages.Add(new Sent(to, subject, htmlBody, attachments));
        return Task.CompletedTask;
    }

    public Task<EmailSendResult> SendWithResultAsync(string to, string subject, string htmlBody, IReadOnlyList<EmailAttachment>? attachments = null, CancellationToken ct = default)
    {
        if (Fail) return Task.FromResult(EmailSendResult.Failed($"The mailbox {to} refused the message."));
        Messages.Add(new Sent(to, subject, htmlBody, attachments));
        return Task.FromResult(EmailSendResult.Sent);
    }
}

internal sealed class FakeEmailTemplates : IEmailTemplateRenderer
{
    public List<(string Type, IReadOnlyDictionary<string, string?> Values)> Asked { get; } = [];
    public RenderedEmail? Answer { get; set; }
    public Task<RenderedEmail?> RenderAsync(string templateType, IReadOnlyDictionary<string, string?> placeholders, CancellationToken ct = default)
    {
        Asked.Add((templateType, placeholders));
        return Task.FromResult(Answer);
    }
}

internal sealed class ListLogger<T> : ILogger<T>
{
    public List<string> Lines { get; } = [];
    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
    public bool IsEnabled(LogLevel logLevel) => true;
    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
    {
        Lines.Add(formatter(state, exception));
        if (exception is not null) Lines.Add(exception.ToString());
    }
}

/// <summary>A50 D-30 / D-93 — the PayslipSent email: only to the employee's own address, only with the right permission, nothing identifying in a log.</summary>
public sealed class A50PayslipEmailTests
{
    private sealed class World
    {
        public PayHarness H = null!;
        public CapturingSender Sender = new();
        public FakeEmailTemplates Templates = new();
        public ListLogger<PayslipEmailService> Log = new();
        public IPayslipEmailService Email = null!;
        public EmployeeDetail Ali = null!;
        public EmployeeDetail Bano = null!;
        public EmployeeDetail Cara = null!;
        public PayrollRunModel Run = null!;
        public IPayrollRunService Runs = null!;
    }

    private static async Task<World> WorldAsync(bool finalize = true)
    {
        QuestPDF.Settings.License = QuestPDF.Infrastructure.LicenseType.Community;
        var w = new World { H = await new PayHarness().ReadyAsync() };
        w.Ali = await w.H.StaffAsync("Ali", 100_000m, 45_000m);
        w.Bano = await w.H.StaffAsync("Bano", 60_000m);
        w.Cara = await w.H.StaffAsync("Cara", 70_000m);
        var ali = await w.H.Db.Employees.FirstAsync(e => e.Uuid == w.Ali.Uuid);
        ali.UserId = 321; ali.WorkEmail = "ali.work@example.com"; ali.PersonalEmail = "ali.home@example.com";
        var bano = await w.H.Db.Employees.FirstAsync(e => e.Uuid == w.Bano.Uuid);
        bano.UserId = 322; bano.PersonalEmail = "bano.home@example.com";
        // Cara has no address on file.
        await w.H.Db.SaveChangesAsync();

        w.Runs = w.H.Runs();
        w.Run = await w.H.ApprovedRunAsync(w.Runs);
        if (finalize) await w.Runs.FinalizeAsync(w.H.Admin, w.Run.Uuid);
        w.Email = new PayslipEmailService(w.H.Db, w.H.Payslips, w.H.Core.Scope, w.Sender, w.Templates, new FixedName("Acme Traders"), w.Log);
        return w;
    }

    private sealed class FixedName(string name) : IOrganizationNameLookup
    {
        public Task<string?> GetNameAsync(Guid organizationId, CancellationToken ct = default) => Task.FromResult<string?>(name);
    }

    private static async Task<Guid> SlipOf(World w, EmployeeDetail e)
    {
        await w.H.Payslips.GenerateAllAsync(w.H.Admin, w.Run.Uuid);
        return (await w.H.Db.Payslips.FirstAsync(p => p.RunLine!.Employee!.Uuid == e.Uuid)).Uuid;
    }

    [Fact]
    public async Task HR_sends_one_payslip_to_the_employees_own_work_address_with_the_pdf_attached()
    {
        var w = await WorldAsync();
        var slip = await SlipOf(w, w.Ali);
        w.Templates.Answer = new RenderedEmail("Your payslip for October 2026", "<p>From the template</p>");

        var result = await w.Email.SendAsync(w.H.Admin, slip);

        result.Should().BeEquivalentTo(new PayslipEmailResult { Sent = true, Outcome = "SENT", SentTo = "a***@example.com" });
        var sent = w.Sender.Messages.Should().ContainSingle().Subject;
        sent.To.Should().Be("ali.work@example.com", "the work address wins over the personal one");
        sent.Subject.Should().Be("Your payslip for October 2026");
        sent.Body.Should().Be("<p>From the template</p>");
        sent.Attachments.Should().ContainSingle().Which.Should().Match<EmailAttachment>(a => a.ContentType == "application/pdf" && a.Content.Length > 500 && a.Content[0] == (byte)'%');

        var asked = w.Templates.Asked.Should().ContainSingle().Subject;
        asked.Type.Should().Be(EmailTemplateTypes.PayslipSent);
        asked.Values["PayPeriod"].Should().Be("October 2026");
        asked.Values["CompanyName"].Should().Be("Acme Traders");
        asked.Values["EmployeeName"].Should().Be("Ali Test");

        var audit = await w.H.Db.SensitiveAccessLogs.IgnoreQueryFilters().SingleAsync();
        (audit.Field, audit.Purpose, audit.UserId).Should().Be(("PAYSLIP_EMAIL", "Payslip emailed PAY-2026-10", 900));
    }

    [Fact]
    public async Task Without_an_organization_template_the_built_in_text_is_sent_and_it_encodes_the_name()
    {
        var w = await WorldAsync();
        var slip = await SlipOf(w, w.Ali);
        var row = await w.H.Db.Employees.FirstAsync(e => e.Uuid == w.Ali.Uuid);
        row.LastName = "<b>Khan</b>";
        await w.H.Db.SaveChangesAsync();

        await w.Email.SendAsync(w.H.Admin, slip);

        var sent = w.Sender.Messages.Single();
        sent.Subject.Should().Be("Your payslip for October 2026");
        sent.Body.Should().Contain("Dear Ali &lt;b&gt;Khan&lt;/b&gt;,").And.Contain("Acme Traders").And.NotContain("<b>Khan");
    }

    [Fact]
    public async Task The_personal_address_is_used_when_there_is_no_work_address()
    {
        var w = await WorldAsync();
        await w.Email.SendAsync(w.H.Admin, await SlipOf(w, w.Bano));
        w.Sender.Messages.Single().To.Should().Be("bano.home@example.com");
    }

    [Fact]
    public async Task An_employee_with_no_address_gets_a_clear_refusal_and_nothing_is_sent()
    {
        var w = await WorldAsync();
        var slip = await SlipOf(w, w.Cara);
        (await w.Email.Invoking(e => e.SendAsync(w.H.Admin, slip)).Should().ThrowAsync<UnprocessableEntityException>()).Which.Message.Should().StartWith("PAYSLIP_NO_EMAIL");
        w.Sender.Messages.Should().BeEmpty();
        (await w.H.Db.SensitiveAccessLogs.IgnoreQueryFilters().CountAsync()).Should().Be(0);
    }

    [Fact]
    public async Task An_invalid_address_on_file_is_not_used()
    {
        var w = await WorldAsync();
        var bano = await w.H.Db.Employees.FirstAsync(e => e.Uuid == w.Bano.Uuid);
        bano.PersonalEmail = "someone@x.com; boss@x.com";   // two addresses: never a valid single recipient
        await w.H.Db.SaveChangesAsync();
        var slip = await SlipOf(w, w.Bano);

        await w.Email.Invoking(e => e.SendAsync(w.H.Admin, slip)).Should().ThrowAsync<UnprocessableEntityException>();
        w.Sender.Messages.Should().BeEmpty();
    }

    [Fact]
    public async Task An_employee_emails_their_own_payslip_to_themselves_but_not_a_colleagues()
    {
        var w = await WorldAsync();
        var mine = await SlipOf(w, w.Ali);
        var theirs = await SlipOf(w, w.Bano);
        var self = w.H.Core.As(321, P.HRM_SELF_SERVICE);

        (await w.Email.SendAsync(self, mine)).Sent.Should().BeTrue();
        w.Sender.Messages.Single().To.Should().Be("ali.work@example.com");

        await w.Email.Invoking(e => e.SendAsync(self, theirs)).Should().ThrowAsync<NotFoundException>();
        w.Sender.Messages.Should().ContainSingle("a refused request sends nothing");
    }

    [Fact]
    public async Task A_caller_with_neither_payroll_view_in_scope_nor_the_slip_gets_a_404()
    {
        var w = await WorldAsync();
        var slip = await SlipOf(w, w.Ali);
        await w.Email.Invoking(e => e.SendAsync(w.H.Core.As(999, P.HRM_PAYROLL_VIEW), slip)).Should().ThrowAsync<NotFoundException>("payroll view without any scope reaches nobody");
        await w.Email.Invoking(e => e.SendAsync(w.H.Core.As(999, P.HRM_SELF_SERVICE), slip)).Should().ThrowAsync<NotFoundException>();
        await w.Email.Invoking(e => e.SendAsync(w.H.Admin, Guid.NewGuid())).Should().ThrowAsync<NotFoundException>();
        w.Sender.Messages.Should().BeEmpty();
    }

    [Fact]
    public async Task A_reversed_runs_payslip_is_not_emailed()
    {
        var w = await WorldAsync();
        var slip = await SlipOf(w, w.Ali);
        var run = await w.H.Db.PayrollRuns.FirstAsync();
        run.Status = PayrollRunStatuses.Reversed;
        await w.H.Db.SaveChangesAsync();

        (await w.Email.Invoking(e => e.SendAsync(w.H.Admin, slip)).Should().ThrowAsync<ConflictException>()).Which.Message.Should().StartWith("PAYROLL_NOT_FINALIZED");
        w.Sender.Messages.Should().BeEmpty();
    }

    [Fact]
    public async Task A_failing_sender_reports_the_failure_records_nothing_and_logs_no_address()
    {
        var w = await WorldAsync();
        var slip = await SlipOf(w, w.Ali);
        w.Sender.Fail = true;

        var result = await w.Email.SendAsync(w.H.Admin, slip);

        result.Should().BeEquivalentTo(new PayslipEmailResult { Sent = false, Outcome = "SEND_FAILED", SentTo = null });
        (await w.H.Db.SensitiveAccessLogs.IgnoreQueryFilters().CountAsync()).Should().Be(0, "nothing was sent, so nothing is recorded as sent");
        w.Log.Lines.Should().NotBeEmpty().And.OnlyContain(l => !l.Contains("example.com") && !l.Contains("refused"));
    }

    [Fact]
    public async Task Nothing_identifying_reaches_a_log()
    {
        var w = await WorldAsync();
        var slip = await SlipOf(w, w.Ali);
        await w.Email.SendAsync(w.H.Admin, slip);
        w.Sender.Fail = true;
        await w.Email.SendAsync(w.H.Admin, slip);
        await w.Email.SendRunAsync(w.H.Admin, w.Run.Uuid, new PayslipBulkEmailRequest { Resend = true });

        var logs = string.Join("\n", w.Log.Lines);
        logs.Should().NotBeEmpty();
        foreach (var secret in new[] { "Ali", "Bano", "Cara", "Test", "example.com", "@", "Acme", "Net pay", "ali.work", "PAY-2026", "refused" })
            logs.Should().NotContain(secret, "a log line must not carry a name, an address, an amount or a document number");
        logs.Should().NotMatchRegex(@"\d,\d{3}", "no amount").And.NotMatchRegex(@"\d\.\d\d", "no amount");
    }

    // ── a whole run ─────────────────────────────────────────────────────────────

    [Fact]
    public async Task The_run_needs_the_payslip_email_permission_and_access_to_everyone()
    {
        var w = await WorldAsync();
        await w.Email.Invoking(e => e.SendRunAsync(w.H.Core.As(50, P.HRM_PAYROLL_VIEW, P.HRM_PAYROLL_RUN, P.HRM_SCOPE_ALL), w.Run.Uuid, null)).Should().ThrowAsync<ForbiddenException>();
        await w.Email.Invoking(e => e.SendRunAsync(w.H.Core.As(53, P.HRM_PAYROLL_PAY, P.HRM_PAYROLL_FINALIZE, P.HRM_PAYROLL_VIEW, P.HRM_SCOPE_ALL), w.Run.Uuid, null))
            .Should().ThrowAsync<ForbiddenException>("D-98: paying payroll is not the permission to mail payslips");
        await w.Email.Invoking(e => e.SendRunAsync(w.H.Core.As(51, P.HRM_PAYSLIP_EMAIL, P.HRM_PAYROLL_VIEW), w.Run.Uuid, null)).Should().ThrowAsync<ForbiddenException>("no all-employee scope");
        w.Sender.Messages.Should().BeEmpty();

        var holder = await w.Email.SendRunAsync(w.H.Core.As(52, P.HRM_PAYSLIP_EMAIL, P.HRM_SCOPE_ALL, P.HRM_PAYROLL_VIEW), w.Run.Uuid, null);
        holder.Sent.Should().Be(2);
    }

    [Fact]
    public async Task The_single_payslip_rule_is_unchanged_by_the_bulk_permission()
    {
        var w = await WorldAsync();
        var slip = await SlipOf(w, w.Ali);
        // payroll view in scope is enough for one payslip; holding the bulk permission alone is not.
        (await w.Email.SendAsync(w.H.Core.As(60, P.HRM_PAYROLL_VIEW, P.HRM_SCOPE_ALL), slip)).Sent.Should().BeTrue();
        await w.Email.Invoking(e => e.SendAsync(w.H.Core.As(61, P.HRM_PAYSLIP_EMAIL, P.HRM_SCOPE_ALL), slip)).Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task The_run_goes_to_each_employees_own_address_once_and_reports_who_has_none()
    {
        var w = await WorldAsync();

        var result = await w.Email.SendRunAsync(w.H.Admin, w.Run.Uuid, null);

        (result.Sent, result.NoAddress, result.Failed, result.AlreadySent).Should().Be((2, 1, 0, 0));
        result.NoAddressEmployeeNumbers.Should().ContainSingle();
        w.Sender.Messages.Select(m => m.To).Should().BeEquivalentTo("ali.work@example.com", "bano.home@example.com");
        w.Sender.Messages.Should().OnlyContain(m => m.Attachments!.Count == 1);

        var again = await w.Email.SendRunAsync(w.H.Admin, w.Run.Uuid, null);
        (again.Sent, again.AlreadySent, again.NoAddress).Should().Be((0, 2, 1), "a second click does not mail everyone again");
        w.Sender.Messages.Should().HaveCount(2);

        var resend = await w.Email.SendRunAsync(w.H.Admin, w.Run.Uuid, new PayslipBulkEmailRequest { Resend = true });
        resend.Sent.Should().Be(2);
        w.Sender.Messages.Should().HaveCount(4);
    }

    [Fact]
    public async Task A_run_that_is_not_finalized_is_refused()
    {
        var w = await WorldAsync(finalize: false);
        (await w.Email.Invoking(e => e.SendRunAsync(w.H.Admin, w.Run.Uuid, null)).Should().ThrowAsync<ConflictException>()).Which.Message.Should().StartWith("PAYROLL_NOT_FINALIZED");
        w.Sender.Messages.Should().BeEmpty();
    }

    [Fact]
    public async Task Without_a_configured_sender_the_service_says_so()
    {
        var w = await WorldAsync();
        var slip = await SlipOf(w, w.Ali);
        var bare = new PayslipEmailService(w.H.Db, w.H.Payslips, w.H.Core.Scope);
        (await bare.Invoking(e => e.SendAsync(w.H.Admin, slip)).Should().ThrowAsync<ConflictException>()).Which.Message.Should().StartWith("PAYSLIP_EMAIL_UNAVAILABLE");
    }

    [Fact]
    public void The_endpoints_are_gated_by_the_right_permissions()
    {
        var single = typeof(SMS.Modules.Hrm.Controllers.PayslipEmailController).GetMethod("Send")!;
        var bulk = typeof(SMS.Modules.Hrm.Controllers.PayslipEmailController).GetMethod("SendRun")!;
        PermissionsOf(single).Should().BeEquivalentTo(P.HRM_PAYROLL_VIEW, P.HRM_SELF_SERVICE);
        PermissionsOf(bulk).Should().BeEquivalentTo(P.HRM_PAYSLIP_EMAIL);
    }

    private static IEnumerable<string> PermissionsOf(System.Reflection.MethodInfo m) =>
        System.Reflection.CustomAttributeExtensions.GetCustomAttributes<SMS.Shared.Authorization.RequirePermissionAttribute>(m, true).SelectMany(a => a.AnyOf);
}
