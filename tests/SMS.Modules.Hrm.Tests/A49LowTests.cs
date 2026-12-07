using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using SMS.Modules.Hrm.Domain;
using SMS.Modules.Hrm.Models;
using SMS.Modules.Hrm.Services;
using SMS.Modules.Hrm.Services.Pay;
using SMS.Shared.Common;
using SMS.Shared.Exceptions;
using Xunit;
using P = SMS.Shared.Authorization.PermissionCodes;

namespace SMS.Modules.Hrm.Tests;

/// <summary>REV49-7, 9, 10 and the save-then-submit cancellation fix (leave, expense claim, salary change).</summary>
public sealed class A49LowTests
{
    // ── REV49-7: the approver is found by permission, not in the first 200 users ────────────────────────────────────

    private sealed class BigDirectory : IOrgUserDirectory
    {
        public int Holder { get; init; }
        public int FindCalls { get; private set; }
        private IEnumerable<OrgUserInfo> All() => Enumerable.Range(1, 300).Select(i => new OrgUserInfo(i, "U" + i, $"u{i}@x.test", true, i == Holder ? [P.HRM_LEAVE_APPROVE] : []));
        public Task<IReadOnlyList<OrgUserInfo>> GetUsersAsync(Guid organizationId, IReadOnlyCollection<int> userIds, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<OrgUserInfo>>(All().Where(u => userIds.Contains(u.UserId)).ToList());
        // The capped search the old code used: the first 200 only.
        public Task<IReadOnlyList<OrgUserInfo>> SearchAsync(Guid organizationId, string? search, int limit, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<OrgUserInfo>>(All().Take(Math.Min(limit, 200)).ToList());
        public Task<IReadOnlyList<OrgUserInfo>> FindByPermissionAsync(Guid organizationId, string permission, int limit, CancellationToken ct = default)
        {
            FindCalls++;
            return Task.FromResult<IReadOnlyList<OrgUserInfo>>(All().Where(u => u.Permissions.Contains(permission)).OrderBy(u => u.UserId).Take(limit).ToList());
        }
    }

    [Fact]
    public async Task The_fallback_approver_is_found_even_when_the_org_has_more_than_200_users()
    {
        var h = await AttHarness.Memory().ReadyAsync();
        var directory = new BigDirectory { Holder = 250 };
        var gateway = new HrmApprovalGateway(h.Db, h.Workflow, directory);
        var approver = await gateway.ResolveApproverAsync(h.Admin(), null, P.HRM_LEAVE_APPROVE, CancellationToken.None);
        approver.Should().Be(250);
        directory.FindCalls.Should().Be(1);

        var nobody = new HrmApprovalGateway(h.Db, h.Workflow, new BigDirectory { Holder = 0 });
        (await nobody.ResolveApproverAsync(h.Admin(), null, P.HRM_LEAVE_APPROVE, CancellationToken.None)).Should().BeNull();
    }

    [Fact]
    public async Task A_directory_without_the_filter_still_works_through_the_default()
    {
        var h = await AttHarness.Memory().ReadyAsync();
        var users = new FakeUsers();
        users.Add(7, "Holder", P.HRM_LEAVE_APPROVE);
        users.Add(8, "Other");
        (await ((IOrgUserDirectory)users).FindByPermissionAsync(h.Org, P.HRM_LEAVE_APPROVE, 5)).Select(u => u.UserId).Should().Equal(7);
    }

    // ── REV49-9: a lost calculation no longer blocks the run for ever ──────────────────────────────────────────────

    [Fact]
    public void A_running_entry_with_no_progress_for_the_stale_window_can_be_started_again()
    {
        var now = new DateTime(2026, 11, 1, 10, 0, 0, DateTimeKind.Utc);
        var tracker = new PayrollProgressTracker { Clock = () => now, StaleAfter = TimeSpan.FromMinutes(15) };
        var run = Guid.NewGuid();
        tracker.TryStart(run, 500).Should().BeTrue();

        now = now.AddMinutes(10);
        tracker.TryStart(run, 500).Should().BeFalse("it is still inside the window");
        tracker.Progress(run, 100, 500); // a live job reports progress
        now = now.AddMinutes(10);
        tracker.TryStart(run, 500).Should().BeFalse("progress 10 minutes ago keeps it alive");
        tracker.Get(run)!.Running.Should().BeTrue();

        now = now.AddMinutes(20);
        tracker.Get(run)!.Running.Should().BeFalse("the screen stops saying it is running");
        tracker.Get(run)!.Error.Should().Contain("did not finish");
        tracker.TryStart(run, 500).Should().BeTrue("the lost job can be queued again");
        tracker.Get(run)!.Processed.Should().Be(0);
    }

    // ── REV49-10: the payment date is checked against the GL period ────────────────────────────────────────────────

    private static async Task<(PayHarness H, IPayrollRunService Runs, PayrollRunModel Run)> PostedRunAsync(bool glActive)
    {
        var h = await new PayHarness().ReadyAsync();
        await h.StaffAsync("Ali", 100_000m);
        h.Readiness.Answer = new PayrollPostingReadiness { InternalGlActive = glActive, NoTarget = !glActive };
        h.Gateway.PostsToGl();
        var runs = h.Runs();
        var run = await h.ApprovedRunAsync(runs);
        await runs.FinalizeAsync(h.Admin, run.Uuid);
        return (h, runs, run);
    }

    [Fact]
    public async Task Pay_refuses_a_payment_date_in_a_closed_period_and_leaves_the_run_unpaid()
    {
        var (h, runs, run) = await PostedRunAsync(glActive: true);
        var paidOn = new DateOnly(2026, 11, 2);
        h.Periods.Closed.Add(paidOn);
        var pay = () => runs.PayAsync(h.Admin, run.Uuid, new PayrollPayRequest { PaidOn = paidOn, Reference = "R" });
        await pay.Should().ThrowAsync<ConflictException>().WithMessage("PAYROLL_PERIOD_CLOSED*");
        h.Db.ChangeTracker.Clear();
        (await runs.GetAsync(h.Admin, run.Uuid)).Status.Should().NotBe("Paid");
        (await h.Db.PayrollPostings.IgnoreQueryFilters().CountAsync(p => p.Kind == PayrollPostingKinds.PayrollPayment)).Should().Be(0);

        h.Periods.Closed.Clear();
        (await runs.PayAsync(h.Admin, run.Uuid, new PayrollPayRequest { PaidOn = paidOn, Reference = "R" })).Status.Should().Be("Paid");
    }

    [Fact]
    public async Task Pay_does_not_ask_the_period_guard_when_there_is_no_active_gl()
    {
        var (h, runs, run) = await PostedRunAsync(glActive: false);
        h.Periods.Closed.Add(new DateOnly(2026, 11, 2)); // an HR-only tenant has no open periods
        (await runs.PayAsync(h.Admin, run.Uuid, new PayrollPayRequest { PaidOn = new DateOnly(2026, 11, 2), Reference = "R" })).Status.Should().Be("Paid");
    }

    // ── a cancelled token must not orphan a request (leave, expense claim, salary change) ──────────────────────────

    [Fact]
    public async Task A_caller_that_disconnects_while_a_leave_request_is_being_submitted_does_not_orphan_it()
    {
        var h = await AttHarness.Memory().ReadyAsync();
        var e = await h.HireAsync();
        var annual = await h.LeaveTypeAsync("ANNUAL");
        await h.Leave.AllocateAsync(h.Admin(), new LeaveAllocateRequest { EmployeeUuid = e.Uuid, LeaveTypeUuid = annual, Days = 10, Year = 2026 });
        using var cts = new CancellationTokenSource();
        h.Workflow.OnSubmit = cts.Cancel;

        try
        {
            await h.Leave.RequestLeaveAsync(h.Admin(), new LeaveRequestCreate { EmployeeUuid = e.Uuid, LeaveTypeUuid = annual, FromDate = new DateOnly(2026, 6, 1), ToDate = new DateOnly(2026, 6, 1) }, cts.Token);
        }
        catch (OperationCanceledException) { } // the final read may notice the cancellation; the request must be whole by then

        h.Db.ChangeTracker.Clear();
        var row = await h.Db.LeaveRequests.IgnoreQueryFilters().SingleAsync();
        row.Status.Should().Be(LeaveRequestStatuses.Pending);
        row.ApprovalUuid.Should().NotBeNull("a Pending request always has its approval");
        h.Workflow.LastSubmit.Should().NotBeNull();
    }

    [Fact]
    public async Task A_caller_that_disconnects_while_an_expense_claim_is_being_submitted_does_not_leave_it_without_an_approval()
    {
        var l = await new LifeHarness().InitAsync();
        var e = await l.H.EmployeeAsync(l.B, "Zainab", "Malik", userId: 7);
        var cat = await l.Categories.CreateAsync(l.H.Admin(), new ExpenseCategoryUpsert { Code = "TAXI", Name = "Taxi", AccountCode = "6310" });
        var me = l.H.As(7, P.HRM_SELF_SERVICE);
        var day = new DateOnly(2026, 3, 10);
        var claim = await l.Claims.CreateAsync(me, new ExpenseClaimUpsert
        {
            SettlementMethod = "SeparatePayment", PaymentMode = "OwnAccount", ClaimDate = day,
            Lines = [new ExpenseLineUpsert { CategoryUuid = cat.Uuid, ExpenseDate = day, Amount = 500m, Description = "Taxi" }]
        });
        using var cts = new CancellationTokenSource();
        l.Approvals.OnSubmit = cts.Cancel;

        try { await l.Claims.SubmitAsync(me, claim.Uuid, cts.Token); }
        catch (OperationCanceledException) { }

        l.H.Db.ChangeTracker.Clear();
        var row = await l.H.Db.ExpenseClaims.IgnoreQueryFilters().SingleAsync(c => c.Uuid == claim.Uuid);
        row.Status.Should().Be(ExpenseClaimStatuses.Submitted);
        row.ApprovalUuid.Should().NotBeNull("a Submitted claim always has its approval");
    }

    [Fact]
    public async Task A_caller_that_disconnects_while_a_salary_change_is_being_submitted_keeps_the_approval_linked()
    {
        var h = await new PayHarness().ReadyAsync();
        var e = await h.StaffAsync("Ali", 100_000m);
        var std = await h.StandardAsync();
        var basic = std.Lines.First(l => l.ComponentCode == "BASIC").ComponentUuid;
        var draft = await h.Salaries.CreateAsync(h.Admin, e.Uuid, new SalaryAssignmentCreate { StructureUuid = std.Uuid, EffectiveFrom = new DateOnly(2026, 11, 1), Lines = [new() { ComponentUuid = basic, Amount = 120_000m }] });
        using var cts = new CancellationTokenSource();
        h.Approvals.OnSubmit = cts.Cancel;

        try { await h.Salaries.SubmitAsync(h.Admin, draft.Uuid, cts.Token); }
        catch (OperationCanceledException) { }

        h.Db.ChangeTracker.Clear();
        var row = await h.Db.SalaryAssignments.IgnoreQueryFilters().SingleAsync(a => a.Uuid == draft.Uuid);
        row.ApprovalStatus.Should().Be(SalaryAssignmentStatuses.PendingApproval);
        row.ApprovalUuid.Should().NotBeNull();
    }
}
