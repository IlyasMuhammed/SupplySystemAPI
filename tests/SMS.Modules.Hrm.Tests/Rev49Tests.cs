using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using SMS.Modules.Hrm.Domain;
using SMS.Modules.Hrm.Security;
using SMS.Modules.Hrm.Services.Life;
using SMS.Shared.Exceptions;
using SMS.Modules.Hrm.Models;
using SMS.Modules.Hrm.Services;
using SMS.Modules.Hrm.Services.Pay;
using SMS.WorkflowEngine.Models;
using SMS.WorkflowEngine.Services;
using Xunit;
using P = SMS.Shared.Authorization.PermissionCodes;

namespace SMS.Modules.Hrm.Tests;

/// <summary>REV-49 review fixes (docs/hrm/ADDENDUM-49-ANALYSIS.md "Review (REV-49)").</summary>
public sealed class Rev49Tests
{
    [Fact]
    public async Task REV49_1_the_fallback_approver_is_never_the_employee_the_document_is_about()
    {
        var h = await AttHarness.Memory().ReadyAsync();
        // The employee holds the approving permission and has the lowest user id, so the old fallback picked them.
        h.Users.Add(77, "Self approver", P.HRM_SALARY_APPROVE);
        h.Users.Add(950, "Other approver", P.HRM_SALARY_APPROVE);
        var subject = await h.HireAsync("Hina", userId: 77);
        var gateway = new HrmApprovalGateway(h.Db, h.Workflow, h.Users);

        var approver = await gateway.ResolveApproverAsync(h.Admin(), await h.IdOfAsync(subject.Uuid), P.HRM_SALARY_APPROVE, default);

        approver.Should().Be(950);
    }

    [Fact]
    public async Task REV49_2_a_system_component_saves_when_the_editor_sends_no_code_or_type()
    {
        var h = await new PayHarness().ReadyAsync();
        var basic = (await h.Components.ListAsync(h.Admin)).First(c => c.Code == "BASIC");

        // What the screen sends: code and type are hidden for a system row, so they arrive as null.
        var saved = await h.Components.UpdateAsync(h.Admin, basic.Uuid, new SalaryComponentUpsert
        {
            Code = null!, Type = null!, Name = "Basic salary (renamed)", CalcMethod = "Fixed", PostingRole = basic.PostingRole, IsTaxable = basic.IsTaxable, InGross = basic.InGross
        });

        saved.Code.Should().Be("BASIC");
        saved.Type.Should().Be(basic.Type);
        saved.Name.Should().Be("Basic salary (renamed)");
    }

    private static async Task<(LifeHarness l, EmployeeDetail e, int id)> LeaverAsync()
    {
        var l = await new LifeHarness().InitAsync();
        var e = await l.H.EmployeeAsync(l.B, "Zainab", "Malik");
        var id = await l.IdOf(e.Uuid);
        await l.SalaryAsync(id);
        var row = await l.H.Db.Employees.IgnoreQueryFilters().FirstAsync(x => x.Id == id);
        row.JoinDate = new DateOnly(2026, 2, 1);
        var rate = await l.H.Db.StatutoryRates.IgnoreQueryFilters().FirstOrDefaultAsync(r => r.OrganizationId == l.H.Org && r.RateType == StatutoryRateTypes.Gratuity);
        if (rate is null)
        {
            rate = new StatutoryRate { OrganizationId = l.H.Org, RateType = StatutoryRateTypes.Gratuity, Name = "Gratuity", EmployerPercent = 100m, EffectiveFrom = new DateOnly(2020, 1, 1) };
            l.H.Db.StatutoryRates.Add(rate);
        }
        rate.IsVerified = true;
        await l.H.Db.SaveChangesAsync();
        return (l, e, id);
    }

