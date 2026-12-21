using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using SMS.Modules.Inventory.Data;

#nullable disable

namespace SMS.Modules.Inventory.Migrations
{
    /// <inheritdoc />
    [DbContext(typeof(InventoryDbContext))]
    [Migration("20261220100000_Pharmacy_BulkStockEntry")]
    public partial class Pharmacy_BulkStockEntry : Migration
    {
        /// <summary>Bulk stock entry drafts and their lines. Guarded: startup migrates shared databases, a re-run must not fail.</summary>
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                IF OBJECT_ID(N'[inventory].[BulkStockEntries]', N'U') IS NULL
                BEGIN
                    CREATE TABLE [inventory].[BulkStockEntries] (
                        [Id] int NOT NULL IDENTITY,
                        [Uuid] uniqueidentifier NOT NULL,
                        [OrganizationId] uniqueidentifier NOT NULL,
                        [EntryNumber] nvarchar(20) NOT NULL,
                        [WarehouseId] int NOT NULL,
                        [Status] nvarchar(20) NOT NULL,
                        [Notes] nvarchar(500) NULL,
                        [CreatedDate] datetime2 NOT NULL,
                        [CreatedBy] int NOT NULL,
                        [ModifiedDate] datetime2 NOT NULL,
                        [PostedBy] int NULL,
                        [PostedAt] datetime2 NULL,
                        [Version] int NOT NULL,
                        CONSTRAINT [PK_BulkStockEntries] PRIMARY KEY ([Id]),
                        CONSTRAINT [FK_BulkStockEntries_Warehouses_WarehouseId] FOREIGN KEY ([WarehouseId]) REFERENCES [inventory].[Warehouses] ([Id])
                    );
                    CREATE UNIQUE INDEX [IX_BulkStockEntries_Uuid] ON [inventory].[BulkStockEntries] ([Uuid]);
                    CREATE INDEX [IX_BulkStockEntries_WarehouseId] ON [inventory].[BulkStockEntries] ([WarehouseId]);
                    CREATE UNIQUE INDEX [IX_BulkStockEntries_OrganizationId_EntryNumber] ON [inventory].[BulkStockEntries] ([OrganizationId], [EntryNumber]);
                END
                """);
            migrationBuilder.Sql("""
                IF OBJECT_ID(N'[inventory].[BulkStockEntryLines]', N'U') IS NULL
                BEGIN
                    CREATE TABLE [inventory].[BulkStockEntryLines] (
                        [Id] int NOT NULL IDENTITY,
                        [EntryId] int NOT NULL,
                        [VariantId] int NOT NULL,
                        [LineNo] int NOT NULL,
                        [Quantity] decimal(18,4) NULL,
                        [BatchNumber] nvarchar(42) NULL,
                        [ExpiryDate] datetime2 NULL,
                        [UnitCost] decimal(18,4) NULL,
                        [SellingPrice] decimal(18,4) NULL,
                        [ReorderLevel] decimal(18,4) NULL,
                        CONSTRAINT [PK_BulkStockEntryLines] PRIMARY KEY ([Id]),
                        CONSTRAINT [FK_BulkStockEntryLines_BulkStockEntries_EntryId] FOREIGN KEY ([EntryId]) REFERENCES [inventory].[BulkStockEntries] ([Id]) ON DELETE CASCADE,
                        CONSTRAINT [FK_BulkStockEntryLines_ProductVariants_VariantId] FOREIGN KEY ([VariantId]) REFERENCES [inventory].[ProductVariants] ([Id])
                    );
                    CREATE INDEX [IX_BulkStockEntryLines_EntryId] ON [inventory].[BulkStockEntryLines] ([EntryId]);
                    CREATE INDEX [IX_BulkStockEntryLines_VariantId] ON [inventory].[BulkStockEntryLines] ([VariantId]);
                END
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("IF OBJECT_ID(N'[inventory].[BulkStockEntryLines]', N'U') IS NOT NULL DROP TABLE [inventory].[BulkStockEntryLines];");
            migrationBuilder.Sql("IF OBJECT_ID(N'[inventory].[BulkStockEntries]', N'U') IS NOT NULL DROP TABLE [inventory].[BulkStockEntries];");
        }
    }
}
