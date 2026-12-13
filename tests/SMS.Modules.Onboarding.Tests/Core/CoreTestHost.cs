using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using SMS.Modules.Onboarding.Data;
using SMS.Modules.Onboarding.Domain;
using SMS.Modules.Onboarding.Models;
using SMS.Modules.Onboarding.Services.Defaults;
using SMS.Modules.Onboarding.Services.Setup;
using SMS.Shared.Common;
using SMS.Shared.Onboarding;

namespace SMS.Modules.Onboarding.Tests.Core;

/// <summary>CORE-50 tests: an in-memory onboarding database shared by every organization of one test, fake seeders whose
/// "owning tables" are a dictionary per organization, a module gate and an inviter.</summary>
internal sealed class CoreTestHost
{
    private readonly string _dbName = "onb-core-" + Guid.NewGuid().ToString("N");

    public FakeGate Gate { get; } = new();
    public FakeInviter Inviter { get; } = new();
    public FakeProgress Progress { get; } = new();
    public List<FakeSeeder> Seeders { get; } = new();
    public PackCatalog Catalog { get; set; } = new([], null);
    public IIndustryModuleSwitch? ModuleSwitch { get; set; }

    public OnboardingDbContext Db(Guid org, bool superAdmin = false) =>
        new(new DbContextOptionsBuilder<OnboardingDbContext>().UseInMemoryDatabase(_dbName)
                .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning)).Options,
            new StaticTenantContext { OrganizationId = org, IsSuperAdmin = superAdmin });

    public FakeSeeder AddSeeder(string category, string? requiresModule = null)
    {
        var s = new FakeSeeder(category, requiresModule);
        Seeders.Add(s);
        return s;
    }

    public SetupPayloadValidator Validator() => new(Catalog, Seeders);

    public SetupDefaultsService Defaults(OnboardingDbContext db) => new(db, Validator());

    public TenantSetupService Setup(Guid org)
    {
        var db = Db(org);
        foreach (var s in Seeders) s.Org = org;
        return new TenantSetupService(db, Defaults(db), Validator(), new StaticTenantContext { OrganizationId = org }, Inviter, Gate, Progress, moduleSwitch: ModuleSwitch);
    }

    /// <summary>Adds a SetupDefault row directly (super admin data).</summary>
    public async Task<SetupDefault> AddDefaultAsync(string country, string industry, string category, string payload, bool active = true, bool systemPack = false)
    {
        await using var db = Db(Guid.Empty, superAdmin: true);
        var row = new SetupDefault
        {
            CountryCode = country, IndustryType = industry, DataCategory = category, DisplayName = $"{country} {industry} {category}",
            DataPayload = payload, IsActive = active, IsSystemPack = systemPack
        };
        db.SetupDefaults.Add(row);
        await db.SaveChangesAsync();
        return row;
    }

    public static string Items(params string[] codes) =>
        JsonSerializer.Serialize(new { items = codes.Select(c => new { code = c, name = "Name " + c }) });

    public static JsonElement Json(string json) => JsonDocument.Parse(json).RootElement.Clone();
}

internal sealed class FakeGate : IModuleGate
{
    public HashSet<string> Disabled { get; } = new(StringComparer.OrdinalIgnoreCase);
    public Task<bool> IsEnabledAsync(Guid organizationId, string featureCode, CancellationToken ct = default) =>
        Task.FromResult(!Disabled.Contains(featureCode));
}

internal sealed class FakeInviter : ISetupUserInviter
{
    public List<(Guid Org, string Email, int RoleId)> Calls { get; } = new();
    public Task<SetupInviteResult> InviteAsync(Guid organizationId, string organizationName, string email, string? firstName, string? lastName,
        int roleId, int invitedBy, CancellationToken ct = default)
    {
        Calls.Add((organizationId, email, roleId));
        return Task.FromResult(new SetupInviteResult { Email = email, Outcome = SetupInviteOutcomes.Invited, UserId = 100 + Calls.Count });
    }
}

internal sealed class FakeProgress : IOnboardingProgress
{
    public List<string> Marked { get; } = new();
    public Task MarkCompletedAsync(string stepCode, CancellationToken ct = default)
    {
        Marked.Add(stepCode);
        return Task.CompletedTask;
    }
}

/// <summary>
/// A category seeder over an in-memory "table" per organization: payload <c>{ "items": [ { "code", "name" } ] }</c>,
/// natural key = code, fingerprint = name. Implements the D-3 contract the way a real module does.
/// </summary>
internal sealed class FakeSeeder : ISetupCategorySeeder
{
    public FakeSeeder(string category, string? requiresModule)
    {
        Category = category;
        RequiresModule = requiresModule;
    }

