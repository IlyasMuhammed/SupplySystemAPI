using FluentAssertions;
using Moq;
using SMS.Modules.Finance.ArAp.Reporting;
using SMS.Modules.Finance.Models;
using SMS.Modules.Finance.Services;
using SMS.Modules.Lookups.Models;
using SMS.Modules.Lookups.Services;
using SMS.Shared.Common;
using SMS.Shared.Exceptions;
using SMS.Shared.Onboarding;
using UglyToad.PdfPig;
using Xunit;

namespace SMS.Modules.Finance.Tests.A50;

/// <summary>A50 TPL (D-25, D-26) — the sales invoice / statement / receipt with a document template, and the invoice email.</summary>
public class A50BrandingTests
{
    private sealed class FixedBranding(DocumentBranding? branding) : IDocumentBrandingProvider
    {
        public List<string> Asked { get; } = new();
        public Task<DocumentBranding?> GetAsync(string templateType, CancellationToken ct = default)
        {
            Asked.Add(templateType);
            return Task.FromResult(branding);
        }
    }

    private sealed class RecordingTemplated : ITemplatedDocumentRenderer
    {
        public TemplatedDocument? Last { get; private set; }
        public byte[]? Render(DocumentBranding branding, TemplatedDocument document)
        {
            Last = document;
            return "%PDF-templated"u8.ToArray();
        }
    }

    private sealed class FakeSender : IEmailSender
    {
        public List<(string To, string Subject, string Body, IReadOnlyList<EmailAttachment>? Files)> Sent { get; } = new();
        public Task SendAsync(string to, string subject, string htmlBody, IReadOnlyList<EmailAttachment>? attachments = null) => Task.CompletedTask;
        public Task<EmailSendResult> SendWithResultAsync(string to, string subject, string htmlBody, IReadOnlyList<EmailAttachment>? attachments = null, CancellationToken ct = default)
        {
            Sent.Add((to, subject, htmlBody, attachments));
            return Task.FromResult(EmailSendResult.Sent);
        }
    }

    private static DocumentBranding Brand(string? body = null) => new()
    {
        TemplateType = DocumentTemplateTypes.SalesInvoice, PrimaryColor = "#1F4E79",
        HeaderHtml = "<div style=\"font-size:18px;font-weight:bold\">{CompanyName} Branded</div><div>Head office: Lahore</div>",
        FooterHtml = "<div>Branded footer for {DocumentNumber}</div>", ShowBankDetails = true, BankDetailsText = "Meezan Bank 0099",
        TermsAndConditions = "Goods once sold are not returnable.", BodyHtml = body,
    };

    private static string Text(byte[] pdf)
    {
        using var doc = PdfDocument.Open(pdf);
        return string.Join(" ", doc.GetPages().SelectMany(p => p.GetWords()).Select(w => w.Text));
    }

    private static SalesInvoiceDocumentService Invoices(IDocumentBrandingProvider? branding, ITemplatedDocumentRenderer? templated = null)
    {
        var invoices = new Mock<ISalesInvoiceService>();
        invoices.Setup(i => i.GetAsync(It.IsAny<Guid>())).ReturnsAsync(A50UnchangedOutputTests.Invoice());
        var templates = new Mock<IPoDocumentTemplateService>();
        templates.Setup(t => t.GetActiveAsync()).ReturnsAsync(A50UnchangedOutputTests.Letterhead());
        var contacts = new Mock<ISupplierContactLookupService>();
        contacts.Setup(c => c.GetContactInfoAsync(It.IsAny<Guid>())).ReturnsAsync(new SupplierContactInfo("+92 300 1112222", "buyer@acme.example", "5 Mall Road, Lahore"));
        var env = new Mock<Microsoft.AspNetCore.Hosting.IWebHostEnvironment>();
        env.SetupGet(e => e.WebRootPath).Returns((string?)null);
        return new SalesInvoiceDocumentService(invoices.Object, templates.Object, contacts.Object, env.Object, new TestClock(), branding, templated);
    }

