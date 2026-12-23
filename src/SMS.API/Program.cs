using Microsoft.AspNetCore.Http;
using System.Threading.RateLimiting;
using Hangfire;
using Hangfire.SqlServer;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.IdentityModel.Tokens;
using SMS.API.Middleware;
using Microsoft.AspNetCore.Authorization;
using SMS.Shared.Authorization;
using SMS.Shared.Middleware;
using SMS.Modules.Auth;
using SMS.Modules.Auth.Authorization;
using SMS.Modules.Demand;
using SMS.Modules.Finance;
using SMS.Modules.Integration;
using SMS.Modules.Inventory;
using SMS.Modules.Logistics;
using SMS.Modules.Lookups;
using SMS.Modules.Notifications;
using SMS.Modules.Notifications.Hubs;
using SMS.Modules.Procurement;
using SMS.Modules.Reports;
using SMS.Modules.Suppliers;
using SMS.Modules.Tenancy;
using SMS.Modules.Warehouse;
using SMS.Modules.Material;
using SMS.Modules.Pos;
using SMS.Modules.Import;
using SMS.Modules.Crm;
using SMS.Modules.Onboarding;
using SMS.Modules.Hrm;
using SMS.Modules.Accounting;
using SMS.Shared.Common;
using SMS.WorkflowEngine;
using Swashbuckle.AspNetCore.SwaggerUI;
using System.Text;

QuestPDF.Settings.License = QuestPDF.Infrastructure.LicenseType.Community;

var builder = WebApplication.CreateBuilder(args);

// ── CORS ─────────────────────────────────────────────────────────────────────
// Any localhost/127.0.0.1 origin, any port — not a fixed allow-list — since the Angular dev
// server's port varies by machine/run (ng serve auto-increments off 4200 when it's taken) and
// this API is reachable from developer machines calling a shared deployed backend (Azure), not
// just via a local API instance where the port would be stable. Still requires a valid bearer
// token for anything beyond the unauthenticated endpoints; this only widens which browser origins
// may attempt the call.
builder.Services.AddCors(options =>
    options.AddPolicy("CorsPolicy", p => p
        .SetIsOriginAllowed(origin =>
            Uri.TryCreate(origin, UriKind.Absolute, out var uri) &&
            (uri.Host == "localhost" || uri.Host == "127.0.0.1"))
        .AllowAnyMethod()
        .AllowAnyHeader()
        .WithExposedHeaders("Content-Disposition") // A40 — lets the browser read server file names on downloads
        .AllowCredentials()));

// ── App settings ──────────────────────────────────────────────────────────────
var appSettingsSection = builder.Configuration.GetSection("AppSettings");
builder.Services.Configure<AppSettings>(appSettingsSection);
var appSettings = appSettingsSection.Get<AppSettings>()!;

// ── Multi-tenancy (MT-003) — registered once, before any module ─────────────
builder.Services.AddTenantContext();

// ── Controllers ───────────────────────────────────────────────────────────────
builder.Services.AddControllers(options =>
{
    // Prevent .NET 8 from inferring [Required] from non-nullable reference types;
    // all input validation is done explicitly in service/repository code.
    options.SuppressImplicitRequiredAttributeForNonNullableReferenceTypes = true;

    // Require a valid JWT for every endpoint by default.
    // Individual actions/controllers can opt out with [AllowAnonymous].
    var authPolicy = new AuthorizationPolicyBuilder()
        .RequireAuthenticatedUser()
        .Build();
    options.Filters.Add(new Microsoft.AspNetCore.Mvc.Authorization.AuthorizeFilter(authPolicy));

    // MT-004 — enforces [RequiresFeature] at the API level, not just in the UI.
    options.Filters.Add<FeatureAuthorizationFilter>();

    // REQ-2.x — enforces [RequiresSupplierAccess] at the API level: direct-ID/URL access to a
    // supplier the caller isn't mapped to is a 403, not just a hidden picker entry.
    options.Filters.Add<SupplierAccessAuthorizationFilter>();
});
builder.Services.AddSignalR();
builder.Services.AddNotificationsModule(builder.Configuration);

// ── AutoMapper (scans all module assemblies) ──────────────────────────────────
builder.Services.AddAutoMapper(
    typeof(IAuthModule).Assembly,
    typeof(ILookupsModule).Assembly,
    typeof(ISuppliersModule).Assembly,
    typeof(IInventoryModule).Assembly,
    typeof(IDemandModule).Assembly,
    typeof(IProcurementModule).Assembly,
    typeof(IWarehouseModule).Assembly,
    typeof(ILogisticsModule).Assembly,
    typeof(IFinanceModule).Assembly,
    typeof(IReportsModule).Assembly);

