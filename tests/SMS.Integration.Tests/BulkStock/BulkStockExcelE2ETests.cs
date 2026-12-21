using System.Net;
using System.Net.Http.Headers;
using ClosedXML.Excel;
using FluentAssertions;
using SMS.Integration.Tests.GeneralLedger;
using SMS.Integration.Tests.Onboarding;
using SMS.Integration.Tests.SapAlignment;
using Xunit;

namespace SMS.Integration.Tests.BulkStock;

/// <summary>
/// Bulk stock entry, step 2, through the real host on LocalDB: the Excel template download and the upload into a draft.
/// <para>Run alone: <c>dotnet test tests\SMS.Integration.Tests --filter FullyQualifiedName~BulkStock.BulkStockExcelE2ETests</c>.</para>
/// </summary>
public sealed class BulkStockExcelE2ETests : IClassFixture<SapWebApplicationFactory>
{
    private const string Url = "/api/bulk-stock-entries";
    private readonly SapKit _root;
    private readonly SapWebApplicationFactory _f;

    public BulkStockExcelE2ETests(SapWebApplicationFactory factory)
    {
        _f = factory;
        _f.ShouldBeOnLocalDb();
        _root = new SapKit(factory, "BSX");
    }

    private static object Draft(Guid warehouse, params object[] lines) => new { WarehouseUuid = warehouse, Notes = "e2e", Lines = lines };

    [Fact]
    public async Task The_template_downloads_filled_in_and_the_upload_fills_the_draft_with_row_errors()
    {
        var o = await _root.NewOrgAsync("BSX");
        var k = o.K;
        var wh = await k.CreateWarehouseAsync();
        var p = await k.CreateProductAsync("Bulk sheet", 2m, null);
        var draft = await k.Ok(k.Post(Url, Draft(wh.Uuid)), "empty draft");
        var uuid = draft.G("uuid");

        using var download = await k.Admin.GetAsync($"{Url}/template?search={Uri.EscapeDataString(p.Name)}");
        download.StatusCode.Should().Be(HttpStatusCode.OK);
        download.Content.Headers.ContentType!.MediaType.Should().Contain("spreadsheetml");
        var bytes = await download.Content.ReadAsByteArrayAsync();

        using var book = new XLWorkbook(new MemoryStream(bytes));
        var ws = book.Worksheet("Stock entry");
        ws.Cell(2, 2).GetString().Should().Contain(p.Name);
        ws.Cell(2, 10).Value = 12; ws.Cell(2, 13).Value = 2.25; ws.Cell(2, 14).Value = 5;
        ws.Cell(3, 1).Value = "NO-SUCH-SKU"; ws.Cell(3, 10).Value = 1; ws.Cell(3, 13).Value = 1;
        using var filled = new MemoryStream();
        book.SaveAs(filled);

        using var form = new MultipartFormDataContent();
        var part = new ByteArrayContent(filled.ToArray());
        part.Headers.ContentType = new MediaTypeHeaderValue("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet");
        form.Add(part, "file", "stock.xlsx");
        using var up = await k.Admin.PostAsync($"{Url}/{uuid}/import", form);
        up.StatusCode.Should().Be(HttpStatusCode.OK, await up.Content.ReadAsStringAsync());
        using var json = System.Text.Json.JsonDocument.Parse(await up.Content.ReadAsStringAsync());
        var result = json.RootElement.GetProperty("result");
        result.I("imported").Should().Be(1);
        result.I("skipped").Should().Be(1);
        result.A("errors").Should().ContainSingle(e => e.S("code") == "UNKNOWN_PRODUCT" && e.I("row") == 3);
        result.P("entry").A("lines").Should().ContainSingle().Which.D("quantity").Should().Be(12m);

        (await k.Ok(k.Post($"{Url}/{uuid}/post"), "post the uploaded draft")).I("stockLines").Should().Be(1);
        (await k.Ok(k.Get($"/api/products/{p.ProductId}/stock-summary"), "stock")).D("totalOnHand").Should().Be(12m);

        using var notExcel = new MultipartFormDataContent { { new ByteArrayContent([1, 2, 3]), "file", "stock.csv" } };
        (await k.Admin.PostAsync($"{Url}/{uuid}/import", notExcel)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }
}
