using ClosedXML.Excel;
using FluentAssertions;
using SMS.Modules.Inventory.BulkStock;
using SMS.Shared.Exceptions;
using Xunit;

namespace SMS.Modules.Inventory.Tests;

/// <summary>Bulk stock entry, step 2: the Excel template pre-filled with the catalog and the upload into a draft.</summary>
public class BulkStockExcelTests
{
    private const int User = 9;
    private static readonly DateTime Next = DateTime.UtcNow.Date.AddYears(1);

    private static MemoryStream Workbook(byte[] template, Action<IXLWorksheet> fill)
    {
        using var wb = new XLWorkbook(new MemoryStream(template));
        fill(wb.Worksheet(BulkStockEntryService.SheetName));
        var ms = new MemoryStream();
        wb.SaveAs(ms);
        ms.Position = 0;
        return ms;
    }

    [Fact]
    public async Task The_template_lists_the_filtered_catalog_and_the_upload_fills_the_draft_and_lists_row_errors()
    {
        var s = await BulkStockEntryTests.NewShop();
        var (bytes, name) = await s.Service.ExportTemplateAsync(new BulkGridFilter { Search = "a" });
        name.Should().EndWith(".xlsx");
        using (var wb = new XLWorkbook(new MemoryStream(bytes)))
        {
            var ws = wb.Worksheet(BulkStockEntryService.SheetName);
            ws.Cell(1, 1).GetString().Should().Be("SKU");
            ws.Cell(1, 10).GetString().Should().Be("Quantity");
            Enumerable.Range(2, 2).Select(r => ws.Cell(r, 1).GetString()).Should().BeEquivalentTo(["MED-1-A", "GZ-1-A"]);
        }
        (await s.Service.ExportTemplateAsync(new BulkGridFilter { Search = "Panadol" })).Content
            .Should().Match<byte[]>(b => new XLWorkbook(new MemoryStream(b)).Worksheet(1).LastRowUsed()!.RowNumber() == 2);

        var draft = await s.Service.SaveAsync(null, BulkStockEntryTests.Draft(s), User);
        using var file = Workbook(bytes, ws =>
        {
            for (var r = 2; r <= 3; r++)
            {
                var sku = ws.Cell(r, 1).GetString();
                if (sku == "MED-1-A")
                {
                    ws.Cell(r, 10).Value = 24; ws.Cell(r, 11).Value = "B7"; ws.Cell(r, 12).Value = Next; ws.Cell(r, 13).Value = 4.5; ws.Cell(r, 14).Value = 8;
                }
                else { ws.Cell(r, 10).Value = "many"; ws.Cell(r, 13).Value = 2; }   // a number that cannot be read
            }
            ws.Cell(4, 1).Value = "NOPE-1"; ws.Cell(4, 10).Value = 5; ws.Cell(4, 13).Value = 1;   // unknown product
            ws.Cell(5, 1).Value = "MED-1-A"; ws.Cell(5, 10).Value = 3; ws.Cell(5, 13).Value = 4;  // a second batch row with no batch or expiry
        });

        var result = await s.Service.ImportAsync(draft.Uuid, file, User);
        result.SheetRows.Should().Be(4);
        result.Skipped.Should().Be(2);
        result.Imported.Should().Be(2);
        result.Errors.Should().Contain(e => e.Row == 2 && e.Sku == "GZ-1-A" && e.Code == "BAD_NUMBER" && e.Field == "quantity");
        result.Errors.Should().Contain(e => e.Row == 4 && e.Code == "UNKNOWN_PRODUCT");
        result.Errors.Should().Contain(e => e.Row == 5 && e.Field == "batchNumber" && e.Code == "REQUIRED");
        result.Errors.Should().Contain(e => e.Row == 5 && e.Field == "expiryDate" && e.Code == "REQUIRED");

        // The valid row and the second row are in the draft (fixable on the screen); posting is blocked until fixed.
        result.Entry.Lines.Should().HaveCount(2);
        result.Entry.Lines.First(l => l.BatchNumber == "B7").Should().Match<BulkLineModel>(l =>
            l.Quantity == 24 && l.UnitCost == 4.5m && l.SellingPrice == 8m && l.ExpiryDate == Next);
        result.Entry.Issues.Should().NotBeEmpty();
    }

