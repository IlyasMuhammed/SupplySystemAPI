using System.Diagnostics;
using System.Net;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using SMS.Integration.Tests.FinancialPosting;
using SMS.Integration.Tests.GeneralLedger;
using SMS.Integration.Tests.ModuleRegistry;
using SMS.Integration.Tests.SalesPreOrder;
using SMS.Integration.Tests.SapAlignment;
using SMS.Integration.Tests.ServiceOrders;
using SMS.Modules.Hrm.Security;
using SMS.Modules.Hrm.Services.Pay;
using SMS.Shared.Common;
using Xunit;
using Xunit.Abstractions;

namespace SMS.Integration.Tests.Hrm;

/// <summary>
/// A49 QA-49B, task 416: a payroll calculation for 500 employees on LocalDB, timed on the background (Hangfire) path a person uses and on the
/// engine alone. Seeding goes through the real routes (employee, bank account, salary draft, submit, approve).
/// Run alone: dotnet test tests\SMS.Integration.Tests --filter FullyQualifiedName~Hrm.HrmPayrollScaleE2ETests
/// </summary>
public sealed class HrmPayrollScaleE2ETests : IClassFixture<SapWebApplicationFactory>
{
    private const string Runs = "/api/hrm/payroll-runs";
    private readonly SapWebApplicationFactory _f;
    private readonly SapKit _root;
    private readonly ITestOutputHelper _out;

    public HrmPayrollScaleE2ETests(SapWebApplicationFactory f, ITestOutputHelper output)
    {
        _f = f;
        _out = output;
        f.ShouldBeOnLocalDb();
        _root = new SapKit(f, "Q49B");
    }

    [Fact]
    public async Task T416_payroll_calculation_for_500_employees_completes_under_30_seconds()
    {
        var o = await _root.ReadyOrgAsync("Q500");
        var k = o.K;

        var seed = Stopwatch.StartNew();
        using var gate = new SemaphoreSlim(6);
        var failures = new List<string>();
        await Task.WhenAll(Enumerable.Range(0, 500).Select(async i =>
        {
            await gate.WaitAsync();
            try
            {
                for (var attempt = 1; ; attempt++)
                {
                    try
                    {
                        await o.PaidStaffAsync($"Scale{i:D3}", 40_000m + i * 10m, 4_000m);
                        return;
                    }
                    catch (Exception ex) when (attempt < 3)
                    {
                        lock (failures) failures.Add($"{i} attempt {attempt}: {ex.Message[..Math.Min(200, ex.Message.Length)]}");
                    }
                }
            }
            finally
            {
                gate.Release();
            }
        }));
        seed.Stop();
        _out.WriteLine($"T416 seed: 500 employees with bank + approved salary in {seed.Elapsed.TotalSeconds:0.0} s; retried {failures.Count}");
        foreach (var f in failures.Take(5)) _out.WriteLine("  retry: " + f);

        var employees = Convert.ToInt32((await _f.QueryAsync("SELECT COUNT(*) AS N FROM hrm.Employees WHERE OrganizationId = @o AND IsDeleted = 0", ("@o", o.OrgId)))[0]["N"]);
        var approved = Convert.ToInt32((await _f.QueryAsync("SELECT COUNT(DISTINCT EmployeeId) AS N FROM hrm.SalaryAssignments WHERE OrganizationId = @o AND ApprovalStatus = 'Approved'", ("@o", o.OrgId)))[0]["N"]);
        (employees, approved).Should().Be((500, 500), "every person is seeded once with an approved salary");

        // 1) As a person does it: POST calculate → 202, the Hangfire job, poll until Calculated. Includes the job pickup latency.
        var run = (await o.NewRunAsync()).G("uuid");
        var clock = Stopwatch.StartNew();
        var calc = await k.Post($"{Runs}/{run}/calculate");
        calc.Status.Should().Be(HttpStatusCode.Accepted, "more than 200 employees goes to the job: " + calc);
        var acceptedAfter = clock.Elapsed;
        TimeSpan? firstProgress = null;
        JsonElement done = default;
        while (clock.Elapsed < TimeSpan.FromMinutes(3))
        {
            var p = await k.Ok(k.Get($"{Runs}/{run}/progress"), "progress");
            if (firstProgress is null && p.I("processed") > 0) firstProgress = clock.Elapsed;
            if (p.S("status") == "Calculated" && !p.B("running")) { done = p; break; }
            if (!p.IsNull("error")) throw new InvalidOperationException("The calculation failed: " + J.Short(p));
            await Task.Delay(200);
        }
        clock.Stop();
        done.ValueKind.Should().Be(JsonValueKind.Object, "the job finished within 3 minutes");
        var background = clock.Elapsed;
        _out.WriteLine($"T416 background path: 202 after {acceptedAfter.TotalSeconds:0.00} s, first progress at {firstProgress?.TotalSeconds:0.00} s, Calculated at {background.TotalSeconds:0.00} s");

        var model = await k.Ok(k.Get($"{Runs}/{run}"), "run");
        (model.I("totalEmployees"), model.I("blockedEmployees")).Should().Be((500, 0));
        var lines = Convert.ToInt32((await _f.QueryAsync("SELECT COUNT(*) AS N FROM hrm.PayrollRunLines l JOIN hrm.PayrollRuns r ON r.Id = l.RunId WHERE r.Uuid = @u", ("@u", run)))[0]["N"]);
        lines.Should().Be(500);

        // 2) The engine alone, in-process, on the same run (a Calculated run recalculates): no HTTP, no job pickup.
        var userId = ServiceKit.AdminUserId(k.Admin);
        var engineTimes = new List<double>();
        for (var i = 0; i < 2; i++)
        {
            var sw = Stopwatch.StartNew();
            await _f.AsOrgAsync(o.OrgId, async sp =>
            {
                await sp.GetRequiredService<IPayrollCalculationEngine>().CalculateRunAsync(new HrmCaller(o.OrgId, userId, [], "QA-49B"), run);
                return 0;
            });
            sw.Stop();
            engineTimes.Add(sw.Elapsed.TotalSeconds);
        }
        _out.WriteLine($"T416 engine alone (recalculate): {string.Join(" s, ", engineTimes.Select(t => t.ToString("0.00")))} s");
        (await k.Ok(k.Get($"{Runs}/{run}"), "run")).I("totalEmployees").Should().Be(500);

        background.Should().BeLessThan(TimeSpan.FromSeconds(30), "task 416, measured from the calculate request to Calculated");
        engineTimes.Max().Should().BeLessThan(30);
    }
}

