using Hangfire;
using SMS.Modules.Warehouse.Models;
using SMS.Modules.Warehouse.Repositories;
using SMS.Shared.Common;
using SMS.Shared.Exceptions;
using SMS.Shared.Pagination;
using SMS.WorkflowEngine.Jobs;
using SMS.WorkflowEngine.Models;
using SMS.WorkflowEngine.Services;

namespace SMS.Modules.Warehouse.Services;

internal sealed class GrnService : IGrnService
{
    private readonly IGrnRepository         _repo;
    private readonly IWorkflowActionService _workflow;
    private readonly IDocumentStatusService _docStatus;
    private readonly IBackgroundJobClient   _jobs;

    public GrnService(
        IGrnRepository repo, IWorkflowActionService workflow, IDocumentStatusService docStatus, IBackgroundJobClient jobs)
    {
        _repo      = repo;
        _workflow  = workflow;
        _docStatus = docStatus;
        _jobs      = jobs;
    }

    public async Task<Guid> CreateAsync(CreateGrnRequest req, int createdBy)
    {
        var uuid = await _repo.CreateAsync(req, createdBy);
        var grn  = await _repo.GetByIdAsync(uuid);

        if (grn is not null)
            _jobs.Enqueue<ITimelineAppendJob>(j => j.AppendAsync(
                grn.TraceId,
                new TimelineEvent("GRN_CREATED", "GRN", uuid, grn.GrnNumber, DateTime.UtcNow, createdBy, null),
                "GRN", grn.GrnNumber));

        return uuid;
    }

    public Task UpdateAsync(Guid uuid, PatchGrnRequest req, int modifiedBy) =>
        _repo.UpdateAsync(uuid, req, modifiedBy);

    public Task DeleteAsync(Guid uuid, int deletedBy) =>
        _repo.DeleteAsync(uuid, deletedBy);

    public Task UpdateLineAsync(Guid grnUuid, Guid lineUuid, UpdateGrnLineRequest req, int modifiedBy) =>
        _repo.UpdateLineAsync(grnUuid, lineUuid, req, modifiedBy);

    public Task LinkLineVariantAsync(Guid grnUuid, Guid lineUuid, Guid variantUuid, int modifiedBy) =>
        _repo.LinkLineVariantAsync(grnUuid, lineUuid, variantUuid, modifiedBy);

    public Task InspectLineAsync(Guid grnUuid, Guid lineUuid, InspectGrnLineRequest req, int inspectedBy) =>
        _repo.InspectLineAsync(grnUuid, lineUuid, req, inspectedBy);

    public async Task SubmitAsync(Guid grnUuid, int modifiedBy)
    {
        // Validate DRAFT + set IsPartialReceipt (no status change yet)
        await _repo.SubmitAsync(grnUuid, modifiedBy);

        var grn        = await _repo.GetByIdAsync(grnUuid);
        var totalValue = grn!.Lines.Sum(l => l.QtyReceived * (l.UnitCost ?? 0m));

        // If inspection is required, start the QC workflow first.
        // GrnQcStatusHandler will set status → PENDING_QC and, on full QC approval,
        // will automatically submit to the GRN approval workflow.
        // If no inspection is needed, go straight to the GRN approval workflow.
        // A phase the organization has no workflow for is passed over; with neither, the goods go straight into stock.
        foreach (var interfaceCode in grn.RequiresInspection ? new[] { "GRN_QC", "GRN" } : ["GRN"])
        {
            try
            {
                await _workflow.SubmitAsync(new SubmitDocumentCommand
                {
                    InterfaceCode  = interfaceCode,
                    DocumentId     = grnUuid,
                    DocumentNumber = grn.GrnNumber,
                    ConditionValue = totalValue,
                    SubmittedBy    = modifiedBy
                });
                return;
            }
            catch (WorkflowNotFoundException) { }
        }

        await _docStatus.UpdateStatusAsync("GRN", grnUuid, "APPROVED");
        await LogApprovedAsync(grnUuid, modifiedBy);
    }

    public Task MarkAllocationRunAsync(Guid grnUuid, int runBy) =>
        _repo.MarkAllocationRunAsync(grnUuid, runBy);

    // QC confirm: advances the current GRN_QC workflow step.
    // When the final QC step is approved, GrnQcStatusHandler auto-submits to the GRN approval workflow.
    //
    // Blocks up front if any line still requiring inspection has no recorded result. Without this,
    // GrnQcStatusHandler's own fallback (any line with InspectionResult == null gets silently
    // stamped QtyAccepted = QtyReceived / "Pass") would auto-accept a line the inspector typed a
    // rejection into on screen but never actually saved via "Save" on that row — the goods look
    // fully accepted, and the auto-generated invoice bills the supplier for the full quantity
    // instead of only what QC actually passed.
    public async Task QcConfirmAsync(Guid grnUuid, QcConfirmRequest req, int confirmedBy)
    {
        var grn = await _repo.GetByIdAsync(grnUuid)
            ?? throw new NotFoundException("GRN", grnUuid);

        var uninspected = grn.Lines
            .Where(l => l.RequiresInspection && string.IsNullOrEmpty(l.InspectionResult))
            .ToList();
        if (uninspected.Count > 0)
            throw new UnprocessableEntityException(
                "Cannot confirm QC — inspection has not been saved for: " +
                string.Join(", ", uninspected.Select(l => l.ItemDescription)) +
                ". Record and save the inspection result for each line before confirming.");

        await _workflow.ApproveByDocumentAsync("GRN_QC", grnUuid, confirmedBy, req.QcNotes);
    }

