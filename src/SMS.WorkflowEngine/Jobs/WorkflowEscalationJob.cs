using Hangfire;
using Microsoft.EntityFrameworkCore;
using SMS.Shared.Authorization;
using SMS.Shared.Common;
using SMS.WorkflowEngine.Data;
using SMS.WorkflowEngine.Domain;

namespace SMS.WorkflowEngine.Jobs;

internal sealed class WorkflowEscalationJob : IWorkflowEscalationJob
{
    private readonly WorkflowDbContext    _db;
    private readonly IOrgChartService     _orgChart;
    private readonly INotificationService _notifications;
    private readonly IOrgUserDirectory    _users;

    public WorkflowEscalationJob(
        WorkflowDbContext    db,
        IOrgChartService     orgChart,
        INotificationService notifications,
        IOrgUserDirectory    users)
    {
        _db            = db;
        _orgChart      = orgChart;
        _notifications = notifications;
        _users         = users;
    }

    // ── Tier 1 ───────────────────────────────────────────────────────────────

    public async Task EscalateStepAsync(Guid stepUuid)
    {
        var step = await _db.DocumentApprovalSteps
            .Include(s => s.Approval)
            .FirstOrDefaultAsync(s => s.UUID == stepUuid && s.Status == "PENDING");

        if (step is null) return; // already acted on or cancelled — idempotent

        var now      = DateTime.UtcNow;
        var approval = step.Approval;

        // ── Mark escalated ───────────────────────────────────────────────────
        step.IsEscalated     = true;
        step.ModifiedDate    = now;
        approval.IsEscalated = true;
        approval.ModifiedDate = now;

        // ── Audit log ────────────────────────────────────────────────────────
        _db.WorkflowAuditLogs.Add(new WorkflowAuditLog
        {
            UUID           = Guid.NewGuid(),
            // Explicit, not auto-stamped: this job runs on a Hangfire worker thread with no
            // HttpContext, so the ambient ITenantContext can't know which org this escalation
            // belongs to — it must be copied from the approval being escalated.
            OrganizationId = approval.OrganizationId,
            ApprovalId  = approval.Id,
            StepNumber  = step.StepNumber,
            Action      = "ESCALATED",
            PerformedBy = 0, // system action
            PerformedAt = now,
            FromStatus  = "PENDING",
            ToStatus    = "PENDING",
            Remarks     = $"SLA breached on step '{step.StepName}'. Tier 1 escalation fired.",
            CreatedBy   = 0,
            CreatedDate = now
        });

        // ── Schedule Tier 2 job ──────────────────────────────────────────────
        // Tier 2 fires at now + 50% of the step SLA hours (so total elapsed = 1.5 × SLA)
        var tier2Delay = step.SlaHours.HasValue
            ? TimeSpan.FromHours(step.SlaHours.Value * 0.5)
            : TimeSpan.FromHours(4); // fallback: 4-hour grace period when no SLA defined

        var tier2JobId = BackgroundJob.Schedule<IWorkflowEscalationJob>(
            j => j.EscalateSecondTierAsync(stepUuid),
            tier2Delay);

        step.EscalationJobIdTier2 = tier2JobId;

        await _db.SaveChangesAsync();

        // ── Notify approver and supervisor (post-save, best-effort) ──────────
        var docRef      = $"{approval.InterfaceCode}-{approval.DocumentNumber}";
        var approverMsg = $"Action required: approval step '{step.StepName}' for document {docRef} " +
                          $"has exceeded its SLA deadline. Please take action immediately.";

        if (step.AssignedTo.HasValue)
        {
            await _notifications.TryCreateAsync(new NotificationRequest(
                UserId      : step.AssignedTo.Value,
                Type        : "ESCALATION",
                Title       : "SLA Breach — Approval Overdue",
                Message     : approverMsg,
                Category    : "Workflow",
                EntityType  : "DocumentApproval",
                EntityUuid  : approval.UUID.ToString(),
                CreatedBy   : 0));

            var supervisor = await _orgChart.GetSupervisorAsync(step.AssignedTo.Value);
            if (supervisor is not null)
            {
                await _notifications.TryCreateAsync(new NotificationRequest(
                    UserId      : supervisor.UserId,
                    Type        : "ESCALATION",
                    Title       : "SLA Escalation Alert",
                    Message     : $"Approver '{step.ResolvedApproverName}' has not acted on " +
                                  $"step '{step.StepName}' for document {docRef} past its SLA deadline.",
                    Category    : "Workflow",
                    EntityType  : "DocumentApproval",
                    EntityUuid  : approval.UUID.ToString(),
                    CreatedBy   : 0));
            }
        }
        else
        {
            // ANY-type step — no specific assignee; notify the step's configured escalation user if present
            if (step.SlaHours.HasValue) // SlaHours presence implies escalation is configured
            {
                // Fallback: the supervisor of the initiator acts as escalation contact
                var supervisor = await _orgChart.GetSupervisorAsync(approval.InitiatedBy);
                if (supervisor is not null)
                {
                    await _notifications.TryCreateAsync(new NotificationRequest(
                        UserId      : supervisor.UserId,
                        Type        : "ESCALATION",
                        Title       : "SLA Escalation Alert",
                        Message     : $"Open-assignment step '{step.StepName}' for document {docRef} " +
                                      $"has passed its SLA. No approver has acted yet.",
                        Category    : "Workflow",
                        EntityType  : "DocumentApproval",
                        EntityUuid  : approval.UUID.ToString(),
                        CreatedBy   : 0));
                }
            }
        }
    }

