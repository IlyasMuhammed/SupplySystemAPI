using System.Text.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using SMS.Modules.Onboarding.Data;
using SMS.Modules.Onboarding.Domain;
using SMS.Modules.Onboarding.Templates;
using SMS.Modules.Onboarding.Tests.Core;
using SMS.Shared.Common;
using SMS.Shared.Exceptions;
using SMS.Shared.Onboarding;
using Xunit;

namespace SMS.Modules.Onboarding.Tests.Templates;

/// <summary>A50 TPL — document / email templates: the {Token} engine, services, seeders, providers and the welcome email.</summary>
public class TemplateTests
{
    private static readonly Guid Org = Guid.NewGuid();
    private static readonly Guid OtherOrg = Guid.NewGuid();

    private readonly CoreTestHost _host = new();

    private sealed class FakeLetterhead : ILegacyLetterheadSource
    {
        public LegacyLetterhead? Value { get; set; }
        public Task<LegacyLetterhead?> GetAsync(CancellationToken ct = default) => Task.FromResult(Value);
    }

    private sealed class FakeAssets : IDocumentAssetReader
    {
        public Dictionary<Guid, DocumentAsset> Files { get; } = new();
        public Task<DocumentAsset?> ReadAsync(Guid id, string code, CancellationToken ct = default) =>
            Task.FromResult(code == "DOC_TEMPLATE_LOGO" && Files.TryGetValue(id, out var f) ? f : null);
    }

    internal sealed class FakeSender : IEmailSender
    {
        public List<(string To, string Subject, string Body, int Attachments)> Sent { get; } = new();
        public string? FailWith { get; set; }
        public Task SendAsync(string to, string subject, string htmlBody, IReadOnlyList<EmailAttachment>? attachments = null) => Task.CompletedTask;
        public Task<EmailSendResult> SendWithResultAsync(string to, string subject, string htmlBody, IReadOnlyList<EmailAttachment>? attachments = null, CancellationToken ct = default)
        {
            Sent.Add((to, subject, htmlBody, attachments?.Count ?? 0));
            return Task.FromResult(FailWith is null ? EmailSendResult.Sent : EmailSendResult.Failed(FailWith));
        }
    }

    private sealed class FakeOrgNames : IOrganizationNameLookup
    {
        public Task<string?> GetNameAsync(Guid organizationId, CancellationToken ct = default) => Task.FromResult<string?>("Sunrise Electricals");
    }

    private readonly FakeLetterhead _letterhead = new();
    private readonly FakeAssets _assets = new();
    private readonly FakeSender _sender = new();

    private TemplateSupport Support(OnboardingDbContext db) => new(db, _host.Defaults(db), _letterhead, _assets, new FakeOrgNames());
    private DocumentTemplateService Documents(OnboardingDbContext db) => new(db, Support(db), new TemplatedDocumentRenderer());
    private EmailTemplateService Emails(OnboardingDbContext db) => new(db, Support(db), _sender);

    private const string DocPack = """
        { "templates": [
          { "templateType": "SalesInvoice", "name": "Standard Sales Invoice", "headerHtml": "<div style=\"font-size:18px;font-weight:bold;\">{CompanyName}</div>",
            "bodyHtml": null, "footerHtml": "<div>Thank you</div>", "primaryColor": "#1F4E79", "showBankDetails": true, "bankDetailsText": null,
            "termsAndConditions": "Pay by the due date.", "isDefault": true },
          { "templateType": "Quotation", "name": "Standard Quotation", "primaryColor": "#1F4E79", "isDefault": true },
          { "templateType": "PurchaseOrder", "name": "Standard Purchase Order", "isDefault": true },
          { "templateType": "DeliveryNote", "name": "Standard Delivery Note", "isDefault": true },
          { "templateType": "PaymentReceipt", "name": "Standard Payment Receipt", "isDefault": true },
          { "templateType": "CustomerStatement", "name": "Standard Statement", "isDefault": true } ] }
        """;

    private const string EmailPack = """
        { "templates": [
          { "templateType": "InvoiceSent", "name": "Invoice", "subjectTemplate": "Invoice {InvoiceNumber} from {CompanyName}", "bodyHtml": "<p>Dear {CustomerName},</p><p>{Message}</p>", "isDefault": true },
          { "templateType": "WelcomeEmail", "name": "Welcome", "subjectTemplate": "Welcome to {OrganizationName}", "bodyHtml": "<p>Hello {FirstName}</p><p>{LoginUrl}</p>", "isDefault": true },
          { "templateType": "PayslipSent", "name": "Payslip", "subjectTemplate": "Payslip {PayPeriod}", "bodyHtml": "<p>{EmployeeName}</p>", "isDefault": true, "afterA49": true } ] }
        """;

