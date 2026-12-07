using System.Net;
using System.Text.Json;
using FluentAssertions;
using SMS.Integration.Tests.GeneralLedger;
using SMS.Integration.Tests.ModuleRegistry;
using SMS.Integration.Tests.SapAlignment;
using Xunit;

namespace SMS.Integration.Tests.Onboarding;

/// <summary>
/// A50 (QA-50) — document templates (D-25, QuestPDF branding) and email templates (D-26, {Token} engine, send-test through the
/// factory's capturing IEmailSender — nothing leaves the machine). TS-50-020 / TS-50-021.
/// <para>Run alone: <c>dotnet test tests\SMS.Integration.Tests --filter FullyQualifiedName~Onboarding.OnboardingTemplatesE2ETests</c>.</para>
/// </summary>
public sealed class OnboardingTemplatesE2ETests : IClassFixture<SapWebApplicationFactory>
{
    private const string Footer = "QA50 FOOTER Bank Alfalah IBAN PK00QA50";

    private readonly SapKit _root;
    private readonly SapWebApplicationFactory _f;

    public OnboardingTemplatesE2ETests(SapWebApplicationFactory factory)
    {
        _f = factory;
        _f.ShouldBeOnLocalDb();
        _root = new SapKit(factory, "A50T");
    }

    /// <summary>An issued sales invoice: vendor → PO → GRN (stock) → customer SO → delivery → invoice → issue.</summary>
    private static async Task<Guid> IssuedInvoiceAsync(ModOrg o)
    {
        var k = o.K;
        await k.CreateApproverPlaceholdersAsync();
        var vendor = await k.CreateVendorAsync("Vendor");
        var wh = await k.CreateWarehouseAsync();
        var item = await k.CreateProductAsync("Item", 50m, 80m);
        await k.StockUpAsync(vendor, wh, (item, 10m, 50m));
        var customer = await k.CreateCustomerAsync("Customer");
        var (_, _, invoice) = await k.SellAsync(customer, o.Pkr, SapKit.Line(item, 2m));
        return invoice;
    }

    private static async Task<byte[]> PdfAsync(SapKit k, string url)
    {
        var (status, bytes, type) = await k.BytesAsync(HttpMethod.Get, url);
        status.Should().Be(HttpStatusCode.OK, $"{url} — {System.Text.Encoding.UTF8.GetString(bytes.Take(400).ToArray())}");
        type.Should().Be("application/pdf");
        return bytes;
    }

    // ── TS-50-020 ────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Editing_the_invoice_template_changes_the_pdf_and_no_template_changes_nothing()
    {
        var o = await _root.NewOrgAsync("DOC");
        var k = o.K;
        var invoice = await IssuedInvoiceAsync(o);
        var url = $"/api/sales-invoices/{invoice}/pdf";

        // No template: the built-in layout, stable from render to render.
        Ob.Rows(await k.Ok(k.Get(Ob.DocTemplates), "templates")).Should().BeEmpty("nothing applied yet");
        var plain = await PdfAsync(k, url);
        var plainText = Ob.PdfText(plain);
        Ob.PdfText(await PdfAsync(k, url)).Should().Be(plainText, "no template → the renderer keeps its built-in output");
        var plainImages = Ob.PdfImageCount(plain);

        // A SalesInvoice template with a colour, a footer and a logo.
        var created = await k.Ok(k.Post(Ob.DocTemplates, new
        {
            templateType = "SalesInvoice", name = "QA50 invoice", footerHtml = $"<p>{Footer}</p>", primaryColor = "#AA0011",
            showBankDetails = true, bankDetailsText = "QA50 BANK DETAILS", isDefault = true
        }), "create invoice template");
        var uuid = created.G("uuid");
        var logo = await k.UploadAttachment("DOC_TEMPLATE_LOGO", uuid, Ob.Png(), "logo.png", "image/png");
        logo.Status.Should().Be(HttpStatusCode.OK, logo.ToString());
        var current = await k.Ok(k.Get($"{Ob.DocTemplates}/{uuid}"), "read template");
        await k.Ok(k.Put($"{Ob.DocTemplates}/{uuid}", new
        {
            templateType = "SalesInvoice", name = current.S("name"), footerHtml = current.S("footerHtml"), primaryColor = "#AA0011",
            showBankDetails = true, bankDetailsText = "QA50 BANK DETAILS", isDefault = true, logoAttachmentUuid = logo.Result.GetGuid(),
            isActive = true
        }), "attach the logo");

        var branded = await PdfAsync(k, url);
        var brandedText = Ob.PdfText(branded);
        brandedText.Should().Contain("QA50 FOOTER", "the footer prints (TS-50-020)");
        brandedText.Should().Contain("QA50 BANK DETAILS", "bank details print when ShowBankDetails");
        branded.Should().NotEqual(plain);
        Ob.PdfImageCount(branded).Should().BeGreaterThan(plainImages, "the logo is drawn");

        // The template preview renders a PDF too. A body is the unsaved form (the PUT shape; "{}" would preview an empty
        // template), so send the values as saved.
        var (ps, pb, pt) = await k.BytesAsync(HttpMethod.Post, $"{Ob.DocTemplates}/{uuid}/preview", new
        {
            templateType = "SalesInvoice", name = current.S("name"), footerHtml = current.S("footerHtml"), primaryColor = "#AA0011",
            showBankDetails = true, bankDetailsText = "QA50 BANK DETAILS", isDefault = true, logoAttachmentUuid = logo.Result.GetGuid(),
            isActive = true
        });
        ps.Should().Be(HttpStatusCode.OK);
        pt.Should().Be("application/pdf");
        Ob.PdfText(pb).Should().Contain("QA50 FOOTER");

        // Another organization without templates is untouched by A's branding.
        var other = await _root.NewOrgAsync("DOC2");
        var otherInvoice = await IssuedInvoiceAsync(other);
        Ob.PdfText(await PdfAsync(other.K, $"/api/sales-invoices/{otherInvoice}/pdf")).Should().NotContain("QA50");
    }

