using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using SMS.Modules.Inventory.Data;

#nullable disable

namespace SMS.Modules.Inventory.Migrations
{
    /// <inheritdoc />
    [DbContext(typeof(InventoryDbContext))]
    [Migration("20261219090000_Pharmacy_Mrp")]
    public partial class Pharmacy_Mrp : Migration
    {
        /// <summary>Maximum retail price per variant (DRAP). Nullable, guarded: startup migrates shared databases, a re-run must not fail.</summary>
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                IF COL_LENGTH(N'inventory.ProductVariants', N'Mrp') IS NULL ALTER TABLE [inventory].[ProductVariants] ADD [Mrp] decimal(18,2) NULL;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                IF COL_LENGTH(N'inventory.ProductVariants', N'Mrp') IS NOT NULL ALTER TABLE [inventory].[ProductVariants] DROP COLUMN [Mrp];
                """);
        }
    }
}
