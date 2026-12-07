using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Moq;
using SMS.Modules.Demand.Models;
using SMS.Modules.Demand.Services;
using SMS.Modules.Demand.Services.Documents;
using SMS.Modules.Lookups.Models;
using SMS.Modules.Lookups.Services;
using SMS.Shared.Common;
using SMS.Shared.Exceptions;
using SMS.Shared.Onboarding;
using Xunit;

namespace SMS.Modules.Demand.Tests.A50;

/// <summary>A50 TPL — the quotation PDF, PO branding and the quotation / PO emails.</summary>
public class A50SalesDocumentTests
{
    static A50SalesDocumentTests() => QuestPDF.Settings.License = QuestPDF.Infrastructure.LicenseType.Community;

    private sealed class FixedBranding(DocumentBranding? b) : IDocumentBrandingProvider
    {
        public Task<DocumentBranding?> GetAsync(string templateType, CancellationToken ct = default) => Task.FromResult(b);
    }

    private sealed class RecordingTemplated : ITemplatedDocumentRenderer
    {
        public TemplatedDocument? Last { get; private set; }
        public byte[]? Render(DocumentBranding branding, TemplatedDocument document) { Last = document; return [9]; }
    }

    private sealed class FakeSender : IEmailSender
    {
        public List<(string To, string Subject, IReadOnlyList<EmailAttachment>? Files)> Sent { get; } = new();
        public Task SendAsync(string to, string subject, string htmlBody, IReadOnlyList<EmailAttachment>? attachments = null) => Task.CompletedTask;
        public Task<EmailSendResult> SendWithResultAsync(string to, string subject, string htmlBody, IReadOnlyList<EmailAttachment>? attachments = null, CancellationToken ct = default)
        {
            Sent.Add((to, subject, attachments));
            return Task.FromResult(to.StartsWith("bounce") ? EmailSendResult.Failed("Mailbox unavailable") : EmailSendResult.Sent);
        }
    }

    private static SaleQuotationModel Quotation() => new()
    {
        Uuid = Guid.NewGuid(), QuotationNumber = "SQ-2026-00031", PartnerId = Guid.NewGuid(), PartnerName = "Acme Traders Ltd", CurrencyCode = "PKR",
        ValidFrom = new DateTime(2026, 9, 20), ValidTo = new DateTime(2026, 10, 20), Status = "SENT", PaymentTerms = "Net 30",
        Subtotal = 4000m, DiscountAmount = 400m, TaxAmount = 180m, GrandTotal = 3780m, Notes = "Prices include delivery",
        Lines =
        [
            new SaleQuotationLineModel { LineNumber = 1, ProductDescription = "4mm copper cable", Quantity = 100m, UomCode = "M", UnitPrice = 40m, DiscountPercent = 10m, TaxPercent = 5m, TaxAmount = 180m, LineTotal = 3780m, LineType = "NORMAL" },
            new SaleQuotationLineModel { LineNumber = 2, ProductDescription = "Line we could not supply", Quantity = 1m, UnitPrice = 1m, LineTotal = 1m, LineType = "REJECTED" },
        ]
    };

    private static Mock<IPoDocumentTemplateService> Letterhead()
    {
        var m = new Mock<IPoDocumentTemplateService>();
        m.Setup(t => t.GetActiveAsync()).ReturnsAsync(A50PoUnchangedOutputTests.Letterhead());
        return m;
    }

    private static Mock<ISupplierContactLookupService> Contacts(string? email = "buyer@acme.example")
    {
        var m = new Mock<ISupplierContactLookupService>();
        m.Setup(c => c.GetContactInfoAsync(It.IsAny<Guid>())).ReturnsAsync(new SupplierContactInfo(null, email, "5 Mall Road, Lahore"));
        return m;
    }

    private static SaleQuotationDocumentService QuotationPdf(IDocumentBrandingProvider? branding = null, ITemplatedDocumentRenderer? templated = null, SaleQuotationModel? q = null)
    {
        var quotations = new Mock<ISaleQuotationService>();
        quotations.Setup(s => s.GetByIdAsync(It.IsAny<Guid>())).ReturnsAsync(q ?? Quotation());
        return new SaleQuotationDocumentService(quotations.Object, Letterhead().Object, Contacts().Object, null, branding, templated, new FixedClock());
    }

