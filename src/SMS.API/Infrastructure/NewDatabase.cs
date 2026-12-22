using System.Reflection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Microsoft.EntityFrameworkCore.Storage;

namespace SMS.API.Infrastructure;

/// <summary>
/// Creates the tables of a NEW, empty database (a pharmacy's own computer, a new server). The migrations cannot do that: each
/// module migrates on its own while older ones read other modules' tables, and some tables (warehouse.grns, finance.credit_notes)
/// were made by hand and have no migration the application sees. So every module's tables are built from its current model, and
/// the migrations the model already contains are recorded as applied. The guarded, repeatable SQL migrations written since
/// <see cref="FirstRepeatable"/> are left to each module's normal Migrate(): they add their seed rows and constraints.
/// A database that holds any application table is never touched, except to finish a creation that was interrupted.
/// </summary>
public static class NewDatabase
{
    /// <summary>Before this id, SQL-only migrations are backfills of existing rows: nothing for them to do in an empty database.</summary>
    private const string FirstRepeatable = "20260919";
    private const string Marker = "SMS_CreatingDatabase";

    public static void CreateTablesIfEmpty(IServiceProvider services, IReadOnlyCollection<Type> contextTypes)
    {
        using var scope = services.CreateScope();
        var contexts = contextTypes.Select(t => (DbContext)scope.ServiceProvider.GetRequiredService(t)).ToList();
        var first = contexts.FirstOrDefault(c => c.Database.IsSqlServer());
        if (first is null || !first.Database.CanConnect()) return;

        var interrupted = Scalar(first, $"SELECT COUNT(*) AS [Value] FROM sys.extended_properties WHERE class = 0 AND name = N'{Marker}'") > 0;
        if (!interrupted)
        {
            if (Scalar(first, "SELECT COUNT(*) AS [Value] FROM sys.tables WHERE SCHEMA_NAME(schema_id) <> N'HangFire'") > 0) return;
            first.Database.ExecuteSqlRaw($"EXEC sys.sp_addextendedproperty @name = N'{Marker}', @value = N'1'");
        }

        var log = scope.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger("SMS.API.NewDatabase");
        log.LogWarning("The database is empty: creating the tables of {Count} modules.", contexts.Count);

        foreach (var db in contexts)
        {
            // One transaction per module, so a module's tables are either all there or not at all.
            if (!HasTables(db)) db.GetService<IRelationalDatabaseCreator>().CreateTables();
            RecordContainedMigrations(db);
        }

        // A51's catalog seed was written before 20261213100000_A51_CategoryAutoAdd added this column, and relies on its default.
        first.Database.ExecuteSqlRaw("""
            IF NOT EXISTS (SELECT 1 FROM sys.default_constraints WHERE name = N'DF_CC_AutoAddToNewOrganizations')
                ALTER TABLE [inventory].[CatalogCategories] ADD CONSTRAINT [DF_CC_AutoAddToNewOrganizations] DEFAULT 1 FOR [AutoAddToNewOrganizations];
            """);

        first.Database.ExecuteSqlRaw($"EXEC sys.sp_dropextendedproperty @name = N'{Marker}'");
        log.LogWarning("All tables are created.");
    }

    private static bool HasTables(DbContext db)
    {
        var table = db.GetService<IDesignTimeModel>().Model.GetRelationalModel().Tables.FirstOrDefault(t => !t.IsExcludedFromMigrations);
        return table is null || Scalar(db, $"SELECT CASE WHEN OBJECT_ID(N'[{table.Schema ?? "dbo"}].[{table.Name}]') IS NULL THEN 0 ELSE 1 END AS [Value]") == 1;
    }

    private static void RecordContainedMigrations(DbContext db)
    {
        var assembly = db.GetService<IMigrationsAssembly>();
        var history = db.GetService<IHistoryRepository>();
        db.Database.ExecuteSqlRaw(history.GetCreateIfNotExistsScript());
        var applied = db.Database.GetAppliedMigrations().ToHashSet(StringComparer.Ordinal);
        foreach (var (id, type) in assembly.Migrations.Where(m => !applied.Contains(m.Key)))
        {
            if (string.CompareOrdinal(id, FirstRepeatable) >= 0 && IsSqlOnly(assembly, type, db.Database.ProviderName!)) continue;
            db.Database.ExecuteSqlRaw(history.GetInsertScript(new HistoryRow(id, ProductInfo.GetVersion())));
        }
    }

    private static bool IsSqlOnly(IMigrationsAssembly assembly, TypeInfo type, string provider)
    {
        var operations = assembly.CreateMigration(type, provider).UpOperations;
        return operations.Count > 0 && operations.All(o => o is SqlOperation);
    }

    private static int Scalar(DbContext db, string sql) => db.Database.SqlQueryRaw<int>(sql).AsEnumerable().Single();
}