    public string Category { get; }
    public string? RequiresModule { get; }
    public Guid Org { get; set; }
    /// <summary>org → code → (ref, name).</summary>
    public Dictionary<Guid, Dictionary<string, (string Ref, string Name)>> Tables { get; } = new();
    public HashSet<string> Referenced { get; } = new(StringComparer.OrdinalIgnoreCase);
    public bool ThrowOnApply { get; set; }
    /// <summary>EntityRef = an int string (like Auth's RoleID) instead of a uuid.</summary>
    public bool NumericRefs { get; set; }
    public List<SetupSeedContext> Contexts { get; } = new();
    public List<JsonElement> Payloads { get; } = new();

    public Dictionary<string, (string Ref, string Name)> Table =>
        Tables.TryGetValue(Org, out var t) ? t : Tables[Org] = new(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyList<string> ValidatePayload(JsonElement payload) =>
        payload.TryGetProperty("items", out var items) && items.ValueKind == JsonValueKind.Array ? [] : ["items is required"];

    private static IEnumerable<(string Code, string Name)> ItemsOf(JsonElement payload) =>
        payload.GetProperty("items").EnumerateArray().Select(i => (i.GetProperty("code").GetString()!, i.GetProperty("name").GetString()!));

    public Task<SetupPreview> PreviewAsync(JsonElement payload, SetupSeedContext context, CancellationToken ct = default)
    {
        var items = ItemsOf(payload).ToList();
        return Task.FromResult(new SetupPreview { Category = Category, InPayload = items.Count, AlreadyPresent = items.Count(i => Table.ContainsKey(i.Code)) });
    }

    public Task<SetupApplyResult> ApplyAsync(JsonElement payload, SetupSeedContext context, CancellationToken ct = default)
    {
        Contexts.Add(context);
        Payloads.Add(payload.Clone());
        if (ThrowOnApply) throw new InvalidOperationException($"{Category} exploded");
        return Task.FromResult(Seed(payload, []));
    }

    private SetupApplyResult Seed(JsonElement payload, List<string> removed)
    {
        var created = 0;
        var skipped = 0;
        var seeded = new List<SeededRecordRef>();
        foreach (var (code, name) in ItemsOf(payload))
        {
            if (Table.TryGetValue(code, out var existing))
            {
                skipped++;
                seeded.Add(new SeededRecordRef(code, existing.Ref, existing.Name));
                continue;
            }
            var r = NumericRefs ? (50 + Table.Count).ToString() : Guid.NewGuid().ToString();
            Table[code] = (r, name);
            seeded.Add(new SeededRecordRef(code, r, name));
            created++;
        }
        return new SetupApplyResult { Category = Category, Created = created, Skipped = skipped, Removed = removed.Count, Seeded = seeded, RemovedKeys = removed };
    }

    public Task<SetupCategoryStatus> GetStatusAsync(SetupSeedContext context, CancellationToken ct = default) =>
        Task.FromResult(new SetupCategoryStatus
        {
            Category = Category, SeededCount = context.AlreadySeeded.Count, CurrentCount = Table.Count,
            ModifiedKeys = context.AlreadySeeded.Where(s => Table.TryGetValue(s.NaturalKey, out var v) && v.Name != s.Fingerprint).Select(s => s.NaturalKey).ToList(),
            MissingKeys = context.AlreadySeeded.Where(s => !Table.ContainsKey(s.NaturalKey)).Select(s => s.NaturalKey).ToList()
        });

    public Task<SetupReferenceCheck> CheckReferencesAsync(SetupSeedContext context, CancellationToken ct = default)
    {
        var keys = Table.Keys.Where(Referenced.Contains).ToList();
        return Task.FromResult(new SetupReferenceCheck { ReferencedCount = keys.Count, ReferencedKeys = keys });
    }

    public Task<SetupApplyResult> ResetAsync(JsonElement payload, SetupResetMode mode, SetupSeedContext context, CancellationToken ct = default)
    {
        Contexts.Add(context);
        var removed = new List<string>();
        if (mode == SetupResetMode.Overwrite)
            foreach (var s in context.AlreadySeeded.Where(s => Table.Remove(s.NaturalKey))) removed.Add(s.NaturalKey);
        if (mode == SetupResetMode.Full)
        {
            removed.AddRange(Table.Keys.Where(k => context.AlreadySeeded.Any(s => s.NaturalKey == k)));
            Table.Clear();
        }
        var result = Seed(payload, removed);
        // A re-created key is seeded again, so it is not "removed" from provenance.
        result.RemovedKeys.RemoveAll(k => result.Seeded.Any(s => s.NaturalKey == k));
        return Task.FromResult(result);
    }
}