    [Fact]
    public async Task Invoice_email_action_attaches_the_pdf()
    {
        var o = await _root.NewOrgAsync("EML");
        var k = o.K;
        var invoice = await IssuedInvoiceAsync(o);
        _f.Mail.Accept = true;
        var to = $"buyer-{Guid.NewGuid():N}@a50-qa.test";
        await k.Ok(k.Post($"/api/sales-invoices/{invoice}/email", new { to, message = "QA50 please pay" }), "email the invoice");
        var sent = _f.Mail.To(to);
        sent.Should().ContainSingle();
        sent[0].Attachments.Should().ContainSingle(a => a.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase));
    }

    // ── TS-50-021 ────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Editing_an_email_template_sends_the_rendered_test_mail()
    {
        var o = await _root.NewOrgAsync("ETP");
        var k = o.K;
        await k.ApplyOkAsync(skip: [.. Ob.Categories.Where(c => c != "EMAIL_TEMPLATES")]);

        var all = Ob.Rows(await k.Ok(k.Get(Ob.EmailTemplates), "email templates"));
        all.Select(t => t.S("templateType")).Should().Contain(["InvoiceSent", "QuotationSent", "POToSupplier", "PaymentReminder", "PaymentReceived", "WelcomeEmail", "PayslipSent"]);
        var invoiceSent = all.First(t => t.S("templateType") == "InvoiceSent");

        var placeholders = (await k.Ok(k.Get($"{Ob.EmailTemplates}/placeholders/InvoiceSent"), "placeholders")).GetRawText();
        placeholders.Should().Contain("{InvoiceNumber}");

        await k.Ok(k.Put($"{Ob.EmailTemplates}/{invoiceSent.G("uuid")}", new
        {
            name = invoiceSent.S("name"), subjectTemplate = "QA50 invoice {InvoiceNumber}",
            bodyHtml = "<p>QA50 body for {CustomerName} {NotAToken}</p>", isActive = true
        }), "edit the email template");

        _f.Mail.Accept = true;
        var to = $"test-{Guid.NewGuid():N}@a50-qa.test";
        await k.Ok(k.Post($"{Ob.EmailTemplates}/{invoiceSent.G("uuid")}/send-test", new { toEmail = to }), "send test");

        var mail = _f.Mail.To(to).Should().ContainSingle().Subject;
        mail.Subject.Should().StartWith("[TEST] QA50 invoice ").And.NotContain("{InvoiceNumber}", "known tokens are filled with sample values");
        mail.Body.Should().Contain("QA50 body for").And.Contain("{NotAToken}", "unknown tokens stay as typed (D-26)");
        mail.Body.Should().NotContain("{CustomerName}");
    }

    [Fact]
    public async Task Templates_need_their_permissions()
    {
        var o = await _root.NewOrgAsync("TPR");
        var clerk = await SalesPreOrder.PreOrder.LoginWithPermissionsAsync(o.K, "clerk", "INVENTORY_VIEW");
        (await o.K.Get(Ob.DocTemplates, clerk)).ShouldBeForbidden("DOC_TEMPLATE_MANAGE");
        (await o.K.Get(Ob.EmailTemplates, clerk)).ShouldBeForbidden("EMAIL_TEMPLATE_MANAGE");
    }
}
