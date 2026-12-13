using SMS.Modules.Tenancy.Data;
using SMS.Modules.Tenancy.Domain;
using SMS.Shared.Common;
using SMS.Shared.Exceptions;
using SMS.Shared.Onboarding;

namespace SMS.Modules.Tenancy.Services;

internal sealed class IndustryModuleSwitch : IIndustryModuleSwitch
{
    private readonly TenancyDbContext _db;
    private readonly ITenantSnapshotProvider _snapshots;
    private readonly IReadOnlyList<IModuleEnablementGuard> _guards;

    public IndustryModuleSwitch(TenancyDbContext db, ITenantSnapshotProvider snapshots, IEnumerable<IModuleEnablementGuard>? guards = null)
    {
        _db = db;
        _snapshots = snapshots;
        _guards = guards?.ToList() ?? [];
    }

    public async Task<IReadOnlyList<string>> SwitchOnLicensedAsync(
        Guid organizationId, IReadOnlyCollection<string> moduleCodes, int? userId, CancellationToken ct = default)
    {
        var writer = await OrgFeatureWriter.LoadAsync(_db, organizationId, DateTime.UtcNow, ct);
        var switched = new List<string>();
        var waiting = moduleCodes.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        bool progressed;
        do
        {
            progressed = false;
            foreach (var code in waiting.ToList())
            {
                var module = writer.Find(code);
                if (module is null || !module.IsModule || !module.Definition.IsAvailable || !module.IsLicensed || module.IsOn
                    || module.Row!.DisabledAt is not null)
                {
                    waiting.Remove(code);
                    continue;
                }
                if (TenancyFeatureCatalog.Dependencies.Any(d => d.Dependent.Equals(module.Code, StringComparison.OrdinalIgnoreCase)
                        && writer.Find(d.RequiredBy)?.IsOn != true))
                    continue; // its dependency may be later in the list

                waiting.Remove(code);
                if (!await GuardsAllowAsync(organizationId, module.Code, ct)) continue;

                writer.SwitchOn(module.Code, userId, FeatureHistoryActions.Enabled, "Switched on by the setup wizard for the industry.");
                if (TenancyFeatureCatalog.BomManagementDrivers.Contains(module.Code, StringComparer.OrdinalIgnoreCase))
                    writer.ApplyBomRule(module.Name);
                switched.Add(module.Code);
                progressed = true;
            }
        } while (progressed);

        if (switched.Count > 0)
        {
            await _db.SaveChangesAsync(ct);
            _snapshots.Invalidate(organizationId);
        }
        return switched;
    }

    private async Task<bool> GuardsAllowAsync(Guid organizationId, string code, CancellationToken ct)
    {
        try
        {
            foreach (var guard in _guards.Where(g => g.ModuleCode.Equals(code, StringComparison.OrdinalIgnoreCase)))
                await guard.CheckAsync(organizationId, ct);
            return true;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return false; // the administrator switches it on in Settings, where the guard says what is missing
        }
    }
}