/// <summary>
/// A49 QA-49B, tasks 418 (tenant isolation incl. filters, jobs, imports, bulk routes and exports), 419 (S3 ciphertext proven by decrypting the
/// raw column; S2 salary masked or refused by role) and 420 (Department / Branch / Self scope on writes and on every list).
/// Builds on HrmSecurityE2ETests (every by-uuid route, every-column scan, reads by scope) without repeating it.
/// Run alone: dotnet test tests\SMS.Integration.Tests --filter FullyQualifiedName~Hrm.HrmSecurityAndScaleE2ETests
/// </summary>
public sealed class HrmSecurityAndScaleE2ETests : IClassFixture<SapWebApplicationFactory>
{
    private const string Cnic = "35202-4433221-7", CnicDigits = "3520244332217";
    private const string Ntn = "4455667-1";
    private const string Account = "99887766554433", Iban = "PK70HABB0099887766554433";

    private readonly SapWebApplicationFactory _f;
    private readonly SapKit _root;

    public HrmSecurityAndScaleE2ETests(SapWebApplicationFactory f)
    {
        _f = f;
        f.ShouldBeOnLocalDb();
        _root = new SapKit(f, "Q49S");
    }

    private async Task<int> CountAsync(string sql, params (string, object)[] ps) => Convert.ToInt32((await _f.QueryAsync(sql, ps))[0]["N"]);

    private static async Task<Api> UploadCsvAsync(HttpClient client, string url, string csv)
    {
        using var form = new MultipartFormDataContent();
        var bytes = new ByteArrayContent(Encoding.UTF8.GetBytes(csv));
        bytes.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("text/csv");
        form.Add(bytes, "file", "events.csv");
        using var resp = await client.PostAsync(url, form);
        var raw = await resp.Content.ReadAsStringAsync();
        JsonElement parsed;
        try { parsed = JsonDocument.Parse(string.IsNullOrWhiteSpace(raw) ? "{}" : raw).RootElement.Clone(); }
        catch (JsonException) { parsed = JsonDocument.Parse("{}").RootElement.Clone(); }
        return new Api(resp.StatusCode, parsed, raw);
    }

    // ── 418 ─────────────────────────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task T418_filters_lists_jobs_imports_bulk_routes_and_exports_of_org_B_never_reach_org_A()
    {
        var a = await _root.ReadyOrgAsync("Q8A");
        var ka = a.K;
        var login = await a.UserAsync("q8w", "HRM_SELF_SERVICE");
        var e = await a.PaidStaffAsync("Isolde", 70_000m, login: login);
        await a.BankAsync(e, Account, Iban);
        var others = new List<Guid>();
        for (var i = 0; i < 4; i++) others.Add(await a.PaidStaffAsync("Filler" + i, 30_000m));
        var annual = (await ka.Ok(ka.Get("/api/hrm/leave/types"), "types")).Items().Single(t => t.S("code") == "ANNUAL").G("uuid");
        await ka.Ok(ka.Post("/api/hrm/leave/allocate", new { employeeUuid = e, leaveTypeUuid = annual, days = 5m, year = 2026 }), "allocate");
        var leave = (await ka.Ok(ka.Post("/api/hrm/leave/requests", new { leaveTypeUuid = annual, fromDate = "2026-11-03", toDate = "2026-11-03" }, login), "leave")).G("uuid");
        await ka.Ok(ka.Post("/api/hrm/attendance/events", new { employeeUuid = e, eventTimeUtc = "2026-10-05T04:00:00Z", eventType = "IN" }), "event");
        var ot = (await ka.Ok(ka.Post("/api/hrm/overtime", new { employeeUuid = e, date = "2026-10-06", minutes = 60 }), "overtime")).G("uuid");
        var adj = await ka.Ok(ka.Post("/api/hrm/payroll-adjustments", new { employeeUuid = e, componentCode = "BONUS", amount = 1_234m, reason = "q" }), "adjustment");
        _ = adj;
        var category = (await ka.Ok(ka.Post("/api/hrm/expense-categories", new { code = "TAXI", name = "Taxi", accountRole = "DEFAULT_BONUS_EXPENSE" }), "category")).G("uuid");
        var claim = (await ka.Ok(ka.Post("/api/hrm/expense-claims", new { settlementMethod = "SeparatePayment", lines = new[] { new { categoryUuid = category, expenseDate = "2026-10-10", amount = 100m, taxAmount = 0m } } }, login), "claim")).G("uuid");
        var loan = (await ka.Ok(ka.Post("/api/hrm/loans", new { employeeUuid = e, type = "Advance", principal = 1_000m, installmentCount = 1, startMonth = "2026-12-01" }), "loan")).G("uuid");
        var run = await a.ApprovedRunAsync();
        await ka.Ok(ka.Post($"/api/hrm/payroll-runs/{run}/finalize"), "finalize");
        await ka.Ok(ka.Post($"/api/hrm/payroll-runs/{run}/payslips"), "payslips");
        var draftA = (await a.NewRunAsync(new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30))).G("uuid");