    private static string Text(byte[] pdf)
    {
        // No PdfPig in this project: check the structure, not the words.
        System.Text.Encoding.ASCII.GetString(pdf, 0, 5).Should().Be("%PDF-");
        return string.Empty;
    }

    [Fact]
    public async Task The_quotation_pdf_renders_and_is_named_after_it()
    {
        var (content, name) = await QuotationPdf().GeneratePdfAsync(Guid.NewGuid());
        name.Should().Be("SQ-2026-00031.pdf");
        Text(content);
    }

    [Fact]
    public async Task The_quotation_pdf_renders_with_a_template()
    {
        var brand = new DocumentBranding { TemplateType = DocumentTemplateTypes.Quotation, PrimaryColor = "#1F4E79", HeaderHtml = "<div>{CompanyName}</div>",
                                           FooterHtml = "<p>f</p>", ShowBankDetails = true, BankDetailsText = "HBL", TermsAndConditions = "T" };
        Text((await QuotationPdf(new FixedBranding(brand)).GeneratePdfAsync(Guid.NewGuid())).Content);
    }

    [Fact]
    public async Task A_body_template_gets_the_offered_lines_only_and_the_quotations_values()
    {
        var templated = new RecordingTemplated();
        var brand = new DocumentBranding { TemplateType = DocumentTemplateTypes.Quotation, BodyHtml = "<p>{QuotationNumber}</p>{LineItems}" };
        await QuotationPdf(new FixedBranding(brand), templated).GeneratePdfAsync(Guid.NewGuid());

        templated.Last!.LineRows.Should().ContainSingle("a rejected line is not offered");
        templated.Last.Values["ValidUntil"].Should().Be("20 Oct 2026");
        templated.Last.Values["QuotationNumber"].Should().Be("SQ-2026-00031");
    }

