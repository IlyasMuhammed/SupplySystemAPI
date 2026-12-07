using FluentAssertions;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using SMS.Modules.Onboarding.Data;
using SMS.Modules.Onboarding.Domain;
using SMS.Modules.Onboarding.Services.Defaults;
using SMS.Shared.Common;
using Xunit;

namespace SMS.Modules.Onboarding.Tests.Core;

/// <summary>
/// A50 on real SQL Server (LocalDB only — never the shared Azure database): the guarded migration applied twice (the
/// second time with its history row removed, as on a drifted database), the D-6 LEGACY backfill, a database without the
/// tenant schema, and the built-in packs inserted by the startup seeder (every embedded pack passes its schema).
/// </summary>
[Trait("Category", "LocalDb")]
public sealed class LocalDbOnboardingMigrationTests : IDisposable
{
    private readonly string _dbName = "A50_OnbMigration_" + Guid.NewGuid().ToString("N")[..12];
    private readonly string _bareDbName = "A50_OnbBare_" + Guid.NewGuid().ToString("N")[..12];
    private static string Conn(string db) => $"Server=(localdb)\\MSSQLLocalDB;Database={db};Trusted_Connection=True;TrustServerCertificate=True";

    private OnboardingDbContext Db(string db) =>
        new(new DbContextOptionsBuilder<OnboardingDbContext>().UseSqlServer(Conn(db)).Options, new StaticTenantContext { IsSuperAdmin = true });

    private static async Task ExecAsync(string db, string sql)
    {
        await using var c = new SqlConnection(Conn(db));
        await c.OpenAsync();
        await using var cmd = new SqlCommand(sql, c);
        await cmd.ExecuteNonQueryAsync();
    }

    private static async Task<int> CountAsync(string db, string sql)
    {
        await using var c = new SqlConnection(Conn(db));
        await c.OpenAsync();
        await using var cmd = new SqlCommand(sql, c);
        return Convert.ToInt32(await cmd.ExecuteScalarAsync());
    }

    [Fact]
    public async Task Migration_is_idempotent_backfills_legacy_orgs_and_packs_seed_once()
    {
        await ExecAsync("master", $"CREATE DATABASE [{_dbName}]");
        var legacy1 = Guid.NewGuid();
        var legacy2 = Guid.NewGuid();
        await ExecAsync(_dbName, "CREATE SCHEMA [tenant];");
        await ExecAsync(_dbName, $"""
            CREATE TABLE [tenant].[Organizations] ([Id] uniqueidentifier NOT NULL PRIMARY KEY, [Name] nvarchar(200) NOT NULL);
            INSERT INTO [tenant].[Organizations] VALUES ('{legacy1}', N'Legacy one'), ('{legacy2}', N'Legacy two');
            """);

        await using (var db = Db(_dbName)) await db.Database.MigrateAsync();
        (await CountAsync(_dbName, "SELECT COUNT(*) FROM [onboarding].[OrganizationSetups] WHERE [SetupStatus] = 'Completed' AND [Note] = 'LEGACY'"))
            .Should().Be(2);

        // A drifted database: the tables exist but the history row does not — Up runs again and must not fail or duplicate.
        await ExecAsync(_dbName, """
            IF OBJECT_ID(N'[onboarding].[__EFMigrationsHistory]', N'U') IS NOT NULL DELETE FROM [onboarding].[__EFMigrationsHistory] WHERE [MigrationId] LIKE '%A50_OnboardingInitial';
            IF OBJECT_ID(N'[dbo].[__EFMigrationsHistory]', N'U') IS NOT NULL DELETE FROM [dbo].[__EFMigrationsHistory] WHERE [MigrationId] LIKE '%A50_OnboardingInitial';
            """);
        await using (var db = Db(_dbName)) await db.Database.MigrateAsync();
        await using (var db = Db(_dbName)) await db.Database.MigrateAsync();

        (await CountAsync(_dbName, "SELECT COUNT(*) FROM [onboarding].[OrganizationSetups]")).Should().Be(2);
        (await CountAsync(_dbName, "SELECT COUNT(*) FROM sys.indexes WHERE name = 'UQ_SD_Key'")).Should().Be(1);
        (await CountAsync(_dbName, "SELECT COUNT(*) FROM sys.check_constraints WHERE name = 'CK_OrganizationSetups_Status'")).Should().Be(1);

        // The CHECK and the unique key hold on SQL Server.
        var badStatus = () => ExecAsync(_dbName, $"UPDATE [onboarding].[OrganizationSetups] SET [SetupStatus] = 'Bogus' WHERE [OrganizationId] = '{legacy1}'");
        await badStatus.Should().ThrowAsync<SqlException>();

        // Built-in packs (DATA): every embedded pack passes its schema and is inserted once; a second run adds nothing.
        var catalog = new PackCatalog();
        catalog.Packs.Should().NotBeEmpty();
        await using (var db = Db(_dbName))
        {
            var seeder = new SetupPackSeeder(db, catalog, new SetupPayloadValidator(catalog, []));
            (await seeder.SeedAsync()).Should().Be(catalog.Packs.Count);
        }
        await using (var db = Db(_dbName))
            (await new SetupPackSeeder(db, catalog, new SetupPayloadValidator(catalog, [])).SeedAsync()).Should().Be(0);

        await using (var db = Db(_dbName))
        {
            var dup = new SetupDefault { CountryCode = "PK", IndustryType = "Trading", DataCategory = "COA", DisplayName = "dup", DataPayload = "{}" };
            db.SetupDefaults.Add(dup);
            await FluentActions.Invoking(() => db.SaveChangesAsync()).Should().ThrowAsync<DbUpdateException>("UQ_SD_Key (task 011 on SQL Server)");
        }
    }

