using System.Text.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Moq;
using SMS.Modules.Auth.Data;
using SMS.Modules.Auth.Domain;
using SMS.Modules.Auth.Onboarding;
using SMS.Shared.Common;
using SMS.Shared.Onboarding;
using Xunit;

namespace SMS.Modules.Auth.Tests.Onboarding;

// A50 D-20 / D-55 — the ROLES category seeder.
public class RoleSetupSeederTests
{
    private static readonly string[] PermissionSeed =
        ["PO_VIEW", "PO_CREATE", "SALE_ORDER_VIEW", "INVENTORY_VIEW", "CURRENCY_VIEW", "CURRENCY_RATE_VIEW",
         "PLATFORM_SUPER_ADMIN", "SYSTEM_CONFIGURE", "REPORT_VIEW"];

    private sealed class Bed
    {
        public required string DbName;
        public required Guid Org;
        public required AuthDbContext Db;
        public required RoleSetupSeeder Seeder;
    }

    private static Bed New(string? dbName = null, Guid? org = null, params string[] disabledModules)
    {
        dbName ??= Guid.NewGuid().ToString();
        var o = org ?? Guid.NewGuid();
        var db = new AuthDbContext(new DbContextOptionsBuilder<AuthDbContext>().UseInMemoryDatabase(dbName).Options,
            new StaticTenantContext { OrganizationId = o });
        if (!db.Permissions.IgnoreQueryFilters().Any())
        {
            var id = 1;
            foreach (var code in PermissionSeed)
                db.Permissions.Add(new Permission { PermissionID = id++, Code = code, Name = code });
            db.Roles.Add(new Role { RoleID = (int)EnumRole.OrgAdmin, Name = "Organization Admin", RoleCode = "ORG_ADMIN", IsGlobal = true });
            db.Roles.Add(new Role { RoleID = (int)EnumRole.ProcurementManager, Name = "Procurement Manager", RoleCode = "PROCUREMENT_MANAGER", IsGlobal = true });
            db.SaveChanges();
        }
        var gate = new Mock<IModuleGate>();
        gate.Setup(g => g.IsEnabledAsync(It.IsAny<Guid>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid _, string code, CancellationToken _) => !disabledModules.Contains(code));
        return new Bed { DbName = dbName, Org = o, Db = db, Seeder = new RoleSetupSeeder(db, new StaticTenantContext { OrganizationId = o }, gate.Object) };
    }

    private static JsonElement Payload(string json) => JsonDocument.Parse(json).RootElement;

    private static readonly JsonElement Pack = Payload("""
        { "roles": [
            { "code": "ORG_ADMIN", "name": "Organization Admin", "permissions": ["ALL"], "requiredModules": [] },
            { "code": "BUYER", "name": "Buyer", "permissions": ["PO_VIEW", "PO_CREATE", "INVENTORY_VIEW", "NOT_A_CODE"], "requiredModules": ["MODULE_DEMAND"] },
            { "code": "STOREKEEPER", "name": "Storekeeper", "permissions": ["INVENTORY_VIEW"], "requiredModules": ["MODULE_INVENTORY"] },
            { "code": "EVERYTHING", "name": "Everything", "permissions": ["ALL"], "requiredModules": [] }
        ] }
        """);

    private static SetupSeedContext Ctx(IReadOnlyList<SeededRecordRef>? seeded = null) => new() { AlreadySeeded = seeded ?? [] };

    private static List<string> Grants(AuthDbContext db, int roleId) =>
        (from rp in db.RolePermissions.IgnoreQueryFilters()
         join p in db.Permissions on rp.PermissionID equals p.PermissionID
         where rp.RoleID == roleId && rp.IsAllowed
         select p.Code).ToList();

    [Fact]
    public async Task A_global_role_is_reused_not_copied_and_never_edited()
    {
        var bed = New(disabledModules: "MODULE_INVENTORY");
        var result = await bed.Seeder.ApplyAsync(Pack, Ctx());

        var orgAdmin = result.Seeded.Single(s => s.NaturalKey == "ORG_ADMIN");
        orgAdmin.Reused.Should().BeTrue();
        orgAdmin.EntityRef.Should().Be(((int)EnumRole.OrgAdmin).ToString());
        bed.Db.Roles.IgnoreQueryFilters().Count(r => r.RoleCode == "ORG_ADMIN").Should().Be(1);
        Grants(bed.Db, (int)EnumRole.OrgAdmin).Should().BeEmpty("a global role's grants are never touched");
    }