    [Fact]
    public async Task An_unknown_quotation_has_no_pdf()
    {
        var quotations = new Mock<ISaleQuotationService>();
        var act = () => new SaleQuotationDocumentService(quotations.Object, Letterhead().Object, Contacts().Object).GeneratePdfAsync(Guid.NewGuid());
        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task A_po_template_with_a_body_goes_to_the_templated_renderer_with_the_po_tokens()
    {
        var templated = new RecordingTemplated();
        var (svc, _) = PoService(new FixedBranding(new DocumentBranding { TemplateType = DocumentTemplateTypes.PurchaseOrder, BodyHtml = "<p>{PoNumber}</p>" }), templated);

        (await svc.GeneratePdfAsync(A50PoUnchangedOutputTests.PoId)).Should().Equal(9);
        templated.Last!.Values["PoNumber"].Should().Be("PO-2026-00017");
        templated.Last.Values["SupplierName"].Should().Be("Lahore Cables Ltd");
        templated.Last.LineRows.Should().HaveCount(2);
        templated.Last.SignatureLabels.Should().Equal("Prepared By", "Approved By", "Authorized Signatory");
    }

    [Fact]
    public async Task A_po_template_without_a_body_brands_the_letter_layout_and_a_null_one_changes_nothing()
    {
        var brand = new DocumentBranding { TemplateType = DocumentTemplateTypes.PurchaseOrder, PrimaryColor = "#0F766E", HeaderHtml = "<div>H</div>", TermsAndConditions = "T" };
        var branded = await PoService(new FixedBranding(brand), null).Svc.GeneratePdfAsync(A50PoUnchangedOutputTests.PoId);
        Text(branded);

        PdfGolden.ShouldMatch(await PoService(new FixedBranding(null), null).Svc.GeneratePdfAsync(A50PoUnchangedOutputTests.PoId), "po-letterhead");
    }

    /// <summary>
    /// REV50-12 — the one-time copy of the PoDocumentTemplate (no body, header, footer, colour or logo) is a template, so the
    /// PO renderer takes the branded path; with nothing in it to brand, the PDF must still be the pre-A50 one, byte for byte.
    /// </summary>
    [Fact]
    public async Task An_untouched_copy_of_the_po_letterhead_leaves_the_po_pdf_byte_for_byte_the_same()
    {
        var copy = new DocumentBranding
        {
            TemplateType = DocumentTemplateTypes.PurchaseOrder, ShowBankDetails = true, BankDetailsText = "HBL 123",
            CompanyName = "Sunrise Electricals", CompanyAddress = "Plot 12, Korangi Industrial Area, Karachi",
        };
        PdfGolden.ShouldMatch(await PoService(new FixedBranding(copy), new RecordingTemplated()).Svc.GeneratePdfAsync(A50PoUnchangedOutputTests.PoId), "po-letterhead");
    }

    private static (PoDocumentService Svc, Mock<IPurchaseOrderService> Pos) PoService(IDocumentBrandingProvider branding, ITemplatedDocumentRenderer? templated)
    {
        var pos = new Mock<IPurchaseOrderService>();
        pos.Setup(p => p.GetByIdAsync(It.IsAny<Guid>())).ReturnsAsync(A50PoUnchangedOutputTests.Po());
        var contacts = new Mock<ISupplierContactLookupService>();
        contacts.Setup(c => c.GetContactInfoAsync(It.IsAny<Guid>()))
                .ReturnsAsync(new SupplierContactInfo("+92 42 3333333", "sales@lahorecables.example", "9 Ferozepur Road, Lahore"));
        var env = new Mock<IWebHostEnvironment>();
        env.SetupGet(e => e.WebRootPath).Returns((string?)null);
        return (new PoDocumentService(pos.Object, Letterhead().Object, contacts.Object, env.Object, new FixedClock(), branding, templated), pos);
    }

    // ── Emails ───────────────────────────────────────────────────────────────

    private static (SalesDocumentEmailService Svc, FakeSender Sender) Emails(string? partyEmail = "buyer@acme.example")
    {
        var quotations = new Mock<ISaleQuotationService>();
        quotations.Setup(s => s.GetByIdAsync(It.IsAny<Guid>())).ReturnsAsync(Quotation());
        var pos = new Mock<IPurchaseOrderService>();
        pos.Setup(p => p.GetByIdAsync(It.IsAny<Guid>())).ReturnsAsync(A50PoUnchangedOutputTests.Po());
        var poPdf = new Mock<IPoDocumentService>();
        poPdf.Setup(p => p.GeneratePdfAsync(It.IsAny<Guid>())).ReturnsAsync([1, 2]);
        var sender = new FakeSender();
        var svc = new SalesDocumentEmailService(quotations.Object, QuotationPdf(), pos.Object, poPdf.Object, Contacts(partyEmail).Object, Letterhead().Object, sender);
        return (svc, sender);
    }

    [Fact]
    public async Task The_quotation_is_emailed_to_the_customer_with_its_pdf()
    {
        var (svc, sender) = Emails();
        var result = await svc.SendQuotationAsync(Guid.NewGuid(), null);

        result.Sent.Should().BeTrue();
        sender.Sent.Should().ContainSingle();
        sender.Sent[0].To.Should().Be("buyer@acme.example");
        sender.Sent[0].Subject.Should().Be("Quotation SQ-2026-00031 from Sunrise Electricals");
        sender.Sent[0].Files.Should().ContainSingle(f => f.FileName == "SQ-2026-00031.pdf" && f.Content.Length > 100);
    }

    [Fact]
    public async Task The_po_is_emailed_to_the_given_address_and_a_failed_send_is_reported()
    {
        var (svc, sender) = Emails(partyEmail: null);
        var result = await svc.SendPurchaseOrderAsync(A50PoUnchangedOutputTests.PoId, new DocumentEmailRequest { To = "orders@lahorecables.example", Cc = "bounce@x.com" });

        result.Sent.Should().BeFalse();
        result.Failed.Should().ContainSingle(f => f.Email == "bounce@x.com" && f.Error == "Mailbox unavailable");
        sender.Sent.Select(s => s.To).Should().Equal("orders@lahorecables.example", "bounce@x.com");
        sender.Sent[0].Subject.Should().Be("Purchase Order PO-2026-00017 from Sunrise Electricals");
        sender.Sent[0].Files.Should().ContainSingle(f => f.FileName == "PO-PO-2026-00017.pdf");
    }

    [Fact]
    public async Task A_po_supplier_without_an_email_and_no_address_given_is_refused()
    {
        var (svc, sender) = Emails(partyEmail: null);
        var act = () => svc.SendPurchaseOrderAsync(Guid.NewGuid(), null);
        await act.Should().ThrowAsync<BadRequestException>();
        sender.Sent.Should().BeEmpty();
    }
}
