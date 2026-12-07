using System.Text.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using SMS.Modules.Logistics.Data;
using SMS.Modules.Logistics.Domain;
using SMS.Modules.Logistics.Onboarding;
using SMS.Modules.Logistics.Services;
using SMS.Shared.Common;
using SMS.Shared.Onboarding;
using Xunit;

namespace SMS.Modules.Logistics.Tests;

// A50 D-19 / D-57 — DOC_NUMBERING: the formats table, the seeder and the generator mapping.
public class NumberingSetupSeederTests
{
    private static JsonElement P(string json) => JsonDocument.Parse(json).RootElement;

    private static readonly JsonElement Pack = P("""
        { "sequences": [
            { "documentType": "PurchaseOrder", "defaultPrefix": "PO", "prefix": "PUR", "pattern": "PUR-{YYYY}-{NNNNN}", "sharedGenerator": true },
            { "documentType": "SaleOrder", "prefix": "SO", "startNumber": 100 },
            { "documentType": "SalesInvoice", "defaultPrefix": "SINV", "prefix": "INV", "sharedGenerator": false }
        ] }
        """);

    private static SetupSeedContext Ctx(IReadOnlyList<SeededRecordRef>? s = null) => new() { AlreadySeeded = s ?? [] };

    private static NumberingSetupSeeder Seeder(LogisticsDbContext db, Guid org) => new(db, new StaticTenantContext { OrganizationId = org });
    private static DocumentNumberGenerator Generator(LogisticsDbContext db, Guid org) => new(db, new StaticTenantContext { OrganizationId = org });

    [Fact]
    public async Task Apply_stores_every_entry_and_only_shared_generator_documents_are_live()
    {
        var (db, tenant, _) = LogisticsTestDb.New();
        var result = await Seeder(db, tenant.OrganizationId).ApplyAsync(Pack, Ctx());

        result.Created.Should().Be(3);
        var rows = db.DocumentNumberFormats.IgnoreQueryFilters().ToList();
        rows.Single(r => r.DocumentType == "PurchaseOrder").Should().Match<DocumentNumberFormat>(r => r.IsApplied && r.DefaultPrefix == "PO" && r.Prefix == "PUR");
        rows.Single(r => r.DocumentType == "SalesInvoice").IsApplied.Should().BeFalse();
        result.Warnings.Should().Contain(w => w.StartsWith("SalesInvoice") && w.Contains("R-3"));
        result.Warnings.Should().Contain(w => w.StartsWith("SaleOrder") && w.Contains("startNumber"));

        var again = await Seeder(db, tenant.OrganizationId).ApplyAsync(Pack, Ctx(result.Seeded));
        again.Created.Should().Be(0);
        db.DocumentNumberFormats.IgnoreQueryFilters().Count().Should().Be(3);
    }

    [Fact]
    public async Task The_generator_uses_the_organizations_prefix_and_keeps_year_and_padding()
    {
        var (db, tenant, _) = LogisticsTestDb.New();
        await Seeder(db, tenant.OrganizationId).ApplyAsync(Pack, Ctx());
        var when = new DateTime(2026, 3, 1);

        (await Generator(db, tenant.OrganizationId).NextAsync("PO", when)).Should().Be("PUR-2026-00001");
        (await Generator(db, tenant.OrganizationId).NextAsync("po", when)).Should().Be("PUR-2026-00002");
        (await Generator(db, tenant.OrganizationId).NextAsync("DLV", when)).Should().Be("DLV-2026-00001", "no format = unchanged");
    }

    [Fact]
    public async Task An_inert_format_does_not_change_numbers_and_another_organization_is_unaffected()
    {
        var (db, tenant, name) = LogisticsTestDb.New();
        db.DocumentNumberFormats.Add(new DocumentNumberFormat { OrganizationId = tenant.OrganizationId, DocumentType = "X", DefaultPrefix = "SINV", Prefix = "INV", IsApplied = false });
        await Seeder(db, tenant.OrganizationId).ApplyAsync(Pack, Ctx());
        var when = new DateTime(2026, 3, 1);

        (await Generator(db, tenant.OrganizationId).NextAsync("SINV", when)).Should().Be("SINV-2026-00001");

        var other = Guid.NewGuid();
        await using var dbB = LogisticsTestDb.OpenAs(name, other);
        (await Generator(dbB, other).NextAsync("PO", when)).Should().Be("PO-2026-00001");
    }

