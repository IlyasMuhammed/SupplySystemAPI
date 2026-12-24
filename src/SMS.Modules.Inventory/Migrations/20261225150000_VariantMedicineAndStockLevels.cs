using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using SMS.Modules.Inventory.Data;

#nullable disable

namespace SMS.Modules.Inventory.Migrations
{
    /// <summary>
    /// Strength, form, pack size, DRAP number and stock levels per variant. Null means "as on the product", so nothing has to be copied.
    /// Guarded: a re-run must not fail.
    /// </summary>
    [DbContext(typeof(InventoryDbContext))]
    [Migration("20261225150000_VariantMedicineAndStockLevels")]
    public partial class VariantMedicineAndStockLevels : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                IF COL_LENGTH(N'inventory.ProductVariants', N'Strength') IS NULL ALTER TABLE [inventory].[ProductVariants] ADD [Strength] nvarchar(100) NULL;
                IF COL_LENGTH(N'inventory.ProductVariants', N'DosageForm') IS NULL ALTER TABLE [inventory].[ProductVariants] ADD [DosageForm] nvarchar(100) NULL;
                IF COL_LENGTH(N'inventory.ProductVariants', N'PackSize') IS NULL ALTER TABLE [inventory].[ProductVariants] ADD [PackSize] nvarchar(100) NULL;
                IF COL_LENGTH(N'inventory.ProductVariants', N'DrapRegNo') IS NULL ALTER TABLE [inventory].[ProductVariants] ADD [DrapRegNo] nvarchar(50) NULL;
                IF COL_LENGTH(N'inventory.ProductVariants', N'ReorderQty') IS NULL ALTER TABLE [inventory].[ProductVariants] ADD [ReorderQty] decimal(18,4) NULL;
                IF COL_LENGTH(N'inventory.ProductVariants', N'MinStockLevel') IS NULL ALTER TABLE [inventory].[ProductVariants] ADD [MinStockLevel] decimal(18,4) NULL;
                IF COL_LENGTH(N'inventory.ProductVariants', N'MaxStockLevel') IS NULL ALTER TABLE [inventory].[ProductVariants] ADD [MaxStockLevel] decimal(18,4) NULL;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                IF COL_LENGTH(N'inventory.ProductVariants', N'Strength') IS NOT NULL ALTER TABLE [inventory].[ProductVariants] DROP COLUMN [Strength];
                IF COL_LENGTH(N'inventory.ProductVariants', N'DosageForm') IS NOT NULL ALTER TABLE [inventory].[ProductVariants] DROP COLUMN [DosageForm];
                IF COL_LENGTH(N'inventory.ProductVariants', N'PackSize') IS NOT NULL ALTER TABLE [inventory].[ProductVariants] DROP COLUMN [PackSize];
                IF COL_LENGTH(N'inventory.ProductVariants', N'DrapRegNo') IS NOT NULL ALTER TABLE [inventory].[ProductVariants] DROP COLUMN [DrapRegNo];
                IF COL_LENGTH(N'inventory.ProductVariants', N'ReorderQty') IS NOT NULL ALTER TABLE [inventory].[ProductVariants] DROP COLUMN [ReorderQty];
                IF COL_LENGTH(N'inventory.ProductVariants', N'MinStockLevel') IS NOT NULL ALTER TABLE [inventory].[ProductVariants] DROP COLUMN [MinStockLevel];
                IF COL_LENGTH(N'inventory.ProductVariants', N'MaxStockLevel') IS NOT NULL ALTER TABLE [inventory].[ProductVariants] DROP COLUMN [MaxStockLevel];
                """);
        }
    }
}
