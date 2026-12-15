using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SMS.Shared.Authorization;
using SMS.Shared.Pagination;
using SMS.WorkflowEngine.Models;
using SMS.WorkflowEngine.Services;

namespace SMS.WorkflowEngine.Controllers;

[ApiController]
[Route("api/workflow/approvals/{uuid:guid}")]
[Authorize]
public class WorkflowApprovalActionsController : ControllerBase
{
    private readonly IWorkflowActionService _svc;

    public WorkflowApprovalActionsController(IWorkflowActionService svc) => _svc = svc;

    // ── POST /api/workflow/approvals/{uuid}/delegate ──────────────────────────
    [HttpPost("delegate")]
    public async Task<IActionResult> Delegate(Guid uuid, [FromBody] DelegateRequest req)
    {
        var command = new DelegateCommand
        {
            ApprovalUUID   = uuid,
            DelegatedBy    = User.GetUserId(),
            DelegateUserId = req.DelegateUserId,
            Remarks        = req.Remarks
        };
        var approvalUuid = await _svc.DelegateAsync(command);
        return Ok(ApiResponse<Guid>.Ok(approvalUuid, "Step delegated successfully."));
    }

    // ── POST /api/workflow/approvals/{uuid}/reject ────────────────────────────
    [HttpPost("reject")]
    public async Task<IActionResult> Reject(Guid uuid, [FromBody] RejectRequest req)
    {
        var command = new RejectCommand
        {
            ApprovalUUID    = uuid,
            RejectedBy      = User.GetUserId(),
            RejectionReason = req.RejectionReason
        };
        var approvalUuid = await _svc.RejectAsync(command);
        return Ok(ApiResponse<Guid>.Ok(approvalUuid, "Document rejected successfully."));
    }

    // ── POST /api/workflow/approvals/{uuid}/recall ────────────────────────────
    [HttpPost("recall")]
    public async Task<IActionResult> Recall(Guid uuid, [FromBody] RecallRequest req)
    {
        var command = new RecallCommand
        {
            ApprovalUUID = uuid,
            RecalledBy   = User.GetUserId(),
            RecallReason = req.RecallReason
        };
        var approvalUuid = await _svc.RecallAsync(command);
        return Ok(ApiResponse<Guid>.Ok(approvalUuid, "Document recalled successfully."));
    }

    // ── POST /api/workflow/approvals/{uuid}/cancel ────────────────────────────
    [HttpPost("cancel")]
    [RequirePermission(PermissionCodes.WORKFLOW_ADMIN)]
    public async Task<IActionResult> Cancel(Guid uuid, [FromBody] CancelRequest req)
    {
        var command = new CancelCommand
        {
            ApprovalUUID       = uuid,
            CancelledBy        = User.GetUserId(),
            CancellationReason = req.CancellationReason
        };
        var approvalUuid = await _svc.CancelAsync(command);
        return Ok(ApiResponse<Guid>.Ok(approvalUuid, "Approval cancelled successfully."));
    }

    // ── POST /api/workflow/approvals/{uuid}/reissue ────────────────────────────
    [HttpPost("reissue")]
    [RequirePermission(PermissionCodes.WORKFLOW_ADMIN)]
    public async Task<IActionResult> Reissue(Guid uuid, [FromBody] ReissueRequest req)
    {
        var command = new ReissueCommand
        {
            ApprovalUUID   = uuid,
            ReissuedBy     = User.GetUserId(),
            ConditionValue = req.ConditionValue
        };
        var newApprovalUuid = await _svc.ReissueAsync(command);
        return Ok(ApiResponse<Guid>.Ok(newApprovalUuid, "Document reissued as a new revision."));
    }
}

// ── Thin request bodies (route UUID and actor come from path/JWT, not body) ──

public record DelegateRequest(int DelegateUserId, string? Remarks);
public record RejectRequest(string RejectionReason);
public record RecallRequest(string? RecallReason);
public record CancelRequest(string CancellationReason);
public record ReissueRequest(decimal? ConditionValue);