    [Fact]
    public async Task A_provider_that_has_no_template_gives_the_pre_A50_invoice_byte_for_byte()
    {
        var provider = new FixedBranding(null);
        var pdf = await Invoices(provider).GeneratePdfAsync(A50UnchangedOutputTests.InvoiceId);
        PdfGolden.ShouldMatch(pdf.Content, "sales-invoice-letterhead");
        provider.Asked.Should().Equal(DocumentTemplateTypes.SalesInvoice);
    }

    [Fact]
    public async Task A_template_brands_the_invoice_header_footer_bank_details_and_terms()
    {
        var pdf = await Invoices(new FixedBranding(Brand())).GeneratePdfAsync(A50UnchangedOutputTests.InvoiceId);
        var text = Text(pdf.Content);

        text.Should().Contain("Sunrise Electricals Branded").And.Contain("Head office: Lahore", "the header replaces the letterhead block");
        text.Should().NotContain("Korangi", "the letterhead's address line is replaced by the template header");
        text.Should().Contain("Branded footer for SINV-20260920-0001").And.NotContain("Thank you for your business");
        text.Should().Contain("Meezan Bank 0099").And.NotContain("PK36HABB", "the template's bank text wins over the letterhead's");
        text.Should().Contain("TERMS & CONDITIONS").And.Contain("Goods once sold are not returnable.");
        text.Should().Contain("Balance Due", "the built-in layout is kept");
    }

    [Fact]
    public async Task A_template_that_hides_bank_details_prints_none()
    {
        var hidden = new DocumentBranding { TemplateType = DocumentTemplateTypes.SalesInvoice, ShowBankDetails = false };
        var text = Text((await Invoices(new FixedBranding(hidden)).GeneratePdfAsync(A50UnchangedOutputTests.InvoiceId)).Content);
        text.Should().Contain("PAYMENT DETAILS").And.NotContain("Bank details");
    }

    [Fact]
    public async Task A_template_with_a_body_goes_to_the_templated_renderer_with_the_invoices_values()
    {
        var templated = new RecordingTemplated();
        var pdf = await Invoices(new FixedBranding(Brand("<p>{InvoiceNumber}</p>{LineItems}")), templated).GeneratePdfAsync(A50UnchangedOutputTests.InvoiceId);

        System.Text.Encoding.ASCII.GetString(pdf.Content).Should().Be("%PDF-templated");
        templated.Last!.Values["InvoiceNumber"].Should().Be("SINV-20260920-0001");
        templated.Last.Values["BalanceDue"].Should().Be("2,780.00");
        templated.Last.Values["AmountInWords"].Should().Be("PKR Three thousand seven hundred and eighty only");
        templated.Last.LineRows.Should().HaveCount(2);
        templated.Last.TaxSummary.Should().ContainSingle(t => t.Label == "5%" && t.Value == "180.00 PKR");
    }

    [Fact]
    public async Task Without_an_onboarding_renderer_a_body_template_falls_back_to_the_branded_layout()
    {
        var pdf = await Invoices(new FixedBranding(Brand("<p>{InvoiceNumber}</p>")), new NullTemplatedDocumentRenderer()).GeneratePdfAsync(A50UnchangedOutputTests.InvoiceId);
        Text(pdf.Content).Should().Contain("Sunrise Electricals Branded").And.Contain("Balance Due");
    }

    [Fact]
    public void A_statement_with_a_template_takes_its_header_and_terms_and_without_one_is_unchanged()
    {
        var brand = new DocumentBranding
        {
            TemplateType = DocumentTemplateTypes.CustomerStatement, PrimaryColor = "#0F766E", HeaderHtml = "<div>Statement letterhead {CompanyName}</div>",
            TermsAndConditions = "Disputes within 14 days."
        };
        var text = Text(StatementPdfRenderer.Render(A50UnchangedOutputTests.Statement(), A50UnchangedOutputTests.Letterhead(), brand));
        text.Should().Contain("Statement letterhead Sunrise Electricals").And.Contain("Disputes within 14 days.").And.Contain("SINV-20260920-0001");

        PdfGolden.ShouldMatch(StatementPdfRenderer.Render(A50UnchangedOutputTests.Statement(), A50UnchangedOutputTests.Letterhead(), null, null), "statement-letterhead");
    }

