using System.Text.Json;
using FluentAssertions;
using SMS.Integration.Tests.FinancialPosting;
using SMS.Integration.Tests.GeneralLedger;
using SMS.Integration.Tests.ModuleRegistry;
using SMS.Integration.Tests.SalesPreOrder;
using SMS.Integration.Tests.SapAlignment;
using SMS.Modules.Integration.Core.Providers;
using SMS.Shared.Finance.Posting;
using SMS.Shared.Integration.QuickBooks;
using Xunit;
using static SMS.Integration.Tests.FinancialPosting.Fp;

namespace SMS.Integration.Tests.Hrm;

/// <summary>
/// A49 QA-49C, tasks 414, 415, 417: HRM documents → internal GL → QuickBooks JournalEntry, end to end through the real host, GL, gateway, outbox
/// and executor. <b>QuickBooks is FakeQuickBooksCompany throughout; none of this is a sandbox pass.</b>
/// Every GL leaf is mapped to a fake QuickBooks account of its own ("GL{code}"), so a QuickBooks line names the GL account it came from and the two
/// books can be compared account by account.
/// Run alone: dotnet test tests\SMS.Integration.Tests --filter FullyQualifiedName~HrmQuickBooksE2ETests
/// </summary>
public sealed class HrmQuickBooksE2ETests : IClassFixture<SapWebApplicationFactory>
{
    private const string Runs = "/api/hrm/payroll-runs";
    private readonly SapWebApplicationFactory _f;
    private readonly SapKit _root;

    public HrmQuickBooksE2ETests(SapWebApplicationFactory f)
    {
        _f = f;
        f.ShouldBeOnLocalDb();
        _root = new SapKit(f, "A49C");
    }

    // ── kit ──────────────────────────────────────────────────────────────────

    private async Task<HrOrg> QboOrgAsync(string prefix)
    {
        var fp = await (await _root.NewOrgAsync(prefix)).ConnectLiveAsync();
        return await fp.ReadyAsync(_root);
    }

    private static string QboTypeOf(string code) => code[0] switch
    {
        '1' => "Other Current Asset", '2' => "Other Current Liability", '3' => "Equity", '4' => "Income", _ => "Expense"
    };

    /// <summary>Every GL leaf gets its own fake QuickBooks account "GL{code}" (added to the fake, reference refreshed), and is mapped to it.</summary>
    private async Task MapEveryAccountAsync(HrOrg o)
    {
        var k = o.K;
        var rows = (await k.Ok(k.Get($"{Qb}/accounts"), "accounts")).A("accounts").Where(a => a.P("accountUuid").ValueKind != JsonValueKind.Null).ToList();
        lock (_f.Company.ExtraAccounts)
            foreach (var code in rows.Select(r => r.S("code")!).Distinct())
                if (_f.Company.ExtraAccounts.All(a => a.Id != "GL" + code))
                    _f.Company.ExtraAccounts.Add(new RemoteAccount("GL" + code, "GL " + code, QboTypeOf(code), null, null, null, true));
        await k.Ok(k.Post($"{Qb}/reference/refresh"), "refresh reference");
        var mappings = rows.Select(a => new { accountUuid = a.G("accountUuid"), qboAccountId = "GL" + a.S("code") }).ToArray();
        await k.Ok(k.Put($"{Qb}/accounts", new { mappings }), "map accounts");
    }

    private static async Task MapCentersAsync(HrOrg o)
    {
        var k = o.K;
        await k.Ok(k.Post($"{Qb}/cost-center-mappings/sync"), "sync centers");
        foreach (var m in (await k.Ok(k.Get($"{Qb}/cost-center-mappings"), "map")).Items())
            await k.Ok(k.Put($"{Qb}/cost-center-mappings/{m.S("costCenterCode")}", new { qboClassRef = "CL-" + m.S("costCenterCode"), qboClassName = m.S("costCenterName") }), "map class");
    }

