using Microsoft.AspNetCore.Hosting;
using Moq;
using SMS.Modules.Demand.Models;
using SMS.Modules.Demand.Services;
using SMS.Modules.Lookups.Models;
using SMS.Modules.Lookups.Services;
using SMS.Shared.Common;
using Xunit;

namespace SMS.Modules.Demand.Tests.A50;

/// <summary>A50 TPL (D-25) — a PO of an organization with no document template is the pre-A50 PDF, byte for byte.</summary>
public class A50PoUnchangedOutputTests
{
    static A50PoUnchangedOutputTests() => QuestPDF.Settings.License = QuestPDF.Infrastructure.LicenseType.Community;

    internal static readonly Guid PoId = Guid.Parse("7a1c2d3e-1111-4b2c-9d8e-0f1a2b3c4d5e");

    internal static PoDetailModel Po() => new()
    {
        UUID = PoId, PoNumber = "PO-2026-00017", Title = "Copper cable restock", SupplierId = Guid.Parse("7a1c2d3e-2222-4b2c-9d8e-0f1a2b3c4d5e"),
        SupplierName = "Lahore Cables Ltd", SupplierContactMobile = "+92 300 7654321", Status = "APPROVED", TotalAmount = 5150m,
        CurrencyCode = "PKR", DeliveryDate = new DateTime(2026, 10, 5), DeliveryWarehouseName = "Central Warehouse", Notes = "Deliver before noon",
        CreatedDate = new DateTime(2026, 9, 20, 9, 0, 0),
        Lines =
        [
            new PoLineModel { LineNo = 1, ItemDescription = "4mm copper cable", Specification = "100m drum", UnitOfMeasure = "DRUM", Quantity = 10m, UnitPrice = 500m, LineTotal = 5000m, BudgetCode = "BC-01" },
            new PoLineModel { LineNo = 2, ItemDescription = "Cable ties", UnitOfMeasure = "PACK", Quantity = 3m, UnitPrice = 50m, LineTotal = 150m }
        ]
    };

    internal static PoDocumentTemplateModel Letterhead() => new()
    {
        CompanyName = "Sunrise Electricals", CompanyAddress = "Plot 12, Korangi Industrial Area, Karachi", CompanyPhone = "+92 21 111 000",
        CompanyEmail = "accounts@sunrise.example", CompanyTaxId = "NTN-1234567", FooterText = "Thank you",
        BodyHtml = "<p>Dear {{SupplierName}},</p><p>Please supply the following against <b>{{PoNumber}}</b> by {{DeliveryDate}}.</p>{{LineItemsTable}}<p>Notes: {{Notes}}</p>{{SignatureBlock}}",
        ShowSignatureBlock = true, PreparedByLabel = "Prepared By", ApprovedByLabel = "Approved By", AuthorizedSignatoryLabel = "Authorized Signatory"
    };

    internal static (PoDocumentService Service, Mock<IPurchaseOrderService> Pos) Service(PoDocumentTemplateModel? template)
    {
        var pos = new Mock<IPurchaseOrderService>();
        pos.Setup(p => p.GetByIdAsync(It.IsAny<Guid>())).ReturnsAsync(Po());
        var templates = new Mock<IPoDocumentTemplateService>();
        templates.Setup(t => t.GetActiveAsync()).ReturnsAsync(template);
        var contacts = new Mock<ISupplierContactLookupService>();
        contacts.Setup(c => c.GetContactInfoAsync(It.IsAny<Guid>()))
                .ReturnsAsync(new SupplierContactInfo("+92 42 3333333", "sales@lahorecables.example", "9 Ferozepur Road, Lahore"));
        var env = new Mock<IWebHostEnvironment>();
        env.SetupGet(e => e.WebRootPath).Returns((string?)null);
        return (new PoDocumentService(pos.Object, templates.Object, contacts.Object, env.Object, new FixedClock()), pos);
    }

    [Fact]
    public async Task A_po_with_no_document_template_is_the_pre_A50_pdf_byte_for_byte()
    {
        PdfGolden.ShouldMatch(await Service(Letterhead()).Service.GeneratePdfAsync(PoId), "po-letterhead");
    }
}
