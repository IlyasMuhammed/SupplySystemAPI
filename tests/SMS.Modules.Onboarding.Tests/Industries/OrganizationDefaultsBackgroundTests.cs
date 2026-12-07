using System.Collections.Concurrent;
using System.Security.Claims;
using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using SMS.Modules.Onboarding.Data;
using SMS.Modules.Onboarding.Domain;
using SMS.Modules.Onboarding.Models;
using SMS.Modules.Onboarding.Services;
using SMS.Modules.Onboarding.Services.Defaults;
using SMS.Modules.Onboarding.Services.Setup;
using SMS.Modules.Onboarding.Tests.Core;
using SMS.Shared.Common;
using SMS.Shared.Onboarding;
using Xunit;

namespace SMS.Modules.Onboarding.Tests.Industries;

/// <summary>
/// A51 P7 (A51-D7) — the default-data apply of a new organization runs in the background: StartApplyAsync returns at once with Running, a
/// worker applies per category (each finished category is visible through the status reader), a failing category leaves the setup
/// InProgress, the request's own token does not matter, and after a restart (no tracker) the status is rebuilt from the durable rows.
/// </summary>
public sealed class OrganizationDefaultsBackgroundTests
{
    private static readonly Guid CallerOrg = Guid.NewGuid();
    private readonly string _dbName = "a51p7-" + Guid.NewGuid().ToString("N");
    private readonly Recorder _rec = new();

