using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Hangfire;
using Hangfire.InMemory;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using SMS.Integration.Tests.QuickBooks;
using SMS.Modules.Auth.Domain;
using SMS.Modules.Auth.Services;
using SMS.Modules.Demand.Data;
using SMS.Modules.Finance.Data;
using SMS.Modules.Integration.Core.Providers;
using SMS.Modules.Inventory.Data;
using SMS.Modules.Lookups.Data;
using SMS.Modules.Material.Data;
using SMS.Modules.Reports.Data;
using SMS.Modules.Suppliers.Data;
using SMS.Modules.Warehouse.Data;
using SMS.Shared.Common;
using Xunit;

namespace SMS.Integration.Tests.SapAlignment;

/// <summary>
/// The real Program.cs host on a throwaway LocalDB database (<c>SMS_SAP_E2E_*</c>, dropped on dispose) for the
/// SAP-alignment end-to-end tests (docs/finance/SAP-ALIGNMENT-PLAN.md). Same technique as
/// <see cref="QuickBooksWebApplicationFactory"/> — EnsureCreated + stamped history for the modules whose
/// migration chains do not replay from empty; Finance's SAP tables come from its current model. Only the
/// Intuit boundary is faked (<see cref="FakeQuickBooksCompany"/>, <see cref="FakeQuickBooksAuth"/>), and every
/// QuickBooks recurring job is scheduled for 31 February, so the tests run the jobs themselves.
/// </summary>
public sealed class SapWebApplicationFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    public const string DatabasePrefix = "SMS_SAP_E2E_";

    private const string AdminEmail    = "admin@sms.local";
    private const string AdminPassword = "Admin@12345";
    private const string TestSecret    = "sap-e2e-integration-test-jwt-secret-min-32-chars!";
    private const string Never         = "0 0 31 2 *";

    public const string ReturnUrl = "http://localhost:4200/portal/pages/integrations/quickbooks";

    private readonly string _dbName = Environment.GetEnvironmentVariable("SMS_E2E_DB_NAME") ?? $"{DatabasePrefix}{Guid.NewGuid():N}";
    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };

    private static readonly string[] EnvVars =
    [
        "Data__mainOrg", "AppSettings__Secret", "AppSettings__AppSupportEmail", "AppSettings__BaseUrl",
        "QuickBooks__ClientId", "QuickBooks__ClientSecret", "QuickBooks__RedirectUri", "QuickBooks__FrontendReturnUrl",
        "QuickBooks__Environment",
        "Integration__Jobs__OutboxCron", "Integration__Jobs__SweepCron", "Integration__Jobs__ReconciliationCron",
        "Integration__Jobs__TokenRefreshCron", "Integration__Jobs__ReferenceRefreshCron", "Integration__Jobs__CleanupCron"
    ];

    internal FakeQuickBooksCompany Company { get; } = new();
    internal FakeQuickBooksAuth    Auth    { get; } = new();

    public string AdminAccessToken { get; private set; } = string.Empty;
    public Guid   OrganizationId   { get; private set; }
    public string DatabaseName     => _dbName;

    private string DbConnectionString =>
        $"Server=(localdb)\\mssqllocaldb;Database={_dbName};Trusted_Connection=True;MultipleActiveResultSets=true";

    private const string MasterConnectionString = "Server=(localdb)\\mssqllocaldb;Database=master;Trusted_Connection=True;";

    public SapWebApplicationFactory()
    {
        Environment.SetEnvironmentVariable("Data__mainOrg", DbConnectionString);
        Environment.SetEnvironmentVariable("AppSettings__Secret", TestSecret);
        Environment.SetEnvironmentVariable("AppSettings__AppSupportEmail", "test@test.com");
        Environment.SetEnvironmentVariable("AppSettings__BaseUrl", "http://localhost");

        Environment.SetEnvironmentVariable("QuickBooks__ClientId", "sap-e2e-client-id");
        Environment.SetEnvironmentVariable("QuickBooks__ClientSecret", "sap-e2e-client-secret");
        Environment.SetEnvironmentVariable("QuickBooks__RedirectUri", "http://localhost/api/integrations/quickbooks/callback");
        Environment.SetEnvironmentVariable("QuickBooks__FrontendReturnUrl", ReturnUrl);
        Environment.SetEnvironmentVariable("QuickBooks__Environment", "Sandbox");

        foreach (var cron in new[] { "OutboxCron", "SweepCron", "ReconciliationCron", "TokenRefreshCron", "ReferenceRefreshCron", "CleanupCron" })
            Environment.SetEnvironmentVariable($"Integration__Jobs__{cron}", Never);
    }

    public async Task InitializeAsync()
    {
        await using (var master = new SqlConnection(MasterConnectionString))
        {
            await master.OpenAsync();
            await using var create = master.CreateCommand();
            create.CommandText = $"CREATE DATABASE [{_dbName}]";
            await create.ExecuteNonQueryAsync();
        }

        async Task EnsureCreatedAndStampHistoryAsync<TContext>(Func<DbContextOptions<TContext>, TContext> factory) where TContext : DbContext
        {
            var opts = new DbContextOptionsBuilder<TContext>().UseSqlServer(DbConnectionString).Options;
            await using var db = factory(opts);
            await db.GetInfrastructure().GetRequiredService<IRelationalDatabaseCreator>().CreateTablesAsync();
            await db.Database.ExecuteSqlRawAsync(
                "IF OBJECT_ID(N'[__EFMigrationsHistory]', N'U') IS NULL " +
                "CREATE TABLE [__EFMigrationsHistory] ([MigrationId] nvarchar(150) NOT NULL, [ProductVersion] nvarchar(32) NOT NULL, " +
                "CONSTRAINT [PK___EFMigrationsHistory] PRIMARY KEY ([MigrationId]));");
            var productVersion = typeof(DbContext).Assembly.GetName().Version!.ToString(3);
            foreach (var migrationId in db.Database.GetMigrations())
                await db.Database.ExecuteSqlRawAsync(
                    "IF NOT EXISTS (SELECT 1 FROM [__EFMigrationsHistory] WHERE [MigrationId] = {0}) " +
                    "INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion]) VALUES ({0}, {1})",
                    migrationId, productVersion);
        }

        await EnsureCreatedAndStampHistoryAsync<LookupsDbContext>(o => new LookupsDbContext(o, new StaticTenantContext()));
        await EnsureCreatedAndStampHistoryAsync<InventoryDbContext>(o => new InventoryDbContext(o, new StaticTenantContext()));
        await EnsureCreatedAndStampHistoryAsync<DemandDbContext>(o => new DemandDbContext(o, new StaticTenantContext()));
        await EnsureCreatedAndStampHistoryAsync<WarehouseDbContext>(o => new WarehouseDbContext(o, new StaticTenantContext()));
        await EnsureCreatedAndStampHistoryAsync<MaterialDbContext>(o => new MaterialDbContext(o, new StaticTenantContext()));
        await EnsureCreatedAndStampHistoryAsync<FinanceDbContext>(o => new FinanceDbContext(o, new StaticTenantContext()));
        await EnsureCreatedAndStampHistoryAsync<SuppliersDbContext>(o => new SuppliersDbContext(o, new StaticTenantContext()));
        await EnsureCreatedAndStampHistoryAsync<ReportsDbContext>(o => new ReportsDbContext(o, new StaticTenantContext()));

        _ = Server; // builds the host: every Use*Module() migrates/seeds

        AdminAccessToken = await LoginAsync(AdminEmail, AdminPassword);
        OrganizationId = Guid.Parse(new System.IdentityModel.Tokens.Jwt.JwtSecurityTokenHandler()
            .ReadJwtToken(AdminAccessToken).Claims.First(c => c.Type == "organizationId").Value);
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IEmailService>();
            services.AddSingleton<IEmailService>(new NoOpEmailService());
            // The other mail senders (NotificationService, EmailSender) are disarmed assembly-wide: see NoRealMail.

            // A48 QA: every IEmailSender send is recorded in Mail. By default the real (disarmed) sender still runs, so a
            // send fails exactly as before; a test that sets Mail.Accept = true sees sends succeed without any SMTP.
            var original = services.LastOrDefault(d => d.ServiceType == typeof(SMS.Shared.Common.IEmailSender))?.ImplementationType;
            services.RemoveAll<SMS.Shared.Common.IEmailSender>();
            services.AddScoped<SMS.Shared.Common.IEmailSender>(sp => new CapturingEmailSender(Mail,
                original is null ? null : (SMS.Shared.Common.IEmailSender)ActivatorUtilities.CreateInstance(sp, original)));

            services.RemoveAll<IAccountingProvider>();
            services.AddSingleton<IAccountingProvider>(Company);
            services.RemoveAll<IAccountingAuthProvider>();
            services.AddSingleton<IAccountingAuthProvider>(Auth);

            GlobalConfiguration.Configuration.UseInMemoryStorage(new InMemoryStorageOptions());
        });
    }

    public HttpClient CreateAdminClient() => CreateBearerClient(AdminAccessToken);

    public HttpClient CreateBearerClient(string token)
    {
        var client = CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    public HttpClient CreateAnonymousClient() =>
        CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

    public async Task<string> LoginAsync(string email, string password)
    {
        using var client = CreateClient();
        var resp = await client.PostAsJsonAsync("/api/auth/login", new { Email = email, Password = password });
        if (!resp.IsSuccessStatusCode)
            throw new InvalidOperationException($"Login of {email} failed ({resp.StatusCode}): {await resp.Content.ReadAsStringAsync()}");
        var body = await resp.Content.ReadFromJsonAsync<JsonElement>();
        return body.GetProperty("result").GetProperty("accessToken").GetString()!;
    }

    /// <summary>
    /// Gives a user created through <c>POST /api/users</c> a known password (the invitation e-mail it would
    /// otherwise get is swallowed), the way ManufacturingCycleTests does.
    /// </summary>
    public async Task SetPasswordAsync(string email, string password)
    {
        string hash;
        using (var scope = Services.CreateScope())
            hash = scope.ServiceProvider.GetRequiredService<IPasswordHasher<UserAccount>>().HashPassword(null!, password);

        await ExecuteAsync("UPDATE auth.UserAccounts SET Password = @hash WHERE Email = @email", ("@hash", hash), ("@email", email));
    }

    public async Task<T> ReadResultAsync<T>(HttpResponseMessage resp)
    {
        var json = await resp.Content.ReadAsStringAsync();
        if (!resp.IsSuccessStatusCode)
            throw new InvalidOperationException($"HTTP {(int)resp.StatusCode}: {json}");
        var wrapped = JsonSerializer.Deserialize<Envelope<T>>(json, Json)
            ?? throw new InvalidOperationException($"Could not deserialize: {json}");
        if (!wrapped.Success) throw new InvalidOperationException($"API call failed: {wrapped.Message}\nRaw: {json}");
        return wrapped.Result!;
    }

    /// <summary>Runs a job (or anything else) from a fresh DI scope, as Hangfire would.</summary>
    internal async Task RunInScopeAsync<T>(Func<T, Task> run) where T : notnull
    {
        await using var scope = Services.CreateAsyncScope();
        await run(scope.ServiceProvider.GetRequiredService<T>());
    }

    public async Task<List<Dictionary<string, object?>>> QueryAsync(string sql, params (string Name, object Value)[] parameters)
    {
        await using var conn = new SqlConnection(DbConnectionString);
        await conn.OpenAsync();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        foreach (var (name, value) in parameters) cmd.Parameters.AddWithValue(name, value);
        await using var reader = await cmd.ExecuteReaderAsync();
        var rows = new List<Dictionary<string, object?>>();
        while (await reader.ReadAsync())
        {
            var row = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < reader.FieldCount; i++) row[reader.GetName(i)] = reader.IsDBNull(i) ? null : reader.GetValue(i);
            rows.Add(row);
        }
        return rows;
    }

    public async Task<int> ExecuteAsync(string sql, params (string Name, object Value)[] parameters)
    {
        await using var conn = new SqlConnection(DbConnectionString);
        await conn.OpenAsync();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        foreach (var (name, value) in parameters) cmd.Parameters.AddWithValue(name, value);
        return await cmd.ExecuteNonQueryAsync();
    }

    public new async Task DisposeAsync()
    {
        Dispose();
        foreach (var name in EnvVars) Environment.SetEnvironmentVariable(name, null);

        if (Environment.GetEnvironmentVariable("SMS_E2E_KEEP_DB") == "1") return; // live-stack seeding: the database is kept

        try
        {
            SqlConnection.ClearAllPools();
            await using var conn = new SqlConnection(MasterConnectionString);
            await conn.OpenAsync();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = $"ALTER DATABASE [{_dbName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{_dbName}];";
            await cmd.ExecuteNonQueryAsync();
        }
        catch
        {
            // Best effort, as in the other factories.
        }
    }

    private sealed class Envelope<T>
    {
        public bool    Success { get; set; }
        public string  Message { get; set; } = string.Empty;
        public T?      Result  { get; set; }
    }

    /// <summary>A48 QA — the sends this host made through <see cref="SMS.Shared.Common.IEmailSender"/>.</summary>
    public MailCapture Mail { get; } = new();

    public sealed class MailCapture
    {
        public sealed record Sent(string To, string Subject, string Body, IReadOnlyList<string> Attachments);
        public System.Collections.Concurrent.ConcurrentQueue<Sent> Items { get; } = new();
        /// <summary>True: sends succeed (nothing goes out). False (default): the disarmed real sender runs and fails.</summary>
        public bool Accept { get; set; }
        /// <summary>A51 P8: every checked send waits this long first (a slow SMTP host); zero by default.</summary>
        public TimeSpan Delay { get; set; }
        public List<Sent> To(string address) => Items.Where(i => string.Equals(i.To, address, StringComparison.OrdinalIgnoreCase)).ToList();
    }

    private sealed class CapturingEmailSender(MailCapture mail, SMS.Shared.Common.IEmailSender? inner) : SMS.Shared.Common.IEmailSender
    {
        public Task SendAsync(string to, string subject, string htmlBody, IReadOnlyList<SMS.Shared.Common.EmailAttachment>? attachments = null)
        {
            mail.Items.Enqueue(new MailCapture.Sent(to, subject, htmlBody, attachments?.Select(a => a.FileName).ToList() ?? []));
            if (mail.Accept || inner is null) return Task.CompletedTask;
            return inner.SendAsync(to, subject, htmlBody, attachments);
        }

        /// <summary>A48 REV-1 — recorded like SendAsync; Accept → sent, else the disarmed real sender's outcome (a failure).</summary>
        public async Task<SMS.Shared.Common.EmailSendResult> SendWithResultAsync(string to, string subject, string htmlBody,
            IReadOnlyList<SMS.Shared.Common.EmailAttachment>? attachments = null, CancellationToken ct = default)
        {
            mail.Items.Enqueue(new MailCapture.Sent(to, subject, htmlBody, attachments?.Select(a => a.FileName).ToList() ?? []));
            if (mail.Delay > TimeSpan.Zero) await Task.Delay(mail.Delay); // A51 P8: a slow / dead mail host, simulated
            if (mail.Accept || inner is null) return SMS.Shared.Common.EmailSendResult.Sent;
            return await inner.SendWithResultAsync(to, subject, htmlBody, attachments, ct);
        }
    }

    private sealed class NoOpEmailService : IEmailService
    {
        public void SendActivationEmail(string email, string name, string token) { }
        public void SendPasswordResetEmail(string email, string code) { }
        public void SendTemporaryPasswordEmail(string email, string name, string tempPassword) { }
        public void SendOrgAdminInviteEmail(string email, string name, string orgName, string token) { }
    }
}