// ── Hangfire (SQL Server backing store) ───────────────────────────────────────
var connString = builder.Configuration["Data:mainOrg"]
    ?? throw new InvalidOperationException("Connection string 'Data:mainOrg' is missing.");

builder.Services.AddHangfire(config => config
    .SetDataCompatibilityLevel(CompatibilityLevel.Version_180)
    .UseSimpleAssemblyNameTypeSerializer()
    .UseRecommendedSerializerSettings()
    .UseSqlServerStorage(connString, new SqlServerStorageOptions
    {
        CommandBatchMaxTimeout = TimeSpan.FromMinutes(5),
        SlidingInvisibilityTimeout = TimeSpan.FromMinutes(5),
        QueuePollInterval = TimeSpan.Zero,
        UseRecommendedIsolationLevel = true,
        DisableGlobalLocks = true
    }));
// A40 — the server also works the "import" queue (background data imports; see ImportExecutionJob).
builder.Services.AddHangfireServer(options => options.Queues = new[] { "default", "import" });

// ── Rate limiting — per-IP throttle for the public RFQ portal ────────────────
builder.Services.AddRateLimiter(opts =>
{
    opts.AddPolicy("rfq-portal-per-ip", httpContext =>
        RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: httpContext.Connection.RemoteIpAddress?.ToString() ?? "anonymous",
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit          = 30,
                Window               = TimeSpan.FromMinutes(1),
                QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                QueueLimit           = 0
            }));
    // REQ-3.x — same throttle profile as the RFQ portal, kept as its own named policy so the two
    // features' rate limits can be tuned independently later.
    opts.AddPolicy("sro-portal-per-ip", httpContext =>
        RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: httpContext.Connection.RemoteIpAddress?.ToString() ?? "anonymous",
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit          = 30,
                Window               = TimeSpan.FromMinutes(1),
                QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                QueueLimit           = 0
            }));
    // T-39 — carrier webhooks. Partitioned by the carrier account in the URL rather than by IP:
    // a carrier sends every organization's events from a handful of addresses, so a per-IP limit
    // would throttle legitimate traffic across tenants, while a flood aimed at one account stays
    // contained to it. Generous, because carriers batch-send after an outage.
    opts.AddPolicy(SMS.Modules.Logistics.Controllers.CarrierWebhooksController.RateLimitPolicy, httpContext =>
        RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: httpContext.Request.RouteValues.TryGetValue("accountUuid", out var account)
                ? account?.ToString() ?? "unknown"
                : "unknown",
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit          = 600,
                Window               = TimeSpan.FromMinutes(1),
                QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                QueueLimit           = 0
            }));
    // T-62 — the public tracking page. Per IP, because a consignee is one person on one connection
    // and there is no account to partition by. Tight: the token is 256 bits, so nobody legitimate
    // needs more than a handful of attempts, and a tight limit is what turns "cannot be guessed"
    // into "cannot be ground through either".
    opts.AddPolicy(SMS.Modules.Logistics.Controllers.PublicTrackingController.RateLimitPolicy, httpContext =>
        RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: httpContext.Connection.RemoteIpAddress?.ToString() ?? "anonymous",
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit          = 30,
                Window               = TimeSpan.FromMinutes(1),
                QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                QueueLimit           = 0
            }));
    opts.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
});

// ── Authorization policy provider (permission-based) ─────────────────────────
builder.Services.AddSingleton<IAuthorizationPolicyProvider, PermissionPolicyProvider>();