    [Fact]
    public async Task Switching_prefix_back_resumes_the_old_counter_so_no_number_is_reissued()
    {
        var (db, tenant, _) = LogisticsTestDb.New();
        var org = tenant.OrganizationId;
        var when = new DateTime(2026, 5, 1);
        (await Generator(db, org).NextAsync("PO", when)).Should().Be("PO-2026-00001");

        var applied = await Seeder(db, org).ApplyAsync(Pack, Ctx());
        (await Generator(db, org).NextAsync("PO", when)).Should().Be("PUR-2026-00001");

        await Seeder(db, org).ResetAsync(P("""{ "sequences": [] }"""), SetupResetMode.Full, Ctx(applied.Seeded));
        (await Generator(db, org).NextAsync("PO", when)).Should().Be("PO-2026-00002");
    }

    [Fact]
    public async Task Overwrite_restores_an_edited_prefix_and_a_custom_format_is_kept()
    {
        var (db, tenant, _) = LogisticsTestDb.New();
        var org = tenant.OrganizationId;
        db.DocumentNumberFormats.Add(new DocumentNumberFormat { OrganizationId = org, DocumentType = "SaleOrder", DefaultPrefix = "SO", Prefix = "ORD", IsApplied = true });
        db.SaveChanges();

        var applied = await Seeder(db, org).ApplyAsync(Pack, Ctx());
        applied.Seeded.Should().NotContain(s => s.NaturalKey == "SaleOrder");
        db.DocumentNumberFormats.IgnoreQueryFilters().Single(f => f.DocumentType == "SaleOrder").Prefix.Should().Be("ORD");

        db.DocumentNumberFormats.IgnoreQueryFilters().Single(f => f.DocumentType == "PurchaseOrder").Prefix = "BUY";
        db.SaveChanges();
        (await Seeder(db, org).GetStatusAsync(Ctx(applied.Seeded))).ModifiedKeys.Should().Equal("PurchaseOrder");

        await Seeder(db, org).ResetAsync(Pack, SetupResetMode.Overwrite, Ctx(applied.Seeded));
        db.DocumentNumberFormats.IgnoreQueryFilters().Single(f => f.DocumentType == "PurchaseOrder").Prefix.Should().Be("PUR");
        (await Seeder(db, org).CheckReferencesAsync(Ctx(applied.Seeded))).ReferencedCount.Should().Be(0);
    }

    [Theory]
    [InlineData("SO")]   // another live document's default prefix
    [InlineData("JE")]   // reserved: journal entries (REV50-5)
    public async Task A_prefix_that_would_share_another_counter_is_refused(string prefix)
    {
        var (db, tenant, _) = LogisticsTestDb.New();
        var payload = P($$"""{ "sequences": [ { "documentType": "PurchaseOrder", "prefix": "{{prefix}}" } ] }""");
        var seeder = Seeder(db, tenant.OrganizationId);

        seeder.ValidatePayload(payload).Should().ContainSingle();
        var result = await seeder.ApplyAsync(payload, Ctx());
        result.Created.Should().Be(0);
        db.DocumentNumberFormats.IgnoreQueryFilters().Should().BeEmpty();
    }

    [Fact]
    public void Validation_rejects_bad_prefixes_and_duplicates()
    {
        var (db, tenant, _) = LogisticsTestDb.New();
        Seeder(db, tenant.OrganizationId).ValidatePayload(Pack).Should().BeEmpty();
        Seeder(db, tenant.OrganizationId).ValidatePayload(P("""
            { "sequences": [ { "documentType": "PurchaseOrder", "prefix": "po-x" }, { "documentType": "Lead", "prefix": "A" }, { "documentType": "lead", "prefix": "B" } ] }
            """)).Should().HaveCount(2);
    }

    [Fact]
    public void The_migration_is_guarded_sql_that_creates_only_the_formats_table()
    {
        using var db = new LogisticsDbContext(new DbContextOptionsBuilder<LogisticsDbContext>()
            .UseSqlServer("Server=none;Database=none;Trusted_Connection=True;").Options, new StaticTenantContext());
        var assembly = db.GetService<IMigrationsAssembly>();
        var type = assembly.Migrations.Single(m => m.Key.EndsWith("_A50_DocumentNumberFormats")).Value;
        var migration = assembly.CreateMigration(type, "Microsoft.EntityFrameworkCore.SqlServer");

        var up = migration.UpOperations;
        up.Should().OnlyContain(o => o is Microsoft.EntityFrameworkCore.Migrations.Operations.SqlOperation);
        var sql = up.Cast<Microsoft.EntityFrameworkCore.Migrations.Operations.SqlOperation>().Select(o => o.Sql).ToList();
        sql.Should().OnlyContain(s => s.TrimStart().StartsWith("IF "));
        sql.Should().NotContain(s => s.Contains("INSERT", StringComparison.OrdinalIgnoreCase));
        string.Join("\n", sql).Should().Contain("[logistics].[document_number_formats]").And.Contain("CREATE UNIQUE INDEX");
    }
}