        var b = await _root.ReadyOrgAsync("Q8B");
        var kb = b.K;
        var eb = await b.PaidStaffAsync("Bertram", 50_000m);
        var runB = await b.ApprovedRunAsync();
        var bApprover = await b.UserAsync("q8ba", "HRM_LEAVE_APPROVE", "HRM_EXPENSE_APPROVE", "HRM_SALARY_APPROVE", "HRM_SCOPE_ALL");

        var leak = new[] { e.ToString(), "Isolde", run.ToString(), draftA.ToString(), leave.ToString(), claim.ToString(), loan.ToString(), ot.ToString(), Account, CnicDigits };
        var wrong = new List<string>();
        // A refusal (404/400) may echo back the key the caller itself sent ("Employee with key X was not found"); that discloses nothing.
        void NoLeak(string what, Api api, string? sent = null)
        {
            foreach (var s in leak)
            {
                if (api.Status != HttpStatusCode.OK && sent is not null && sent.Contains(s, StringComparison.OrdinalIgnoreCase)) continue;
                if (api.Raw.Contains(s, StringComparison.OrdinalIgnoreCase)) wrong.Add($"{what} carries {s}: {api}");
            }
        }

        // Lists of B filtered by A's ids: 404, 400, or a list holding none of A.
        foreach (var url in new[]
                 {
                     $"/api/hrm/attendance/days?employeeUuid={e}&from=2026-10-01&to=2026-10-31&pageSize=200",
                     $"/api/hrm/attendance/days?departmentUuid={a.Department}&from=2026-10-01&to=2026-10-31",
                     $"/api/hrm/attendance/days?branchUuid={a.Branch}&from=2026-10-01&to=2026-10-31",
                     $"/api/hrm/attendance/summary?employeeUuid={e}&year=2026&month=10",
                     $"/api/hrm/overtime?employeeUuid={e}", $"/api/hrm/payroll-adjustments?employeeUuid={e}",
                     $"/api/hrm/leave/requests?employeeUuid={e}", $"/api/hrm/leave/balances?employeeUuid={e}&year=2026",
                     $"/api/hrm/leave/calendar?from=2026-11-01&to=2026-11-30&departmentUuid={a.Department}",
                     $"/api/hrm/expense-claims?employeeUuid={e}", $"/api/hrm/loans?employeeUuid={e}", $"/api/hrm/letters?employeeUuid={e}",
                     $"/api/hrm/employees?departmentUuid={a.Department}", $"/api/hrm/employees?branchUuid={a.Branch}",
                 })
        {
            var api = await kb.Get(url);
            if (api.Status is not (HttpStatusCode.OK or HttpStatusCode.NotFound or HttpStatusCode.BadRequest)) wrong.Add($"{url}: {api}");
            NoLeak("B " + url, api, url);
        }

        // Unfiltered lists of B, as B's admin and as B's approver (workflow inbox included).
        foreach (var url in new[]
                 {
                     "/api/hrm/attendance/days?from=2026-10-01&to=2026-10-31&pageSize=200", "/api/hrm/overtime", "/api/hrm/payroll-adjustments", "/api/hrm/leave/requests?pageSize=200",
                     "/api/hrm/leave/calendar?from=2026-11-01&to=2026-11-30", "/api/hrm/expense-claims?pageSize=200", "/api/hrm/loans?pageSize=200", "/api/hrm/letters",
                     "/api/hrm/payroll-runs?pageSize=200", $"/api/hrm/payroll-runs/{runB}/lines?pageSize=200", "/api/hrm/remittances/tracker?year=2026", "/api/hrm/settlements",
                     "/api/hrm/employees?pageSize=200", "/api/hrm/payslips/me?year=2026", "/api/hrm/reviews", "/api/hrm/enrollments",
                 })
            NoLeak("B list " + url, await kb.Get(url));
        NoLeak("B approver inbox", await kb.Get("/api/workflow/inbox?pageSize=100", bApprover));

        // A's run through every money and export route from B: 404 and A's run did not move.
        foreach (var (method, url) in new[]
                 {
                     (HttpMethod.Get, $"/api/hrm/payroll-runs/{run}/progress"), (HttpMethod.Get, $"/api/hrm/payroll-runs/{run}/journal-export/xlsx"),
                     (HttpMethod.Post, $"/api/hrm/payroll-runs/{run}/retry-posting"), (HttpMethod.Post, $"/api/hrm/payroll-runs/{run}/payslips"),
                     (HttpMethod.Post, $"/api/hrm/payroll-runs/{draftA}/calculate"), (HttpMethod.Post, $"/api/hrm/payroll-runs/{draftA}/cancel"),
                     (HttpMethod.Get, $"/api/hrm/payroll-runs/{draftA}/progress"), (HttpMethod.Post, $"/api/hrm/payroll-runs/{draftA}/reopen"),
                 })
        {
            var api = await kb.Send(method, url, null);
            if (api.Status != HttpStatusCode.NotFound) wrong.Add($"B {method} {url}: {api}");
        }

        // Bulk routes of B with A's people or A's rows in the body.
        var bulkRevision = await kb.Post("/api/hrm/salary-assignments/bulk-revision", new { percent = 10m, componentCode = "BASIC", effectiveFrom = "2027-01-01", employeeUuids = new[] { e }, reason = "x" });
        if (bulkRevision.Status != HttpStatusCode.NotFound) wrong.Add($"B bulk revision of A's person: {bulkRevision}");
        var bAnnual = (await kb.Ok(kb.Get("/api/hrm/leave/types"), "B types")).Items().Single(t => t.S("code") == "ANNUAL").G("uuid");
        var aLedgerBefore = await CountAsync("SELECT COUNT(*) AS N FROM hrm.LeaveLedgerEntries WHERE OrganizationId = @o", ("@o", a.OrgId));
        var bulkA = await kb.Post("/api/hrm/leave/allocate/bulk", new { leaveTypeUuid = annual, year = 2026 });
        if (bulkA.Status != HttpStatusCode.NotFound) wrong.Add($"B bulk allocation with A's leave type: {bulkA}");
        var bulkB = await kb.Ok(kb.Post("/api/hrm/leave/allocate/bulk", new { leaveTypeUuid = bAnnual, year = 2026 }), "B bulk allocation");
        bulkB.I("allocated").Should().Be(1, "only B's one person: " + J.Short(bulkB));
        (await CountAsync("SELECT COUNT(*) AS N FROM hrm.LeaveLedgerEntries WHERE OrganizationId = @o", ("@o", a.OrgId))).Should().Be(aLedgerBefore);