    // ── The {Token} engine ─────────────────────────────────────────────────────

    [Fact]
    public void Tokens_are_replaced_case_insensitively_and_unknown_ones_are_left_as_typed()
    {
        var values = new Dictionary<string, string?> { ["CustomerName"] = "Acme", ["Amount"] = "100.00" };
        TemplateText.Render("Dear {customername}, pay {Amount} by {DueDte}.", values, html: false)
            .Should().Be("Dear Acme, pay 100.00 by {DueDte}.");
    }

    [Fact]
    public void Values_are_html_encoded_in_html_and_left_alone_in_plain_text()
    {
        var values = new Dictionary<string, string?> { ["CustomerName"] = "<b>Tom & Jerry</b>" };
        TemplateText.Render("<p>{CustomerName}</p>", values, html: true).Should().Be("<p>&lt;b&gt;Tom &amp; Jerry&lt;/b&gt;</p>");
        TemplateText.Render("{CustomerName}", values, html: false).Should().Be("<b>Tom & Jerry</b>");
    }

    [Fact]
    public void An_email_keeps_the_senders_line_breaks_encodes_everything_and_never_puts_a_line_break_in_the_subject()
    {
        var rendered = EmailTemplateRenderer.Render("Invoice {InvoiceNumber}", "<p>{Message}</p><p>{CustomerName}</p>",
            new Dictionary<string, string?> { ["InvoiceNumber"] = "INV-1\r\nBcc: x@y.com", ["Message"] = "Line 1\nLine <2>", ["CustomerName"] = "A&B" });

        rendered.Subject.Should().NotContain("\n").And.NotContain("\r").And.StartWith("Invoice INV-1");
        rendered.BodyHtml.Should().Be("<p>Line 1<br>Line &lt;2&gt;</p><p>A&amp;B</p>");
    }

    [Fact]
    public void A_plain_text_body_is_encoded_and_its_lines_kept()
    {
        EmailTemplateRenderer.Render("s", "Hello {FirstName}\nTom & Jerry", new Dictionary<string, string?> { ["FirstName"] = "Ali" })
            .BodyHtml.Should().Be("Hello Ali<br>Tom &amp; Jerry");
    }

    [Fact]
    public void A_header_reads_as_styled_lines_and_table_cells_as_columns()
    {
        var columns = HtmlLite.ToColumns("<table><tr><td><div style=\"font-size:18px;font-weight:bold;color:#1f4e79\">Sunrise</div><div>Karachi &amp; Lahore</div></td>"
                                         + "<td><div style=\"text-align:right\">No. 1</div></td></tr></table>");
        columns.Should().HaveCount(2);
        columns[0][0].Should().Be(new HtmlLiteLine("Sunrise", true, 13.5f, "#1F4E79", "left"));
        columns[0][1].Text.Should().Be("Karachi & Lahore");
        columns[1][0].Align.Should().Be("right");
    }

    [Theory]
    [InlineData(1250.5, "PKR", "PKR One thousand two hundred and fifty and 50/100 only")]
    [InlineData(3780, "PKR", "PKR Three thousand seven hundred and eighty only")]
    [InlineData(1000000, null, "One million only")]
    [InlineData(0, "AED", "AED Zero only")]
    public void Amounts_are_written_in_words(double amount, string? ccy, string expected) =>
        AmountInWords.Format((decimal)amount, ccy).Should().Be(expected);

    // ── Document templates ──────────────────────────────────────────────────────

    [Fact]
    public async Task The_first_template_of_a_type_becomes_its_default_and_set_default_leaves_exactly_one()
    {
        await using var db = _host.Db(Org);
        var svc = Documents(db);
        var a = await svc.CreateAsync(new CreateDocumentTemplateRequest { TemplateType = DocumentTemplateTypes.SalesInvoice, Name = "A" }, 1);
        var b = await svc.CreateAsync(new CreateDocumentTemplateRequest { TemplateType = DocumentTemplateTypes.SalesInvoice, Name = "B" }, 1);
        a.IsDefault.Should().BeTrue();
        b.IsDefault.Should().BeFalse();

        await svc.SetDefaultAsync(b.Uuid, 1);
        await svc.SetDefaultAsync(b.Uuid, 1);

        var all = await svc.ListAsync(DocumentTemplateTypes.SalesInvoice, includeInactive: true, 1);
        all.Where(t => t.IsDefault).Select(t => t.Name).Should().Equal("B");
    }

