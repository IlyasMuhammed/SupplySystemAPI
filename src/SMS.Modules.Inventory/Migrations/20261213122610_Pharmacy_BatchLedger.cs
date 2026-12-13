using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SMS.Modules.Inventory.Migrations
{
    /// <inheritdoc />
    public partial class Pharmacy_BatchLedger : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Guarded, like the module's other migrations, so it can be replayed.
            migrationBuilder.Sql("""
                IF COL_LENGTH('inventory.InventoryLedgerEntries', 'BatchNumber') IS NULL
                    ALTER TABLE inventory.InventoryLedgerEntries ADD BatchNumber nvarchar(100) NULL;
                IF COL_LENGTH('inventory.InventoryLedgerEntries', 'ExpiryDate') IS NULL
                    ALTER TABLE inventory.InventoryLedgerEntries ADD ExpiryDate datetime2 NULL;
                IF COL_LENGTH('inventory.InventoryLedgerEntries', 'OriginSourceUuid') IS NULL
                    ALTER TABLE inventory.InventoryLedgerEntries ADD OriginSourceUuid uniqueidentifier NULL;
                """);
            migrationBuilder.Sql("""
                IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_InventoryLedgerEntries_OriginSourceUuid'
                               AND object_id = OBJECT_ID('inventory.InventoryLedgerEntries'))
                    CREATE INDEX IX_InventoryLedgerEntries_OriginSourceUuid
                        ON inventory.InventoryLedgerEntries (OriginSourceUuid) WHERE [OriginSourceUuid] IS NOT NULL;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                IF EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_InventoryLedgerEntries_OriginSourceUuid')
                    DROP INDEX IX_InventoryLedgerEntries_OriginSourceUuid ON inventory.InventoryLedgerEntries;
                IF COL_LENGTH('inventory.InventoryLedgerEntries', 'BatchNumber') IS NOT NULL
                    ALTER TABLE inventory.InventoryLedgerEntries DROP COLUMN BatchNumber;
                IF COL_LENGTH('inventory.InventoryLedgerEntries', 'ExpiryDate') IS NOT NULL
                    ALTER TABLE inventory.InventoryLedgerEntries DROP COLUMN ExpiryDate;
                IF COL_LENGTH('inventory.InventoryLedgerEntries', 'OriginSourceUuid') IS NOT NULL
                    ALTER TABLE inventory.InventoryLedgerEntries DROP COLUMN OriginSourceUuid;
                """);
        }
    }
}