    [Theory]
    [InlineData(PayrollRunStatuses.Calculated, "SETTLEMENT_PAYROLL_IN_PROGRESS")]
    [InlineData(PayrollRunStatuses.Finalized, "SETTLEMENT_STALE")]
    public async Task REV49_4_a_settlement_is_not_posted_while_a_payroll_run_pays_the_same_days(string runStatus, string code)
    {
        var (l, e, id) = await LeaverAsync();
        var s = await l.Settlements.ComputeAsync(l.H.Admin(), new SettlementComputeRequest { EmployeeUuid = e.Uuid, LastWorkingDay = new DateOnly(2026, 3, 15) });
        s.Lines.Should().Contain(x => x.Code == "REMSAL");
        await l.Settlements.ApproveAsync(l.H.Admin(), s.Uuid);

        var march = await l.RunAsync("MAR", runStatus, month: 3);
        l.H.Db.PayrollRunLines.Add(new PayrollRunLine { OrganizationId = l.H.Org, RunId = march.Id, EmployeeId = id });
        await l.H.Db.SaveChangesAsync();

        (await FluentActions.Awaiting(() => l.Settlements.PostAsync(l.H.Admin(), s.Uuid)).Should().ThrowAsync<ConflictException>()).Which.Message.Should().StartWith(code);

        // A blocked line pays nothing: the post goes through.
        var line = await l.H.Db.PayrollRunLines.IgnoreQueryFilters().FirstAsync(x => x.RunId == march.Id);
        line.IsBlocked = true;
        await l.H.Db.SaveChangesAsync();
        (await l.Settlements.PostAsync(l.H.Admin(), s.Uuid)).Status.Should().Be("Posted");
    }

    [Fact]
    public async Task REV49_4_payroll_blocks_the_line_of_someone_whose_settlement_pays_days_of_the_period()
    {
        var h = await new PayHarness().ReadyAsync();
        var leaver = await h.StaffAsync("Leaver", 100_000m);
        var stays = await h.StaffAsync("Stays", 100_000m);
        var leaverId = await h.Db.Employees.IgnoreQueryFilters().Where(x => x.Uuid == leaver.Uuid).Select(x => x.Id).FirstAsync();
        var settlement = new FinalSettlement { OrganizationId = h.Org, EmployeeId = leaverId, SettlementNumber = "FS-2026-00001", LastWorkingDay = new DateOnly(2026, 10, 15), Status = SettlementStatuses.Draft };
        settlement.Lines.Add(new FinalSettlementLine { OrganizationId = h.Org, Code = "REMSAL", Description = "Salary", Type = "Earning", Amount = 48_387.10m, Basis = 15m, PostingRole = "DEFAULT_SALARY_EXPENSE", Sequence = 1 });
        h.Db.FinalSettlements.Add(settlement);
        await h.Db.SaveChangesAsync();

        var runs = h.Runs();
        var run = await h.NewRunAsync(runs);
        await runs.CalculateAsync(h.Admin, run.Uuid);

        var blocked = await h.LineAsync(runs, run.Uuid, leaver.Uuid);
        blocked.IsBlocked.Should().BeTrue();
        blocked.BlockReason.Should().Contain("FS-2026-00001");
        (await h.LineAsync(runs, run.Uuid, stays.Uuid)).IsBlocked.Should().BeFalse();

        // Cancelled: payroll pays the person again.
        var stored = await h.Db.FinalSettlements.IgnoreQueryFilters().FirstAsync(x => x.Id == settlement.Id);
        stored.Status = SettlementStatuses.Cancelled;
        await h.Db.SaveChangesAsync();
        await runs.CalculateAsync(h.Admin, run.Uuid);
        (await h.LineAsync(runs, run.Uuid, leaver.Uuid)).IsBlocked.Should().BeFalse();
    }

    [Fact]
    public async Task REV49_5_the_employee_lookup_is_scoped_and_carries_no_personal_fields()
    {
        var h = new HrmHarness();
        var b = await h.BaseAsync();
        var boss = await h.EmployeeAsync(b, "Boss", userId: 1, department: b.Ops);
        var report = await h.EmployeeAsync(b, "Report", userId: 2, department: b.Ops, manager: boss.Uuid);
        await h.EmployeeAsync(b, "Elsewhere", department: b.Sales);

        var all = await h.Employees.LookupAsync(h.Admin(), null, 200);
        all.Select(e => e.FullName).Should().Contain(n => n.StartsWith("Elsewhere"));

        // A leave manager with no scope code: themselves and their team only.
        var team = await h.Employees.LookupAsync(new HrmCaller(h.Org, 1, [P.HRM_LEAVE_MANAGE]), "Re", 200);
        team.Select(e => e.Uuid).Should().Equal(report.Uuid);
        typeof(SMS.Modules.Hrm.Models.EmployeeLookupItem).GetProperties().Select(p => p.Name).Should().BeEquivalentTo(["Uuid", "EmployeeNumber", "FullName", "Status", "DepartmentName"]);
    }