    [Fact]
    public async Task Migration_without_the_tenant_schema_creates_tables_and_backfills_nothing()
    {
        await ExecAsync("master", $"CREATE DATABASE [{_bareDbName}]");
        await using (var db = Db(_bareDbName)) await db.Database.MigrateAsync();
        (await CountAsync(_bareDbName, "SELECT COUNT(*) FROM [onboarding].[OrganizationSetups]")).Should().Be(0);
        (await CountAsync(_bareDbName, "SELECT COUNT(*) FROM sys.tables WHERE schema_id = SCHEMA_ID('onboarding') AND name <> '__EFMigrationsHistory'")).Should().Be(11); // A50's nine + A51 Industries and CountryIndustries
    }

    [Fact]
    public async Task A51_industries_migration_is_guarded_seeds_once_and_enforces_both_unique_keys_on_SQL_Server()
    {
        await ExecAsync("master", $"CREATE DATABASE [{_dbName}]");
        await using (var db = Db(_dbName)) await db.Database.MigrateAsync();
        // Drifted database: the tables exist, the history row does not.
        await ExecAsync(_dbName, """
            IF OBJECT_ID(N'[onboarding].[__EFMigrationsHistory]', N'U') IS NOT NULL DELETE FROM [onboarding].[__EFMigrationsHistory] WHERE [MigrationId] LIKE '%A51_Industries';
            IF OBJECT_ID(N'[dbo].[__EFMigrationsHistory]', N'U') IS NOT NULL DELETE FROM [dbo].[__EFMigrationsHistory] WHERE [MigrationId] LIKE '%A51_Industries';
            """);
        await using (var db = Db(_dbName)) await db.Database.MigrateAsync();

        await using (var db = Db(_dbName)) (await new SMS.Modules.Onboarding.Services.IndustrySeeder(db).SeedAsync()).Should().Be(12);
        await using (var db = Db(_dbName)) (await new SMS.Modules.Onboarding.Services.IndustrySeeder(db).SeedAsync()).Should().Be(0);
        (await CountAsync(_dbName, "SELECT COUNT(*) FROM [onboarding].[Industries]")).Should().Be(4);
        (await CountAsync(_dbName, "SELECT COUNT(*) FROM [onboarding].[CountryIndustries]")).Should().Be(8);
        (await CountAsync(_dbName, "SELECT COUNT(*) FROM sys.indexes WHERE name IN ('UQ_Industries_Code','UQ_CountryIndustries_Key')")).Should().Be(2);

        await FluentActions.Invoking(() => ExecAsync(_dbName, "INSERT INTO [onboarding].[Industries] ([Code],[Name],[IsActive],[SortOrder],[CreatedAt],[ModifiedAt]) VALUES ('TRADING','x',1,0,SYSUTCDATETIME(),SYSUTCDATETIME())"))
            .Should().ThrowAsync<SqlException>();
        await FluentActions.Invoking(() => ExecAsync(_dbName, "INSERT INTO [onboarding].[CountryIndustries] ([CountryCode],[IndustryCode],[IsActive],[CreatedAt]) VALUES ('PK','TRADING',1,SYSUTCDATETIME())"))
            .Should().ThrowAsync<SqlException>();
    }

