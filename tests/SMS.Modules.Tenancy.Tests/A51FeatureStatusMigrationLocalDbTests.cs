using FluentAssertions;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Moq;
using SMS.Modules.Tenancy.Data;
using Xunit;

namespace SMS.Modules.Tenancy.Tests;

/// <summary>
/// A51 P2 on real SQL Server (LocalDB only — never the shared Azure database): the guarded A51_FeatureStatusAndPlans migration
/// applied on top of a database that already holds licensed HRM/POS rows, then applied again with its history row removed (a
/// drifted database). Existing rows stay Live/visible, HRM/POS move to ComingSoon + hidden once, only the licensed HRM/POS rows
/// are grandfathered, the CHECK and the unique keys hold, and a re-run changes nothing.
/// </summary>
[Trait("Category", "LocalDb")]
public sealed class A51FeatureStatusMigrationLocalDbTests : IDisposable
{
    private const string Previous = "20261010110222_A37_ModuleRegistry";
    private const string Target = "20261114120000_A51_FeatureStatusAndPlans";
    private readonly string _dbName = "A51_P2_" + Guid.NewGuid().ToString("N")[..12];
    private static string Conn(string db) => $"Server=(localdb)\\MSSQLLocalDB;Database={db};Trusted_Connection=True;TrustServerCertificate=True";

    private TenancyDbContext Db() => new(new DbContextOptionsBuilder<TenancyDbContext>().UseSqlServer(Conn(_dbName)).Options);

    private static async Task ExecAsync(string db, string sql)
    {
        await using var c = new SqlConnection(Conn(db));
        await c.OpenAsync();
        await using var cmd = new SqlCommand(sql, c);
        await cmd.ExecuteNonQueryAsync();
    }

    private static async Task<string?> ScalarAsync(string db, string sql)
    {
        await using var c = new SqlConnection(Conn(db));
        await c.OpenAsync();
        await using var cmd = new SqlCommand(sql, c);
        return Convert.ToString(await cmd.ExecuteScalarAsync());
    }