    [Fact]
    public async Task A_clone_copies_the_source_and_the_default_cannot_be_deactivated()
    {
        await using var db = _host.Db(Org);
        var svc = Documents(db);
        var a = await svc.CreateAsync(new CreateDocumentTemplateRequest { TemplateType = DocumentTemplateTypes.Quotation, Name = "Q", PrimaryColor = "#112233", TermsAndConditions = "T" }, 1);
        var copy = await svc.CreateAsync(new CreateDocumentTemplateRequest { TemplateType = DocumentTemplateTypes.Quotation, CloneFromUuid = a.Uuid }, 1);
        copy.Name.Should().Be("Copy of Q");
        copy.PrimaryColor.Should().Be("#112233");
        copy.TermsAndConditions.Should().Be("T");

        var act = () => svc.UpdateAsync(a.Uuid, new UpdateDocumentTemplateRequest { Name = "Q", IsActive = false }, 1);
        await act.Should().ThrowAsync<BadRequestException>();
    }

    [Theory]
    [InlineData("red")]
    [InlineData("#12345")]
    [InlineData("#GGGGGG")]
    public async Task A_colour_that_is_not_hex_is_refused(string color)
    {
        await using var db = _host.Db(Org);
        var svc = Documents(db);
        var a = await svc.CreateAsync(new CreateDocumentTemplateRequest { TemplateType = DocumentTemplateTypes.SalesInvoice, Name = "A" }, 1);
        var act = () => svc.UpdateAsync(a.Uuid, new UpdateDocumentTemplateRequest { Name = "A", PrimaryColor = color }, 1);
        await act.Should().ThrowAsync<BadRequestException>().WithMessage("*#RRGGBB*");
    }

    [Fact]
    public async Task A_logo_must_be_a_document_template_logo_upload()
    {
        await using var db = _host.Db(Org);
        var svc = Documents(db);
        var a = await svc.CreateAsync(new CreateDocumentTemplateRequest { TemplateType = DocumentTemplateTypes.SalesInvoice, Name = "A" }, 1);

        var act = () => svc.UpdateAsync(a.Uuid, new UpdateDocumentTemplateRequest { Name = "A", LogoAttachmentUuid = Guid.NewGuid() }, 1);
        await act.Should().ThrowAsync<BadRequestException>().WithMessage("*DOC_TEMPLATE_LOGO*");

        var logo = Guid.NewGuid();
        _assets.Files[logo] = new DocumentAsset([1, 2, 3], "image/png", "/uploads/logo.png");
        (await svc.UpdateAsync(a.Uuid, new UpdateDocumentTemplateRequest { Name = "A", LogoAttachmentUuid = logo }, 1)).LogoUrl.Should().Be("/uploads/logo.png");
    }

    [Fact]
    public async Task Reset_restores_the_packs_values_on_the_seeded_row_and_makes_it_the_default_again()
    {
        await _host.AddDefaultAsync("GLOBAL", "GLOBAL", SetupCategories.DocTemplates, DocPack);
        await using var db = _host.Db(Org);
        var seeder = new DocumentTemplatesSetupSeeder(db, Support(db));
        await seeder.ApplyAsync(CoreTestHost.Json(DocPack), new SetupSeedContext());
        var svc = Documents(db);

        var seeded = (await svc.ListAsync(DocumentTemplateTypes.SalesInvoice, true, 1)).Single();
        await svc.UpdateAsync(seeded.Uuid, new UpdateDocumentTemplateRequest { Name = "Mine", PrimaryColor = "#000000", ShowBankDetails = false }, 1);
        var custom = await svc.CreateAsync(new CreateDocumentTemplateRequest { TemplateType = DocumentTemplateTypes.SalesInvoice, Name = "Custom", IsDefault = true }, 1);

        var reset = await svc.ResetToDefaultAsync(DocumentTemplateTypes.SalesInvoice, 1);

        reset.Uuid.Should().Be(seeded.Uuid);
        reset.Name.Should().Be("Standard Sales Invoice");
        reset.PrimaryColor.Should().Be("#1F4E79");
        reset.TermsAndConditions.Should().Be("Pay by the due date.");
        reset.IsDefault.Should().BeTrue();
        (await svc.GetAsync(custom.Uuid)).IsDefault.Should().BeFalse("the custom template is kept, no longer the default");
    }

