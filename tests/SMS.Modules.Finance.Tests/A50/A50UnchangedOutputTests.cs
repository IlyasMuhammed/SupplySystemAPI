using Microsoft.AspNetCore.Hosting;
using Moq;
using SMS.Modules.Finance.ArAp.Reporting;
using SMS.Modules.Finance.Models;
using SMS.Modules.Finance.Services;
using SMS.Modules.Lookups.Models;
using SMS.Modules.Lookups.Services;
using SMS.Shared.Common;
using Xunit;

namespace SMS.Modules.Finance.Tests.A50;

/// <summary>
/// A50 TPL (D-25) — an organization with no document template gets exactly the PDF it got before A50: the sales invoice and
/// the statement are compared byte for byte with goldens rendered by the pre-A50 code (<see cref="PdfGolden"/>).
/// </summary>
public class A50UnchangedOutputTests
{
    internal static readonly Guid InvoiceId = Guid.Parse("6b3f1f7e-6d0a-4a39-9d0e-1f3e2a7c5b11");

    internal static SalesInvoiceDetailModel Invoice() => new()
    {
        Uuid = InvoiceId, InvoiceNumber = "SINV-20260920-0001", SaleOrderUuid = Guid.Parse("0f6c9a52-1111-4a39-9d0e-1f3e2a7c5b11"),
        SaleOrderNumber = "SO-2026-00042", DeliveryNumber = "DLV-2026-00007", PartnerId = Guid.Parse("0f6c9a52-2222-4a39-9d0e-1f3e2a7c5b11"),
        PartnerName = "Acme Traders Ltd", InvoiceDate = new DateTime(2026, 9, 20), DueDate = new DateTime(2026, 10, 20),
        Subtotal = 4000m, DiscountAmount = 400m, TaxAmount = 180m, GrandTotal = 3780m, AmountPaid = 1000m, BalanceDue = 2780m,
        Status = "PARTIALLY_PAID", CurrencyCode = "PKR", Notes = "Deliver to gate 2",
        Lines =
        [
            new SalesInvoiceLineModel { LineNo = 1, Description = "4mm copper cable, 100m drum", Quantity = 100m, UnitPrice = 40m, DiscountPercent = 10m, TaxPercent = 5m, LineTotal = 3780m },
            new SalesInvoiceLineModel { LineNo = 2, Description = "Cable ties", Quantity = 3m, UnitPrice = 50m, DiscountPercent = 0m, TaxPercent = 0m, LineTotal = 150m }
        ],
        Payments =
        [
            new SalesInvoicePaymentModel { PaymentNumber = "CPAY-20260925-0001", PaymentDate = new DateTime(2026, 9, 25), PaymentMethod = "BANK_TRANSFER", PaymentStatus = "RECEIVED", AllocatedAmount = 1000m }
        ]
    };

    internal static PoDocumentTemplateModel Letterhead() => new()
    {
        CompanyName = "Sunrise Electricals", CompanyAddress = "Plot 12, Korangi Industrial Area, Karachi",
        CompanyPhone = "+92 21 111 000", CompanyEmail = "accounts@sunrise.example", CompanyTaxId = "NTN-1234567",
        FooterText = "Thank you for your business", BankDetails = "Habib Bank Ltd\nIBAN: PK36HABB0000123456702568"
    };

    internal static SalesInvoiceDocumentService InvoiceService(PoDocumentTemplateModel? template)
    {
        var invoices = new Mock<ISalesInvoiceService>();
        invoices.Setup(i => i.GetAsync(It.IsAny<Guid>())).ReturnsAsync(Invoice());
        var templates = new Mock<IPoDocumentTemplateService>();
        templates.Setup(t => t.GetActiveAsync()).ReturnsAsync(template);
        var contacts = new Mock<ISupplierContactLookupService>();
        contacts.Setup(c => c.GetContactInfoAsync(It.IsAny<Guid>()))
                .ReturnsAsync(new SupplierContactInfo("+92 300 1112222", "buyer@acme.example", "5 Mall Road, Lahore"));
        var env = new Mock<IWebHostEnvironment>();
        env.SetupGet(e => e.WebRootPath).Returns((string?)null);
        return new SalesInvoiceDocumentService(invoices.Object, templates.Object, contacts.Object, env.Object, new TestClock());
    }

    internal static StatementResult Statement() => new()
    {
        PartnerType = "Customer", PartnerId = Guid.Parse("0f6c9a52-3333-4a39-9d0e-1f3e2a7c5b11"), PartnerName = "Acme Traders Ltd",
        PartnerCode = "C-0001", PartnerEmail = "ap@acme.example", PartnerAddress = "5 Mall Road, Lahore", CompanyName = "Sunrise Electricals",
        FromDate = new DateOnly(2026, 9, 1), ToDate = new DateOnly(2026, 9, 30), Type = StatementTypes.Activity, BaseCurrencyCode = "PKR",
        OpeningBalanceBase = 500m, ClosingBalanceBase = 3280m, LineCount = 2, AgingLabels = ["Current", "1-30", "31-60"],
        GeneratedAt = new DateTime(2026, 10, 1, 9, 15, 0, DateTimeKind.Utc),
        Sections =
        [
            new StatementCurrencySection
            {
                CurrencyCode = "PKR", OpeningBalance = 500m, TotalDebits = 3780m, TotalCredits = 1000m, ClosingBalance = 3280m,
                Aging = [2780m, 500m, 0m],
                Lines =
                [
                    new StatementLine { Date = new DateOnly(2026, 9, 20), DocumentType = "INV", EntryNumber = "SINV-20260920-0001", Description = "Invoice", DueDate = new DateOnly(2026, 10, 20), Debit = 3780m, RunningBalance = 4280m, Status = "Partially Paid" },
                    new StatementLine { Date = new DateOnly(2026, 9, 25), DocumentType = "PAY", EntryNumber = "CPAY-20260925-0001", Description = "Payment", Credit = 1000m, RunningBalance = 3280m, Status = "Applied" }
                ]
            }
        ]
    };

    [Fact]
    public async Task A_sales_invoice_with_no_document_template_is_the_pre_A50_pdf_byte_for_byte()
    {
        var pdf = await InvoiceService(Letterhead()).GeneratePdfAsync(InvoiceId);
        PdfGolden.ShouldMatch(pdf.Content, "sales-invoice-letterhead");
    }

    [Fact]
    public async Task A_sales_invoice_with_no_letterhead_and_no_template_is_the_pre_A50_pdf_byte_for_byte()
    {
        var pdf = await InvoiceService(null).GeneratePdfAsync(InvoiceId);
        PdfGolden.ShouldMatch(pdf.Content, "sales-invoice-bare");
    }

    [Fact]
    public void A_statement_with_no_document_template_is_the_pre_A50_pdf_byte_for_byte()
    {
        PdfGolden.ShouldMatch(StatementPdfRenderer.Render(Statement(), Letterhead()), "statement-letterhead");
    }
}