    [Fact]
    public async Task A_second_upload_replaces_only_the_products_it_names_and_a_bad_file_is_refused()
    {
        var s = await BulkStockEntryTests.NewShop();
        var draft = await s.Service.SaveAsync(null, BulkStockEntryTests.Draft(s,
            new BulkLineModel { VariantUuid = s.GauzeUuid, Quantity = 5, UnitCost = 2m },
            new BulkLineModel { VariantUuid = s.MedUuid, Quantity = 1, BatchNumber = "OLD", ExpiryDate = Next, UnitCost = 1m }), User);
        var (bytes, _) = await s.Service.ExportTemplateAsync(new BulkGridFilter { Search = "Panadol" });

        using var file = Workbook(bytes, ws => { ws.Cell(2, 10).Value = 30; ws.Cell(2, 11).Value = "NEW"; ws.Cell(2, 12).Value = Next.ToString("yyyy-MM-dd"); ws.Cell(2, 13).Value = 6; });
        var result = await s.Service.ImportAsync(draft.Uuid, file, User);
        result.Errors.Should().BeEmpty();
        result.Entry.Lines.Select(l => (l.Sku, l.BatchNumber)).Should().BeEquivalentTo([("GZ-1-A", (string?)null), ("MED-1-A", "NEW")]);
        result.Entry.Issues.Should().BeEmpty();

        await FluentActions.Awaiting(() => s.Service.ImportAsync(draft.Uuid, new MemoryStream([1, 2, 3]), User)).Should().ThrowAsync<BadRequestException>();
        using var noSku = new MemoryStream();
        using (var wb = new XLWorkbook()) { wb.Worksheets.Add("x").Cell(1, 1).Value = "Name"; wb.SaveAs(noSku); }
        noSku.Position = 0;
        await FluentActions.Awaiting(() => s.Service.ImportAsync(draft.Uuid, noSku, User)).Should().ThrowAsync<BadRequestException>();
    }

    [Fact]
    public async Task Rows_left_as_the_template_gave_them_are_skipped_and_a_changed_price_is_taken()
    {
        var s = await BulkStockEntryTests.NewShop();
        foreach (var v in s.Db.ProductVariants.Where(v => v.OrganizationId == s.Org)) { v.SellingPrice = 12.5m; v.ReorderPoint = 3m; }
        await s.Db.SaveChangesAsync();
        var draft = await s.Service.SaveAsync(null, BulkStockEntryTests.Draft(s), User);
        var (bytes, _) = await s.Service.ExportTemplateAsync(new BulkGridFilter());

        using var same = Workbook(bytes, _ => { });
        (await s.Service.ImportAsync(draft.Uuid, same, User)).Should().Match<BulkImportResult>(r => r.SheetRows == 0 && r.Imported == 0 && r.Entry.Lines.Count == 0);

        using var changed = Workbook(bytes, ws => ws.Cell(2, 14).Value = 14);
        var result = await s.Service.ImportAsync(draft.Uuid, changed, User);
        result.Entry.Lines.Should().ContainSingle().Which.SellingPrice.Should().Be(14m);
    }

    [Fact]
    public async Task The_template_follows_the_brand_filter()
    {
        var s = await BulkStockEntryTests.NewShop();
        var (bytes, _) = await s.Service.ExportTemplateAsync(new BulkGridFilter { Brand = "Getz" });
        using var wb = new XLWorkbook(new MemoryStream(bytes));
        wb.Worksheet(1).LastRowUsed()!.RowNumber().Should().Be(2, "only the Getz medicine is listed");
    }
}
