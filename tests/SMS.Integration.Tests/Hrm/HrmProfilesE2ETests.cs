using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using ClosedXML.Excel;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using SMS.Integration.Tests.FinancialPosting;
using SMS.Integration.Tests.GeneralLedger;
using SMS.Integration.Tests.JournalEngine;
using SMS.Integration.Tests.ModuleRegistry;
using SMS.Integration.Tests.SalesPreOrder;
using SMS.Integration.Tests.SapAlignment;
using Xunit;
using static SMS.Integration.Tests.FinancialPosting.Fp;

namespace SMS.Integration.Tests.Hrm;

/// <summary>
/// A49 QA-49D: the deployment profiles (§11A, ModuleProfileService) on the real host. Rows 095-099 and 413 / E-11.
/// Every profile is applied the way the product does it: the super admin's POST api/tenancy/organizations/{id}/apply-profile.
/// Figures by hand, one employee: basic 100,000 + rent 20,000 = gross 120,000; tax 2,700; EOBI 370 + 1,850; PF 8,330 twice;
/// net 108,600; employer 10,180. Journal 130,180 = 2,700 + 2,220 + 16,660 + 108,600.
/// Run alone: dotnet test tests\SMS.Integration.Tests --filter FullyQualifiedName~HrmProfilesE2ETests
/// </summary>
public sealed class HrmProfilesE2ETests : IClassFixture<SapWebApplicationFactory>
{
    private const string Runs = "/api/hrm/payroll-runs";
    private static readonly DateTime From = new(2026, 1, 1), To = new(2026, 12, 31);

    private static readonly string[] Operations =
        ["MODULE_DEMAND", "MODULE_INVENTORY", "MODULE_WAREHOUSE", "MODULE_LOGISTICS", "MODULE_MIR", "MODULE_MANUFACTURING", "MODULE_SERVICES", "MODULE_POS"];

    private readonly SapWebApplicationFactory _f;
    private readonly SapKit _root;

    public HrmProfilesE2ETests(SapWebApplicationFactory f)
    {
        _f = f;
        f.ShouldBeOnLocalDb();
        _root = new SapKit(f, "A49D");
    }

    // ── shared ───────────────────────────────────────────────────────────────────

    private async Task<FpOrg> ProfiledOrgAsync(string prefix, string profile)
    {
        var fp = await _root.NewOrgAsync(prefix);
        var applied = await _root.Ok(_root.Post($"/api/tenancy/organizations/{fp.OrgId}/apply-profile", new { code = profile }), "apply " + profile);
        applied.ValueKind.Should().NotBe(JsonValueKind.Undefined);
        return fp;
    }

    private static async Task<List<string>> EnabledAsync(SapKit k) =>
        (await k.Ok(k.Get("/api/tenant/modules/enabled"), "enabled")).A("modules").Select(m => m.GetString()!).ToList();

    /// <summary>Error-level log lines (with their exception) the host writes while a test runs.</summary>
    private sealed class ErrorCapture : ILoggerProvider
    {
        public ConcurrentQueue<string> Errors { get; } = new();
        public bool On { get; set; } = true;
        public ILogger CreateLogger(string category) => new Sink(this, category);
        public void Dispose() { }