    [Fact]
    public async Task A_new_code_becomes_an_org_owned_custom_role_with_permissions_filtered_by_enabled_modules()
    {
        var bed = New(disabledModules: "MODULE_INVENTORY");
        var result = await bed.Seeder.ApplyAsync(Pack, Ctx());

        var buyer = bed.Db.Roles.IgnoreQueryFilters().Single(r => r.RoleCode == "BUYER");
        buyer.IsGlobal.Should().BeFalse();
        buyer.OrganizationId.Should().Be(bed.Org);
        // 071 — INVENTORY_VIEW belongs to MODULE_INVENTORY, which is off; the every-role currency codes are added.
        Grants(bed.Db, buyer.RoleID).Should().BeEquivalentTo(["PO_CREATE", "PO_VIEW", "CURRENCY_VIEW", "CURRENCY_RATE_VIEW"]);
        result.Warnings.Should().Contain(w => w.Contains("NOT_A_CODE"));
        result.Seeded.Single(s => s.NaturalKey == "BUYER").Reused.Should().BeFalse();
    }

    [Fact]
    public async Task A_role_whose_required_module_is_off_is_not_created()
    {
        var bed = New(disabledModules: "MODULE_INVENTORY");
        var result = await bed.Seeder.ApplyAsync(Pack, Ctx());

        bed.Db.Roles.IgnoreQueryFilters().Any(r => r.RoleCode == "STOREKEEPER").Should().BeFalse();
        result.Warnings.Should().Contain(w => w.StartsWith("STOREKEEPER") && w.Contains("MODULE_INVENTORY"));
    }

    [Fact]
    public async Task ALL_never_grants_the_platform_only_permissions()
    {
        var bed = New();
        await bed.Seeder.ApplyAsync(Pack, Ctx());

        var everything = bed.Db.Roles.IgnoreQueryFilters().Single(r => r.RoleCode == "EVERYTHING");
        Grants(bed.Db, everything.RoleID).Should().Contain("PO_VIEW").And.NotContain("PLATFORM_SUPER_ADMIN").And.NotContain("SYSTEM_CONFIGURE");
    }

    [Fact]
    public async Task A_second_apply_creates_nothing()
    {
        var bed = New();
        var first = await bed.Seeder.ApplyAsync(Pack, Ctx());
        var second = await bed.Seeder.ApplyAsync(Pack, Ctx(first.Seeded));

        first.Created.Should().Be(3);
        second.Created.Should().Be(0);
        second.Seeded.Select(s => s.NaturalKey).Should().BeEquivalentTo(first.Seeded.Select(s => s.NaturalKey));
        bed.Db.Roles.IgnoreQueryFilters().Count(r => !r.IsGlobal).Should().Be(3);
    }

    [Fact]
    public async Task A_role_the_organization_already_has_with_that_code_is_left_alone()
    {
        var bed = New();
        bed.Db.Roles.Add(new Role { RoleID = 50, Name = "Our buyers", RoleCode = "BUYER", IsGlobal = false, OrganizationId = bed.Org });
        bed.Db.SaveChanges();

        var result = await bed.Seeder.ApplyAsync(Pack, Ctx());

        bed.Db.Roles.IgnoreQueryFilters().Single(r => r.RoleCode == "BUYER").Name.Should().Be("Our buyers");
        result.Seeded.Should().NotContain(s => s.NaturalKey == "BUYER", "a custom role gets no provenance");
    }

    [Fact]
    public async Task Each_organization_gets_its_own_role_and_never_sees_the_others()
    {
        var a = New();
        await a.Seeder.ApplyAsync(Pack, Ctx());
        var b = New(a.DbName);
        await b.Seeder.ApplyAsync(Pack, Ctx());

        var buyers = a.Db.Roles.IgnoreQueryFilters().Where(r => r.RoleCode == "BUYER").ToList();
        buyers.Should().HaveCount(2);
        buyers.Select(r => r.OrganizationId).Should().BeEquivalentTo(new Guid?[] { a.Org, b.Org });
        buyers.Select(r => r.RoleID).Should().OnlyHaveUniqueItems();
    }