    [Fact]
    public async Task QA49_1_a_period_with_no_tax_table_blocks_every_line_with_what_to_do_never_a_zero_tax()
    {
        var h = await new PayHarness().ReadyAsync();
        var e = await h.StaffAsync("Notax", 100_000m);
        var runs = h.Runs();
        // The harness's table ends 2027-06-30 and the seed's 2026-06-30: nothing covers October 2027.
        var run = await runs.CreateAsync(h.Admin, new PayrollRunCreate { PeriodStart = new DateOnly(2027, 10, 1), PeriodEnd = new DateOnly(2027, 10, 31), PayDate = new DateOnly(2027, 11, 1) });
        await runs.CalculateAsync(h.Admin, run.Uuid);

        var line = await h.LineAsync(runs, run.Uuid, e.Uuid);
        line.IsBlocked.Should().BeTrue();
        line.BlockReason.Should().Contain("No income tax table covers 2027-10-01 to 2027-10-31").And.Contain("Tax tables");
    }

    private sealed class CancelRecorder : IWorkflowActionService
    {
        public List<CancelCommand> Cancels { get; } = [];
        public Task<Guid> CancelAsync(CancelCommand command) { Cancels.Add(command); return Task.FromResult(command.ApprovalUUID); }
        public Task<Guid> SubmitAsync(SubmitDocumentCommand command) => throw new NotSupportedException();
        public Task<Guid> ApproveAsync(ApproveCommand command) => throw new NotSupportedException();
        public Task<Guid> RejectAsync(RejectCommand command) => throw new NotSupportedException();
        public Task<Guid> RecallAsync(RecallCommand command) => throw new NotSupportedException();
        public Task<Guid> ReissueAsync(ReissueCommand command) => throw new NotSupportedException();
        public Task<Guid> DelegateAsync(DelegateCommand command) => throw new NotSupportedException();
        public Task<Guid> ApproveByDocumentAsync(string interfaceCode, Guid documentId, int approvedBy, string? remarks = null) => throw new NotSupportedException();
        public Task<Guid> RejectByDocumentAsync(string interfaceCode, Guid documentId, int rejectedBy, string rejectionReason) => throw new NotSupportedException();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task REV49_3_a_salary_decided_on_the_screen_closes_its_workflow_approval(bool approve)
    {
        var h = await new PayHarness().ReadyAsync();
        var workflow = new CancelRecorder();
        var salaries = new SalaryAssignmentService(h.Db, h.Core.Scope, h.Approvals, new SalaryDecisions(h.Db), workflow);
        var employee = await h.Core.Employees.CreateAsync(h.Admin, new EmployeeUpsert
        {
            FirstName = "Sara", LastName = "Test", JoinDate = new DateOnly(2026, 1, 1), Employment = h.Core.Hire(h.Structure, new DateOnly(2026, 1, 1))
        });
        var std = await h.StandardAsync();
        var draft = await salaries.CreateAsync(h.Admin, employee.Uuid, new SalaryAssignmentCreate
        {
            StructureUuid = std.Uuid, EffectiveFrom = new DateOnly(2026, 1, 1),
            Lines = [new() { ComponentUuid = std.Lines.First(l => l.ComponentCode == "BASIC").ComponentUuid, Amount = 100_000m }]
        });
        await salaries.SubmitAsync(h.Admin, draft.Uuid);

        var decided = approve ? await salaries.ApproveAsync(h.Admin, draft.Uuid) : await salaries.RejectAsync(h.Admin, draft.Uuid, "No");

        decided.ApprovalStatus.Should().Be(approve ? "Approved" : "Rejected");
        workflow.Cancels.Should().ContainSingle().Which.CancelledBy.Should().Be(h.Admin.UserId);
    }
}