        // Attendance CSV import of B naming A's employee numbers that B does not have: a row error, nothing written to A.
        var aNumbers = (await _f.QueryAsync("SELECT EmployeeNumber FROM hrm.Employees WHERE OrganizationId = @a AND EmployeeNumber NOT IN (SELECT EmployeeNumber FROM hrm.Employees WHERE OrganizationId = @b)", ("@a", a.OrgId), ("@b", b.OrgId)))
            .Select(r => (string)r["EmployeeNumber"]!).ToList();
        aNumbers.Should().NotBeEmpty();
        var aEventsBefore = await CountAsync("SELECT COUNT(*) AS N FROM hrm.AttendanceEvents WHERE OrganizationId = @o", ("@o", a.OrgId));
        var csv = "employeeNumber,eventTimeUtc,eventType,externalEventId\n" + string.Join("\n", aNumbers.Select((n, i) => $"{n},2026-10-07T04:00:00Z,IN,Q8X{i}"));
        var import = await UploadCsvAsync(kb.Admin, "/api/hrm/attendance/events/import", csv);
        import.Raw.Should().NotContain("Isolde");
        (await CountAsync("SELECT COUNT(*) AS N FROM hrm.AttendanceEvents WHERE OrganizationId = @o", ("@o", a.OrgId))).Should().Be(aEventsBefore, "B's import wrote nothing to A: " + import);
        (await CountAsync("SELECT COUNT(*) AS N FROM hrm.AttendanceEvents WHERE OrganizationId = @o", ("@o", b.OrgId))).Should().Be(0, "and nothing to B either: " + import);

        // Jobs: the payroll job takes its organization explicitly. Called with B's org and A's draft it finds nothing; A's draft keeps no lines.
        var userId = ServiceKit.AdminUserId(ka.Admin);
        Func<Task> crossJob = () => _f.AsOrgAsync(b.OrgId, async sp =>
        {
            await ActivatorUtilities.CreateInstance<PayrollCalculationJob>(sp).RunAsync(b.OrgId, draftA, userId, "QA");
            return 0;
        });
        await crossJob.Should().ThrowAsync<Exception>("org B's job cannot load org A's run");
        var draftState = (await _f.QueryAsync("SELECT r.Status, (SELECT COUNT(*) FROM hrm.PayrollRunLines l WHERE l.RunId = r.Id) AS N FROM hrm.PayrollRuns r WHERE r.Uuid = @u", ("@u", draftA))).Single();
        (draftState["Status"], Convert.ToInt32(draftState["N"])).Should().Be(("Draft", 0));
        // Control: the same job with A's org calculates A's draft, and every line it writes is A's.
        await _f.AsOrgAsync(a.OrgId, async sp =>
        {
            await ActivatorUtilities.CreateInstance<PayrollCalculationJob>(sp).RunAsync(a.OrgId, draftA, userId, "QA");
            return 0;
        });
        var draftLines = await _f.QueryAsync("SELECT l.OrganizationId AS O, e.OrganizationId AS EO FROM hrm.PayrollRunLines l JOIN hrm.PayrollRuns r ON r.Id = l.RunId JOIN hrm.Employees e ON e.Id = l.EmployeeId WHERE r.Uuid = @u", ("@u", draftA));
        draftLines.Should().HaveCount(5);
        draftLines.Should().OnlyContain(r => (Guid)r["O"]! == a.OrgId && (Guid)r["EO"]! == a.OrgId);
        // B's run, calculated by B, holds only B's person.
        (await kb.Ok(kb.Get($"/api/hrm/payroll-runs/{runB}"), "B run")).I("totalEmployees").Should().Be(1);

        // Exports of B's own run carry none of A.
        await kb.Ok(kb.Post($"/api/hrm/payroll-runs/{runB}/finalize"), "B finalize");
        var bankB = await kb.DownloadAsync($"/api/hrm/payroll-runs/{runB}/bank-file");
        bankB.Status.Should().Be(HttpStatusCode.OK);
        var bankText = Encoding.UTF8.GetString(bankB.Bytes);
        bankText.Should().Contain("Bertram").And.NotContain(Account).And.NotContain("Isolde");
        foreach (var url in new[] { $"/api/hrm/payroll-runs/{runB}/journal-export/csv", $"/api/hrm/payroll-runs/{runB}/journal-export/xlsx" })
        {
            var file = await kb.DownloadAsync(url);
            file.Status.Should().Be(HttpStatusCode.OK, url);
            Encoding.UTF8.GetString(file.Bytes).Should().NotContain("Isolde").And.NotContain(run.ToString());
        }
        _ = eb;