    // ── Receipt PDF ───────────────────────────────────────────────────────────

    private static CustomerPaymentDetailModel Payment() => new()
    {
        Uuid = Guid.NewGuid(), PaymentNumber = "CPAY-20260925-0001", PartnerId = Guid.NewGuid(), PartnerName = "Acme Traders Ltd",
        PaymentDate = new DateTime(2026, 9, 25), Amount = 1500m, AllocatedAmount = 1000m, UnallocatedAmount = 500m, PaymentMethod = "BANK_TRANSFER",
        BankReference = "HBL-77812", CurrencyCode = "PKR", Status = "RECEIVED",
        Allocations = [new CustomerPaymentAllocationModel { InvoiceNumber = "SINV-20260920-0001", AllocatedAmount = 1000m, InvoiceBalanceDue = 2780m, InvoiceStatus = "PARTIALLY_PAID" }]
    };

    private static CustomerPaymentReceiptService Receipts(IDocumentBrandingProvider? branding)
    {
        var payments = new Mock<ICustomerPaymentService>();
        payments.Setup(p => p.GetAsync(It.IsAny<Guid>())).ReturnsAsync(Payment());
        var templates = new Mock<IPoDocumentTemplateService>();
        templates.Setup(t => t.GetActiveAsync()).ReturnsAsync(A50UnchangedOutputTests.Letterhead());
        return new CustomerPaymentReceiptService(payments.Object, templates.Object, branding, null, new TestClock());
    }

    [Fact]
    public async Task The_receipt_says_who_paid_how_much_how_and_against_what()
    {
        var (content, fileName) = await Receipts(null).GeneratePdfAsync(Guid.NewGuid());
        fileName.Should().Be("Receipt-CPAY-20260925-0001.pdf");
        var text = Text(content);
        text.Should().Contain("PAYMENT RECEIPT").And.Contain("Acme Traders Ltd").And.Contain("1,500.00 PKR").And.Contain("BANK TRANSFER")
            .And.Contain("HBL-77812").And.Contain("SINV-20260920-0001").And.Contain("500.00 PKR").And.Contain("Sunrise Electricals");
        text.Should().Contain("One thousand five hundred");
    }

    [Fact]
    public async Task The_receipt_takes_the_payment_receipt_template()
    {
        var brand = new DocumentBranding { TemplateType = DocumentTemplateTypes.PaymentReceipt, FooterHtml = "<p>Receipt footer</p>", TermsAndConditions = "Cheques subject to clearance." };
        var text = Text((await Receipts(new FixedBranding(brand)).GeneratePdfAsync(Guid.NewGuid())).Content);
        text.Should().Contain("Receipt footer").And.Contain("Cheques subject to clearance.");
    }

    [Fact]
    public async Task An_unknown_payment_has_no_receipt()
    {
        var payments = new Mock<ICustomerPaymentService>();
        var act = () => new CustomerPaymentReceiptService(payments.Object, new Mock<IPoDocumentTemplateService>().Object).GeneratePdfAsync(Guid.NewGuid());
        await act.Should().ThrowAsync<NotFoundException>();
    }

    // ── Invoice email ────────────────────────────────────────────────────────

