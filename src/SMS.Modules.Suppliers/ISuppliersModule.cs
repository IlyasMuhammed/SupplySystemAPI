using Hangfire;
using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using SMS.Modules.Suppliers.Data;
using SMS.Modules.Suppliers.Integration;
using SMS.Modules.Suppliers.Models;
using SMS.Modules.Suppliers.Repositories;
using SMS.Modules.Suppliers.Services;
using SMS.Modules.Warehouse.Events;
using SMS.Shared.Common;
using SMS.Shared.Finance.Posting;
using SMS.Shared.Integration.QuickBooks;

namespace SMS.Modules.Suppliers;

public interface ISuppliersModule { }

public static class SuppliersModuleExtensions
{
    public static IServiceCollection AddSuppliersModule(this IServiceCollection services, IConfiguration configuration)
    {
        var connString = configuration["Data:mainOrg"]!;

        services.AddDbContext<SuppliersDbContext>(options =>
            options.UseSqlServer(connString, sql => sql.EnableRetryOnFailure(3, TimeSpan.FromMilliseconds(500), null)));

        services.AddScoped<ISuppliersRepository, SuppliersRepository>();
        // Shared since F29 — carrier credentials need the same thing. TryAdd because more than one
        // module now registers it, and they must not fight over which instance wins.
        services.TryAddScoped<IEncryptionService, AesEncryptionService>();
        services.AddScoped<ISupplierEventPublisher, DefaultSupplierEventPublisher>();
        services.AddSingleton<IPhoneNumberValidationService, PhoneNumberValidationService>();
        services.AddScoped<ISuppliersService, SuppliersService>();
        services.AddScoped<ISupplierRatingJob, SupplierRatingJob>();
        services.AddScoped<ISupplierContactLookupService, SupplierContactLookupService>();
        services.AddScoped<ISupplierNameLookupService, SupplierNameLookupService>();
        // A32 — Demand's sale inquiry/quotation customer check (BR-C1-01/BR-C2-01).
        services.AddScoped<IPartnerRoleLookup, PartnerRoleLookup>();
        // A48 D-3 — partners (names, contacts, credit limit, bank details) for Finance's AR/AP sub-ledgers.
        services.AddScoped<IPartnerLookupService, PartnerLookupService>();
        // A34 D-11 tier 4 — the supplier record's lead time, for Inventory's lead-time calculator.
        services.AddScoped<ISupplierLeadTimeLookup, SupplierLeadTimeLookup>();
        services.AddScoped<ISupplierScoreLookupService, SupplierScoreLookupService>();
        services.AddScoped<IScorecardRepository, ScorecardRepository>();
        services.AddScoped<IScorecardService, ScorecardService>();
        services.AddScoped<ScorecardDataSeeder>();
        services.AddScoped<IOrganizationProvisionedHandler, ScorecardWeightsProvisioningHandler>();
        services.AddScoped<ISupplierScoringService, SupplierScoringService>();
        services.AddScoped<IScorecardRecalculationService, ScorecardRecalculationService>();
        services.AddScoped<IScorecardDashboardService, ScorecardDashboardService>();
        services.AddScoped<ScorecardRecalculationJob>();
        // P1-03 — matches SMS.WorkflowEngine's AddTransient<TValidator> pattern.
        services.AddTransient<BusinessPartnerModelValidator>();
        // P1-04
        services.AddScoped<IBusinessPartnerRepository, BusinessPartnerRepository>();
        services.AddScoped<IBusinessPartnerService, BusinessPartnerService>();
        // Lookups asks every checker before it deletes a currency or changes its code.
        services.AddScoped<ILookupReferenceChecker, SuppliersCurrencyReferenceChecker>();
        // A35 D-9 — partner default currencies (resolution for Demand/Finance, BR-C4-01 validation).
        services.AddScoped<IPartnerCurrencyDefaults, PartnerCurrencyDefaultsService>();
        services.AddScoped<PartnerCurrencyRules>();
        // A37 D-13 — customer master facade, the per-organization walk-in customer (CUST-01) and customer balances
        // (TryAdd: Finance may register its own ICustomerBalanceLookup and it wins).
        services.AddScoped<ICustomerService, CustomerService>();
        services.AddScoped<WalkInCustomerSeeder>();
        services.AddScoped<IOrganizationProvisionedHandler>(sp => sp.GetRequiredService<WalkInCustomerSeeder>());
        services.TryAddScoped<ICustomerBalanceLookup, SalesInvoiceCustomerBalanceLookup>();
        // A38 — the customer master as the POS module reads it (explicit organization).
        services.AddScoped<IPosCustomerSource, PosCustomerSource>();
        // Till quick-add: find a customer by phone, or create one from a name and phone.
        services.AddScoped<IPosCustomerQuickAdd, PosCustomerQuickAdd>();
        // A41 D-19/D-20 — accounts and contact persons for the CRM (lead conversion, duplicate check, pickers).
        services.AddScoped<ICrmAccountGateway, CrmAccountGateway>();
        // A38 (FIN) — payment terms for the due date of a POS credit sale.
        services.AddScoped<SMS.Modules.Finance.Services.ICustomerPaymentTermsLookup, CustomerPaymentTermsLookup>();
        // A40 (TFIN) — partners by code for Finance's customer / supplier opening-balance import targets.
        services.AddScoped<SMS.Modules.Finance.Import.IImportPartnerLookup, ImportPartnerLookup>();
        // A40 (TSUP) — data import targets: customers, suppliers (approved on import, D-4), supplier contacts.
        services.AddScoped<IImportTarget, SMS.Modules.Suppliers.Import.CustomerImportTarget>();
        services.AddScoped<IImportTarget, SMS.Modules.Suppliers.Import.SupplierImportTarget>();
        services.AddScoped<IImportTarget, SMS.Modules.Suppliers.Import.SupplierContactImportTarget>();
        // A50 D-27/D-28 — demo customers and vendors, and the ADD_CUSTOMER / ADD_SUPPLIER checklist signal.
        services.AddScoped<SMS.Shared.Onboarding.ISampleDataContributor, Onboarding.SuppliersSampleDataContributor>();
        services.AddScoped<SMS.Shared.Onboarding.IOnboardingSignal, Onboarding.SuppliersOnboardingSignal>();

        // Replaces Warehouse's NullGrnEventPublisher registration — must run AFTER AddWarehouseModule()
        // in Program.cs for this override to win (last registration for a given service type wins).
        services.AddScoped<IGrnEventPublisher, SupplierScoringGrnEventPublisher>();

        // QuickBooks — business partners as customers and vendors. TryAdd: in a host without the
        // Integration module the gateway is the Null one (every call answers Disabled); the Integration
        // module replaces it with the real gateway. The source is registered once and exposed both as
        // itself (for the publisher) and as an IQuickBooksSource (for the gateway), one per scope.
        services.TryAddScoped<IQuickBooksGateway, NullQuickBooksGateway>();
        // A44 D-25/D-76 — edits reach QuickBooks through the provider-neutral entity sync gateway (the
        // Accounting router fans out to every active target). Null until the router replaces it.
        services.TryAddScoped<IEntitySyncGateway, NullEntitySyncGateway>();
        services.AddScoped<IPartnerCurrencyCodes, LookupsPartnerCurrencyCodes>();
        services.AddScoped<PartnerQuickBooksSource>();
        services.AddScoped<IQuickBooksSource>(sp => sp.GetRequiredService<PartnerQuickBooksSource>());
        services.AddScoped<PartnerQuickBooksPublisher>();

        return services;
    }