        private sealed class Sink(ErrorCapture owner, string category) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
            public bool IsEnabled(LogLevel level) => level >= LogLevel.Error;
            public void Log<TState>(LogLevel level, EventId id, TState state, Exception? e, Func<TState, Exception?, string> format)
            {
                if (owner.On && level >= LogLevel.Error) owner.Errors.Enqueue($"{level} {category}: {format(state, e)} {e}");
            }
        }
    }

    private ErrorCapture CaptureErrors()
    {
        var capture = new ErrorCapture();
        _f.Services.GetRequiredService<ILoggerFactory>().AddProvider(capture);
        return capture;
    }

    /// <summary>Every route must answer without a server error; the ones in <paramref name="ok"/> with 200.</summary>
    private static async Task SweepAsync(SapKit k, string profile, string[] ok, string[] anyNon500, HttpClient? c = null)
    {
        var failures = new List<string>();
        foreach (var url in ok)
        {
            var r = await k.Get(url, c);
            if (r.Status != HttpStatusCode.OK) failures.Add($"{url} → {(int)r.Status} {Trim(r.Raw)}");
        }
        foreach (var url in anyNon500)
        {
            var r = await k.Get(url, c);
            if ((int)r.Status >= 500) failures.Add($"{url} → {(int)r.Status} {Trim(r.Raw)}");
        }
        failures.Should().BeEmpty($"under {profile} every page's data call answers without a server error");
    }

    /// <summary>
    /// A37 D-6: a module the organization once had and lost is ReadOnly, so its GETs still answer (history). What the profile
    /// shuts is new work: a create is 403 MODULE_NOT_LICENSED.
    /// </summary>
    private static async Task WriteRefusedAsync(SapKit k, string url, string because)
    {
        var r = await k.Post(url, new { });
        r.Status.Should().Be(HttpStatusCode.Forbidden, $"{because}: POST {url} → {r}");
        r.Raw.Should().Contain("MODULE_NOT_LICENSED");
    }

    private static void NoErrors(ErrorCapture capture, string because)
    {
        capture.On = false;
        // Harness, not product: SapWebApplicationFactory creates no tables for NotificationsDbContext, so every notification
        // insert and the cleanup job fail on 'notifications.notifications' in every class. Those lines are left out here.
        // Also test-made: T095's second host leaves Hangfire's static log provider on that host's disposed LoggerFactory.
        // Also test-made (A51 P7): creating an organization now sends the initial admin's invitation through the checked send path;
        // NoRealMail disarms the sender (its address is not an address), so that send is logged as a failure by design.
        var errors = capture.Errors.Where(e => !e.Contains("[notifications].[notifications]") && !e.Contains("'notifications.notifications'")
                                               && !(e.Contains("Hangfire") && e.Contains("Object name: 'LoggerFactory'"))
                                               && !(e.Contains("Auth.Services.EmailSender") && e.Contains("not in the form required for an e-mail address"))).ToList();
        errors.Should().BeEmpty($"{because}. Logged:\n{string.Join("\n---\n", errors.Select(e => e.Length > 3000 ? e[..3000] : e))}");
    }

    private static string Trim(string raw) => raw.Length > 300 ? raw[..300] : raw;

    private static readonly string[] HrmRoutes =
    [
        "/api/hrm/setup/status", "/api/hrm/settings", "/api/hrm/branches", "/api/hrm/cost-centers", "/api/hrm/departments", "/api/hrm/designations",
        "/api/hrm/employees", "/api/hrm/payroll-runs", "/api/hrm/salary-structures", "/api/hrm/tax-tables", "/api/hrm/statutory-rates",
        "/api/hrm/expense-categories", "/api/hrm/expense-claims"
    ];

    private static readonly string[] FinanceRoutes =
    [
        "/api/finance/setup/status", "/api/finance/accounting-defaults", "/api/finance/posting/config", Gl.Chart + "/flat",
        "/api/finance/trial-balance?fromDate=2026-01-01&toDate=2026-12-31"
    ];

    // Pages of switched-off modules and Finance pages that list partners: refused or empty, never a 500.
    private static readonly string[] OffRoutes =
    [
        "/api/grns", "/api/sale-orders", "/api/purchase-orders", "/api/warehouses", "/api/products", "/api/sale-inquiries", "/api/deliveries",
        "/api/service-orders", "/api/crm/leads", "/api/pos/registers", "/api/sales-invoices", "/api/customer-payments", "/api/finance/invoices",
        "/api/supplier-payments", "/api/suppliers", "/api/finance/journal-entries", "/api/finance/posting/log", "/api/reports/product-ledger"
    ];

    /// <summary>One employee 100,000 + 20,000 and an approved October run.</summary>
    private static async Task<Guid> OneManRunAsync(HrOrg o, string name)
    {
        await o.PaidStaffAsync(name, 100_000m, 20_000m);
        return await o.ApprovedRunAsync();
    }

    // ── 095 ──────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task T095_P2_startup_and_HRM_work_with_selling_buying_and_stock_off_and_no_server_errors()
    {
        var capture = CaptureErrors();
        var fp = await ProfiledOrgAsync("P2UP", "P2");
        var k = fp.K;

        // What the profile means, as the menu reads it.
        var modules = await EnabledAsync(k);
        modules.Should().Contain("MODULE_FINANCE").And.Contain("MODULE_INTEGRATION");
        foreach (var off in Operations.Concat(["MODULE_SUPPLIERS", "MODULE_CUSTOMERS", "MODULE_CRM"]))
            modules.Should().NotContain(off, "P2 switches it off");
        (await k.Ok(k.Get("/api/hrm/setup/status"), "setup")).B("licensed").Should().BeTrue("P2 licenses HRM; its switch waits for the payroll cost center (FD-9)");

        var o = await fp.ReadyAsync(_root);
        (await EnabledAsync(k)).Should().Contain("MODULE_HRM");

        // Every HRM / Finance page answers; every off page is refused, not crashed.
        await SweepAsync(k, "P2", [.. HrmRoutes, .. FinanceRoutes, "/api/tenant/modules/enabled", "/api/tenant/module-profiles"], OffRoutes);
        await WriteRefusedAsync(k, "/api/grns", "receiving is off");
        await WriteRefusedAsync(k, "/api/sale-orders", "selling is off");
        await WriteRefusedAsync(k, "/api/purchase-orders", "buying is off");

        // HRM works end to end: payroll posts to the internal GL.
        var run = await OneManRunAsync(o, "Startup");
        (await k.Ok(k.Post($"{Runs}/{run}/finalize"), "finalize")).S("status").Should().Be("Posted");
        (await k.Ok(k.Post($"{Runs}/{run}/pay", new { paidOn = "2026-10-31", reference = "OCT", paidFromAccount = "Bank" }), "pay")).S("status").Should().Be("Paid");

        // A second host starting on this database (every module migrates and seeds again) with a P2 tenant in it.
        var startup = new ErrorCapture();
        var token = k.Admin.DefaultRequestHeaders.Authorization!;
        await using (var second = _f.WithWebHostBuilder(b => b.ConfigureLogging(l => l.AddProvider(startup))))
        {
            _ = second.Server;
            using var client = second.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
            client.DefaultRequestHeaders.Authorization = token;
            await SweepAsync(k, "P2 after a restart", [.. HrmRoutes, $"{Runs}/{run}", "/api/finance/trial-balance?fromDate=2026-01-01&toDate=2026-12-31"], OffRoutes, client);
        }
        NoErrors(startup, "the restarted host logs no error with a P2 tenant in the database");

        NoErrors(capture, "nothing above logs a server error");
    }

    // ── 096 ──────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task T096_P2_trial_balance_ledger_balance_and_export_with_only_payroll_data()
    {
        var fp = await ProfiledOrgAsync("P2GL", "P2");
        var o = await fp.ReadyAsync(_root);
        var k = o.K;
        var codes = await k.DefaultCodesAsync();
        var run = await OneManRunAsync(o, "Ledger");
        (await k.Ok(k.Post($"{Runs}/{run}/finalize"), "finalize")).S("status").Should().Be("Posted");
        await k.Ok(k.Post($"{Runs}/{run}/pay", new { paidOn = "2026-10-31", reference = "OCT", paidFromAccount = "Bank" }), "pay");

        // Only payroll data in this org's books.
        var all = await _f.AllJournalsAsync(o.OrgId);
        all.Should().HaveCount(2, string.Join(" | ", all)).And.OnlyContain(j => j.Balanced);

        // Trial balance: balanced, per-account figures by hand.
        var tb = await k.TrialBalanceAsync(From, To);
        tb.B("isBalanced").Should().BeTrue(J.Short(tb));
        tb.D("totalDebit").Should().Be(tb.D("totalCredit"));
        var net = HrQa.PeriodNet(tb);
        net[HrQa.CodeOf("DEFAULT_SALARY_EXPENSE")].Should().Be(120_000m);
        net[HrQa.CodeOf("DEFAULT_EMPLOYER_CONTRIB_EXPENSE")].Should().Be(10_180m);
        net[HrQa.CodeOf("DEFAULT_EMPLOYEE_TAX_PAYABLE")].Should().Be(-2_700m);
        net[HrQa.CodeOf("DEFAULT_EOBI_PAYABLE")].Should().Be(-2_220m);
        net[HrQa.CodeOf("DEFAULT_PF_PAYABLE")].Should().Be(-16_660m);
        net.GetValueOrDefault(HrQa.CodeOf("DEFAULT_SALARY_PAYABLE")).Should().Be(0m, "accrued, then paid");
        net[codes["DEFAULT_BANK"]].Should().Be(-108_600m);
        net.Values.Sum().Should().Be(0m);
        tb.TbRow(HrQa.CodeOf("DEFAULT_SALARY_PAYABLE")).D("periodDebit").Should().Be(108_600m);

        // P&L as derived from the trial balance by root type: 130,180 of cost, no income.
        var accounts = await k.AccountsAsync();
        net.Where(n => accounts[n.Key].S("rootType") == "Revenue").Sum(n => n.Value).Should().Be(0m);
        net.Where(n => accounts[n.Key].S("rootType") == "Expense").Sum(n => n.Value).Should().Be(130_180m);

        // Ledger drill-down and balance.
        var salary = accounts[HrQa.CodeOf("DEFAULT_SALARY_EXPENSE")].G("uuid");
        var ledger = await k.Ok(k.Ledger(salary, From, To), "salary ledger");
        (ledger.D("totalDebit"), ledger.D("totalCredit"), ledger.D("closingBalance")).Should().Be((120_000m, 0m, 120_000m), J.Short(ledger));
        ledger.P("page").A("data").Should().ContainSingle();
        var payable = accounts[HrQa.CodeOf("DEFAULT_SALARY_PAYABLE")].G("uuid");
        var pl = await k.Ok(k.Ledger(payable, From, To), "payable ledger");
        (pl.D("totalDebit"), pl.D("totalCredit"), pl.D("closingBalance")).Should().Be((108_600m, 108_600m, 0m), J.Short(pl));
        pl.P("page").A("data").Should().HaveCount(2);
        var balance = await k.Ok(k.Get($"/api/finance/accounts/{salary}/balance?asOfDate=2026-12-31"), "balance");
        balance.D("balance").Should().Be(120_000m);

        // CSV export.
        var csv = await k.DownloadAsync("/api/finance/trial-balance/export?fromDate=2026-01-01&toDate=2026-12-31");
        csv.Status.Should().Be(HttpStatusCode.OK);
        var text = Encoding.UTF8.GetString(csv.Bytes);
        text.Should().Contain(HrQa.CodeOf("DEFAULT_SALARY_EXPENSE")).And.Contain("120000").And.Contain(HrQa.CodeOf("DEFAULT_PF_PAYABLE"));
    }

    /// <summary>§11A.5 and TS-G8-002 name a P&L report. Probed, not assumed.</summary>
    [Fact(Skip = "No P&L route; REV49-13 / QA49-2 / QA49D-1, Accounting task, open with user")]
    public async Task T096_P2_profit_and_loss_report_exists()
    {
        var fp = await ProfiledOrgAsync("P2PL", "P2");
        var o = await fp.ReadyAsync(_root);
        var probes = new[] { "/api/finance/profit-and-loss", "/api/finance/reports/profit-and-loss", "/api/finance/income-statement" };
        var answers = new List<string>();
        foreach (var p in probes)
        {
            var r = await o.K.Get($"{p}?fromDate=2026-01-01&toDate=2026-12-31");
            answers.Add($"{p} → {(int)r.Status}");
            if (r.Status == HttpStatusCode.OK) return;
        }
        Assert.Fail("QA49D-1: no P&L report route; " + string.Join(", ", answers));
    }

    // ── 097 ──────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task T097_P2_QuickBooks_settings_pages_work_before_and_after_connecting_with_partners_and_stock_off()
    {
        var capture = CaptureErrors();
        var fp = await ProfiledOrgAsync("P2QB", "P2");
        var k = fp.K;
        string[] settings =
        [
            $"{Qb}/connection", $"{Qb}/settings", $"{Qb}/preflight", $"{Qb}/tax-mappings", $"{Qb}/term-mappings", $"{Qb}/sync-control",
            $"{Qb}/provider-defaults", $"{Qb}/document-overrides", $"{Qb}/sync/summary", $"{Qb}/sync/log", $"{Qb}/sync/items"
        ];
        string[] needConnection = [$"{Qb}/reference", $"{Qb}/accounts", $"{Qb}/coverage", $"{Qb}/cost-center-mappings", $"{Qb}/matching/Customer"];

        // Not connected yet: every settings page reads.
        await SweepAsync(k, "P2, not connected", settings, needConnection);

        // Connect (fake Intuit), save the settings, tax, matching, Live: the A44 path, with customers, suppliers and items off.
        fp = await fp.ConnectLiveAsync();
        var o = await fp.ReadyAsync(_root);
        await SweepAsync(k, "P2, live", [.. settings, .. needConnection.Where(u => !u.Contains("matching"))], [$"{Qb}/matching/Customer"]);

        var saved = await k.Ok(k.Get($"{Qb}/settings"), "settings");
        J.Short(saved).Should().Contain("\"1\"", "the income account saved above reads back");
        var rows = await k.SyncControlAllAsync();
        rows.Should().Contain(r => r.S("documentType") == "PayrollRun", "HRM's types show once HRM is on");
        var payroll = rows.Single(r => r.S("documentType") == "PayrollRun");
        (payroll.B("isEnabled"), payroll.B("holdWhenDisabled")).Should().Be((false, true));
        (await k.Ok(k.Get($"{Qb}/cost-center-mappings"), "centers")).Items().Should().Contain(m => m.S("costCenterCode") == HrmEnableKit.PayrollCostCenter);
        (await k.Ok(k.Get($"{Runs}/{await OneManRunAsync(o, "Qbo")}/posting-readiness"), "readiness")).B("internalGlActive").Should().BeTrue();

        NoErrors(capture, "no server error");
    }

    // ── 098 ──────────────────────────────────────────────────────────────────────

    private async Task<HrOrg> P3OrgAsync(string prefix)
    {
        var fp = await ProfiledOrgAsync(prefix, "P3");
        var o = await fp.ReadyAsync(_root, gl: false);
        var modules = await EnabledAsync(o.K);
        modules.Should().Contain("MODULE_HRM").And.NotContain("MODULE_FINANCE").And.NotContain("FEATURE_GENERAL_LEDGER").And.NotContain("MODULE_INTEGRATION");
        foreach (var off in Operations) modules.Should().NotContain(off);
        return o;
    }

    [Fact]
    public async Task T098_P3_finalize_with_no_target_is_Finalized_then_pays_and_claims_settle_without_error()
    {
        var capture = CaptureErrors();
        var o = await P3OrgAsync("P3FIN");
        var k = o.K;
        var run = await OneManRunAsync(o, "Nopost");

        var ready = await k.Ok(k.Get($"{Runs}/{run}/posting-readiness"), "readiness");
        (ready.B("internalGlActive"), ready.B("quickBooksActive")).Should().Be((false, false), ready.GetRawText());
        ready.B("isReady").Should().BeTrue("no target is a ready state (G-19): " + ready.GetRawText());

        var final = await k.Ok(k.Post($"{Runs}/{run}/finalize"), "finalize");
        final.S("status").Should().Be("Finalized", final.GetRawText());
        final.A("postings").Should().NotBeEmpty().And.OnlyContain(p => p.S("status") == "NoTarget", final.GetRawText());
        (final.S("postingNote") ?? "").Should().NotContainEquivalentOf("fail").And.NotContainEquivalentOf("error");
        (await k.Ok(k.Get($"{Runs}/{run}"), "run")).S("status").Should().Be("Finalized");

        // No journal anywhere; the gateway answered ModuleNotLicensed or NoTargetConfigured, recorded as NoTarget.
        (await _f.JournalsAsync(o.OrgId, run)).Should().BeEmpty();
        var rows = await _f.QueryAsync("SELECT Status, LastError FROM hrm.PayrollPostings WHERE OrganizationId = @o", ("@o", o.OrgId));
        rows.Should().NotBeEmpty();
        rows.Select(r => ((string?)r["Status"], r["LastError"] == null || r["LastError"] == DBNull.Value)).Should().OnlyContain(x => x.Item1 == "NoTarget" && x.Item2);

        // Retry changes nothing and is not an error.
        var retry = await k.Post($"{Runs}/{run}/retry-posting");
        ((int)retry.Status).Should().BeLessThan(500, retry.ToString());
        (await k.Ok(k.Get($"{Runs}/{run}"), "run")).S("status").Should().Be("Finalized");

        // Pay from Finalized.
        var paid = await k.Ok(k.Post($"{Runs}/{run}/pay", new { paidOn = "2026-10-31", reference = "P3" }), "pay");
        paid.S("status").Should().Be("Paid", paid.GetRawText());

        // An expense claim approves and pays with no posting target, not an error.
        var boss = await o.UserAsync("p3boss", "HRM_SELF_SERVICE", "HRM_EXPENSE_APPROVE");
        var staff = await o.UserAsync("p3staff", "HRM_SELF_SERVICE");
        var bossE = (await o.EmployeeAsync("Boss", login: boss)).G("uuid");
        await o.EmployeeAsync("Claimer", login: staff, manager: bossE);
        var cat = await k.Ok(k.Post("/api/hrm/expense-categories", new { code = "TRV", name = "Travel", accountRole = "DEFAULT_BONUS_EXPENSE" }), "category");
        var claim = await k.Ok(k.Post("/api/hrm/expense-claims", new { settlementMethod = "SeparatePayment", lines = new[] { new { categoryUuid = cat.G("uuid"), expenseDate = "2026-10-10", amount = 700m, taxAmount = 0m } } }, staff), "claim");
        await k.Ok(k.Post($"/api/hrm/expense-claims/{claim.G("uuid")}/submit", null, staff), "submit");
        (await k.Ok(k.Post($"/api/hrm/expense-claims/{claim.G("uuid")}/approve", null, boss), "approve")).S("postingState").Should().Be("NoTarget");
        (await k.Ok(k.Post($"/api/hrm/expense-claims/{claim.G("uuid")}/pay", new { paidOn = "2026-10-20", paidFromAccount = "Bank" }), "pay claim")).S("paymentPostingState").Should().Be("NoTarget");

        // Finance stays shut.
        await WriteRefusedAsync(k, "/api/sales-invoices/service", "Finance is off");
        await WriteRefusedAsync(k, "/api/finance/journal-entries", "Finance is off");
        await SweepAsync(k, "P3", HrmRoutes, [.. OffRoutes, .. FinanceRoutes]);

        NoErrors(capture, "no server error");
    }

    // ── 099 ──────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task T099_P3_CSV_and_XLSX_journal_export_match_the_journal_and_the_hand_figures()
    {
        var o = await P3OrgAsync("P3EXP");
        var k = o.K;
        var run = await OneManRunAsync(o, "Export");
        (await k.Post($"{Runs}/{run}/journal-export/csv")).Status.Should().NotBe(HttpStatusCode.OK, "GET only");
        var early = await k.Get($"{Runs}/{run}/journal-export/csv");
        early.Status.Should().Be(HttpStatusCode.Conflict, "PAYROLL_NOT_FINALIZED: " + early);
        await k.Ok(k.Post($"{Runs}/{run}/finalize"), "finalize");

        var journal = await k.Ok(k.Get($"{Runs}/{run}/journal"), "journal");
        var lines = journal.A("lines").Select(l => (Role: l.S("accountRole")!, Center: l.S("costCenter") ?? "", Debit: l.D("debit"), Credit: l.D("credit"))).ToList();
        (journal.D("totalDebit"), journal.D("totalCredit")).Should().Be((130_180m, 130_180m));

        decimal Net(IEnumerable<(string Role, string Center, decimal Debit, decimal Credit)> ls, string role) => ls.Where(l => l.Role == role).Sum(l => l.Debit - l.Credit);
        var expected = new Dictionary<string, decimal>
        {
            ["DEFAULT_SALARY_EXPENSE"] = 120_000m, ["DEFAULT_EMPLOYER_CONTRIB_EXPENSE"] = 10_180m, ["DEFAULT_EMPLOYEE_TAX_PAYABLE"] = -2_700m,
            ["DEFAULT_EOBI_PAYABLE"] = -2_220m, ["DEFAULT_PF_PAYABLE"] = -16_660m, ["DEFAULT_SALARY_PAYABLE"] = -108_600m
        };
        foreach (var (role, amount) in expected) Net(lines, role).Should().Be(amount, role);
        lines.Where(l => l.Credit > 0).Should().OnlyContain(l => l.Center == HrmEnableKit.PayrollCostCenter, "BR-G5-003: balance-sheet lines on the payroll cost center");

        // CSV: header, one row per journal line, same values.
        var csv = await k.DownloadAsync($"{Runs}/{run}/journal-export/csv");
        csv.Status.Should().Be(HttpStatusCode.OK);
        csv.ContentType.Should().Be("text/csv");
        var text = Encoding.UTF8.GetString(csv.Bytes).TrimStart('﻿');
        var rows = text.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(r => r.TrimEnd('\r')).ToList();
        rows[0].Should().Be("Account role,Account code,Cost center,Debit,Credit,Description");
        var csvLines = rows.Skip(1).Select(r => r.Split(',')).Select(c => (Role: c[0].Trim('"'), Center: c[2].Trim('"'),
            Debit: decimal.Parse(c[3], CultureInfo.InvariantCulture), Credit: decimal.Parse(c[4], CultureInfo.InvariantCulture))).ToList();
        csvLines.Should().BeEquivalentTo(lines, "the CSV is the journal");
        csvLines.Sum(l => l.Debit).Should().Be(csvLines.Sum(l => l.Credit)).And.Be(130_180m);
        text.Should().NotContain("Export Tester", "G-11: no employee in the export");

        // XLSX: the same rows, numbers as numbers.
        var xlsx = await k.DownloadAsync($"{Runs}/{run}/journal-export/xlsx");
        xlsx.Status.Should().Be(HttpStatusCode.OK);
        xlsx.ContentType.Should().Be("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet");
        using var book = new XLWorkbook(new MemoryStream(xlsx.Bytes));
        var sheet = book.Worksheet("Journal");
        Enumerable.Range(1, 6).Select(i => sheet.Cell(1, i).GetString()).Should().Equal("Account role", "Account code", "Cost center", "Debit", "Credit", "Description");
        var used = sheet.LastRowUsed()!.RowNumber();
        var xLines = Enumerable.Range(2, used - 1).Select(r => (Role: sheet.Cell(r, 1).GetString(), Center: sheet.Cell(r, 3).GetString(),
            Debit: (decimal)sheet.Cell(r, 4).GetDouble(), Credit: (decimal)sheet.Cell(r, 5).GetDouble())).ToList();
        sheet.Cell(2, 4).DataType.Should().Be(XLDataType.Number);
        xLines.Should().BeEquivalentTo(lines, "the workbook is the journal");
        foreach (var (role, amount) in expected) Net(xLines, role).Should().Be(amount, role);
    }

    // ── 413 / E-11 ───────────────────────────────────────────────────────────────

    [Fact]
    public async Task T413_E11_P2S_service_invoice_receipt_bill_payroll_expense_then_TB_and_PnL_totals()
    {
        var capture = CaptureErrors();
        var fp = await ProfiledOrgAsync("P2S", "P2-S");
        var o = await fp.ReadyAsync(_root);
        var k = o.K;

        var modules = await EnabledAsync(k);
        modules.Should().Contain("MODULE_HRM").And.Contain("MODULE_FINANCE").And.Contain("MODULE_CUSTOMERS").And.Contain("MODULE_SUPPLIERS");
        foreach (var off in Operations.Append("MODULE_CRM")) modules.Should().NotContain(off, "selling and stock menus are hidden");
        await WriteRefusedAsync(k, "/api/sale-orders", "selling is off");
        await WriteRefusedAsync(k, "/api/grns", "receiving is off");
        await WriteRefusedAsync(k, "/api/purchase-orders", "buying is off");
        var codes = await k.DefaultCodesAsync();

        // Service invoice 300,000 → receipt.
        var customer = await k.CreateCustomerAsync("Consulting client");
        var invoice = (await k.Ok(k.Post("/api/sales-invoices/service", new
        {
            customerUuid = customer.Uuid, invoiceDate = "2026-10-05", dueDate = "2026-11-05", currencyCode = "PKR",
            lines = new[] { new { description = "Consulting", quantity = 2m, unitPrice = 150_000m } }
        }), "service invoice")).G("uuid");
        await k.IssueAsync(invoice);
        await k.RecordPaymentAsync(customer, 300_000m, "BANK_TRANSFER", (invoice, 300_000m));
        (await k.GetInvoiceAsync(invoice)).S("status").Should().BeOneOf("PAID", "Paid");

        // A supplier's service bill 40,000 → paid (Finance AP, no purchase order).
        var vendor = await k.CreateVendorAsync("Office services");
        var bill = await k.ApprovedBillAsync(vendor, 40_000m);
        await k.PostedSupplierPaymentAsync(vendor, bill, 40_000m);
        var billJes = await _f.JournalsAsync(o.OrgId, bill);
        billJes.Should().ContainSingle().Which.Balanced.Should().BeTrue();

        // Payroll → paid.
        var boss = await o.UserAsync("p2sboss", "HRM_SELF_SERVICE", "HRM_EXPENSE_APPROVE");
        var staff = await o.UserAsync("p2sstaff", "HRM_SELF_SERVICE");
        var bossE = (await o.EmployeeAsync("Boss", login: boss)).G("uuid");
        await o.PaidStaffAsync("Staff", 100_000m, 20_000m, staff, manager: bossE);
        var run = await o.ApprovedRunAsync();
        (await k.Ok(k.Post($"{Runs}/{run}/finalize"), "finalize")).S("status").Should().Be("Posted");
        await k.Ok(k.Post($"{Runs}/{run}/pay", new { paidOn = "2026-10-31", reference = "OCT", paidFromAccount = "Bank" }), "pay");

        // Expense claim 5,000 → paid.
        var cat = await k.Ok(k.Post("/api/hrm/expense-categories", new { code = "TRV", name = "Travel", accountRole = "DEFAULT_BONUS_EXPENSE" }), "category");
        var claim = await k.Ok(k.Post("/api/hrm/expense-claims", new { settlementMethod = "SeparatePayment", lines = new[] { new { categoryUuid = cat.G("uuid"), expenseDate = "2026-10-10", amount = 5_000m, taxAmount = 0m } } }, staff), "claim");
        await k.Ok(k.Post($"/api/hrm/expense-claims/{claim.G("uuid")}/submit", null, staff), "submit");
        (await k.Ok(k.Post($"/api/hrm/expense-claims/{claim.G("uuid")}/approve", null, boss), "approve")).S("postingState").Should().Be("Posted");
        (await k.Ok(k.Post($"/api/hrm/expense-claims/{claim.G("uuid")}/pay", new { paidOn = "2026-10-20", paidFromAccount = "Bank" }), "pay claim")).S("paymentPostingState").Should().Be("Posted");

        // Trial balance: balanced, each figure by hand.
        var tb = await k.TrialBalanceAsync(From, To);
        tb.B("isBalanced").Should().BeTrue(J.Short(tb));
        tb.D("totalDebit").Should().Be(tb.D("totalCredit"));
        var net = HrQa.PeriodNet(tb);
        net.Values.Sum().Should().Be(0m);
        net[codes["DEFAULT_REVENUE"]].Should().Be(-300_000m);
        net.GetValueOrDefault(codes["DEFAULT_RECEIVABLE"]).Should().Be(0m, "invoiced and received");
        net.GetValueOrDefault(codes["DEFAULT_PAYABLE"]).Should().Be(0m, "billed and paid");
        net[HrQa.CodeOf("DEFAULT_SALARY_EXPENSE")].Should().Be(120_000m);
        net[HrQa.CodeOf("DEFAULT_EMPLOYER_CONTRIB_EXPENSE")].Should().Be(10_180m);
        net[HrQa.CodeOf("DEFAULT_BONUS_EXPENSE")].Should().Be(5_000m);
        net.GetValueOrDefault(HrQa.CodeOf("DEFAULT_SALARY_PAYABLE")).Should().Be(0m);
        net.GetValueOrDefault(HrQa.CodeOf("DEFAULT_EXPENSE_CLAIM_PAYABLE")).Should().Be(0m);
        // Bank: + 300,000 receipt - 40,000 bill - 108,600 net pay - 5,000 claim.
        net[codes["DEFAULT_BANK"]].Should().Be(146_400m, J.Short(tb));

        // P&L from the trial balance by root type: income 300,000 - (130,180 payroll + 5,000 claim + 40,000 bill) = 124,820 profit.
        var accounts = await k.AccountsAsync();
        decimal Root(string root) => net.Where(n => accounts[n.Key].S("rootType") == root).Sum(n => n.Value);
        Root("Revenue").Should().Be(-300_000m);
        Root("Expense").Should().Be(175_180m, "the service bill is a cost: " + billJes.Single());
        (Root("Revenue") + Root("Expense")).Should().Be(-124_820m);
        (Root("Asset") + Root("Liability") + Root("Equity")).Should().Be(124_820m, "the balance sheet carries the profit until the year closes");

        NoErrors(capture, "no server error");
    }
}