    private ServiceProvider Provider(bool withBackground = true, Action<IServiceCollection>? more = null)
    {
        var http = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("organizationId", CallerOrg.ToString()), new Claim("is_super_admin", "true")], "test"))
        };
        var s = new ServiceCollection();
        s.AddLogging();
        s.AddSingleton<IHttpContextAccessor>(new HttpContextAccessor { HttpContext = http });
        s.AddTenantContext();
        s.AddSingleton(_rec);
        s.AddScoped(sp => new OnboardingDbContext(
            new DbContextOptionsBuilder<OnboardingDbContext>().UseInMemoryDatabase(_dbName)
                .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning)).Options, sp.GetRequiredService<ITenantContext>()));
        s.AddSingleton(new PackCatalog([], null));
        foreach (var c in new[] { "CURRENCY", "TAX", "UOM" })
            s.AddScoped<ISetupCategorySeeder>(sp => new GatedSeeder(c, sp.GetRequiredService<ITenantContext>(), _rec));
        s.AddScoped<SetupPayloadValidator>();
        s.AddScoped<ISetupDefaultsService, SetupDefaultsService>();
        s.AddScoped<ISetupUserInviter, FakeInviter>();
        s.AddScoped<ITenantSetupService, TenantSetupService>();
        s.AddScoped<IOrganizationDefaultsApplier, OrganizationDefaultsApplier>();
        s.AddScoped<IOrganizationDefaultsStatusReader, OrganizationDefaultsStatusReader>();
        s.AddScoped<IOrganizationSetupSummaries, OrganizationSetupSummaries>();
        if (withBackground)
        {
            s.AddSingleton<OrganizationDefaultsQueue>();
            s.AddSingleton<OrganizationDefaultsTracker>();
            s.AddSingleton<OrganizationDefaultsWorker>();
        }
        else
        {
            s.AddSingleton<OrganizationDefaultsTracker>(); // the "restarted" process: a tracker that has never heard of the job
        }
        more?.Invoke(s);
        return s.BuildServiceProvider();
    }

    private OnboardingDbContext SuperDb() =>
        new(new DbContextOptionsBuilder<OnboardingDbContext>().UseInMemoryDatabase(_dbName)
                .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning)).Options, new StaticTenantContext { IsSuperAdmin = true });

    private async Task SeedPackAsync()
    {
        await using var db = SuperDb();
        foreach (var (country, industry, category, codes) in new[]
                 {
                     ("PK", "TRADING", "CURRENCY", new[] { "PKR" }), ("PK", "GLOBAL", "TAX", new[] { "GST18", "WHT" }), ("GLOBAL", "GLOBAL", "UOM", new[] { "PCS", "KG" })
                 })
            db.SetupDefaults.Add(new SetupDefault
            {
                CountryCode = country, IndustryType = industry, DataCategory = category, DisplayName = $"{country} {industry} {category}",
                DataPayload = JsonSerializer.Serialize(new { items = codes.Select(c => new { code = c, name = c }) }), IsActive = true
            });
        await db.SaveChangesAsync();
    }

    private static async Task<OrganizationDefaultsStatus> StatusAsync(ServiceProvider sp, Guid org)
    {
        using var scope = sp.CreateScope();
        return (await scope.ServiceProvider.GetRequiredService<IOrganizationDefaultsStatusReader>().GetAsync(org))!;
    }

    private static async Task<OrganizationDefaultsStatus> UntilNotRunningAsync(ServiceProvider sp, Guid org)
    {
        for (var i = 0; i < 400; i++)
        {
            var s = await StatusAsync(sp, org);
            if (s.Status != OrganizationDefaultsStatuses.Running) return s;
            await Task.Delay(25);
        }
        throw new TimeoutException("the background apply never finished");
    }

    private static async Task<OrganizationDefaultsOutcome> StartAsync(ServiceProvider sp, Guid org, CancellationToken ct = default)
    {
        using var scope = sp.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<IOrganizationDefaultsApplier>().StartApplyAsync(org, "pk", "trading", 7, ct);
    }

    [Fact]
    public async Task Start_returns_Running_at_once_without_applying_anything_and_records_the_choice_for_the_wizard()
    {
        await SeedPackAsync();
        var org = Guid.NewGuid();
        await using var sp = Provider();

        var outcome = await StartAsync(sp, org);

        outcome.Should().Match<OrganizationDefaultsOutcome>(o => o.Attempted && o.Status == "Running" && !o.Completed && o.Categories.Count == 0 && o.CountryCode == "PK" && o.IndustryType == "TRADING");
        _rec.Applied.Should().BeEmpty("the worker has not been started: the request did no seeding");
        await using var db = SuperDb();
        (await db.OrganizationSetups.SingleAsync(s => s.OrganizationId == org)).Should().Match<OrganizationSetup>(s => s.CountryCode == "PK" && s.IndustryType == "TRADING");

        var status = await StatusAsync(sp, org);
        status.Status.Should().Be("Running");
        status.Categories.Should().OnlyContain(c => c.Status == "Pending");
    }

    [Fact]
    public async Task The_worker_applies_per_category_and_each_finished_category_is_visible_while_it_runs()
    {
        await SeedPackAsync();
        var org = Guid.NewGuid();
        _rec.Gate["TAX"] = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var sp = Provider();
        var worker = sp.GetRequiredService<OrganizationDefaultsWorker>();
        await worker.StartAsync(CancellationToken.None);
        try
        {
            await StartAsync(sp, org);

            // CURRENCY finishes, TAX is blocked: the status shows exactly that.
            OrganizationDefaultsStatus mid;
            do { await Task.Delay(25); mid = await StatusAsync(sp, org); } while (mid.Categories.Single(c => c.Category == "CURRENCY").Status == "Pending");
            mid.Status.Should().Be("Running");
            mid.Categories.Single(c => c.Category == "CURRENCY").Should().Match<OrganizationDefaultsCategoryResult>(c => c.Status == "Applied" && c.Created == 1 && c.PackLevel == "Exact");
            mid.Categories.Single(c => c.Category == "TAX").Status.Should().Be("Pending");

            _rec.Gate["TAX"].SetResult();
            var done = await UntilNotRunningAsync(sp, org);

            done.Status.Should().Be("Completed");
            done.SetupStatus.Should().Be("Completed");
            done.StartedAt.Should().NotBeNull();
            done.FinishedAt.Should().NotBeNull();
            done.Categories.Where(c => c.Category is "CURRENCY" or "TAX" or "UOM").Should().OnlyContain(c => c.Status == "Applied");
            _rec.Applied.Should().OnlyContain(a => a.Org == org && !a.IsSuperAdmin, "the super admin's own organization is never touched");
        }
        finally { await worker.StopAsync(CancellationToken.None); }
    }

    [Fact]
    public async Task One_failing_category_ends_InProgress_with_that_category_Failed_and_the_choice_kept()
    {
        await SeedPackAsync();
        _rec.FailCategory = "TAX";
        var org = Guid.NewGuid();
        await using var sp = Provider();
        var worker = sp.GetRequiredService<OrganizationDefaultsWorker>();
        await worker.StartAsync(CancellationToken.None);
        try
        {
            await StartAsync(sp, org);
            var done = await UntilNotRunningAsync(sp, org);

            done.Status.Should().Be("InProgress");
            done.SetupStatus.Should().Be("InProgress");
            done.Categories.Single(c => c.Category == "TAX").Should().Match<OrganizationDefaultsCategoryResult>(c => c.Status == "Failed" && c.Message!.Contains("exploded"));
            done.Categories.Single(c => c.Category == "CURRENCY").Status.Should().Be("Applied");
            done.Message.Should().Contain("TAX");
        }
        finally { await worker.StopAsync(CancellationToken.None); }
    }

    [Fact]
    public async Task The_apply_survives_a_cancelled_request_token()
    {
        await SeedPackAsync();
        var org = Guid.NewGuid();
        await using var sp = Provider();
        var worker = sp.GetRequiredService<OrganizationDefaultsWorker>();
        await worker.StartAsync(CancellationToken.None);
        try
        {
            using var request = new CancellationTokenSource();
            await StartAsync(sp, org, request.Token);
            request.Cancel(); // the browser tab closes right after the response

            (await UntilNotRunningAsync(sp, org)).Status.Should().Be("Completed");
        }
        finally { await worker.StopAsync(CancellationToken.None); }
    }

    [Fact]
    public async Task A_job_that_throws_is_logged_and_recorded_as_Failed_and_the_next_job_still_runs()
    {
        await SeedPackAsync();
        var bad = Guid.NewGuid();
        var good = Guid.NewGuid();
        await using var sp = Provider(more: s => s.AddScoped<IOrganizationDefaultsApplier>(p => new ThrowingApplier(bad, new OrganizationDefaultsApplier(p.GetRequiredService<IServiceScopeFactory>(), null,
            p.GetRequiredService<OrganizationDefaultsQueue>(), p.GetRequiredService<OrganizationDefaultsTracker>()))));
        var worker = sp.GetRequiredService<OrganizationDefaultsWorker>();
        await worker.StartAsync(CancellationToken.None);
        try
        {
            await StartAsync(sp, bad);
            await StartAsync(sp, good);

            var failed = await UntilNotRunningAsync(sp, bad);
            failed.Status.Should().Be("Failed");
            failed.Message.Should().Contain("could not be applied");
            (await UntilNotRunningAsync(sp, good)).Status.Should().Be("Completed");
        }
        finally { await worker.StopAsync(CancellationToken.None); }
    }

    [Fact]
    public async Task After_a_restart_the_status_is_rebuilt_from_the_durable_rows_and_a_second_apply_is_idempotent()
    {
        await SeedPackAsync();
        _rec.FailCategory = "TAX";
        var org = Guid.NewGuid();

        // Process 1: partial apply (TAX fails; UOM never runs).
        await using (var first = Provider())
        {
            var worker = first.GetRequiredService<OrganizationDefaultsWorker>();
            await worker.StartAsync(CancellationToken.None);
            await StartAsync(first, org);
            (await UntilNotRunningAsync(first, org)).Status.Should().Be("InProgress");
            await worker.StopAsync(CancellationToken.None);
        }

        // Process 2: a fresh tracker knows nothing about the job; only OrganizationSetups + TenantSetupLogs speak.
        _rec.FailCategory = null;
        await using var second = Provider(withBackground: false);
        var restarted = await StatusAsync(second, org);
        restarted.Status.Should().Be("InProgress");
        restarted.SetupStatus.Should().Be("InProgress");
        restarted.Categories.Single(c => c.Category == "CURRENCY").Status.Should().Be("Applied");
        restarted.Categories.Single(c => c.Category == "TAX").Status.Should().Be("Failed");
        restarted.Categories.Single(c => c.Category == "UOM").Status.Should().Be("Pending");

        // The org admin's wizard (the same engine, same idempotency) finishes it; the earlier categories add nothing.
        using (var scope = second.CreateScope())
        using (TenantOverrideScope.Begin(org))
        {
            var response = await scope.ServiceProvider.GetRequiredService<ITenantSetupService>().ApplyAsync(new SetupApplyRequest { CountryCode = "PK", IndustryType = "TRADING" }, 7);
            response.Completed.Should().BeTrue();
            response.Results.Single(r => r.Category == "CURRENCY").Created.Should().Be(0, "already seeded in the first run");
            response.Results.Single(r => r.Category == "TAX").Created.Should().Be(2);
        }
        var finished = await StatusAsync(second, org);
        finished.Status.Should().Be("Completed");
        await using var db = SuperDb();
        (await db.SeededRecords.CountAsync(s => s.OrganizationId == org)).Should().Be(5, "one provenance row per seeded record, no duplicates");
    }

    [Fact]
    public async Task Without_a_background_worker_registered_the_start_runs_inline_and_returns_the_finished_outcome()
    {
        await SeedPackAsync();
        await using var sp = Provider(withBackground: false);

        var outcome = await StartAsync(sp, Guid.NewGuid());

        outcome.Should().Match<OrganizationDefaultsOutcome>(o => o.Status == "Completed" && o.Completed && o.Categories.Count > 0);
    }

    [Fact]
    public async Task Two_organizations_started_together_never_see_each_others_data()
    {
        await SeedPackAsync();
        var a = Guid.NewGuid();
        var b = Guid.NewGuid();
        await using var sp = Provider();
        var worker = sp.GetRequiredService<OrganizationDefaultsWorker>();
        await worker.StartAsync(CancellationToken.None);
        try
        {
            await StartAsync(sp, a);
            await StartAsync(sp, b);
            await UntilNotRunningAsync(sp, a);
            await UntilNotRunningAsync(sp, b);

            _rec.Applied.Select(x => x.Org).Distinct().Should().BeEquivalentTo([a, b]);
            _rec.Applied.Should().NotContain(x => x.Org == CallerOrg);
            await using var db = SuperDb();
            (await db.SeededRecords.CountAsync(s => s.OrganizationId == CallerOrg)).Should().Be(0);
            (await db.SeededRecords.CountAsync(s => s.OrganizationId == a)).Should().Be(5);
            (await db.SeededRecords.CountAsync(s => s.OrganizationId == b)).Should().Be(5);
        }
        finally { await worker.StopAsync(CancellationToken.None); }
    }

    [Fact]
    public async Task An_unknown_organization_has_no_status_and_the_summaries_only_list_organizations_with_a_setup_row()
    {
        var org = Guid.NewGuid();
        await using var sp = Provider();
        using var scope = sp.CreateScope();
        (await scope.ServiceProvider.GetRequiredService<IOrganizationDefaultsStatusReader>().GetAsync(Guid.NewGuid())).Should().BeNull();

        await scope.ServiceProvider.GetRequiredService<IOrganizationDefaultsApplier>().PrefillAsync(org, "ae", "retail");
        var summaries = await scope.ServiceProvider.GetRequiredService<IOrganizationSetupSummaries>().GetAsync([org, Guid.NewGuid()]);

        summaries.Should().ContainSingle().Which.Value.Should().Be(new OrganizationSetupSummary("AE", "RETAIL", "NotStarted"));
        (await scope.ServiceProvider.GetRequiredService<IOrganizationSetupSummaries>().GetAsync([])).Should().BeEmpty();
    }

    // ── test doubles ──

    private sealed class Recorder
    {
        public ConcurrentBag<(Guid Org, bool IsSuperAdmin, string Category)> Applied { get; } = new();
        public ConcurrentDictionary<(Guid, string), HashSet<string>> Tables { get; } = new();
        public ConcurrentDictionary<string, TaskCompletionSource> Gate { get; } = new();
        public string? FailCategory { get; set; }
    }

    private sealed class ThrowingApplier(Guid failFor, IOrganizationDefaultsApplier inner) : IOrganizationDefaultsApplier
    {
        public Task<OrganizationDefaultsOutcome> PrefillAsync(Guid organizationId, string countryCode, string? industryType, CancellationToken ct = default) =>
            inner.PrefillAsync(organizationId, countryCode, industryType, ct);
        public Task<OrganizationDefaultsOutcome> StartApplyAsync(Guid organizationId, string countryCode, string industryType, int? userId, CancellationToken ct = default) =>
            inner.StartApplyAsync(organizationId, countryCode, industryType, userId, ct);
        public Task<OrganizationDefaultsOutcome> ApplyAsync(Guid organizationId, string countryCode, string industryType, int? userId, CancellationToken ct = default) =>
            organizationId == failFor ? throw new InvalidOperationException("engine down") : inner.ApplyAsync(organizationId, countryCode, industryType, userId, ct);
    }

    /// <summary>Seeds into a per-organization table; a category can be gated (blocks until released) or made to fail.</summary>
    private sealed class GatedSeeder(string category, ITenantContext tenant, Recorder rec) : ISetupCategorySeeder
    {
        public string Category => category;
        public string? RequiresModule => null;
        public IReadOnlyList<string> ValidatePayload(JsonElement payload) => [];
        private static string[] Codes(JsonElement p) => p.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("code").GetString()!).ToArray();

        public Task<SetupPreview> PreviewAsync(JsonElement payload, SetupSeedContext context, CancellationToken ct = default) =>
            Task.FromResult(new SetupPreview { Category = Category, InPayload = Codes(payload).Length });

        public async Task<SetupApplyResult> ApplyAsync(JsonElement payload, SetupSeedContext context, CancellationToken ct = default)
        {
            if (rec.Gate.TryGetValue(Category, out var gate)) await gate.Task;
            rec.Applied.Add((tenant.OrganizationId, tenant.IsSuperAdmin, Category));
            if (rec.FailCategory == Category) throw new InvalidOperationException($"{Category} exploded");
            var table = rec.Tables.GetOrAdd((tenant.OrganizationId, Category), _ => new HashSet<string>());
            var seeded = new List<SeededRecordRef>();
            int created = 0, skipped = 0;
            foreach (var code in Codes(payload))
            {
                if (table.Add(code)) created++; else skipped++;
                seeded.Add(new SeededRecordRef(code, code, code));
            }
            return new SetupApplyResult { Category = Category, Created = created, Skipped = skipped, Seeded = seeded };
        }

        public Task<SetupCategoryStatus> GetStatusAsync(SetupSeedContext context, CancellationToken ct = default) => Task.FromResult(new SetupCategoryStatus { Category = Category });
        public Task<SetupReferenceCheck> CheckReferencesAsync(SetupSeedContext context, CancellationToken ct = default) => Task.FromResult(new SetupReferenceCheck());
        public Task<SetupApplyResult> ResetAsync(JsonElement payload, SetupResetMode mode, SetupSeedContext context, CancellationToken ct = default) => ApplyAsync(payload, context, ct);
    }
}