    /// <summary>
    /// A35 — migrates the suppliers schema ONLY (no scorecard seeder, no recurring job). The host never called
    /// <see cref="UseSuppliersModule"/>, so the shared database was migrated by hand up to 2026-09-21; this is what applies
    /// later migrations (A35_PartnerDefaultSaleCurrency — guarded, idempotent) on every API start. Defensive (REV-08): when
    /// the tables exist but the history lacks InitialCreate it logs a critical error and skips instead of crashing.
    /// </summary>
    public static IApplicationBuilder MigrateSuppliersSchema(this IApplicationBuilder app)
    {
        using var scope = app.ApplicationServices.CreateScope();
        var log = scope.ServiceProvider.GetService<Microsoft.Extensions.Logging.ILoggerFactory>()?
                      .CreateLogger("SMS.Modules.Suppliers.Migrations")
                  ?? (Microsoft.Extensions.Logging.ILogger)Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance;
        if (!SuppliersSchemaMigrator.MigrateIfSafe(scope.ServiceProvider.GetRequiredService<SuppliersDbContext>(), log)) return app;

        // A37 CUST-01 — every organization's walk-in customer (idempotent). Tenancy migrates first, so its organizations
        // exist. A failure is logged, never fatal: the customer API also creates the row lazily.
        try
        {
            var organizations = scope.ServiceProvider.GetService<IOrganizationDirectory>();
            if (organizations is not null)
                scope.ServiceProvider.GetRequiredService<WalkInCustomerSeeder>()
                    .EnsureForAllAsync(organizations.GetOrganizationIdsAsync().GetAwaiter().GetResult()).GetAwaiter().GetResult();
        }
        catch (Exception ex)
        {
            Microsoft.Extensions.Logging.LoggerExtensions.LogError(log, ex, "Walk-in customers could not be seeded at startup; the customer API creates them on first use.");
        }
        return app;
    }

    public static IApplicationBuilder UseSuppliersModule(this IApplicationBuilder app)
    {
        using var scope = app.ApplicationServices.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<SuppliersDbContext>();
        db.Database.Migrate();

        var seeder = scope.ServiceProvider.GetRequiredService<ScorecardDataSeeder>();
        seeder.SeedAsync().GetAwaiter().GetResult();

        var config    = scope.ServiceProvider.GetRequiredService<IConfiguration>();
        var frequency = config["SupplierScorecard:RecalculationFrequency"] ?? "daily";
        var cron = frequency.Trim().ToLowerInvariant() switch
        {
            "weekly"  => Cron.Weekly(),
            "monthly" => Cron.Monthly(),
            _         => Cron.Daily()
        };
        RecurringJob.AddOrUpdate<ScorecardRecalculationJob>(
            "supplier-scorecard-recalculation",
            job => job.RunAsync(),
            cron);

        return app;
    }
}
