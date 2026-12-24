using Microsoft.EntityFrameworkCore;
using SMS.WorkflowEngine.Domain;

namespace SMS.WorkflowEngine.Data;

/// <summary>Whether goods wait for a check and an approval between being received and entering stock, for the caller's organization.</summary>
public interface IWorkflowSwitch
{
    Task<bool> IsReceiptAuditOnAsync(CancellationToken ct = default);
    Task SetReceiptAuditAsync(bool on, CancellationToken ct = default);
}

/// <summary>
/// Turns the receipt's two workflows (GRN_QC, GRN) off and on together, keeping any steps the organization has edited. A definition
/// switched off carries <see cref="OffMark"/>, so it is told apart from the older versions an edit leaves inactive, and the startup
/// seeding does not bring it back.
/// </summary>
internal sealed class WorkflowSwitch : IWorkflowSwitch
{
    internal const string OffMark = " [switched off]";
    internal static readonly string[] ReceiptAudit = ["GRN_QC", "GRN"];

    private readonly WorkflowDbContext _db;
    public WorkflowSwitch(WorkflowDbContext db) => _db = db;

    public Task<bool> IsReceiptAuditOnAsync(CancellationToken ct = default) =>
        _db.WorkflowDefinitions.AnyAsync(d => ReceiptAudit.Contains(d.InterfaceCode) && d.IsActive, ct);

    public async Task SetReceiptAuditAsync(bool on, CancellationToken ct = default)
    {
        var all = await _db.WorkflowDefinitions.Where(d => ReceiptAudit.Contains(d.InterfaceCode)).OrderBy(d => d.Id).ToListAsync(ct);
        if (!on)
            foreach (var definition in all.Where(d => d.IsActive)) TurnOff(definition);
        else
            foreach (var code in ReceiptAudit)
            {
                var ofCode = all.Where(d => d.InterfaceCode == code).ToList();
                if (ofCode.Any(d => d.IsActive)) continue;
                var off = ofCode.Where(IsOff).ToList();
                foreach (var definition in off)
                {
                    definition.IsActive    = true;
                    definition.Description = definition.Description![..^OffMark.Length];
                }
                if (off.Count == 0) _db.WorkflowDefinitions.Add(WorkflowDefinitionSeeder.ReceiptDefinition(code, _db.TenantContext.OrganizationId));
            }
        await _db.SaveChangesAsync(ct);
    }

    internal static bool IsOff(WorkflowDefinition d) => !d.IsActive && d.Description?.EndsWith(OffMark, StringComparison.Ordinal) == true;

    internal static void TurnOff(WorkflowDefinition d)
    {
        var text = d.Description ?? string.Empty;
        d.IsActive    = false;
        d.Description = (text.Length + OffMark.Length > 500 ? text[..(500 - OffMark.Length)] : text) + OffMark;
    }
}