    // ── Tier 2 ───────────────────────────────────────────────────────────────

    public async Task EscalateSecondTierAsync(Guid stepUuid)
    {
        var step = await _db.DocumentApprovalSteps
            .Include(s => s.Approval)
            .FirstOrDefaultAsync(s => s.UUID == stepUuid && s.Status == "PENDING");

        if (step is null) return; // already actioned between Tier 1 and Tier 2 fires — idempotent

        var now      = DateTime.UtcNow;
        var approval = step.Approval;
        var docRef   = $"{approval.InterfaceCode}-{approval.DocumentNumber}";

        // ── Audit log ────────────────────────────────────────────────────────
        _db.WorkflowAuditLogs.Add(new WorkflowAuditLog
        {
            UUID           = Guid.NewGuid(),
            OrganizationId = approval.OrganizationId, // see Tier-1 comment above: no HttpContext here
            ApprovalId  = approval.Id,
            StepNumber  = step.StepNumber,
            Action      = "ESCALATED_TIER2",
            PerformedBy = 0,
            PerformedAt = now,
            FromStatus  = "PENDING",
            ToStatus    = "PENDING",
            Remarks     = $"Step '{step.StepName}' still unactioned at Tier 2 escalation. Admin alerted.",
            CreatedBy   = 0,
            CreatedDate = now
        });

        await _db.SaveChangesAsync();

        // ── Critical alert to the organization's admins (post-save, best-effort) ──
        // Never BroadcastAsync: it reaches every organization's users.
        var criticalMsg = $"Critical escalation: document {docRef} approval step '{step.StepName}' " +
                          $"has been unactioned since the SLA deadline (revision {approval.RevisionNo}). " +
                          $"Immediate administrative intervention is required.";

        var admins     = await _users.FindByPermissionAsync(approval.OrganizationId, PermissionCodes.WORKFLOW_ADMIN, 200);
        var recipients = admins.Select(u => u.UserId).ToHashSet();

        // The definition's escalation admin, only if that user belongs to this organization.
        if (approval.EscalationAdminId is int named
            && (await _users.GetUsersAsync(approval.OrganizationId, [named])).Any(u => u.IsActive))
            recipients.Add(named);

        foreach (var userId in recipients)
        {
            await _notifications.TryCreateAsync(new NotificationRequest(
                UserId      : userId,
                Type        : "CRITICAL_ESCALATION",
                Title       : "Critical: Workflow SLA Tier 2 Breach",
                Message     : criticalMsg,
                Category    : "Workflow",
                EntityType  : "DocumentApproval",
                EntityUuid  : approval.UUID.ToString(),
                CreatedBy   : 0));
        }
    }
}
