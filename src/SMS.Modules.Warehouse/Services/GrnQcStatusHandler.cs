using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SMS.Modules.Warehouse.Data;
using SMS.Shared.Common;
using SMS.Shared.Exceptions;
using SMS.WorkflowEngine.Models;
using SMS.WorkflowEngine.Services;

namespace SMS.Modules.Warehouse.Services;

/// <summary>
/// Handles status transitions for the GRN_QC workflow (Quality Check phase).
/// When QC is approved, it automatically submits the GRN to the GRN approval workflow.
/// IWorkflowActionService is resolved lazily via IServiceProvider to avoid a circular
/// dependency (WorkflowActionService → DocumentStatusService → GrnQcStatusHandler → WorkflowActionService).
/// </summary>
internal sealed class GrnQcStatusHandler : IDocumentStatusHandler
{
    public string InterfaceCode => "GRN_QC";

    private readonly WarehouseDbContext _wh;
    private readonly IServiceProvider   _sp;

    public GrnQcStatusHandler(WarehouseDbContext wh, IServiceProvider sp)
    {
        _wh = wh;
        _sp = sp;
    }

    public async Task<string?> GetStatusAsync(Guid documentId)
    {
        var grn = await _wh.Grns
            .AsNoTracking()
            .FirstOrDefaultAsync(g => g.UUID == documentId && !g.IsDelete);
        return grn?.Status;
    }

    public async Task UpdateStatusAsync(Guid documentId, string newStatus)
    {
        var grn = await _wh.Grns
            .Include(g => g.Lines)
            .FirstOrDefaultAsync(g => g.UUID == documentId && !g.IsDelete);
        if (grn is null) return;

        switch (newStatus)
        {
            case "PENDING":
                // QC workflow started — awaiting QC team approval
                grn.Status       = "PENDING_QC";
                grn.ModifiedDate = DateTime.UtcNow;
                await _wh.SaveChangesAsync();
                break;

            case "APPROVED":
                // Defense in depth — GrnService.QcConfirmAsync already blocks this transition when
                // an inspection-required line has no saved result, but this handler is the actual
                // authority on GRN state, so it re-checks rather than trusting every caller to have
                // validated first. A line here with RequiresInspection=false was already stamped
                // QtyAccepted=QtyReceived at GRN creation time (never entered QC), so only
                // inspection-required lines are meaningful to check.
                var uninspected = grn.Lines.Where(l => l.RequiresInspection && l.InspectionResult is null).ToList();
                if (uninspected.Count > 0)
                    throw new UnprocessableEntityException(
                        "Cannot confirm QC — inspection has not been saved for: " +
                        string.Join(", ", uninspected.Select(l => l.ItemDescription)) +
                        ". Record and save the inspection result for each line before confirming.");

                // QC workflow fully approved — proceeds to the GRN approval step either way (a
                // partially-rejected receipt still has accepted qty to post), but QcPassed itself
                // must reflect whether QC actually found anything wrong, not just "confirmation
                // happened" — otherwise a line rejected during inspection (QtyRejected > 0) still
                // shows as an overall "Passed" QC result, the exact submission/confirmation
                // mismatch this fixes.
                grn.QcPassed        = grn.Lines.All(l => l.QtyRejected == 0);
                grn.QcConfirmedAt   = DateTime.UtcNow;
                grn.ModifiedDate    = DateTime.UtcNow;
                await _wh.SaveChangesAsync();

                // SkipStatusCheck = true because the GRN is in PENDING_QC, not DRAFT.
                // GrnStatusHandler.UpdateStatusAsync("PENDING") will set status to PENDING_APPROVAL.
                var workflow   = _sp.GetRequiredService<IWorkflowActionService>();
                var totalValue = grn.Lines.Sum(l => l.QtyReceived * (l.UnitCost ?? 0m));
                try
                {
                    await workflow.SubmitAsync(new SubmitDocumentCommand
                    {
                        InterfaceCode   = "GRN",
                        DocumentId      = grn.UUID,
                        DocumentNumber  = grn.GrnNumber,
                        ConditionValue  = totalValue,
                        SubmittedBy     = 1,   // system-initiated; QC actor is in the workflow audit log
                        SkipStatusCheck = true
                    });
                }
                catch (WorkflowNotFoundException)
                {
                    // The organization has no approval after the quality check: the goods are in.
                    await _sp.GetRequiredService<IDocumentStatusService>().UpdateStatusAsync("GRN", grn.UUID, "APPROVED");
                }
                // Status is now PENDING_APPROVAL (set by GrnStatusHandler)
                break;

            case "REJECTED":
                grn.Status       = "REJECTED";
                grn.ModifiedDate = DateTime.UtcNow;
                if (_sp.GetService<SMS.Modules.Demand.Data.DemandDbContext>() is { } demand)
                    await GrnStatusHandler.CloseDirectOrderAsync(demand, grn);
                await _wh.SaveChangesAsync();
                break;

            case "CANCELLED":
            case "CLOSED":
                grn.Status       = "DRAFT";
                grn.ModifiedDate = DateTime.UtcNow;
                await _wh.SaveChangesAsync();
                break;
        }
    }
}