    [Fact]
    public async Task Full_reset_deletes_seeded_roles_no_user_holds_and_keeps_held_ones()
    {
        var bed = New();
        var applied = await bed.Seeder.ApplyAsync(Pack, Ctx());
        var buyerId = int.Parse(applied.Seeded.Single(s => s.NaturalKey == "BUYER").EntityRef);
        var everythingId = int.Parse(applied.Seeded.Single(s => s.NaturalKey == "EVERYTHING").EntityRef);
        bed.Db.UserAccounts.Add(new UserAccount { Email = "u@x.test", FirstName = "U", RoleID = buyerId, OrganizationId = bed.Org, Password = "x" });
        bed.Db.SaveChanges();

        var refs = await bed.Seeder.CheckReferencesAsync(Ctx(applied.Seeded));
        refs.ReferencedKeys.Should().BeEquivalentTo(["BUYER"]);

        var reset = await bed.Seeder.ResetAsync(Payload("""{ "roles": [] }"""), SetupResetMode.Full, Ctx(applied.Seeded));

        bed.Db.Roles.IgnoreQueryFilters().Any(r => r.RoleID == buyerId).Should().BeTrue("a user holds it");
        bed.Db.Roles.IgnoreQueryFilters().Any(r => r.RoleID == everythingId).Should().BeFalse();
        bed.Db.RolePermissions.IgnoreQueryFilters().Any(rp => rp.RoleID == everythingId).Should().BeFalse();
        bed.Db.Roles.IgnoreQueryFilters().Any(r => r.RoleCode == "ORG_ADMIN").Should().BeTrue("global roles are never deleted");
        reset.RemovedKeys.Should().Contain("EVERYTHING").And.NotContain("BUYER").And.NotContain("ORG_ADMIN");
        reset.Warnings.Should().Contain(w => w.StartsWith("BUYER"));
    }

    [Fact]
    public async Task Overwrite_restores_a_seeded_roles_grants_and_status_reports_the_edit_first()
    {
        var bed = New();
        var applied = await bed.Seeder.ApplyAsync(Pack, Ctx());
        var buyerId = int.Parse(applied.Seeded.Single(s => s.NaturalKey == "BUYER").EntityRef);
        bed.Db.Roles.IgnoreQueryFilters().Single(r => r.RoleID == buyerId).Name = "Renamed";
        bed.Db.SaveChanges();

        (await bed.Seeder.GetStatusAsync(Ctx(applied.Seeded))).ModifiedKeys.Should().Equal("BUYER");

        var reset = await bed.Seeder.ResetAsync(Pack, SetupResetMode.Overwrite, Ctx(applied.Seeded));

        bed.Db.Roles.IgnoreQueryFilters().Single(r => r.RoleID == buyerId).Name.Should().Be("Buyer");
        (await bed.Seeder.GetStatusAsync(Ctx(reset.Seeded))).ModifiedKeys.Should().BeEmpty();
    }

    [Fact]
    public void An_invalid_payload_is_reported()
    {
        var bed = New();
        bed.Seeder.ValidatePayload(Payload("""{ "roles": [ { "code": "bad code", "name": "" }, { "code": "X", "name": "X" }, { "code": "X", "name": "Y" } ] }"""))
            .Should().HaveCount(3);
        bed.Seeder.ValidatePayload(Pack).Should().BeEmpty();
    }

    [Fact]
    public async Task Preview_counts_present_roles_and_warns_about_disabled_modules()
    {
        var bed = New(disabledModules: "MODULE_INVENTORY");
        var preview = await bed.Seeder.PreviewAsync(Pack, Ctx());

        preview.InPayload.Should().Be(4);
        preview.AlreadyPresent.Should().Be(1);
        preview.Warnings.Should().ContainSingle(w => w.StartsWith("STOREKEEPER"));
    }
}