    private static (SalesInvoiceEmailService Svc, FakeSender Sender) Emailer(string status = "PARTIALLY_PAID", string? partyEmail = "ap@acme.example", IEmailTemplateRenderer? templates = null)
    {
        var invoice = A50UnchangedOutputTests.Invoice();
        invoice.Status = status;
        var invoices = new Mock<ISalesInvoiceService>();
        invoices.Setup(i => i.GetAsync(It.IsAny<Guid>())).ReturnsAsync(invoice);
        var docs = new Mock<ISalesInvoiceDocumentService>();
        docs.Setup(d => d.GeneratePdfAsync(It.IsAny<Guid>())).ReturnsAsync(new SalesInvoicePdf("SINV-20260920-0001.pdf", [1, 2, 3]));
        var contacts = new Mock<ISupplierContactLookupService>();
        contacts.Setup(c => c.GetContactInfoAsync(It.IsAny<Guid>())).ReturnsAsync(new SupplierContactInfo(null, partyEmail, null));
        var letter = new Mock<IPoDocumentTemplateService>();
        letter.Setup(t => t.GetActiveAsync()).ReturnsAsync(A50UnchangedOutputTests.Letterhead());
        var sender = new FakeSender();
        return (new SalesInvoiceEmailService(invoices.Object, docs.Object, contacts.Object, letter.Object, sender, templates), sender);
    }

    [Fact]
    public async Task The_invoice_goes_to_the_customers_email_with_the_pdf_attached_and_the_built_in_text()
    {
        var (svc, sender) = Emailer();
        var result = await svc.SendAsync(Guid.NewGuid(), new DocumentEmailRequest { Message = "Thanks for\nyour order <3" });

        result.Sent.Should().BeTrue();
        result.SentTo.Should().Equal("ap@acme.example");
        sender.Sent.Should().ContainSingle();
        var mail = sender.Sent[0];
        mail.Subject.Should().Be("Invoice SINV-20260920-0001 from Sunrise Electricals");
        mail.Files.Should().ContainSingle(f => f.FileName == "SINV-20260920-0001.pdf" && f.ContentType == "application/pdf");
        mail.Body.Should().Contain("Thanks for<br>your order &lt;3");
    }

    [Fact]
    public async Task The_orgs_template_is_used_and_every_cc_gets_its_own_copy()
    {
        var templates = new Mock<IEmailTemplateRenderer>();
        templates.Setup(t => t.RenderAsync(EmailTemplateTypes.InvoiceSent, It.IsAny<IReadOnlyDictionary<string, string?>>(), It.IsAny<CancellationToken>()))
                 .ReturnsAsync((string _, IReadOnlyDictionary<string, string?> v, CancellationToken _) =>
                     new RenderedEmail($"Custom {v["InvoiceNumber"]} due {v["DueDate"]}", "<p>custom</p>"));
        var (svc, sender) = Emailer(templates: templates.Object);

        var result = await svc.SendAsync(Guid.NewGuid(), new DocumentEmailRequest { To = "a@x.com; b@x.com", Cc = "c@x.com,a@x.com" });

        result.SentTo.Should().Equal("a@x.com", "b@x.com");
        result.Cc.Should().Equal("c@x.com");
        sender.Sent.Select(s => s.To).Should().Equal("a@x.com", "b@x.com", "c@x.com");
        sender.Sent.Should().OnlyContain(s => s.Subject == "Custom SINV-20260920-0001 due 20 Oct 2026" && s.Files!.Count == 1);
    }

    [Theory]
    [InlineData("DRAFT")]
    [InlineData("CANCELLED")]
    public async Task A_draft_or_cancelled_invoice_is_not_emailed(string status)
    {
        var (svc, sender) = Emailer(status);
        var act = () => svc.SendAsync(Guid.NewGuid(), null);
        await act.Should().ThrowAsync<BadRequestException>();
        sender.Sent.Should().BeEmpty();
    }

    [Fact]
    public async Task No_address_on_file_and_none_given_is_refused_and_a_bad_address_too()
    {
        var (svc, _) = Emailer(partyEmail: null);
        await ((Func<Task>)(() => svc.SendAsync(Guid.NewGuid(), null))).Should().ThrowAsync<BadRequestException>().WithMessage("No recipient*");
        await ((Func<Task>)(() => svc.SendAsync(Guid.NewGuid(), new DocumentEmailRequest { To = "not-an-email" }))).Should().ThrowAsync<BadRequestException>();
    }
}
