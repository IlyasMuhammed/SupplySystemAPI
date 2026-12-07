using System.Diagnostics;
using System.Net;
using System.Text;
using FluentAssertions;
using SMS.Integration.Tests.DataImport;
using SMS.Integration.Tests.GeneralLedger;
using SMS.Integration.Tests.SapAlignment;
using SMS.Integration.Tests.ServiceOrders;
using Xunit;
using Xunit.Abstractions;
using static SMS.Integration.Tests.DataImport.Imp;

namespace SMS.Integration.Tests.Onboarding;

/// <summary>
/// A50 (QA-50) — the P2 import pieces A50 adds or re-checks on top of A40 (D-24): the GL opening balance target (TS-50-016/017,
/// BR-50-011/012), the 10 MB file limit (row 355, not the FSD's 50 MB), the upload type checks (row 356 per D-32/R-4), and the
/// 5,000-product import time (row 351, the A40 path). TS-50-014/015 stay with A40's DataImportE2ETests.
/// <para>Run alone: <c>dotnet test tests\SMS.Integration.Tests --filter FullyQualifiedName~Onboarding.OnboardingImportE2ETests</c>.</para>
/// </summary>
public sealed class OnboardingImportE2ETests : IClassFixture<SapWebApplicationFactory>
{
    private const string GlOpening = "GL_OPENING_BALANCE";
    private static readonly string[] ObHeaders = ["Account Code", "Debit", "Credit", "Notes"];

    private readonly SapKit _root;
    private readonly SapWebApplicationFactory _f;
    private readonly ITestOutputHelper _out;

    public OnboardingImportE2ETests(SapWebApplicationFactory factory, ITestOutputHelper output)
    {
        _f = factory;
        _f.ShouldBeLocalDb();
        _root = new SapKit(factory, "A50I");
        _out = output;
    }

    private static IReadOnlyList<object?>[] Lines(params (string Code, decimal? Dr, decimal? Cr)[] rows) =>
        rows.Select(r => (IReadOnlyList<object?>)new object?[] { r.Code, r.Dr, r.Cr, "QA-50" }).ToArray();

    private Task<int> OpeningJournalsAsync(Guid org) =>
        _f.CountAsync("SELECT COUNT(*) FROM finance.JournalEntries WHERE OrganizationId = @o AND EntryType = 'OPENING_BALANCE'", ("@o", org));

    // ── TS-50-016 / BR-50-011 / BR-50-012 ────────────────────────────────────────

    [Fact]
    public async Task Unbalanced_opening_balances_are_rejected_and_nothing_is_written()
    {
        var o = await _root.NewOrgAsync("OBU");
        var k = o.K;
        await k.ReadyForBalancesAsync();

        var s = (await k.UploadOk(GlOpening, Xlsx(ObHeaders, Lines(("1111", 1000m, null), ("2111", null, 900m))), "ob.xlsx")).G("uuid");
        var v = await k.ValidateOk(s);
        var text = J.Short(v);
        text.Should().MatchRegex("(?i)debit.*credit|balance", "the refusal says the totals do not balance (TS-50-016)");
        var exec = await k.Execute(s);
        if (exec.Status == HttpStatusCode.OK)
            (await k.SessionAsync(s)).I("importedRows").Should().Be(0, "an unbalanced file imports no row");
        (await k.Ok(k.Get("/api/finance/opening-balances/summary"), "summary")).I("entryCount").Should().Be(0, "BR-50-012: nothing before all rows pass");

        // Row rules: unknown account, a group account, both sides on one row.
        var bad = (await k.UploadOk(GlOpening, Xlsx(ObHeaders, Lines(("9999999", 10m, null), ("1", 10m, null), ("1111", 5m, 5m), ("2111", null, 10m))), "bad.xlsx")).G("uuid");
        var bv = await k.ValidateOk(bad);
        bv.P("session").I("invalidRows").Should().BeGreaterThanOrEqualTo(3, J.Short(bv));
        (await k.Ok(k.Get("/api/finance/opening-balances/summary"), "summary")).I("entryCount").Should().Be(0);
    }

    // ── TS-50-017 (D-24: posting stays separate) ─────────────────────────────────

    [Fact]
    public async Task Balanced_opening_balances_land_in_the_draft_and_posting_stays_separate()
    {
        var o = await _root.NewOrgAsync("OBB");
        var k = o.K;
        await k.ReadyForBalancesAsync();

        var (v, session) = await k.ImportXlsxAsync(GlOpening, ObHeaders, Lines(("1111", 1500m, null), ("1121", 500m, null), ("2111", null, 1200m), ("3100", null, 800m)));
        session.I("importedRows").Should().Be(4, Imp.Counts(session) + " " + J.Short(v));

        var summary = await k.Ok(k.Get("/api/finance/opening-balances/summary"), "summary");
        (summary.I("entryCount"), summary.D("totalDebits"), summary.B("isBalanced")).Should().Be((4, 2000m, true));
        (await OpeningJournalsAsync(o.OrgId)).Should().Be(0, "the import never posts (D-24)");

        await k.Ok(k.PostOpening(), "post opening balances — the separate deliberate step");
        (await OpeningJournalsAsync(o.OrgId)).Should().Be(1, "one OPENING_BALANCE journal once posted");
    }