    // QC reject: rejects the GRN_QC workflow, which sets GRN status to REJECTED.
    public async Task QcRejectAsync(Guid grnUuid, QcRejectRequest req, int rejectedBy)
    {
        await _workflow.RejectByDocumentAsync("GRN_QC", grnUuid, rejectedBy, req.Reason);
        await _repo.RecordRejectionAsync(grnUuid, req.Reason, rejectedBy, atQc: true);
    }

    public async Task ApproveAsync(Guid grnUuid, int approvedBy, string? remarks = null)
    {
        try
        {
            await _workflow.ApproveByDocumentAsync("GRN", grnUuid, approvedBy, remarks);
        }
        catch (NotFoundException)
        {
            // GRN has no workflow record — approve directly.
            // Handles GRNs created before the workflow engine was properly configured.
            await EnsureAwaitingApprovalAsync(grnUuid);
            await _docStatus.UpdateStatusAsync("GRN", grnUuid, "APPROVED");
        }

        await LogApprovedAsync(grnUuid, approvedBy);
    }

    private async Task LogApprovedAsync(Guid grnUuid, int approvedBy)
    {
        var grn = await _repo.GetByIdAsync(grnUuid);

        // Only log a GRN_APPROVED timeline event once the workflow is genuinely fully
        // approved (grn.Status is only flipped by DocumentStatusService at final-step
        // completion). Under ALL/MAJORITY approval modes a single vote is just one of
        // several required, and logging here on every partial vote produces one
        // duplicate "Grn Approved" timeline entry per approver.
        if (grn is not null && grn.Status == "APPROVED")
        {
            var accepted = grn.Lines.Sum(l => l.QtyAccepted);
            var rejected = grn.Lines.Sum(l => l.QtyRejected);
            var notes    = $"Accepted: {accepted:F4}, Rejected: {rejected:F4}.";

            _jobs.Enqueue<ITimelineAppendJob>(j => j.AppendAsync(
                grn.TraceId,
                new TimelineEvent("GRN_APPROVED", "GRN", grnUuid, grn.GrnNumber, DateTime.UtcNow, approvedBy, notes),
                "GRN", grn.GrnNumber));
        }
    }

    public async Task RejectAsync(Guid grnUuid, int rejectedBy, string rejectionReason)
    {
        try
        {
            await _workflow.RejectByDocumentAsync("GRN", grnUuid, rejectedBy, rejectionReason);
        }
        catch (NotFoundException)
        {
            // GRN has no workflow record — reject directly.
            // Handles GRNs created before the workflow engine was properly configured
            // (mirrors the same fallback in ApproveAsync above).
            await EnsureAwaitingApprovalAsync(grnUuid);
            await _docStatus.UpdateStatusAsync("GRN", grnUuid, "REJECTED");
        }

        await _repo.RecordRejectionAsync(grnUuid, rejectionReason, rejectedBy, atQc: false);

        var grn = await _repo.GetByIdAsync(grnUuid);
        if (grn is not null)
            _jobs.Enqueue<ITimelineAppendJob>(j => j.AppendAsync(
                grn.TraceId,
                new TimelineEvent("GRN_REJECTED", "GRN", grnUuid, grn.GrnNumber, DateTime.UtcNow, rejectedBy, rejectionReason),
                "GRN", grn.GrnNumber));
    }

    // "No approval in progress" also describes a draft, a receipt still in QC (GRN_QC runs first and, once confirmed, submits
    // the GRN approval) and a closed one. Only a receipt already awaiting approval, i.e. one that predates the workflow
    // setup, may be decided without a workflow record; QC cannot be skipped this way.
    private async Task EnsureAwaitingApprovalAsync(Guid grnUuid)
    {
        var grn = await _repo.GetByIdAsync(grnUuid) ?? throw new NotFoundException("GRN", grnUuid);
        if (grn.Status != "PENDING_APPROVAL")
            throw new UnprocessableEntityException(
                $"GRN {grn.GrnNumber} is not awaiting approval (status {grn.Status}).");
    }

    public Task<PaginatedResponse<GrnListItemModel>> GetListAsync(GrnListFilter filter) =>
        _repo.GetListAsync(filter);

    public Task<GrnDetailModel?> GetByIdAsync(Guid uuid) =>
        _repo.GetByIdAsync(uuid);
}