    [Fact]
    public async Task Migration_keeps_existing_rows_live_moves_hrm_and_pos_once_grandfathers_licensed_orgs_and_reruns_cleanly()
    {
        await ExecAsync("master", $"CREATE DATABASE [{_dbName}]");
        await using (var db = Db()) await db.GetService<IMigrator>().MigrateAsync(Previous);

        string hrm = Guid.NewGuid().ToString(), pos = Guid.NewGuid().ToString(), sup = Guid.NewGuid().ToString();
        string licensedOrg = Guid.NewGuid().ToString(), freshOrg = Guid.NewGuid().ToString();
        await ExecAsync(_dbName, $"""
            INSERT INTO [tenant].[FeatureDefinitions] ([Id],[FeatureCode],[FeatureName],[Category],[IsCore],[DisplayOrder])
            VALUES ('{hrm}', N'MODULE_HRM', N'Human Resources', N'MODULE', 0, 147),
                   ('{pos}', N'MODULE_POS', N'Point of Sale', N'MODULE', 0, 135),
                   ('{sup}', N'MODULE_SUPPLIERS', N'Suppliers', N'MODULE', 0, 20);
            INSERT INTO [tenant].[Organizations] ([Id],[OrgCode],[OrgName],[Plan],[IsActive],[CreatedBy],[CreatedDate])
            VALUES ('{licensedOrg}', N'LIC', N'Licensed', N'ENTERPRISE', 1, 0, SYSUTCDATETIME()),
                   ('{freshOrg}', N'FRESH', N'Fresh', N'BASIC', 1, 0, SYSUTCDATETIME());
            INSERT INTO [tenant].[OrganizationFeatures] ([Id],[OrganizationId],[FeatureDefinitionId],[IsEnabled],[IsLicensed])
            VALUES (NEWID(), '{licensedOrg}', '{hrm}', 1, 1), (NEWID(), '{licensedOrg}', '{pos}', 1, 1), (NEWID(), '{licensedOrg}', '{sup}', 1, 1),
                   (NEWID(), '{freshOrg}', '{hrm}', 0, 0), (NEWID(), '{freshOrg}', '{pos}', 0, 0), (NEWID(), '{freshOrg}', '{sup}', 1, 1);
            """);

        await using (var db = Db()) await db.GetService<IMigrator>().MigrateAsync(Target);

        async Task AssertStateAsync()
        {
            (await ScalarAsync(_dbName, "SELECT [Status] + '/' + CAST([IsVisible] AS varchar(1)) FROM [tenant].[FeatureDefinitions] WHERE [FeatureCode] = 'MODULE_HRM'")).Should().Be("ComingSoon/0");
            (await ScalarAsync(_dbName, "SELECT [Status] + '/' + CAST([IsVisible] AS varchar(1)) FROM [tenant].[FeatureDefinitions] WHERE [FeatureCode] = 'MODULE_POS'")).Should().Be("ComingSoon/0");
            (await ScalarAsync(_dbName, "SELECT [Status] + '/' + CAST([IsVisible] AS varchar(1)) FROM [tenant].[FeatureDefinitions] WHERE [FeatureCode] = 'MODULE_SUPPLIERS'")).Should().Be("Live/1");
            // only the LICENSED HRM / POS rows are grandfathered
            (await ScalarAsync(_dbName, "SELECT COUNT(*) FROM [tenant].[OrganizationFeatures] WHERE [IsGrandfathered] = 1")).Should().Be("2");
            (await ScalarAsync(_dbName, $"SELECT COUNT(*) FROM [tenant].[OrganizationFeatures] WHERE [IsGrandfathered] = 1 AND [OrganizationId] = '{licensedOrg}'")).Should().Be("2");
            (await ScalarAsync(_dbName, "SELECT COUNT(*) FROM [tenant].[OrganizationFeatures]")).Should().Be("6", "nothing was deleted");
        }
        await AssertStateAsync();

        (await ScalarAsync(_dbName, "SELECT COUNT(*) FROM sys.check_constraints WHERE name = 'CK_FeatureDefinitions_Status'")).Should().Be("1");
        (await ScalarAsync(_dbName, "SELECT COUNT(*) FROM sys.indexes WHERE name IN ('UQ_Plans_Code','UQ_PlanFeatures_Key')")).Should().Be("2");
        await FluentActions.Invoking(() => ExecAsync(_dbName, "UPDATE [tenant].[FeatureDefinitions] SET [Status] = 'Bogus' WHERE [FeatureCode] = 'MODULE_SUPPLIERS'"))
            .Should().ThrowAsync<SqlException>("the status CHECK holds");

        // a super admin edit after the migration, then a drifted re-run (history row gone): nothing is repeated
        await ExecAsync(_dbName, "UPDATE [tenant].[FeatureDefinitions] SET [Status] = 'Live', [IsVisible] = 1 WHERE [FeatureCode] = 'MODULE_HRM'");
        await ExecAsync(_dbName, $"""
            IF OBJECT_ID(N'[tenant].[__EFMigrationsHistory]', N'U') IS NOT NULL DELETE FROM [tenant].[__EFMigrationsHistory] WHERE [MigrationId] = '{Target}';
            IF OBJECT_ID(N'[dbo].[__EFMigrationsHistory]', N'U') IS NOT NULL DELETE FROM [dbo].[__EFMigrationsHistory] WHERE [MigrationId] = '{Target}';
            """);
        await using (var db = Db()) await db.Database.MigrateAsync();
        await using (var db = Db()) await db.Database.MigrateAsync();

        (await ScalarAsync(_dbName, "SELECT [Status] + '/' + CAST([IsVisible] AS varchar(1)) FROM [tenant].[FeatureDefinitions] WHERE [FeatureCode] = 'MODULE_HRM'"))
            .Should().Be("Live/1", "the one-time move to ComingSoon is not repeated");
        (await ScalarAsync(_dbName, "SELECT COUNT(*) FROM [tenant].[OrganizationFeatures] WHERE [IsGrandfathered] = 1")).Should().Be("2");

        // Plans / PlanFeatures: unique keys on SQL Server
        await ExecAsync(_dbName, "INSERT INTO [tenant].[Plans] ([Code],[Name],[IsActive],[SortOrder],[CreatedAt],[ModifiedAt]) VALUES (N'BASIC', N'Default', 1, 10, SYSUTCDATETIME(), SYSUTCDATETIME())");
        await FluentActions.Invoking(() => ExecAsync(_dbName, "INSERT INTO [tenant].[Plans] ([Code],[Name],[IsActive],[SortOrder],[CreatedAt],[ModifiedAt]) VALUES (N'BASIC', N'Dup', 1, 10, SYSUTCDATETIME(), SYSUTCDATETIME())"))
            .Should().ThrowAsync<SqlException>();
        await ExecAsync(_dbName, "INSERT INTO [tenant].[PlanFeatures] ([PlanCode],[FeatureCode]) VALUES (N'BASIC', N'MODULE_POS')");
        (await ScalarAsync(_dbName, "SELECT CAST([IsIncluded] AS varchar(1)) FROM [tenant].[PlanFeatures]")).Should().Be("1", "IsIncluded defaults to 1");
        await FluentActions.Invoking(() => ExecAsync(_dbName, "INSERT INTO [tenant].[PlanFeatures] ([PlanCode],[FeatureCode]) VALUES (N'BASIC', N'MODULE_POS')"))
            .Should().ThrowAsync<SqlException>();
    }

    [Fact]
    public async Task On_a_fresh_database_the_seeder_creates_plans_and_features_and_a_second_run_adds_nothing()
    {
        await ExecAsync("master", $"CREATE DATABASE [{_dbName}]");
        await using (var db = Db()) await db.Database.MigrateAsync();

        var users = new Mock<SMS.Shared.Common.IUserQueryService>();
        users.Setup(u => u.GetFirstSystemAdminUserIdAsync()).ReturnsAsync((int?)null);
        await using (var db = Db()) await new TenancyDataSeeder(db, users.Object).SeedAsync();
        var plans = await ScalarAsync(_dbName, "SELECT COUNT(*) FROM [tenant].[Plans]");
        var planFeatures = await ScalarAsync(_dbName, "SELECT COUNT(*) FROM [tenant].[PlanFeatures]");
        plans.Should().Be("3");
        planFeatures.Should().Be((TenancyFeatureCatalog.Catalog.Count * 3).ToString());
        (await ScalarAsync(_dbName, "SELECT [Status] + '/' + CAST([IsVisible] AS varchar(1)) FROM [tenant].[FeatureDefinitions] WHERE [FeatureCode] = 'MODULE_POS'")).Should().Be("ComingSoon/0");

        await using (var db = Db()) await new TenancyDataSeeder(db, users.Object).SeedAsync();
        (await ScalarAsync(_dbName, "SELECT COUNT(*) FROM [tenant].[Plans]")).Should().Be(plans);
        (await ScalarAsync(_dbName, "SELECT COUNT(*) FROM [tenant].[PlanFeatures]")).Should().Be(planFeatures);
    }

    public void Dispose()
    {
        try
        {
            ExecAsync("master", $"IF DB_ID(N'{_dbName}') IS NOT NULL BEGIN ALTER DATABASE [{_dbName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{_dbName}]; END")
                .GetAwaiter().GetResult();
        }
        catch { /* best effort */ }
    }
}