    // ── Row 355 (D-24: 10 MB) ────────────────────────────────────────────────────

    [Fact]
    public async Task File_limit_is_10_mb()
    {
        var o = await _root.NewOrgAsync("LIM");
        var big = Csv(["Code", "Name", "Address"], [["B1", "Big", new string('x', 10 * 1024 * 1024 + 200_000)]]);
        big.Length.Should().BeGreaterThan(10 * 1024 * 1024);
        var api = await o.K.Upload("WAREHOUSE", big, "big.csv");
        api.Status.Should().BeOneOf([HttpStatusCode.BadRequest, HttpStatusCode.RequestEntityTooLarge], api.ToString());
        if (api.Status == HttpStatusCode.BadRequest) api.Message.Should().Contain("10 MB");
        (await _f.CountAsync("SELECT COUNT(*) FROM inventory.Warehouses WHERE OrganizationId = @o", ("@o", o.OrgId))).Should().Be(0);
    }

    // ── Row 356 (D-32 / R-4: type checks, no AV engine) ──────────────────────────

    [Fact]
    public async Task Upload_type_checks_refuse_executables_and_disguised_files()
    {
        var o = await _root.NewOrgAsync("TYP");
        var k = o.K;
        var exe = new byte[] { 0x4D, 0x5A, 0x90, 0x00, 0x03, 0x00, 0x00, 0x00 }.Concat(new byte[2000]).ToArray(); // "MZ" header

        (await k.Upload("WAREHOUSE", exe, "tool.exe")).ShouldFail(HttpStatusCode.BadRequest, "an executable", "Only .xlsx and .csv");
        (await k.Upload("WAREHOUSE", exe, "tool.xls")).ShouldFail(HttpStatusCode.BadRequest, "old Excel", "Only .xlsx and .csv");
        (await k.Upload("WAREHOUSE", exe, "renamed.xlsx")).ShouldFail(HttpStatusCode.BadRequest, "an exe renamed .xlsx", "could not be read");
        (await k.Upload("WAREHOUSE", Encoding.UTF8.GetBytes("<html><script>alert(1)</script>"), "page.html"))
            .ShouldFail(HttpStatusCode.BadRequest, "html", "Only .xlsx and .csv");

        // The template logo upload (DOC_TEMPLATE_LOGO) takes pictures only.
        await k.ApplyOkAsync(skip: [.. Ob.Categories.Where(c => c != "DOC_TEMPLATES")]);
        var template = Ob.Rows(await k.Ok(k.Get(Ob.DocTemplates), "templates")).First();
        var docId = template.G("uuid");
        (await k.UploadAttachment("DOC_TEMPLATE_LOGO", docId, exe, "logo.exe", "application/octet-stream")).Status.Should().Be(HttpStatusCode.BadRequest);
        (await k.UploadAttachment("DOC_TEMPLATE_LOGO", docId, Encoding.UTF8.GetBytes("not a picture"), "logo.txt", "text/plain")).Status
            .Should().Be(HttpStatusCode.BadRequest, "a logo must be a picture");
        var ok = await k.UploadAttachment("DOC_TEMPLATE_LOGO", docId, Ob.Png(), "logo.png", "image/png");
        ok.Status.Should().Be(HttpStatusCode.OK, ok.ToString());
    }

    // ── Row 351 ──────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Five_thousand_products_import_under_60s()
    {
        var o = await _root.NewOrgAsync("P5K");
        var k = o.K;
        var t = Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();
        var rows = Enumerable.Range(1, 5000)
            .Select(i => (IReadOnlyList<object?>)new object?[] { $"P{t}-{i:D5}", $"Perf product {t} {i}", "PCS", (decimal)(10 + i % 90), (decimal)(5 + i % 40) })
            .ToList();
        var file = Xlsx(["SKU", "Name", "Unit", "Sale Price", "Cost Price"], rows);

        var sw = Stopwatch.StartNew();
        var s = (await k.UploadOk("PRODUCT", file, "products.xlsx")).G("uuid");
        var v = await k.ValidateOk(s);
        v.P("session").I("validRows").Should().Be(5000, J.Short(v));
        var e = await k.ExecuteOk(s);
        var done = e.B("isBackground") ? await k.WaitFinishedAsync(s, 120) : e.P("session");
        sw.Stop();

        _out.WriteLine($"PERF row 351: 5,000-product import (upload+validate+execute) = {sw.Elapsed.TotalSeconds:0.0} s (background={e.B("isBackground")})");
        done.I("importedRows").Should().Be(5000, Imp.Counts(done));
        (await _f.CountAsync("SELECT COUNT(*) FROM inventory.Products WHERE OrganizationId = @o", ("@o", o.OrgId))).Should().BeGreaterThanOrEqualTo(5000);
        sw.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(60), "row 351");
    }
}