    private static string CodeOfQbo(RemoteJournalEntryLine l) => l.AccountId.StartsWith("GL") ? l.AccountId[2..] : "?" + l.AccountId;

    /// <summary>Per GL account code, debit − credit, of what QuickBooks received.</summary>
    private static Dictionary<string, decimal> QboNet(IEnumerable<RemoteJournalEntry> entries) =>
        entries.SelectMany(e => e.Lines).GroupBy(CodeOfQbo).ToDictionary(g => g.Key, g => g.Sum(l => l.IsDebit ? l.Amount : -l.Amount));

    private static Dictionary<string, decimal> GlNet(Journal j) =>
        j.Lines.GroupBy(l => l.Code).ToDictionary(g => g.Key, g => g.Sum(l => l.Debit - l.Credit));

    private static void ShouldBalance(RemoteJournalEntry e) =>
        e.Lines.Where(l => l.IsDebit).Sum(l => l.Amount).Should().Be(e.Lines.Where(l => !l.IsDebit).Sum(l => l.Amount), e.DocNumber + " balances");

    private async Task<string?> JournalTypeCodeAsync(int journalId) =>
        (await _f.QueryAsync("SELECT jt.Code FROM finance.JournalEntries j JOIN finance.JournalTypes jt ON jt.Id = j.JournalTypeId WHERE j.Id = @j", ("@j", journalId)))
        .Select(r => r["Code"] as string).SingleOrDefault();

    private async Task<List<Dictionary<string, object?>>> JeMapsAsync(Guid org, Guid source) =>
        await _f.QueryAsync("SELECT m.ExternalId, m.State, m.RemoteId, m.RemoteDocNumber, m.LastErrorCode, m.LastError, m.PayloadJson FROM integration.EntityMaps m " +
                            "JOIN integration.Connections c ON c.Id = m.ConnectionId WHERE c.OrganizationId = @o AND m.Kind = 'JournalEntry' AND m.ExternalId LIKE @e ORDER BY m.Id",
            ("@o", org), ("@e", source + "%"));

    private static string Describe(IEnumerable<Dictionary<string, object?>> maps) =>
        string.Join(" | ", maps.Select(m => $"{m["ExternalId"]} {m["State"]} remote={m["RemoteId"]} doc={m["RemoteDocNumber"]} {m["LastErrorCode"]}: {m["LastError"]}"));

    private List<RemoteJournalEntry> SentEntries(Func<RemoteJournalEntry, bool> which) =>
        _f.Company.Records(SyncKind.JournalEntry).Select(r => r.Entity).OfType<RemoteJournalEntry>().Where(which).ToList();

    private async Task PushOutboxDueAsync(Guid org) =>
        await _f.ExecuteAsync("UPDATE x SET NextAttemptAt = DATEADD(MINUTE, -1, SYSUTCDATETIME()) FROM integration.Outbox x JOIN integration.Connections c ON c.Id = x.ConnectionId WHERE c.OrganizationId = @o", ("@o", org));

    // ── 414 ──────────────────────────────────────────────────────────────────