    [Fact]
    public async Task Reset_without_any_pack_still_gives_a_plain_default()
    {
        await using var db = _host.Db(Org);
        var reset = await Documents(db).ResetToDefaultAsync(DocumentTemplateTypes.DeliveryNote, 1);
        reset.Name.Should().Be("Standard Delivery Note");
        reset.IsDefault.Should().BeTrue();
        reset.IsSeeded.Should().BeTrue();
    }

    [Theory]
    [MemberData(nameof(DocTypes))]
    public async Task The_preview_of_every_type_is_a_pdf_with_or_without_a_body(string type)
    {
        await using var db = _host.Db(Org);
        var svc = Documents(db);
        var t = await svc.CreateAsync(new CreateDocumentTemplateRequest { TemplateType = type, Name = "T", HeaderHtml = "<div><b>{CompanyName}</b></div>",
                                                                          FooterHtml = "<p>{CompanyName} · {DocumentNumber}</p>", TermsAndConditions = "Terms", ShowBankDetails = true }, 1);
        var plain = await svc.PreviewAsync(t.Uuid, null);
        System.Text.Encoding.ASCII.GetString(plain, 0, 5).Should().Be("%PDF-");

        var withBody = await svc.PreviewAsync(t.Uuid, new UpdateDocumentTemplateRequest
        {
            Name = "T", BodyHtml = "<h2>Hello {CustomerName}{SupplierName}</h2><p>Total {TotalAmount} ({AmountInWords})</p>{LineItems}{TaxSummary}{Totals}{BankDetails}{TermsAndConditions}{SignatureBlock}<ul><li>one</li></ul>",
            PrimaryColor = "#1F6FEB"
        });
        System.Text.Encoding.ASCII.GetString(withBody, 0, 5).Should().Be("%PDF-");
    }

    public static IEnumerable<object[]> DocTypes() => DocumentTemplateTypes.All.Select(t => new object[] { t });

