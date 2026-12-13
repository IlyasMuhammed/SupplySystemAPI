using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SMS.Modules.Inventory.Migrations
{
    /// <inheritdoc />
    public partial class Pharmacy_CatalogSync : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Guarded, like the module's other migrations, so it can be replayed.
            migrationBuilder.Sql("""
                IF COL_LENGTH('inventory.ProductPharmaDetails', 'MatchKey') IS NULL
                    ALTER TABLE inventory.ProductPharmaDetails ADD MatchKey nvarchar(450) NULL;
                IF COL_LENGTH('inventory.CatalogProductImports', 'SyncedValues') IS NULL
                    ALTER TABLE inventory.CatalogProductImports ADD SyncedValues nvarchar(max) NULL;
                IF COL_LENGTH('inventory.CatalogProductImports', 'SyncedAt') IS NULL
                    ALTER TABLE inventory.CatalogProductImports ADD SyncedAt datetime2 NULL;
                """);
            migrationBuilder.Sql("""
                IF EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_ProductPharmaDetails_OrganizationId'
                           AND object_id = OBJECT_ID('inventory.ProductPharmaDetails'))
                    DROP INDEX IX_ProductPharmaDetails_OrganizationId ON inventory.ProductPharmaDetails;
                IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_ProductPharmaDetails_OrganizationId_MatchKey'
                               AND object_id = OBJECT_ID('inventory.ProductPharmaDetails'))
                    CREATE INDEX IX_ProductPharmaDetails_OrganizationId_MatchKey
                        ON inventory.ProductPharmaDetails (OrganizationId, MatchKey);

                IF OBJECT_ID('inventory.CatalogSyncRuns') IS NULL
                BEGIN
                    CREATE TABLE inventory.CatalogSyncRuns (
                        Id int IDENTITY(1,1) NOT NULL CONSTRAINT PK_CatalogSyncRuns PRIMARY KEY,
                        TargetOrganizationId uniqueidentifier NOT NULL,
                        CatalogCategoryId int NOT NULL,
                        CategoryName nvarchar(200) NOT NULL,
                        Selection nvarchar(max) NOT NULL,
                        Status nvarchar(20) NOT NULL,
                        Total int NOT NULL,
                        Processed int NOT NULL,
                        Created int NOT NULL,
                        Updated int NOT NULL,
                        Unchanged int NOT NULL,
                        Skipped int NOT NULL,
                        Messages nvarchar(max) NULL,
                        RequestedBy nvarchar(100) NOT NULL,
                        RequestedByUserId int NOT NULL,
                        CreatedAt datetime2 NOT NULL,
                        StartedAt datetime2 NULL,
                        FinishedAt datetime2 NULL);
                    CREATE INDEX IX_CSR_Org ON inventory.CatalogSyncRuns (TargetOrganizationId, CreatedAt);
                    CREATE UNIQUE INDEX UQ_CSR_ActiveRun ON inventory.CatalogSyncRuns (TargetOrganizationId)
                        WHERE [Status] IN ('Queued','Running');
                END
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                IF OBJECT_ID('inventory.CatalogSyncRuns') IS NOT NULL DROP TABLE inventory.CatalogSyncRuns;
                IF EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_ProductPharmaDetails_OrganizationId_MatchKey')
                    DROP INDEX IX_ProductPharmaDetails_OrganizationId_MatchKey ON inventory.ProductPharmaDetails;
                IF COL_LENGTH('inventory.ProductPharmaDetails', 'MatchKey') IS NOT NULL
                    ALTER TABLE inventory.ProductPharmaDetails DROP COLUMN MatchKey;
                IF COL_LENGTH('inventory.CatalogProductImports', 'SyncedValues') IS NOT NULL
                    ALTER TABLE inventory.CatalogProductImports DROP COLUMN SyncedValues;
                IF COL_LENGTH('inventory.CatalogProductImports', 'SyncedAt') IS NOT NULL
                    ALTER TABLE inventory.CatalogProductImports DROP COLUMN SyncedAt;
                IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_ProductPharmaDetails_OrganizationId')
                    CREATE INDEX IX_ProductPharmaDetails_OrganizationId ON inventory.ProductPharmaDetails (OrganizationId);
                """);
        }
    }
}