    [Fact]
    public async Task T414_payroll_run_finalized_and_paid_reaches_GL_and_QuickBooks_account_by_account()
    {
        var o = await QboOrgAsync("C414");
        var k = o.K;
        await k.Ok(k.Put("/api/hrm/settings", new { payrollCostCenterMode = "BY_DEPARTMENT" }), "by department");
        var sales = await k.Ok(k.Post("/api/hrm/cost-centers", new { code = "SLS", name = "Selling" }), "center");
        var salesDept = await k.Ok(k.Post("/api/hrm/departments", new { code = "SLS", name = "Selling", costCenterUuid = sales.G("uuid") }), "dept");
        await o.PaidStaffAsync("Alphaqa", 150_000m, 30_000m);                               // OPS
        await o.PaidStaffAsync("Bravoqa", 90_000m, department: salesDept.G("uuid"));         // SLS
        await o.PaidStaffAsync("Charlieqa", 60_000m, 12_000m, department: salesDept.G("uuid"));
        await MapEveryAccountAsync(o);
        await MapCentersAsync(o);
        await k.Ok(k.SetSyncControl("PayrollRun", enabled: true, hold: true), "enable PayrollRun");
        await k.Ok(k.SetSyncControl("PayrollPayment", enabled: true, hold: true), "enable PayrollPayment");

        var run = await o.ApprovedRunAsync();
        var head = await k.Ok(k.Get($"{Runs}/{run}"), "run");
        var runNumber = head.S("runNumber")!;
        var (gross, deductions, net, employer) = (head.D("totalGross"), head.D("totalDeductions"), head.D("totalNet"), head.D("totalEmployerCost"));
        gross.Should().Be(342_000m, head.GetRawText());
        (gross - deductions).Should().Be(net);

        (await k.Ok(k.Post($"{Runs}/{run}/finalize"), "finalize")).S("status").Should().Be("Posted");
        await _f.RunJobsAsync(3);

        // GL: one balanced journal, every line on the account its HR default key names.
        var gl = (await _f.JournalsAsync(o.OrgId, run)).Should().ContainSingle().Subject;
        gl.Balanced.Should().BeTrue(gl.ToString());
        gl.Debit.Should().Be(gross + employer, gl.ToString());
        var hrCodes = HrQa.HrAccounts.Select(a => a.Code).ToHashSet();
        gl.Lines.Select(l => l.Code).Should().OnlyContain(c => hrCodes.Contains(c), "only HR default accounts: " + gl);
        gl.Net(HrQa.CodeOf("DEFAULT_SALARY_EXPENSE")).Should().Be(gross, gl.ToString());
        gl.Net(HrQa.CodeOf("DEFAULT_EMPLOYER_CONTRIB_EXPENSE")).Should().Be(employer, gl.ToString());
        gl.Net(HrQa.CodeOf("DEFAULT_SALARY_PAYABLE")).Should().Be(-net, gl.ToString());
        // Deductions + employer contributions are the other liabilities.
        gl.Lines.Where(l => l.Code.StartsWith("29") && l.Code != HrQa.CodeOf("DEFAULT_SALARY_PAYABLE")).Sum(l => l.Credit - l.Debit).Should().Be(deductions + employer, gl.ToString());
        (await JournalTypeCodeAsync(gl.Id)).Should().Be("MISC", "D-6: PayrollRun resolves to MISC");

        // QuickBooks: one JournalEntry, the same per account as the GL, classes per center, liabilities on the payroll center.
        var sent = SentEntries(e => e.DocNumber == runNumber).Should().ContainSingle().Subject;
        ShouldBalance(sent);
        QboNet([sent]).Should().BeEquivalentTo(GlNet(gl), "QuickBooks carries the GL journal account by account");
        sent.Lines.Where(l => l.IsDebit).Sum(l => l.Amount).Should().Be(gl.Debit);
        sent.TxnDate.Date.Should().Be(new DateTime(2026, 10, 31));
        sent.CurrencyCode.Should().BeOneOf("PKR", null);
        var salary = HrQa.CodeOf("DEFAULT_SALARY_EXPENSE");
        sent.Lines.Where(l => l.IsDebit && CodeOfQbo(l) == salary && l.ClassId == "CL-OPS").Sum(l => l.Amount).Should().Be(180_000m, "Alphaqa on OPS");
        sent.Lines.Where(l => l.IsDebit && CodeOfQbo(l) == salary && l.ClassId == "CL-SLS").Sum(l => l.Amount).Should().Be(162_000m, "Bravoqa + Charlieqa on SLS");
        sent.Lines.Where(l => !l.IsDebit).Should().OnlyContain(l => l.ClassId == "CL-" + HrmEnableKit.PayrollCostCenter, "BR-G5-003");
        var payload = JsonSerializer.Serialize(sent, sent.GetType());
        payload.Should().NotContain("Alphaqa").And.NotContain("Bravoqa").And.NotContain("Charlieqa");

        var maps = await JeMapsAsync(o.OrgId, run);
        maps.Should().ContainSingle(Describe(maps));
        maps[0]["State"].Should().Be("Synced", Describe(maps));
        var runRecordId = (string)maps[0]["RemoteId"]!;
        var row = (await k.PostingRowsAsync(run)).Where(r => r.S("documentType") == "PayrollRun").Should().ContainSingle().Subject;
        row.TargetStatus("quickbooks").Should().Be("Posted", row.GetRawText());
        row.TargetStatus("internal_gl").Should().Be("Posted", row.GetRawText());

        // Retry: same key, nothing sent again.
        var writes = _f.Company.Writes.Count;
        await k.Post($"{Runs}/{run}/retry-posting");
        await _f.RunJobsAsync(2);
        _f.Company.Writes.Count.Should().Be(writes, "an unchanged run sends nothing on retry");

        // Pay: a second, separate JournalEntry Dr salary payable / Cr bank; the payroll entry stays as it was.
        await k.Ok(k.Post($"{Runs}/{run}/pay", new { paidOn = "2026-10-31", reference = "OCT", paidFromAccount = "Bank" }), "pay");
        await _f.RunJobsAsync(3);
        var journals = await _f.JournalsAsync(o.OrgId, run);
        journals.Should().HaveCount(2, string.Join("\n", journals));
        var payJe = journals.Single(j => j.Id != gl.Id);
        payJe.Balanced.Should().BeTrue();
        payJe.Net(HrQa.CodeOf("DEFAULT_SALARY_PAYABLE")).Should().Be(net, payJe.ToString());
        (await JournalTypeCodeAsync(payJe.Id)).Should().Be("BANK", "D-6: a money type off DEFAULT_CASH is BANK");

        var allMaps = await JeMapsAsync(o.OrgId, run);
        var runRecord = _f.Company.Records(SyncKind.JournalEntry).Single(r => r.Id == runRecordId);
        var runEntity = (RemoteJournalEntry)runRecord.Entity!;
        QboNet([runEntity]).Should().BeEquivalentTo(GlNet(gl), "paying the run must not change the payroll entry in QuickBooks. Maps: " + Describe(allMaps)
            + ". JE writes: " + string.Join(", ", _f.WritesOf(SyncKind.JournalEntry)));
        var payments = SentEntries(e => e.Lines.Count == 2 && e.Lines.Any(l => l.IsDebit && CodeOfQbo(l) == HrQa.CodeOf("DEFAULT_SALARY_PAYABLE") && l.Amount == net));
        payments.Should().ContainSingle("the payment reaches QuickBooks as its own JournalEntry. Maps: " + Describe(allMaps)
            + ". JE writes: " + string.Join(", ", _f.WritesOf(SyncKind.JournalEntry)));
        QboNet(payments).Should().BeEquivalentTo(GlNet(payJe));
    }

