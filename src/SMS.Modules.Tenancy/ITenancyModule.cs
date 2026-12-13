using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using SMS.Modules.Tenancy.Data;
using SMS.Modules.Tenancy.Repositories;
using SMS.Modules.Tenancy.Services;
using SMS.Shared.Common;

namespace SMS.Modules.Tenancy;

public interface ITenancyModule { }

public static class TenancyModuleExtensions
{
    public static IServiceCollection AddTenancyModule(this IServiceCollection services, IConfiguration configuration)
    {
        var connString = configuration["Data:mainOrg"]!;

        services.AddDbContext<TenancyDbContext>(options =>
            options.UseSqlServer(connString, sql => sql.EnableRetryOnFailure(3, TimeSpan.FromMilliseconds(500), null)));

        // TenantSnapshotProvider's cache — AddMemoryCache is safe to call more than once (TryAdd
        // semantics), so the module owns its own dependency rather than relying on Program.cs.
        services.AddMemoryCache();

        services.AddScoped<ITenancyRepository, TenancyRepository>();
        services.AddScoped<ITenancyService, TenancyService>();
        // A51 P2 — plans (PlanFeatures is the source of truth) and the feature status/visibility switches.
        services.AddScoped<IPlanService, PlanService>();
        services.AddScoped<IFeatureAdminService, FeatureAdminService>();
        services.AddScoped<IFeatureGuard, FeatureGuard>();
        services.AddScoped<IOrganizationStatusService,OrganizationStatusService>();
        services.AddScoped<ISuperAdminService, SuperAdminService>();
        services.AddScoped<ITenantSnapshotProvider, TenantSnapshotProvider>();
        services.AddScoped<IOrganizationSettingsService, OrganizationSettingsService>();
        services.AddScoped<IOrganizationCurrencyService, OrganizationCurrencyService>();
        // A32 — other modules' startup backfill of per-organization data (Demand's rejection reasons).
        services.AddScoped<IOrganizationDirectory, OrganizationDirectory>();
        // A49 — the organization's name on generated HR letters.
        services.AddScoped<IOrganizationNameLookup, OrganizationNameLookup>();
        // A49 — attendance reads shifts in the organization's zone.
        services.AddScoped<IOrganizationTimeZoneLookup, OrganizationTimeZoneLookup>();
        // Lookups asks every checker before it deletes a currency or changes its code.
        services.AddScoped<ILookupReferenceChecker, TenancyCurrencyReferenceChecker>();
        services.AddScoped<TenancyDataSeeder>();
        // A35 D-7 — organization currency settings (API + provisioning row).
        services.AddScoped<IOrganizationCurrencySettingsService, OrganizationCurrencySettingsService>();
        services.AddScoped<OrganizationCurrencySettingsProvisioningHandler>();
        services.AddScoped<IOrganizationProvisionedHandler, OrganizationCurrencySettingsProvisioningHandler>();
        // A50 D-50 (SEED-FIN) — the CURRENCY setup seeder's base-currency writer.
        services.AddScoped<SMS.Shared.Onboarding.IOrganizationBaseCurrencySetter, SMS.Modules.Tenancy.Onboarding.OrganizationBaseCurrencySetter>();
        // A37 — module registry: org-admin module switches, the jobs' module gate, the daily grace expiry.
        services.AddScoped<IModuleRegistryService, ModuleRegistryService>();
        services.AddScoped<IModuleGate, ModuleGate>();
        services.AddScoped<SMS.Shared.Onboarding.IIndustryModuleSwitch, IndustryModuleSwitch>();
        // A49 D-14, FD-9
        services.AddScoped<IModuleLicenceReader, ModuleLicenceReader>();
        services.AddScoped<IModuleProfileService, ModuleProfileService>();
        services.AddScoped<ModuleGraceExpiryJob>();

        return services;
    }

    /// <summary>Call after <c>app.UseHangfireDashboard()</c> (registers the daily module grace expiry job).</summary>
    public static IApplicationBuilder UseTenancyModule(this IApplicationBuilder app)
    {
        ModuleGraceExpiryJob.Schedule();

        using var scope = app.ApplicationServices.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<TenancyDbContext>();
        db.Database.Migrate();

        var seeder = scope.ServiceProvider.GetRequiredService<TenancyDataSeeder>();
        seeder.SeedAsync().GetAwaiter().GetResult();

        // A35 P1-14 — repairs a missed provisioning call: every organization with a base currency gets its settings row.
        // Idempotent; a failure here must not stop the API (reads fall back to Organization.BaseCurrency ?? PKR).
        try
        {
            scope.ServiceProvider.GetRequiredService<OrganizationCurrencySettingsProvisioningHandler>()
                .BackfillAsync().GetAwaiter().GetResult();
        }
        catch (Exception ex)
        {
            scope.ServiceProvider.GetService<Microsoft.Extensions.Logging.ILoggerFactory>()?
                .CreateLogger("SMS.Modules.Tenancy").LogError(ex, "Backfilling organization currency settings failed; retried at the next start.");
        }

        return app;
    }
}
