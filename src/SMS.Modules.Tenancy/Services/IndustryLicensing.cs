using SMS.Modules.Tenancy.Data;

namespace SMS.Modules.Tenancy.Services;

/// <summary>Which modules an industry brings. The plan limits them; only industry-only modules come on top of the plan.</summary>
internal static class IndustryLicensing
{
    /// <summary>
    /// The modules for an organization of an industry: the industry's default modules that the plan includes, its industry-only
    /// modules, and the modules the plan always has on. Null when the industry lists none (the plan's defaults then apply).
    /// </summary>
    public static HashSet<string>? Modules(IReadOnlyCollection<string>? industryDefaults, ISet<string> planIncluded)
    {
        if (industryDefaults is not { Count: > 0 }) return null;

        var modules = industryDefaults
            .Where(c => TenancyFeatureCatalog.ByCode.TryGetValue(c, out var e) && e.Parent is null
                        && (planIncluded.Contains(c) || e.IsIndustryOnly))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        modules.UnionWith(TenancyFeatureCatalog.Catalog
            .Where(e => e.Parent is null && e.IsAlwaysOn && planIncluded.Contains(e.Code))
            .Select(e => e.Code));
        return modules;
    }

    /// <summary>Adds what the given modules depend on.</summary>
    public static HashSet<string> WithDependencies(IEnumerable<string> codes)
    {
        var set = new HashSet<string>(codes, StringComparer.OrdinalIgnoreCase);
        bool changed;
        do
        {
            changed = false;
            foreach (var (dependent, requiredBy) in TenancyFeatureCatalog.Dependencies)
                if (set.Contains(dependent) && set.Add(requiredBy)) changed = true;
        } while (changed);
        return set;
    }
}