    // ── 415 ──────────────────────────────────────────────────────────────────

    [Fact]
    public async Task T415_expense_claim_approved_and_paid_reaches_GL_and_QuickBooks_as_journal_entries_not_bills()
    {
        var o = await QboOrgAsync("C415");
        var k = o.K;
        var boss = await o.UserAsync("c5b", "HRM_SELF_SERVICE", "HRM_EXPENSE_APPROVE");
        var staff = await o.UserAsync("c5s", "HRM_SELF_SERVICE");
        var bossE = (await o.EmployeeAsync("Bossqa", login: boss)).G("uuid");
        await o.EmployeeAsync("Claimantqa", login: staff, manager: bossE);
        await MapEveryAccountAsync(o);
        await MapCentersAsync(o);
        await k.Ok(k.SetSyncControl("Expense", enabled: true, hold: true), "enable Expense");
        await k.Ok(k.SetSyncControl("ExpensePayment", enabled: true, hold: true), "enable ExpensePayment");

        var travel = await k.Ok(k.Post("/api/hrm/expense-categories", new { code = "TRV", name = "Travel", accountRole = "DEFAULT_BONUS_EXPENSE" }), "category by role");
        var meals = await k.Ok(k.Post("/api/hrm/expense-categories", new { code = "MEAL", name = "Meals", accountCode = HrQa.CodeOf("DEFAULT_LEAVE_ENCASHMENT_EXPENSE") }), "category by code");
        var claim = await k.Ok(k.Post("/api/hrm/expense-claims", new
        {
            settlementMethod = "SeparatePayment", description = "Client visit",
            lines = new object[]
            {
                new { categoryUuid = travel.G("uuid"), expenseDate = "2026-10-10", amount = 700m, taxAmount = 0m, description = "Taxi" },
                new { categoryUuid = travel.G("uuid"), expenseDate = "2026-10-11", amount = 300.50m, taxAmount = 0m, description = "Train" },
                new { categoryUuid = meals.G("uuid"), expenseDate = "2026-10-11", amount = 1_000m, taxAmount = 0m, description = "Lunch" }
            }
        }, staff), "claim");
        var uuid = claim.G("uuid");
        var number = claim.S("claimNumber")!;
        claim.D("totalAmount").Should().Be(2_000.50m);
        await k.Ok(k.Post($"/api/hrm/expense-claims/{uuid}/submit", null, staff), "submit");
        (await k.Ok(k.Post($"/api/hrm/expense-claims/{uuid}/approve", null, boss), "approve")).S("postingState").Should().Be("Posted");
        await _f.RunJobsAsync(3);

        // GL: PURCH, Dr each category's account, Cr the claim payable.
        var claimPayable = HrQa.CodeOf("DEFAULT_EXPENSE_CLAIM_PAYABLE");
        var accrual = (await _f.JournalsAsync(o.OrgId, uuid)).Should().ContainSingle().Subject;
        accrual.Balanced.Should().BeTrue(accrual.ToString());
        accrual.Net(HrQa.CodeOf("DEFAULT_BONUS_EXPENSE")).Should().Be(1_000.50m, accrual.ToString());
        accrual.Net(HrQa.CodeOf("DEFAULT_LEAVE_ENCASHMENT_EXPENSE")).Should().Be(1_000m, accrual.ToString());
        accrual.Net(claimPayable).Should().Be(-2_000.50m, accrual.ToString());
        (await JournalTypeCodeAsync(accrual.Id)).Should().Be("PURCH", "task 389 / D-6");

        // QuickBooks: a JournalEntry (task 389), never a Bill or a Purchase; the same per account as the GL.
        var expense = SentEntries(e => e.DocNumber == number).Should().ContainSingle("Maps: " + Describe(await JeMapsAsync(o.OrgId, uuid))).Subject;
        ShouldBalance(expense);
        QboNet([expense]).Should().BeEquivalentTo(GlNet(accrual));
        expense.TxnDate.Date.Should().Be(DateTime.Parse(claim.S("claimDate")!).Date);
        _f.Company.Records(SyncKind.Bill).Should().NotContain(r => r.Name == number, "an HR claim is not a vendor bill");
        _f.Company.Writes.Where(w => w.Name == number).Should().OnlyContain(w => w.Kind == SyncKind.JournalEntry);
        expense.Lines.Where(l => !l.IsDebit).Should().OnlyContain(l => l.ClassId == "CL-" + HrmEnableKit.PayrollCostCenter);
        expense.Lines.Should().OnlyContain(l => l.ClassId != null, "every line has a class");
        JsonSerializer.Serialize(expense, expense.GetType()).Should().NotContain("Claimantqa").And.NotContain("Taxi", "line descriptions are the cost center's name only (G-11)");

        // Pay: Dr claim payable / Cr bank, its own JournalEntry; the accrual entry is untouched.
        var expenseRecordId = _f.Company.Records(SyncKind.JournalEntry).Single(r => ReferenceEquals(r.Entity, expense)).Id;
        (await k.Ok(k.Post($"/api/hrm/expense-claims/{uuid}/pay", new { paidOn = "2026-10-20", paidFromAccount = "Bank" }), "pay")).S("paymentPostingState").Should().Be("Posted");
        await _f.RunJobsAsync(3);
        var journals = await _f.JournalsAsync(o.OrgId, uuid);
        journals.Should().HaveCount(2);
        var payment = journals.Single(j => j.Id != accrual.Id);
        payment.Net(claimPayable).Should().Be(2_000.50m, payment.ToString());
        journals.Sum(j => j.Net(claimPayable)).Should().Be(0m, "accrued then cleared");
        (await JournalTypeCodeAsync(payment.Id)).Should().Be("BANK");

        var maps = await JeMapsAsync(o.OrgId, uuid);
        var writes = string.Join(", ", _f.WritesOf(SyncKind.JournalEntry).Where(w => w.EndsWith(number)));
        var accrualNow = (RemoteJournalEntry)_f.Company.Records(SyncKind.JournalEntry).Single(r => r.Id == expenseRecordId).Entity!;
        QboNet([accrualNow]).Should().BeEquivalentTo(GlNet(accrual), $"paying the claim must not rewrite its expense entry in QuickBooks. Maps: {Describe(maps)}. Writes: {writes}");
        var paid = SentEntries(e => e.Lines.Any(l => l.IsDebit && CodeOfQbo(l) == claimPayable)).ToList();
        paid.Should().ContainSingle($"the payment reaches QuickBooks as its own JournalEntry. Maps: {Describe(maps)}. Writes: {writes}");
        QboNet(paid).Should().BeEquivalentTo(GlNet(payment));
    }