    [Fact]
    public async Task Templates_of_another_organization_are_not_found()
    {
        DocumentTemplateModel mine;
        await using (var db = _host.Db(Org))
            mine = await Documents(db).CreateAsync(new CreateDocumentTemplateRequest { TemplateType = DocumentTemplateTypes.SalesInvoice, Name = "A" }, 1);

        await using var other = _host.Db(OtherOrg);
        var act = () => Documents(other).GetAsync(mine.Uuid);
        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task The_pre_A50_po_letterhead_is_copied_once_into_a_default_purchase_order_template()
    {
        _letterhead.Value = new LegacyLetterhead("Sunrise", "Karachi", null, null, null, null,
            "<p>Dear {{SupplierName}},</p>{{LineItemsTable}}{{SignatureBlock}}", "Thanks\nBye", "HBL 123", true, null, null, null, null);
        await using var db = _host.Db(Org);
        var svc = Documents(db);

        var first = await svc.ListAsync(DocumentTemplateTypes.PurchaseOrder, true, 1);
        var second = await svc.ListAsync(DocumentTemplateTypes.PurchaseOrder, true, 1);

        first.Should().ContainSingle();
        second.Should().ContainSingle("the copy is made once");
        var po = first[0];
        po.IsDefault.Should().BeTrue();
        po.BodyHtml.Should().BeNull("the PO keeps rendering its pre-A50 letter until the admin edits the template (REV50-12)");
        po.FooterHtml.Should().BeNull();
        po.PrimaryColor.Should().BeNull();
        TemplateSupport.ConvertLegacyBody("<p>Dear {{SupplierName}},</p>{{LineItemsTable}}{{SignatureBlock}}").Should().Be("<p>Dear {SupplierName},</p>{LineItems}{SignatureBlock}");
        po.ShowBankDetails.Should().BeTrue();
        po.BankDetailsText.Should().Be("HBL 123");
    }

    [Fact]
    public void Placeholders_list_the_common_and_type_tokens_and_mark_the_blocks()
    {
        var list = PlaceholderCatalog.ForDocument(DocumentTemplateTypes.SalesInvoice);
        list.Select(p => p.Token).Should().Contain(["{CompanyName}", "{CustomerName}", "{InvoiceNumber}", "{LineItems}", "{TaxSummary}", "{TotalAmount}", "{AmountInWords}", "{BankDetails}"]);
        list.Single(p => p.Token == "{LineItems}").Structural.Should().BeTrue();
        list.Select(p => p.Token).Should().OnlyHaveUniqueItems();
        PlaceholderCatalog.ForEmail(EmailTemplateTypes.InvoiceSent).Select(p => p.Token).Should().Contain(["{Message}", "{DueDate}", "{AmountDue}"]);
    }

    // ── Branding provider ──────────────────────────────────────────────────────

    [Fact]
    public async Task With_no_template_there_is_no_branding_so_the_renderer_keeps_its_look()
    {
        await using var db = _host.Db(Org);
        (await new DocumentBrandingProvider(db, Support(db)).GetAsync(DocumentTemplateTypes.SalesInvoice)).Should().BeNull();
    }

    [Fact]
    public async Task The_default_active_template_brands_with_its_logo_and_the_letterheads_company()
    {
        _letterhead.Value = new LegacyLetterhead("Sunrise Electricals", "Karachi", "+92", "a@b.com", "NTN-1", null, null, null, null, true, null, null, null, null);
        var logo = Guid.NewGuid();
        _assets.Files[logo] = new DocumentAsset([9, 9], "image/png", "/x.png");
        await using var db = _host.Db(Org);
        await Documents(db).CreateAsync(new CreateDocumentTemplateRequest
        {
            TemplateType = DocumentTemplateTypes.SalesInvoice, Name = "A", PrimaryColor = "#1F4E79", LogoAttachmentUuid = logo,
            ShowBankDetails = true, BankDetailsText = "HBL", TermsAndConditions = "T&C"
        }, 1);

        var b = await new DocumentBrandingProvider(db, Support(db)).GetAsync(DocumentTemplateTypes.SalesInvoice);

        b.Should().NotBeNull();
        b!.PrimaryColor.Should().Be("#1F4E79");
        b.LogoBytes.Should().Equal(9, 9);
        b.CompanyName.Should().Be("Sunrise Electricals");
        b.CompanyTaxId.Should().Be("NTN-1");
        b.BankDetailsText.Should().Be("HBL");
        (await new DocumentBrandingProvider(db, Support(db)).GetAsync(DocumentTemplateTypes.Quotation)).Should().BeNull("only that type has a template");
    }

    // ── Seeders ───────────────────────────────────────────────────────────────

    [Fact]
    public async Task Doc_templates_seed_one_default_per_type_and_a_rerun_creates_nothing()
    {
        await using var db = _host.Db(Org);
        var seeder = new DocumentTemplatesSetupSeeder(db, Support(db));
        seeder.ValidatePayload(CoreTestHost.Json(DocPack)).Should().BeEmpty();

        var first = await seeder.ApplyAsync(CoreTestHost.Json(DocPack), new SetupSeedContext { UserId = 1 });
        var again = await seeder.ApplyAsync(CoreTestHost.Json(DocPack), new SetupSeedContext { UserId = 1 });

        first.Created.Should().Be(6);
        first.Seeded.Select(s => s.NaturalKey).Should().BeEquivalentTo(DocumentTemplateTypes.All);
        again.Created.Should().Be(0);
        again.Skipped.Should().Be(6);
        (await db.DocumentTemplates.CountAsync(t => t.OrganizationId == Org && t.IsDefault && t.IsSeeded)).Should().Be(6);
    }

    [Fact]
    public async Task Doc_template_status_sees_a_modified_and_a_missing_template()
    {
        await using var db = _host.Db(Org);
        var seeder = new DocumentTemplatesSetupSeeder(db, Support(db));
        var applied = await seeder.ApplyAsync(CoreTestHost.Json(DocPack), new SetupSeedContext());

        var invoice = await db.DocumentTemplates.SingleAsync(t => t.TemplateType == DocumentTemplateTypes.SalesInvoice);
        invoice.Name = "Changed";
        db.DocumentTemplates.Remove(await db.DocumentTemplates.SingleAsync(t => t.TemplateType == DocumentTemplateTypes.Quotation));
        await db.SaveChangesAsync();

        var status = await seeder.GetStatusAsync(new SetupSeedContext { AlreadySeeded = applied.Seeded });
        status.ModifiedKeys.Should().Equal(DocumentTemplateTypes.SalesInvoice);
        status.MissingKeys.Should().Equal(DocumentTemplateTypes.Quotation);

        var overwritten = await seeder.ResetAsync(CoreTestHost.Json(DocPack), SetupResetMode.Overwrite, new SetupSeedContext { AlreadySeeded = applied.Seeded });
        overwritten.Seeded.Select(s => s.NaturalKey).Should().Contain([DocumentTemplateTypes.SalesInvoice, DocumentTemplateTypes.Quotation]);
        (await db.DocumentTemplates.SingleAsync(t => t.TemplateType == DocumentTemplateTypes.SalesInvoice)).Name.Should().Be("Standard Sales Invoice");
    }

    [Fact]
    public async Task An_org_with_a_saved_po_letterhead_gets_it_as_its_purchase_order_template()
    {
        _letterhead.Value = new LegacyLetterhead("Sunrise", null, null, null, null, null, "<p>{{PoNumber}}</p>", null, null, true, null, null, null, null);
        await using var db = _host.Db(Org);
        await new DocumentTemplatesSetupSeeder(db, Support(db)).ApplyAsync(CoreTestHost.Json(DocPack), new SetupSeedContext());

        var po = await db.DocumentTemplates.SingleAsync(t => t.TemplateType == DocumentTemplateTypes.PurchaseOrder);
        po.BodyHtml.Should().BeNull();
        po.Name.Should().Be("Purchase Order (from PO template)");
        po.IsSeeded.Should().BeTrue();
    }

    [Fact]
    public async Task Email_templates_seed_every_type_in_the_pack_including_payslip_and_reject_a_subject_with_a_line_break()
    {
        await using var db = _host.Db(Org);
        var seeder = new EmailTemplatesSetupSeeder(db, Support(db));
        (await seeder.ApplyAsync(CoreTestHost.Json(EmailPack), new SetupSeedContext())).Created.Should().Be(3);
        (await db.EmailTemplates.AnyAsync(t => t.TemplateType == EmailTemplateTypes.PayslipSent && t.IsDefault)).Should().BeTrue();

        seeder.ValidatePayload(CoreTestHost.Json("""{ "templates": [ { "templateType": "InvoiceSent", "name": "x", "subjectTemplate": "a\nb", "bodyHtml": "b" } ] }"""))
              .Should().ContainSingle(e => e.Contains("line breaks"));
        seeder.ValidatePayload(CoreTestHost.Json("""{ "templates": [ { "templateType": "Nope", "name": "x", "subjectTemplate": "a", "bodyHtml": "b" } ] }"""))
              .Should().ContainSingle(e => e.Contains("unknown type"));
    }

    // ── Email templates ────────────────────────────────────────────────────────

    [Fact]
    public async Task Send_test_renders_sample_values_and_sends_through_the_sender_with_a_test_subject()
    {
        await using var db = _host.Db(Org);
        var svc = Emails(db);
        var t = await svc.CreateAsync(new CreateEmailTemplateRequest
        {
            TemplateType = EmailTemplateTypes.InvoiceSent, Name = "I", SubjectTemplate = "Invoice {InvoiceNumber}", BodyHtml = "<p>Dear {CustomerName}, {Unknown}</p>"
        }, 1);

        var result = await svc.SendTestAsync(t.Uuid, "me@example.com");

        result.Sent.Should().BeTrue();
        result.Subject.Should().Be("[TEST] Invoice SINV-20260920-0001");
        _sender.Sent.Should().ContainSingle();
        _sender.Sent[0].To.Should().Be("me@example.com");
        _sender.Sent[0].Body.Should().Be("<p>Dear Acme Traders Ltd, {Unknown}</p>");
    }

    [Fact]
    public async Task A_failed_test_send_is_reported_not_thrown_and_a_bad_address_is_refused()
    {
        await using var db = _host.Db(Org);
        var svc = Emails(db);
        var t = await svc.CreateAsync(new CreateEmailTemplateRequest { TemplateType = EmailTemplateTypes.WelcomeEmail, Name = "W", SubjectTemplate = "Hi", BodyHtml = "Hi" }, 1);

        _sender.FailWith = "SMTP down";
        var failed = await svc.SendTestAsync(t.Uuid, "me@example.com");
        failed.Sent.Should().BeFalse();
        failed.Error.Should().Be("SMTP down");

        var act = () => svc.SendTestAsync(t.Uuid, "a@b.com; c@d.com");
        await act.Should().ThrowAsync<BadRequestException>();
    }

    [Fact]
    public async Task Email_set_default_leaves_one_and_reset_restores_the_built_in_text_without_a_pack()
    {
        await using var db = _host.Db(Org);
        var svc = Emails(db);
        var a = await svc.CreateAsync(new CreateEmailTemplateRequest { TemplateType = EmailTemplateTypes.QuotationSent, Name = "A", SubjectTemplate = "A", BodyHtml = "A" }, 1);
        var b = await svc.CreateAsync(new CreateEmailTemplateRequest { TemplateType = EmailTemplateTypes.QuotationSent, Name = "B", SubjectTemplate = "B", BodyHtml = "B" }, 1);
        await svc.SetDefaultAsync(b.Uuid, 1);
        (await svc.ListAsync(EmailTemplateTypes.QuotationSent, true)).Where(t => t.IsDefault).Select(t => t.Name).Should().Equal("B");

        var reset = await svc.ResetToDefaultAsync(EmailTemplateTypes.QuotationSent, 1);
        reset.SubjectTemplate.Should().Be("Quotation {QuotationNumber} from {CompanyName}");
        reset.IsDefault.Should().BeTrue();
        (await svc.GetAsync(a.Uuid)).IsDefault.Should().BeFalse();
    }

    [Fact]
    public async Task The_renderer_uses_the_orgs_default_template_and_answers_null_without_one()
    {
        await using var db = _host.Db(Org);
        var renderer = new EmailTemplateRenderer(db, Support(db));
        (await renderer.RenderAsync(EmailTemplateTypes.InvoiceSent, new Dictionary<string, string?>())).Should().BeNull();

        await Emails(db).CreateAsync(new CreateEmailTemplateRequest { TemplateType = EmailTemplateTypes.InvoiceSent, Name = "I", SubjectTemplate = "Inv {InvoiceNumber}", BodyHtml = "<p>{CustomerName}</p>" }, 1);
        var rendered = await renderer.RenderAsync(EmailTemplateTypes.InvoiceSent, new Dictionary<string, string?> { ["InvoiceNumber"] = "9", ["CustomerName"] = "<x>" });
        rendered!.Subject.Should().Be("Inv 9");
        rendered.BodyHtml.Should().Be("<p>&lt;x&gt;</p>");
    }

    // ── Welcome email (accept-invite, no ambient tenant) ───────────────────────────

    [Fact]
    public async Task The_welcome_email_uses_the_invited_orgs_template_without_an_ambient_tenant()
    {
        await using (var orgDb = _host.Db(Org))
            await new EmailTemplatesSetupSeeder(orgDb, Support(orgDb)).ApplyAsync(CoreTestHost.Json(EmailPack), new SetupSeedContext());

        await using var anonymous = _host.Db(Guid.Empty, superAdmin: true);
        var handler = new WelcomeEmailOnInviteAccepted(new EmailTemplateRenderer(anonymous, Support(anonymous)), _sender, new FakeOrgNames());

        await handler.OnInviteAcceptedAsync(new InviteAcceptedContext(Org, 7, "ali@example.com", "Ali", "Khan", "Sales", null, "https://app/auth/login"));

        _sender.Sent.Should().ContainSingle();
        _sender.Sent[0].Subject.Should().Be("Welcome to Sunrise Electricals");
        _sender.Sent[0].Body.Should().Contain("Hello Ali").And.Contain("https://app/auth/login");
    }

    [Fact]
    public async Task Without_a_template_the_welcome_email_is_the_built_in_text()
    {
        await using var anonymous = _host.Db(Guid.Empty, superAdmin: true);
        var handler = new WelcomeEmailOnInviteAccepted(new EmailTemplateRenderer(anonymous, Support(anonymous)), _sender, new FakeOrgNames());

        await handler.OnInviteAcceptedAsync(new InviteAcceptedContext(OtherOrg, 7, "ali@example.com", "Ali", null, "Sales"));

        _sender.Sent.Should().ContainSingle();
        _sender.Sent[0].Subject.Should().Be("Welcome to Sunrise Electricals");
    }
}