// ── Module registrations ──────────────────────────────────────────────────────
builder.Services.AddAuthModule(builder.Configuration);
builder.Services.AddTenancyModule(builder.Configuration);
builder.Services.AddLookupsModule(builder.Configuration);
builder.Services.AddSuppliersModule(builder.Configuration);
builder.Services.AddInventoryModule(builder.Configuration);
builder.Services.AddDemandModule(builder.Configuration);
builder.Services.AddProcurementModule(builder.Configuration);
builder.Services.AddWarehouseModule(builder.Configuration);
builder.Services.AddLogisticsModule(builder.Configuration);
builder.Services.AddFinanceModule(builder.Configuration);
builder.Services.AddReportsModule(builder.Configuration);
builder.Services.AddWorkflowEngineModule(builder.Configuration);
builder.Services.AddMaterialModule(builder.Configuration);
builder.Services.AddPosModule(builder.Configuration); // A38 — Point of Sale
builder.Services.AddImportModule(builder.Configuration); // A40 — Data import (targets are registered by their owning modules)
builder.Services.AddCrmModule(builder.Configuration); // A41 — CRM: leads, pipeline, opportunities, activities
builder.Services.AddHrmModule(builder.Configuration); // A49 — HRM: employees, leave, attendance, payroll, recruitment, loans, expenses
builder.Services.AddAccountingModule(builder.Configuration); // A42 — GL setup: chart of accounts, fiscal periods, GL opening balances
builder.Services.AddOnboardingModule(builder.Configuration); // A50 — tenant onboarding: setup defaults, wizard, templates, sample data, checklist
// Last on purpose: it replaces the NullQuickBooksGateway the modules above TryAdd.
builder.Services.AddIntegrationModule(builder.Configuration);
// A44 — after every module: the real financial posting / entity sync gateways and account map reader replace the
// Null* that callers TryAdd (order-proof; Integration registers its posting targets, Accounting the GL target).
builder.Services.UseAccountingPostingGateway();

// ── JWT Authentication ─────────────────────────────────────────────────────────
var key = Encoding.ASCII.GetBytes(appSettings.Secret);
builder.Services.AddAuthentication(x =>
{
    x.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
    x.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
})
.AddJwtBearer(x =>
{
    x.RequireHttpsMetadata = false;
    x.SaveToken = true;
    x.TokenValidationParameters = new TokenValidationParameters
    {
        ValidateIssuerSigningKey = true,
        IssuerSigningKey = new SymmetricSecurityKey(key),
        ValidateIssuer = false,
        ValidateAudience = false,
        ClockSkew = TimeSpan.Zero
    };
    x.Events = new JwtBearerEvents
    {
        OnAuthenticationFailed = ctx =>
        {
            if (ctx.Exception is SecurityTokenExpiredException)
                ctx.Response.Headers.Append("Token-Expired", "true");
            return Task.CompletedTask;
        },
        // SignalR sends the token as a query-string param for WebSocket connections
        OnMessageReceived = ctx =>
        {
            var accessToken = ctx.Request.Query["access_token"];
            var path = ctx.HttpContext.Request.Path;
            if (!string.IsNullOrEmpty(accessToken) && path.StartsWithSegments("/hubs"))
                ctx.Token = accessToken;
            return Task.CompletedTask;
        }
    };
});

// ── Swagger ────────────────────────────────────────────────────────────────────
builder.Services.AddSwaggerGen(s =>
{
    s.SwaggerDoc("v1", new Microsoft.OpenApi.Models.OpenApiInfo
    {
        Title = "SMS — Supply Management System API",
        Description = "ASP.NET Core 8 | SQL Server 2022 | Modular Monolith",
        Version = "v1",
        Contact = new Microsoft.OpenApi.Models.OpenApiContact
        {
            Name = "Support Team",
            Email = appSettings.AppSupportEmail
        }
    });

    var securityScheme = new Microsoft.OpenApi.Models.OpenApiSecurityScheme
    {
        Name = "Authorization",
        Description = "Enter JWT Bearer token",
        In = Microsoft.OpenApi.Models.ParameterLocation.Header,
        Type = Microsoft.OpenApi.Models.SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        Reference = new Microsoft.OpenApi.Models.OpenApiReference
        {
            Type = Microsoft.OpenApi.Models.ReferenceType.SecurityScheme,
            Id = "Bearer"
        }
    };
    s.AddSecurityDefinition("Bearer", securityScheme);
    s.AddSecurityRequirement(new Microsoft.OpenApi.Models.OpenApiSecurityRequirement
        { { securityScheme, new[] { "Bearer" } } });

    s.ResolveConflictingActions(apiDescriptions => apiDescriptions.First());

    // Prevent duplicate schemaId errors when multiple modules define types with the same class name
    s.CustomSchemaIds(t => t.FullName?.Replace("+", "_").Replace("`", "_").Replace(",", "_") ?? t.Name);

    // Allow Swashbuckle to correctly represent file-upload endpoints
    s.MapType<IFormFile>(() => new Microsoft.OpenApi.Models.OpenApiSchema
    {
        Type   = "string",
        Format = "binary"
    });
});

// ─────────────────────────────────────────────────────────────────────────────
var dbContextTypes = builder.Services.Select(d => d.ServiceType).Distinct()
    .Where(t => t.IsSubclassOf(typeof(Microsoft.EntityFrameworkCore.DbContext))).ToList();
var app = builder.Build();