    // ── 417 ──────────────────────────────────────────────────────────────────

    /// <summary>
    /// 1,200 lines: 1,100 centers with a salary line, 97 of them also an employer contribution line (a center of two lines), and three liabilities
    /// on the payroll cost center with odd cents, so the proportional sharing has to round.
    /// </summary>
    private static (FinancialTransaction Tx, List<FinancialTransactionLine> Lines) Payroll1200(Guid id, string number, IReadOnlyList<string> centers)
    {
        var lines = new List<FinancialTransactionLine>();
        var n = 0;
        for (var i = 0; i < centers.Count; i++)
            lines.Add(new() { LineNumber = ++n, AccountRole = "DEFAULT_SALARY_EXPENSE", Debit = 1_000.37m + i % 13 * 0.11m + i, CostCenter = centers[i], Label = "Salaries" });
        for (var i = 0; i < 97; i++)
            lines.Add(new() { LineNumber = ++n, AccountRole = "DEFAULT_EMPLOYER_CONTRIB_EXPENSE", Debit = 70.01m + i % 5, CostCenter = centers[i * 11], Label = "Employer" });
        var total = lines.Sum(l => l.Debit);
        lines.Add(new() { LineNumber = ++n, AccountRole = "DEFAULT_EMPLOYEE_TAX_PAYABLE", Credit = 12_345.67m, CostCenter = HrmEnableKit.PayrollCostCenter, Label = "Tax" });
        lines.Add(new() { LineNumber = ++n, AccountRole = "DEFAULT_EOBI_PAYABLE", Credit = 7_777.77m, CostCenter = HrmEnableKit.PayrollCostCenter, Label = "EOBI" });
        lines.Add(new() { LineNumber = ++n, AccountRole = "DEFAULT_SALARY_PAYABLE", Credit = total - 12_345.67m - 7_777.77m, CostCenter = HrmEnableKit.PayrollCostCenter, Label = "Net" });
        n.Should().Be(1200);
        var tx = new FinancialTransaction
        {
            DocumentType = FinDocType.PayrollRun, SourceDocumentId = id, SourceDocumentNumber = number, SourceModule = PostingSourceModules.Hrm,
            TransactionDate = new DateTime(2026, 10, 31), CurrencyCode = "PKR", Description = "Payroll", Lines = lines,
            Metadata = new FinancialDocumentMetadata { Properties = new Dictionary<string, string> { [HrmPostingProperties.Period] = "2026-10", [HrmPostingProperties.Headcount] = "1100" } }
        };
        return (tx, lines);
    }