    /// <summary>A51 P5 — resolution must not depend on the database collation: on a case-sensitive database the exact pack is still found.</summary>
    [Fact]
    public async Task Resolution_finds_the_exact_pack_on_a_case_sensitive_collation_for_new_and_legacy_rows()
    {
        await ExecAsync("master", $"CREATE DATABASE [{_dbName}] COLLATE Latin1_General_CS_AS");
        await using (var db = Db(_dbName)) await db.Database.MigrateAsync();
        var catalog = new PackCatalog();
        await using (var db = Db(_dbName)) await new SetupPackSeeder(db, catalog, new SetupPayloadValidator(catalog, [])).SeedAsync();

        // Prove the database really is case sensitive, then turn one seeded row into a pre-A51 title-case one.
        (await CountAsync(_dbName, "SELECT COUNT(*) FROM [onboarding].[SetupDefaults] WHERE [IndustryType] = 'trading'")).Should().Be(0);
        (await CountAsync(_dbName, "SELECT COUNT(*) FROM [onboarding].[SetupDefaults] WHERE [IndustryType] = 'TRADING'")).Should().BeGreaterThan(0);
        await ExecAsync(_dbName, "UPDATE [onboarding].[SetupDefaults] SET [IndustryType] = 'Trading' WHERE [CountryCode] = 'PK' AND [DataCategory] = 'UOM' AND [IndustryType] = 'TRADING'");

        await using var read = Db(_dbName);
        var svc = new SetupDefaultsService(read, new SetupPayloadValidator(catalog, []));
        foreach (var asked in new[] { "TRADING", "trading", "Trading" })
        {
            var coa = await svc.ResolveAsync("pk", asked, "coa");
            (coa?.Country, coa?.Industry, coa?.Row.IsSystemPack).Should().Be(("PK", "TRADING", true), asked);
            var legacy = await svc.ResolveAsync("PK", asked, "UOM");
            legacy!.Industry.Should().Be("TRADING", asked);
            legacy.Row.IndustryType.Should().Be("Trading", "the legacy row is found, not skipped for GLOBAL");
        }
        var manufacturing = await svc.ResolveAsync("PK", "Manufacturing", "COA");
        (manufacturing!.Country, manufacturing.Industry).Should().Be(("PK", "MANUFACTURING"));
        (await svc.ListAsync("PK", "trading", "UOM", null)).Should().ContainSingle();
        (await svc.ResolveAllAsync("PK", "retail"))["WAREHOUSE"]!.Industry.Should().Be("RETAIL");

        // A second startup seed adds nothing even though 'Trading' and 'TRADING' would be distinct keys under this collation.
        await using (var db = Db(_dbName)) (await new SetupPackSeeder(db, catalog, new SetupPayloadValidator(catalog, [])).SeedAsync()).Should().Be(0);
    }

    public void Dispose()
    {
        SqlConnection.ClearAllPools();
        using var c = new SqlConnection(Conn("master"));
        c.Open();
        foreach (var name in new[] { _dbName, _bareDbName })
        {
            using var cmd = new SqlCommand($"IF DB_ID('{name}') IS NOT NULL BEGIN ALTER DATABASE [{name}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{name}]; END", c);
            cmd.ExecuteNonQuery();
        }
    }
}