// A new, empty database gets all modules' tables first; an existing one is left to the modules' own migrations below.
SMS.API.Infrastructure.NewDatabase.CreateTablesIfEmpty(app.Services, dbContextTypes);

// Lets every Hangfire background job resolve the ambient ITenantContext to the org that actually
// enqueued it, instead of a hardcoded default — see TenantPropagatingJobFilter for why this exists.
GlobalJobFilters.Filters.Add(new SMS.API.Infrastructure.TenantPropagatingJobFilter(
    app.Services.GetRequiredService<IHttpContextAccessor>()));

app.UseMiddleware<GlobalExceptionMiddleware>();
app.UseMiddleware<RequestLoggingMiddleware>();

app.UseHttpsRedirection();
app.UseStaticFiles();
app.UseRouting();
app.UseCors("CorsPolicy");
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
app.UseMiddleware<TenantMiddleware>(); // MT-004 — 401s a deactivated org's requests

app.UseSwagger();
app.UseSwaggerUI(c =>
{
    c.SwaggerEndpoint("/swagger/v1/swagger.json", "SMS API v1.0");
    c.RoutePrefix = "swagger";
    c.DocExpansion(DocExpansion.None);
});

// Diagnostic endpoint — remove after fixing Swagger 500
app.MapGet("/swagger-error", (Swashbuckle.AspNetCore.Swagger.ISwaggerProvider provider) =>
{
    try { provider.GetSwagger("v1"); return Results.Ok("Swagger OK"); }
    catch (Exception ex) { return Results.Text(ex.ToString()); }
}).AllowAnonymous();

app.UseHangfireDashboard("/hangfire", new DashboardOptions
{
    IsReadOnlyFunc = _ => false
});

app.UseAuthModule();           // registers Hangfire jobs + seeds permissions/roles
app.UseTenancyModule();        // migrates tenant schema + seeds org/feature catalog
app.MigrateSuppliersSchema();  // A35 — migrates the suppliers schema only (UseSuppliersModule's seeder/job stay off)
app.UseLookupsModule();        // seeds lookup types and values
app.UseWorkflowEngineModule(); // migrates workflow schema + seeds default PR/PO/GRN definitions
app.UseDemandModule();         // registers RFQ link expiry sweep (daily Hangfire job)
app.UseInventoryModule();      // ensures inventory schema migrations (ledger table, etc.) are applied
app.UseWarehouseModule();      // ensures warehouse schema migrations (SRO tables) are applied
app.UseFinanceModule();        // ensures finance schema migrations are applied; registers sales-invoice overdue sweep (daily Hangfire job)
app.UseMaterialModule();       // ensures material schema migrations (projects, MIR tables) are applied
app.UseLogisticsModule();      // ensures logistics schema migrations (delivery/consignment tables) are applied
app.UsePosModule();            // A38: pos schema migrations + hourly stale-shift alert
app.UseIntegrationModule();    // QuickBooks gateway: integration schema migrations + sync/token jobs
app.UseImportModule();         // A40: import schema migrations + profile reconcile + daily row purge
app.UseCrmModule();            // A41: crm schema migrations + per-organization lead sources / pipeline stages
app.UseAccountingModule();     // A42: GL tables in schema finance (guarded migration)
app.UseHrmModule();            // A49: hrm schema migrations + seed of organizations with MODULE_HRM on (none until licensed by hand)
app.UseOnboardingModule();     // A50: onboarding schema migration (legacy orgs backfilled Completed) + built-in setup packs + checklist job

SMS.API.Licensing.LicenceCheck.UseLicenceCheck(app); // the pharmacy package only: one computer, one end date

app.MapControllers();
app.MapHub<NotificationHub>("/hubs/notifications");
app.MapPosHub();               // A38: /hubs/pos
app.MapImportHub();            // A40: /hubs/import

// Single-computer installation (deploy/pharmacy): the built screens are in wwwroot and this process serves them too.
// Where they are not deployed with the API (Azure, development) nothing here applies.
if (File.Exists(Path.Combine(app.Environment.WebRootPath ?? "", "index.html")))
{
    app.MapFallback("/api/{**rest}", () => Results.NotFound()).AllowAnonymous();
    app.MapFallback("/hubs/{**rest}", () => Results.NotFound()).AllowAnonymous();
    app.MapFallbackToFile("index.html", new StaticFileOptions
    {
        // Always asked for again, so an update is seen at the next opening.
        OnPrepareResponse = c => c.Context.Response.Headers.CacheControl = "no-cache"
    }).AllowAnonymous();
}
app.Run();

public partial class Program { }
    