    /// <summary>What every split must preserve: no line lost or doubled, each batch balanced and under the cap, every account's total exact.</summary>
    private static void ShouldBeTheSplitOf(List<RemoteJournalEntry> batches, List<FinancialTransactionLine> lines, string number, Dictionary<string, string> roleCodes)
    {
        batches.Select(b => b.DocNumber).Should().BeEquivalentTo([number + "-B1", number + "-B2"], "897 debit lines a batch (900 − 3 liabilities): 1,197 make two");
        foreach (var b in batches)
        {
            ShouldBalance(b);
            b.Lines.Count.Should().BeLessThanOrEqualTo(900, b.DocNumber);
        }

        // Debits: exactly the input's, each once.
        var sentDebits = batches.SelectMany(b => b.Lines).Where(l => l.IsDebit).Select(l => $"{CodeOfQbo(l)}|{l.ClassId}|{l.Amount:0.00}").OrderBy(x => x, StringComparer.Ordinal).ToList();
        var inputDebits = lines.Where(l => l.Debit > 0).Select(l => $"{roleCodes[l.AccountRole!]}|CL-{l.CostCenter}|{l.Debit:0.00}").OrderBy(x => x, StringComparer.Ordinal).ToList();
        sentDebits.Should().Equal(inputDebits, "no debit line lost, doubled or changed");

        // A center's lines stay in one batch.
        var centersPerBatch = batches.Select(b => b.Lines.Where(l => l.IsDebit).Select(l => l.ClassId).ToHashSet()).ToList();
        centersPerBatch[0].Intersect(centersPerBatch[1]).Should().BeEmpty("D-POST-4: lines of one cost center stay together");

        // Credits: each liability's total exact across the batches, all on the payroll center, never negative or zero.
        var credits = batches.SelectMany(b => b.Lines).Where(l => !l.IsDebit).ToList();
        credits.Should().OnlyContain(l => l.ClassId == "CL-" + HrmEnableKit.PayrollCostCenter && l.Amount > 0);
        foreach (var liability in lines.Where(l => l.Credit > 0))
            credits.Where(l => CodeOfQbo(l) == roleCodes[liability.AccountRole!]).Sum(l => l.Amount).Should().Be(liability.Credit, liability.AccountRole);
        batches.SelectMany(b => b.Lines).Where(l => l.IsDebit).Sum(l => l.Amount).Should().Be(lines.Sum(l => l.Debit), "the entries' total equals the payroll");
    }