        // A did not move.
        (await ka.Ok(ka.Get($"/api/hrm/payroll-runs/{run}"), "A run")).S("status").Should().Be("Posted");
        (await ka.Ok(ka.Get($"/api/hrm/leave/requests/{leave}"), "A leave")).S("status").Should().Be("Pending");
        wrong.Should().BeEmpty(string.Join("\n", wrong));
    }

    // ── 419 ─────────────────────────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task T419_raw_S3_columns_are_ciphertext_that_decrypts_to_the_value_and_S2_salary_is_refused_or_masked_by_role()
    {
        var o = await _root.ReadyOrgAsync("Q9S");
        var k = o.K;
        var self = await o.UserAsync("q9self", "HRM_SELF_SERVICE");
        var e = (await k.Ok(k.Post("/api/hrm/employees", new { firstName = "Cipher", lastName = "Text", cnic = Cnic, ntn = Ntn, userId = ServiceKit.AdminUserId(self), employment = o.Hire() }), "employee")).G("uuid");
        await o.BankAsync(e, Account, Iban);
        await o.SalaryAsync(e, 81_234m, 7_321m);

        // The raw columns, read with SqlClient: text that is neither the value nor any encoding of it, and decrypts to it with the app's key.
        var row = (await _f.QueryAsync("SELECT CnicEncrypted, CnicHash, NtnEncrypted, NtnHash FROM hrm.Employees WHERE Uuid = @u", ("@u", e))).Single();
        var bank = (await _f.QueryAsync("SELECT a.AccountNumberEncrypted, a.IbanEncrypted FROM hrm.EmployeeBankAccounts a JOIN hrm.Employees e ON e.Id = a.EmployeeId WHERE e.Uuid = @u", ("@u", e))).Single();
        using var cryptoScope = _f.Services.CreateScope(); // IEncryptionService is scoped
        var crypto = cryptoScope.ServiceProvider.GetRequiredService<IEncryptionService>();
        foreach (var (column, cipher, clear) in new[]
                 {
                     ("CnicEncrypted", (string)row["CnicEncrypted"]!, CnicDigits), ("NtnEncrypted", (string)row["NtnEncrypted"]!, Ntn),
                     ("AccountNumberEncrypted", (string)bank["AccountNumberEncrypted"]!, Account), ("IbanEncrypted", (string)bank["IbanEncrypted"]!, Iban),
                 })
        {
            cipher.Should().NotContain(clear, column).And.NotContain(clear[^4..], column + " holds not even the tail");
            cipher.Should().NotBe(Convert.ToBase64String(Encoding.UTF8.GetBytes(clear)), column);
            var opened = crypto.Decrypt(cipher);
            new string(opened.Where(char.IsLetterOrDigit).ToArray()).Should().Be(new string(clear.Where(char.IsLetterOrDigit).ToArray()), column + " decrypts to the value");
            crypto.Encrypt(clear).Should().NotBe(cipher, column + ": a fresh nonce per encryption, so equal values do not show as equal ciphertext");
        }
        ((string)row["CnicHash"]!).Should().MatchRegex("^[0-9a-fA-F]{64}$").And.NotContain(CnicDigits);

        // S2 at rest: the spec classifies salary amounts as S2 (permission-gated, masked), not S3, so they are stored as decimals. Recorded, not a defect.
        (await _f.QueryAsync("SELECT ty.name AS T FROM sys.columns c JOIN sys.types ty ON ty.user_type_id = c.user_type_id WHERE c.object_id = OBJECT_ID('hrm.SalaryAssignmentLines') AND c.name = 'Amount'"))
            .Single()["T"].Should().Be("decimal");

        // S2 in answers, by role.
        var viewer = await o.UserAsync("q9v", "HRM_EMPLOYEE_VIEW", "HRM_SCOPE_ALL");
        var salaryView = await o.UserAsync("q9sv", "HRM_EMPLOYEE_VIEW", "HRM_SALARY_VIEW", "HRM_SCOPE_ALL");
        var salaryOutOfScope = await o.UserAsync("q9so", "HRM_EMPLOYEE_VIEW", "HRM_SALARY_VIEW", "HRM_SCOPE_DEPARTMENT");
        var payrollView = await o.UserAsync("q9pv", "HRM_PAYROLL_VIEW", "HRM_SCOPE_ALL");
        var sensitiveOutOfScope = await o.UserAsync("q9xo", "HRM_EMPLOYEE_VIEW", "HRM_EMPLOYEE_SENSITIVE_VIEW", "HRM_BANK_VIEW", "HRM_SCOPE_DEPARTMENT");
        var recruiter = await o.UserAsync("q9rv", "HRM_RECRUITMENT_VIEW", "HRM_SCOPE_ALL");
        var recruiterPay = await o.UserAsync("q9rs", "HRM_RECRUITMENT_VIEW", "HRM_SALARY_VIEW", "HRM_SCOPE_ALL");

        var run = await o.ApprovedRunAsync();
        await k.Ok(k.Post($"/api/hrm/payroll-runs/{run}/finalize"), "finalize");
        await k.Ok(k.Post($"/api/hrm/payroll-runs/{run}/payslips"), "payslips");

        var wrong = new List<string>();
        var amounts = new[] { "81234", "81,234", "7321", "7,321", "88555", "88,555" };
        foreach (var url in new[] { "/api/hrm/employees?pageSize=200", $"/api/hrm/employees/{e}", $"/api/hrm/employees/{e}/employment" })
        {
            var api = await k.Get(url, viewer);
            if (api.Status != HttpStatusCode.OK) wrong.Add($"viewer {url}: {api}");
            foreach (var s in amounts.Concat([CnicDigits, Cnic, Ntn, Account, Iban]))
                if (api.Raw.Contains(s)) wrong.Add($"viewer {url} carries {s}");
        }
        foreach (var url in new[] { $"/api/hrm/employees/{e}/salary", $"/api/hrm/employees/{e}/salary/current", $"/api/hrm/employees/{e}/payroll-history", $"/api/hrm/payroll-runs/{run}/lines", "/api/hrm/payroll-runs" })
        {
            var api = await k.Get(url, viewer);
            if (api.Status != HttpStatusCode.Forbidden) wrong.Add($"viewer without the salary/payroll code {url}: {api}");
        }
        var current = await k.Get($"/api/hrm/employees/{e}/salary/current", salaryView);
        if (current.Status != HttpStatusCode.OK || !current.Raw.Contains("81234")) wrong.Add($"salary viewer cannot read the salary: {current}");
        var outOfScope = await k.Get($"/api/hrm/employees/{e}/salary/current", salaryOutOfScope);
        if (outOfScope.Status != HttpStatusCode.NotFound || outOfScope.Raw.Contains("81234")) wrong.Add($"salary code outside scope: {outOfScope}");
        var lines = await k.Get($"/api/hrm/payroll-runs/{run}/lines?pageSize=200", payrollView);
        if (lines.Status != HttpStatusCode.OK || !lines.Raw.Contains(e.ToString())) wrong.Add($"payroll viewer reads the lines: {lines}");
        if (lines.Raw.Contains(Account) || lines.Raw.Contains(CnicDigits)) wrong.Add("payroll lines carry S3");

        // Reveal with the code but outside the scope: 404, and no access log row.
        var logsBefore = await CountAsync("SELECT COUNT(*) AS N FROM hrm.SensitiveAccessLogs WHERE OrganizationId = @o", ("@o", o.OrgId));
        foreach (var url in new[] { $"/api/hrm/employees/{e}/sensitive", $"/api/hrm/employees/{e}/bank-accounts" })
        {
            var api = await k.Get(url, sensitiveOutOfScope);
            if (api.Status != HttpStatusCode.NotFound) wrong.Add($"reveal code outside scope {url}: {api}");
        }
        (await CountAsync("SELECT COUNT(*) AS N FROM hrm.SensitiveAccessLogs WHERE OrganizationId = @o", ("@o", o.OrgId))).Should().Be(logsBefore, "a refused reveal logs nothing");

        // The person's own views: masked identity, no account number in the payslip PDF.
        var me = await k.Get("/api/hrm/employees/me", self);
        if (me.Status != HttpStatusCode.OK) wrong.Add($"employees/me: {me}");
        foreach (var s in new[] { CnicDigits, Cnic, Ntn, Account, Iban })
            if (me.Raw.Contains(s)) wrong.Add($"employees/me carries {s}");
        var slip = (await k.Ok(k.Get("/api/hrm/payslips/me?year=2026", self), "my slips")).Items().Single().G("payslipUuid");
        var pdf = await k.DownloadAsync($"/api/hrm/payslips/{slip}/pdf", self);
        pdf.Status.Should().Be(HttpStatusCode.OK);
        var text = HrQa.PdfText(pdf.Bytes);
        text.Should().Contain("Cipher");
        foreach (var s in new[] { CnicDigits, Cnic, Account, Iban })
            if (text.Replace(" ", "").Contains(s)) wrong.Add($"payslip PDF carries {s}");

        // Offered salary (S2, D-TAL-4).
        var vacancy = (await k.Ok(k.Post("/api/hrm/vacancies", new { title = "V", designationUuid = o.Designation, departmentUuid = o.Department, positions = 1 }), "vacancy")).G("uuid");
        var cand = (await k.Ok(k.Post("/api/hrm/candidates", new { firstName = "Offer", lastName = "Masked" }), "candidate")).G("uuid");
        var app = (await k.Ok(k.Post("/api/hrm/applications", new { candidateUuid = cand, vacancyUuid = vacancy }), "app")).G("uuid");
        var offer = (await k.Ok(k.Post($"/api/hrm/applications/{app}/offers", new { offeredSalary = 123_457m, proposedJoinDate = "2026-12-01" }), "offer")).G("uuid");
        var masked = await k.Get($"/api/hrm/offers/{offer}", recruiter);
        if (masked.Status != HttpStatusCode.OK || masked.Raw.Contains("123457")) wrong.Add($"offer without SALARY_VIEW: {masked}");
        var shown = await k.Get($"/api/hrm/offers/{offer}", recruiterPay);
        if (shown.Status != HttpStatusCode.OK || !shown.Raw.Contains("123457")) wrong.Add($"offer with SALARY_VIEW: {shown}");

        wrong.Should().BeEmpty(string.Join("\n", wrong));
    }

    // ── 420 ─────────────────────────────────────────────────────────────────────────────────────────────────────────

    private sealed record Person(Guid Uuid, HttpClient Login, Guid Leave, Guid Ot, Guid Loan, Guid Claim);

    private static async Task<Person> PersonAsync(HrOrg o, string name, Guid department, Guid branch, Guid annual, Guid category)
    {
        var k = o.K;
        var login = await o.UserAsync("q0" + name.ToLowerInvariant(), "HRM_SELF_SERVICE");
        var e = (await o.EmployeeAsync(name, login: login, department: department, branch: branch)).G("uuid");
        await o.BankAsync(e);
        await o.SalaryAsync(e, 50_000m);
        await k.Ok(k.Post("/api/hrm/leave/allocate", new { employeeUuid = e, leaveTypeUuid = annual, days = 5m, year = 2026 }), "allocate " + name);
        var leave = (await k.Ok(k.Post("/api/hrm/leave/requests", new { employeeUuid = e, leaveTypeUuid = annual, fromDate = "2026-11-03", toDate = "2026-11-03" }), "leave " + name)).G("uuid");
        await k.Ok(k.Post("/api/hrm/attendance/events", new { employeeUuid = e, eventTimeUtc = "2026-10-05T04:00:00Z", eventType = "IN" }), "event " + name);
        var ot = (await k.Ok(k.Post("/api/hrm/overtime", new { employeeUuid = e, date = "2026-10-06", minutes = 60 }), "ot " + name)).G("uuid");
        var loan = (await k.Ok(k.Post("/api/hrm/loans", new { employeeUuid = e, type = "Advance", principal = 1_000m, installmentCount = 1, startMonth = "2026-12-01" }), "loan " + name)).G("uuid");
        var claim = (await k.Ok(k.Post("/api/hrm/expense-claims", new { settlementMethod = "SeparatePayment", lines = new[] { new { categoryUuid = category, expenseDate = "2026-10-10", amount = 100m, taxAmount = 0m } } }, login), "claim " + name)).G("uuid");
        return new Person(e, login, leave, ot, loan, claim);
    }

    [Fact]
    public async Task T420_department_branch_and_self_scope_on_writes_bulk_routes_and_every_list()
    {
        var o = await _root.ReadyOrgAsync("Q0S");
        var k = o.K;
        var branchB = (await k.Ok(k.Post("/api/hrm/branches", new { code = "isb", name = "Islamabad" }), "branch")).G("uuid");
        var deptX = o.Department;
        var deptZ = (await k.Ok(k.Post("/api/hrm/departments", new { code = "ZED", name = "Zed", branchUuid = branchB }), "dept z")).G("uuid");
        var deptY = (await k.Ok(k.Post("/api/hrm/departments", new { code = "YEW", name = "Yew", branchUuid = o.Branch }), "dept y")).G("uuid"); // branch A, other department
        var annual = (await k.Ok(k.Get("/api/hrm/leave/types"), "types")).Items().Single(t => t.S("code") == "ANNUAL").G("uuid");
        var category = (await k.Ok(k.Post("/api/hrm/expense-categories", new { code = "MEAL", name = "Meal", accountRole = "DEFAULT_BONUS_EXPENSE" }), "category")).G("uuid");

        var codes = new[]
        {
            "HRM_EMPLOYEE_VIEW", "HRM_EMPLOYEE_EDIT", "HRM_EMPLOYMENT_MANAGE", "HRM_BANK_EDIT", "HRM_SALARY_VIEW", "HRM_SALARY_EDIT", "HRM_PAYROLL_VIEW",
            "HRM_LEAVE_VIEW", "HRM_LEAVE_MANAGE", "HRM_ATTENDANCE_VIEW", "HRM_ATTENDANCE_MANAGE", "HRM_OVERTIME_APPROVE", "HRM_LOAN_VIEW", "HRM_LOAN_MANAGE", "HRM_LOAN_APPROVE",
            "HRM_EXPENSE_VIEW", "HRM_LETTER_ISSUE", "HRM_PAYROLL_RUN", "HRM_SELF_SERVICE"
        };
        var deptUser = await o.UserAsync("q0d", [.. codes, "HRM_SCOPE_DEPARTMENT"]);
        var branchUser = await o.UserAsync("q0b", [.. codes, "HRM_SCOPE_BRANCH"]);
        var selfUser = await o.UserAsync("q0s", codes);
        var dSelf = (await o.EmployeeAsync("DeptOfficer", login: deptUser, department: deptX)).G("uuid");
        var bSelf = (await o.EmployeeAsync("BranchOfficer", login: branchUser, department: deptY)).G("uuid");
        var sSelf = (await o.EmployeeAsync("SelfOnly", login: selfUser, department: deptZ, branch: branchB)).G("uuid");

        var inX = await PersonAsync(o, "Xavier", deptX, o.Branch, annual, category);  // dept X, branch A
        var inY = await PersonAsync(o, "Yasmin", deptY, o.Branch, annual, category);  // dept Y, branch A
        var inZ = await PersonAsync(o, "Zainab", deptZ, branchB, annual, category);   // dept Z, branch B
        var run = await o.ApprovedRunAsync();

        // Who sees whom: department sees X; branch (A) sees X and Y; self sees only self.
        var cases = new (string Who, HttpClient C, Guid Self, Person[] In, Person[] Out)[]
        {
            ("department", deptUser, dSelf, [inX], [inY, inZ]),
            ("branch", branchUser, bSelf, [inX, inY], [inZ]),
            ("self", selfUser, sSelf, [], [inX, inY, inZ]),
        };

        var wrong = new List<string>();
        var lists = new[]
        {
            "/api/hrm/employees?pageSize=200", "/api/hrm/leave/requests?pageSize=200", "/api/hrm/leave/calendar?from=2026-11-01&to=2026-11-30",
            "/api/hrm/attendance/days?from=2026-10-01&to=2026-10-31&pageSize=200", "/api/hrm/overtime", "/api/hrm/loans?pageSize=200",
            "/api/hrm/expense-claims?pageSize=200", $"/api/hrm/payroll-runs/{run}/lines?pageSize=200", "/api/hrm/payroll-adjustments",
        };
        foreach (var (who, client, me, inside, outside) in cases)
        {
            // Lists: insiders present (where the list shows people), outsiders absent.
            foreach (var url in lists)
            {
                var api = await k.Get(url, client);
                if (api.Status != HttpStatusCode.OK) { wrong.Add($"{who} {url}: {api}"); continue; }
                foreach (var p in outside)
                    foreach (var id in new[] { p.Uuid, p.Leave, p.Ot, p.Loan, p.Claim })
                        if (api.Raw.Contains(id.ToString())) wrong.Add($"{who} {url} shows outsider {id}");
                if (url.Contains("payroll-adjustments")) continue; // no adjustments exist
                if (url.Contains("leave/calendar")) continue;      // the calendar shows approved leave only; every leave here is Pending
                foreach (var p in inside)
                    if (!api.Raw.Contains(p.Uuid.ToString())) wrong.Add($"{who} {url} misses insider {p.Uuid}");
            }
            var employees = (await k.Ok(k.Get("/api/hrm/employees?pageSize=200", client), "list")).A("data").Select(r => r.G("uuid")).ToHashSet();
            var expected = inside.Select(p => p.Uuid).Append(me).ToHashSet();
            if (who == "branch") expected.Add(dSelf); // the department officer sits on branch A too
            employees.Should().BeEquivalentTo(expected, who);

            // Detail by uuid of an outsider's rows: 404.
            foreach (var p in outside)
            {
                foreach (var url in new[]
                         {
                             $"/api/hrm/leave/requests/{p.Leave}", $"/api/hrm/loans/{p.Loan}", $"/api/hrm/expense-claims/{p.Claim}",
                             $"/api/hrm/overtime?employeeUuid={p.Uuid}", $"/api/hrm/expense-claims?employeeUuid={p.Uuid}", $"/api/hrm/loans?employeeUuid={p.Uuid}",
                             $"/api/hrm/leave/requests?employeeUuid={p.Uuid}", $"/api/hrm/attendance/days?employeeUuid={p.Uuid}&from=2026-10-01&to=2026-10-31",
                         })
                {
                    var api = await k.Get(url, client);
                    var filtered = url.Contains('?');
                    if (filtered ? api.Status == HttpStatusCode.OK && (api.Raw.Contains(p.Leave.ToString()) || api.Raw.Contains(p.Uuid.ToString()) || api.Raw.Contains(p.Claim.ToString()) || api.Raw.Contains(p.Loan.ToString()))
                                 : api.Status != HttpStatusCode.NotFound)
                        wrong.Add($"{who} reads outsider {url}: {api}");
                }

                // Writes about an outsider: 404 and nothing stored.
                foreach (var (method, url, body) in new (HttpMethod, string, object?)[]
                         {
                             (HttpMethod.Put, $"/api/hrm/employees/{p.Uuid}", new { firstName = "Hacked", lastName = "Name" }),
                             (HttpMethod.Post, $"/api/hrm/employees/{p.Uuid}/bank-accounts", new { bankName = "X", accountNumber = "11112222333344", paymentMethod = "Bank" }),
                             (HttpMethod.Post, $"/api/hrm/employees/{p.Uuid}/salary", new { structureUuid = o.Structure, effectiveFrom = "2027-01-01", lines = new[] { new { componentUuid = o.Components["BASIC"], amount = 1m } } }),
                             (HttpMethod.Post, "/api/hrm/leave/allocate", new { employeeUuid = p.Uuid, leaveTypeUuid = annual, days = 1m, year = 2027 }),
                             (HttpMethod.Post, "/api/hrm/leave/requests", new { employeeUuid = p.Uuid, leaveTypeUuid = annual, fromDate = "2026-11-10", toDate = "2026-11-10" }),
                             (HttpMethod.Post, $"/api/hrm/leave/requests/{p.Leave}/cancel", null),
                             (HttpMethod.Post, "/api/hrm/salary-assignments/bulk-revision", new { percent = 50m, componentCode = "BASIC", effectiveFrom = "2027-02-01", employeeUuids = new[] { p.Uuid } }),
                             (HttpMethod.Post, "/api/hrm/payroll-adjustments", new { employeeUuid = p.Uuid, componentCode = "BONUS", amount = 9m, reason = "x" }),
                             (HttpMethod.Post, $"/api/hrm/overtime/{p.Ot}/approve", null),
                             (HttpMethod.Post, $"/api/hrm/loans/{p.Loan}/approve", null),
                         })
                {
                    var api = await k.Send(method, url, body, client);
                    if (api.Status != HttpStatusCode.NotFound) wrong.Add($"{who} {method} {url} on outsider: {api}");
                }
            }

            // Writes about an insider succeed (the gate is the scope, not the code).
            foreach (var p in inside)
            {
                var put = await k.Put($"/api/hrm/employees/{p.Uuid}", new { firstName = p == inX ? "Xavier" : "Yasmin", lastName = "Tester" }, client);
                if (put.Status != HttpStatusCode.OK) wrong.Add($"{who} cannot edit insider {p.Uuid}: {put}");
            }
        }

        // An attendance day of an outsider cannot be overridden.
        var zDay = (await k.Ok(k.Get($"/api/hrm/attendance/days?employeeUuid={inZ.Uuid}&from=2026-10-05&to=2026-10-05"), "z day")).A("data").Single().G("uuid");
        var overrideZ = await k.Put($"/api/hrm/attendance/days/{zDay}", new { status = "Absent", overrideNote = "x" }, deptUser);
        if (overrideZ.Status != HttpStatusCode.NotFound) wrong.Add($"department officer overrides an outsider's day: {overrideZ}");

        // Bulk allocation by the department officer reaches the department only.
        var sick = (await k.Ok(k.Get("/api/hrm/leave/types"), "types")).Items().First(t => t.S("code") != "ANNUAL" && t.B("isPaid")).G("uuid");
        var bulk = await k.Ok(k.Post("/api/hrm/leave/allocate/bulk", new { leaveTypeUuid = sick, year = 2026 }, deptUser), "bulk");
        var allocatedTo = (await _f.QueryAsync(
            "SELECT DISTINCT e.Uuid AS U FROM hrm.LeaveLedgerEntries l JOIN hrm.Employees e ON e.Id = l.EmployeeId JOIN hrm.LeaveTypes t ON t.Id = l.LeaveTypeId WHERE t.Uuid = @t AND l.Year = 2026",
            ("@t", sick))).Select(r => (Guid)r["U"]!).ToHashSet();
        allocatedTo.Should().NotContain(inZ.Uuid).And.NotContain(inY.Uuid).And.NotContain(sSelf);
        allocatedTo.Should().Contain(inX.Uuid, "bulk said " + J.Short(bulk));

        // Nothing moved for the outsiders.
        var z = await k.Ok(k.Get($"/api/hrm/employees/{inZ.Uuid}"), "z");
        z.S("firstName").Should().Be("Zainab");
        (await CountAsync("SELECT COUNT(*) AS N FROM hrm.EmployeeBankAccounts a JOIN hrm.Employees e ON e.Id = a.EmployeeId WHERE e.Uuid = @u", ("@u", inZ.Uuid))).Should().Be(1);
        (await CountAsync("SELECT COUNT(*) AS N FROM hrm.SalaryAssignments a JOIN hrm.Employees e ON e.Id = a.EmployeeId WHERE e.Uuid = @u", ("@u", inZ.Uuid))).Should().Be(1);
        (await k.Ok(k.Get($"/api/hrm/leave/requests/{inZ.Leave}"), "z leave")).S("status").Should().Be("Pending");

        wrong.Should().BeEmpty(string.Join("\n", wrong));
    }
}
