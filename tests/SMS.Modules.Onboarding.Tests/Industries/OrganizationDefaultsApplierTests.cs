using System.Collections.Concurrent;
using System.Security.Claims;
using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using SMS.Modules.Onboarding.Data;
using SMS.Modules.Onboarding.Domain;
using SMS.Modules.Onboarding.Services;
using SMS.Modules.Onboarding.Services.Defaults;
using SMS.Modules.Onboarding.Services.Setup;
using SMS.Modules.Onboarding.Tests.Core;
using SMS.Shared.Common;
using SMS.Shared.Onboarding;
using Xunit;

namespace SMS.Modules.Onboarding.Tests.Industries;

/// <summary>
/// A51 P3 — create + apply in one flow: the A50 engine runs for the NEW organization even though the caller is a super admin
/// signed in under another organization; fallback chain levels are reported; a failing category never throws; re-apply is idempotent.
/// </summary>
public sealed class OrganizationDefaultsApplierTests
{
    private static readonly Guid CallerOrg = Guid.NewGuid();   // the super admin's own organization
    private readonly string _dbName = "a51p3-" + Guid.NewGuid().ToString("N");
    private readonly Recorder _rec = new();

    private ServiceProvider Provider()
    {
        var http = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(
                [new Claim("organizationId", CallerOrg.ToString()), new Claim("is_super_admin", "true")], "test"))
        };
        var s = new ServiceCollection();
        s.AddSingleton<IHttpContextAccessor>(new HttpContextAccessor { HttpContext = http });
        s.AddTenantContext();
        s.AddSingleton(_rec);
        s.AddScoped(sp => new OnboardingDbContext(
            new DbContextOptionsBuilder<OnboardingDbContext>().UseInMemoryDatabase(_dbName)
                .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning)).Options,
            sp.GetRequiredService<ITenantContext>()));
        s.AddSingleton(new PackCatalog([], null));
        s.AddScoped<ISetupCategorySeeder>(sp => new TenantAwareSeeder("CURRENCY", sp.GetRequiredService<ITenantContext>(), _rec));
        s.AddScoped<ISetupCategorySeeder>(sp => new TenantAwareSeeder("TAX", sp.GetRequiredService<ITenantContext>(), _rec));
        s.AddScoped<ISetupCategorySeeder>(sp => new TenantAwareSeeder("UOM", sp.GetRequiredService<ITenantContext>(), _rec));
        s.AddScoped<SetupPayloadValidator>();
        s.AddScoped<ISetupDefaultsService, SetupDefaultsService>();
        s.AddScoped<ISetupUserInviter, FakeInviter>();
        s.AddScoped<ITenantSetupService, TenantSetupService>();
        s.AddScoped<IOrganizationDefaultsApplier, OrganizationDefaultsApplier>();
        return s.BuildServiceProvider();
    }

    private OnboardingDbContext SuperDb() =>
        new(new DbContextOptionsBuilder<OnboardingDbContext>().UseInMemoryDatabase(_dbName)
                .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning)).Options, new StaticTenantContext { IsSuperAdmin = true });

    private async Task AddDefaultAsync(string country, string industry, string category, params string[] codes)
    {
        await using var db = SuperDb();
        db.SetupDefaults.Add(new SetupDefault
        {
            CountryCode = country, IndustryType = industry, DataCategory = category, DisplayName = $"{country} {industry} {category}",
            DataPayload = JsonSerializer.Serialize(new { items = codes.Select(c => new { code = c, name = c }) }), IsActive = true
        });
        await db.SaveChangesAsync();
    }

    private async Task SeedPackAsync()
    {
        await AddDefaultAsync("PK", "TRADING", "CURRENCY", "PKR");        // exact
        await AddDefaultAsync("PK", "GLOBAL", "TAX", "GST18", "WHT");      // country level
        await AddDefaultAsync("GLOBAL", "GLOBAL", "UOM", "PCS", "KG");     // global level
    }

    [Fact]
    public async Task Applies_for_the_new_organization_not_for_the_super_admins_own()
    {
        await SeedPackAsync();
        var org = Guid.NewGuid();
        await using var sp = Provider();

        var outcome = await sp.GetRequiredService<IOrganizationDefaultsApplier>().ApplyAsync(org, "pk", "TRADING", userId: 7);

        outcome.Should().Match<OrganizationDefaultsOutcome>(o => o.Attempted && o.Completed && o.SetupStatus == "Completed" && o.CountryCode == "PK");
        _rec.Applied.Should().NotBeEmpty().And.OnlyContain(a => a.Org == org && !a.IsSuperAdmin, "the seeders must see the new org, never the caller's");
        await using var db = SuperDb();
        (await db.OrganizationSetups.SingleAsync(s => s.OrganizationId == org)).Should()
            .Match<OrganizationSetup>(s => s.CountryCode == "PK" && s.IndustryType == "TRADING" && s.SetupStatus == "Completed");
        (await db.OrganizationSetups.CountAsync(s => s.OrganizationId == CallerOrg)).Should().Be(0);
        (await db.SeededRecords.CountAsync(s => s.OrganizationId == CallerOrg)).Should().Be(0);
        TenantOverrideScope.OrganizationId.Should().BeNull("the override ends with the call");
    }

    [Fact]
    public async Task Reports_the_pack_level_each_category_resolved_at()
    {
        await SeedPackAsync();
        await using var sp = Provider();

        var outcome = await sp.GetRequiredService<IOrganizationDefaultsApplier>().ApplyAsync(Guid.NewGuid(), "PK", "TRADING", 1);

        outcome.Categories.Single(c => c.Category == "CURRENCY").PackLevel.Should().Be(OrganizationPackLevels.Exact);
        outcome.Categories.Single(c => c.Category == "TAX").PackLevel.Should().Be(OrganizationPackLevels.Country);
        outcome.Categories.Single(c => c.Category == "UOM").PackLevel.Should().Be(OrganizationPackLevels.Global);
        outcome.Categories.Single(c => c.Category == "COA").PackLevel.Should().Be(OrganizationPackLevels.None);
        outcome.PackLevel.Should().Be(OrganizationPackLevels.Exact);
        outcome.FallbackUsed.Should().BeTrue();
    }

    [Theory]
    [InlineData("MANUFACTURING")]
    [InlineData("SERVICES")]
    [InlineData("RETAIL")]
    public async Task An_industry_without_its_own_pack_resolves_through_the_fallback_chain(string industry)
    {
        await SeedPackAsync();
        var org = Guid.NewGuid();
        await using var sp = Provider();

        var outcome = await sp.GetRequiredService<IOrganizationDefaultsApplier>().ApplyAsync(org, "PK", industry, 1);

        outcome.Completed.Should().BeTrue();
        outcome.PackLevel.Should().Be(OrganizationPackLevels.Country, "PK + general is the most specific pack that exists for it");
        outcome.Categories.Single(c => c.Category == "CURRENCY").Should().Match<OrganizationDefaultsCategoryResult>(
            c => c.PackLevel == OrganizationPackLevels.Global || c.PackLevel == OrganizationPackLevels.None);
        outcome.Categories.Single(c => c.Category == "TAX").Should().Match<OrganizationDefaultsCategoryResult>(c => c.Status == "Applied" && c.PackLevel == OrganizationPackLevels.Country);
        outcome.Categories.Single(c => c.Category == "UOM").Status.Should().Be("Applied");
    }

    [Fact]
    public async Task A_country_with_no_pack_at_all_still_applies_the_global_pack()
    {
        await SeedPackAsync();
        await using var sp = Provider();

        var outcome = await sp.GetRequiredService<IOrganizationDefaultsApplier>().ApplyAsync(Guid.NewGuid(), "ZZ", "TRADING", 1);

        outcome.Completed.Should().BeTrue();
        outcome.PackLevel.Should().Be(OrganizationPackLevels.Global);
    }

    [Fact]
    public async Task One_failing_category_does_not_throw_and_leaves_the_setup_in_progress_with_the_choice_recorded()
    {
        await SeedPackAsync();
        _rec.FailCategory = "TAX";
        var org = Guid.NewGuid();
        await using var sp = Provider();

        var outcome = await sp.GetRequiredService<IOrganizationDefaultsApplier>().ApplyAsync(org, "PK", "TRADING", 1);

        outcome.Attempted.Should().BeTrue();
        outcome.Completed.Should().BeFalse();
        outcome.SetupStatus.Should().Be("InProgress");
        outcome.Categories.Single(c => c.Category == "TAX").Should().Match<OrganizationDefaultsCategoryResult>(c => c.Status == "Failed" && !c.Ok && c.Message!.Contains("exploded"));
        outcome.Message.Should().Contain("TAX");
        await using var db = SuperDb();
        (await db.OrganizationSetups.SingleAsync(s => s.OrganizationId == org)).Should()
            .Match<OrganizationSetup>(s => s.CountryCode == "PK" && s.IndustryType == "TRADING" && s.SetupStatus == "InProgress");
    }

    [Fact]
    public async Task Applying_twice_creates_nothing_the_second_time()
    {
        await SeedPackAsync();
        var org = Guid.NewGuid();
        await using var sp = Provider();
        var applier = sp.GetRequiredService<IOrganizationDefaultsApplier>();

        var first = await applier.ApplyAsync(org, "PK", "TRADING", 1);
        var second = await applier.ApplyAsync(org, "PK", "TRADING", 1);

        first.Categories.Where(c => c.Status == "Applied").Sum(c => c.Created).Should().Be(5);
        second.Categories.Where(c => c.Status == "Applied").Sum(c => c.Created).Should().Be(0);
        second.Completed.Should().BeTrue();
        await using var db = SuperDb();
        (await db.SeededRecords.CountAsync(s => s.OrganizationId == org)).Should().Be(5);
    }

    [Fact]
    public async Task Prefill_records_the_country_and_leaves_the_setup_not_started()
    {
        var org = Guid.NewGuid();
        await using var sp = Provider();

        var outcome = await sp.GetRequiredService<IOrganizationDefaultsApplier>().PrefillAsync(org, "ae", null);

        outcome.Attempted.Should().BeFalse();
        outcome.SetupStatus.Should().Be("NotStarted");
        await using var db = SuperDb();
        (await db.OrganizationSetups.SingleAsync(s => s.OrganizationId == org)).Should()
            .Match<OrganizationSetup>(s => s.CountryCode == "AE" && s.IndustryType == null && s.SetupStatus == "NotStarted");
    }

    // ── IIndustryCatalog ──

    [Fact]
    public async Task The_industry_catalog_tells_available_from_unknown_inactive_and_not_offered()
    {
        await using var db = SuperDb();
        await new IndustrySeeder(db).SeedAsync();
        (await db.Industries.SingleAsync(i => i.Code == "RETAIL")).IsActive = false;
        await db.SaveChangesAsync();
        var catalog = new IndustryCatalog(db);

        (await catalog.CheckAsync("PK", "trading")).Should().Be(IndustryAvailability.Available);
        (await catalog.CheckAsync("AE", "MANUFACTURING")).Should().Be(IndustryAvailability.NotOfferedInCountry);
        (await catalog.CheckAsync("PK", "RETAIL")).Should().Be(IndustryAvailability.Inactive);
        (await catalog.CheckAsync("PK", "MINING")).Should().Be(IndustryAvailability.Unknown);
    }

    // ── test doubles ──

    private sealed class Recorder
    {
        public ConcurrentBag<(Guid Org, bool IsSuperAdmin, string Category)> Applied { get; } = new();
        public ConcurrentDictionary<(Guid, string), HashSet<string>> Tables { get; } = new();
        public string? FailCategory { get; set; }
    }

    /// <summary>Seeds into a per-organization "table" for whichever organization the ambient tenant context says it is.</summary>
    private sealed class TenantAwareSeeder : ISetupCategorySeeder
    {
        private readonly ITenantContext _tenant;
        private readonly Recorder _rec;

        public TenantAwareSeeder(string category, ITenantContext tenant, Recorder rec)
        {
            Category = category;
            _tenant = tenant;
            _rec = rec;
        }

        public string Category { get; }
        public string? RequiresModule => null;
        public IReadOnlyList<string> ValidatePayload(JsonElement payload) => [];

        private static string[] Codes(JsonElement p) => p.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("code").GetString()!).ToArray();

        public Task<SetupPreview> PreviewAsync(JsonElement payload, SetupSeedContext context, CancellationToken ct = default) =>
            Task.FromResult(new SetupPreview { Category = Category, InPayload = Codes(payload).Length });

        public Task<SetupApplyResult> ApplyAsync(JsonElement payload, SetupSeedContext context, CancellationToken ct = default)
        {
            _rec.Applied.Add((_tenant.OrganizationId, _tenant.IsSuperAdmin, Category));
            if (_rec.FailCategory == Category) throw new InvalidOperationException($"{Category} exploded");
            var table = _rec.Tables.GetOrAdd((_tenant.OrganizationId, Category), _ => new HashSet<string>());
            var seeded = new List<SeededRecordRef>();
            int created = 0, skipped = 0;
            foreach (var code in Codes(payload))
            {
                if (table.Add(code)) created++; else skipped++;
                seeded.Add(new SeededRecordRef(code, code, code));
            }
            return Task.FromResult(new SetupApplyResult { Category = Category, Created = created, Skipped = skipped, Seeded = seeded });
        }

        public Task<SetupCategoryStatus> GetStatusAsync(SetupSeedContext context, CancellationToken ct = default) =>
            Task.FromResult(new SetupCategoryStatus { Category = Category });

        public Task<SetupReferenceCheck> CheckReferencesAsync(SetupSeedContext context, CancellationToken ct = default) =>
            Task.FromResult(new SetupReferenceCheck());

        public Task<SetupApplyResult> ResetAsync(JsonElement payload, SetupResetMode mode, SetupSeedContext context, CancellationToken ct = default) =>
            ApplyAsync(payload, context, ct);
    }
}