    [Fact]
    public async Task T417_1200_line_payroll_splits_into_balanced_batches_with_exact_totals_and_stable_keys_on_retry()
    {
        var o = await QboOrgAsync("C417");
        var k = o.K;
        var centers = Enumerable.Range(1, 1100).Select(i => $"U{i:D4}").ToList();
        foreach (var c in centers)
            await k.Ok(k.Post("/api/hrm/cost-centers", new { code = c, name = "Unit " + c }), "center");
        await MapEveryAccountAsync(o);
        await MapCentersAsync(o);
        await k.Ok(k.SetSyncControl("PayrollRun", enabled: true, hold: true), "enable");
        var roleCodes = await k.DefaultCodesAsync();

        // 1. A clean send.
        var id = Guid.NewGuid();
        const string number = "PAY-C417A";
        var (tx, lines) = Payroll1200(id, number, centers);
        var result = await _f.PostDirectAsync(o.OrgId, tx);
        await _f.RunJobsAsync(6);

        var batches = SentEntries(e => e.DocNumber.StartsWith(number)).OrderBy(e => e.DocNumber).ToList();
        ShouldBeTheSplitOf(batches, lines, number, roleCodes);

        var maps = await JeMapsAsync(o.OrgId, id);
        maps.Select(m => (string)m["ExternalId"]!).Should().BeEquivalentTo([$"{id}:batch1", $"{id}:batch2"], Describe(maps));
        maps.Should().OnlyContain(m => (string)m["State"]! == "Synced", Describe(maps));
        var stored = maps.Select(m => (string)m["PayloadJson"]!).ToList();
        foreach (var (p, i) in stored.Select((p, i) => (p, i)))
            JsonDocument.Parse(p).RootElement.S("idempotencyKey").Should().Be($"hrm:PayrollRun:{id}:batch{i + 1}");

        // 2. Retry: the same transaction again stores the same payloads and sends nothing.
        var writes = _f.Company.Writes.Count;
        var again = await _f.PostDirectAsync(o.OrgId, tx);
        await _f.RunJobsAsync(3);
        _f.Company.Writes.Count.Should().Be(writes, "a retry of an unchanged split sends nothing");
        (await JeMapsAsync(o.OrgId, id)).Select(m => (string)m["PayloadJson"]!).Should().Equal(stored, "the split is deterministic: same batches, same keys");

        // 3. Faults per batch: batch 1 refused once before it is created, batch 2 created but the answer lost. Retried: each exactly once.
        var id2 = Guid.NewGuid();
        const string number2 = "PAY-C417B";
        var (tx2, lines2) = Payroll1200(id2, number2, centers);
        _f.Company.FailNextCreateOfDocNumber = number2 + "-B1";
        _f.Company.TimeOutAfterCreateOfDocNumber = number2 + "-B2";
        await _f.PostDirectAsync(o.OrgId, tx2);
        await _f.RunJobsAsync(3);
        for (var round = 0; round < 3; round++)
        {
            await PushOutboxDueAsync(o.OrgId);
            await _f.RunJobsAsync(3);
        }
        _f.Company.FailNextCreateOfDocNumber = null;
        _f.Company.TimeOutAfterCreateOfDocNumber = null;
        var maps2 = await JeMapsAsync(o.OrgId, id2);
        var records2 = _f.Company.Records(SyncKind.JournalEntry).Where(r => r.Name.StartsWith(number2)).ToList();
        records2.Select(r => r.Name).Should().BeEquivalentTo([number2 + "-B1", number2 + "-B2"], "each batch once, the timed-out one matched not repeated. Maps: " + Describe(maps2));
        ShouldBeTheSplitOf(records2.Select(r => (RemoteJournalEntry)r.Entity!).OrderBy(e => e.DocNumber).ToList(), lines2, number2, roleCodes);
        maps2.Should().OnlyContain(m => (string)m["State"]! == "Synced", Describe(maps2));
        var row2 = (await k.PostingRowsAsync(id2)).Should().ContainSingle().Subject;
        row2.TargetStatus("quickbooks").Should().Be("Posted", row2.GetRawText());

        // 4. The GL keeps one entry of the whole payroll (the QuickBooks cap is not the GL's). Asserted last so the QuickBooks results above stand on their own.
        result.Target(PostingTargetCodes.InternalGl)?.Status.Should().Be(TargetPostingStatus.Posted, result.Describe());
        var gl = (await _f.JournalsAsync(o.OrgId, id)).Should().ContainSingle().Subject;
        gl.Balanced.Should().BeTrue();
        gl.Lines.Should().HaveCount(1200);
        GlNet(gl).Should().BeEquivalentTo(QboNet(batches), "QA49C-2: the GL's one journal equals -B1 + -B2 account by account");
        again.Status.Should().Be(PostingStatus.Success, again.Describe());
    }
}
