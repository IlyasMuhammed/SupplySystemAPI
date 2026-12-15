using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SMS.Shared.Authorization;
using SMS.Shared.Pagination;
using SMS.WorkflowEngine.Models;
using SMS.WorkflowEngine.Services;

namespace SMS.WorkflowEngine.Controllers;

[ApiController]
[Route("api/workflow")]
[Authorize]
public class WorkflowSubmitController : ControllerBase
{
    private readonly IWorkflowActionService _svc;

    public WorkflowSubmitController(IWorkflowActionService svc) => _svc = svc;

    // ── POST /api/workflow/submit ─────────────────────────────────────────────
    // Modules submit in-process behind their own permissions; this raw route skips those checks.
    [HttpPost("submit")]
    [RequirePermission(PermissionCodes.WORKFLOW_ADMIN)]
    public async Task<IActionResult> Submit([FromBody] SubmitDocumentCommand command)
    {
        command.SubmittedBy     = User.GetUserId();
        command.SkipStatusCheck = false; // for chaining workflows in-process, never for a caller
        var approvalUuid = await _svc.SubmitAsync(command);
        return Ok(ApiResponse<Guid>.Ok(approvalUuid, "Document submitted for approval."));
    }

    // ── POST /api/workflow/approve ────────────────────────────────────────────
    [HttpPost("approve")]
    public async Task<IActionResult> Approve([FromBody] ApproveCommand command)
    {
        command.ApprovedBy = User.GetUserId();
        var approvalUuid = await _svc.ApproveAsync(command);
        return Ok(ApiResponse<Guid>.Ok(approvalUuid, "Approval recorded successfully."));
    }
}
