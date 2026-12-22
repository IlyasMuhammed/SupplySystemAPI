using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using SMS.Modules.Inventory.Data;

#nullable disable

namespace SMS.Modules.Inventory.Migrations
{
    /// <inheritdoc />
    [DbContext(typeof(InventoryDbContext))]
    [Migration("20261222120000_Pharmacy_CatalogMrp")]
    public partial class Pharmacy_CatalogMrp : Migration
    {
        /// <summary>Printed MRP on the platform catalog, copied to organizations. Nullable, guarded: a re-run must not fail.</summary>
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                IF OBJECT_ID(N'inventory.CatalogProducts') IS NOT NULL AND COL_LENGTH(N'inventory.CatalogProducts', N'Mrp') IS NULL
                ALTER TABLE [inventory].[CatalogProducts] ADD [Mrp] decimal(18,2) NULL;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                IF COL_LENGTH(N'inventory.CatalogProducts', N'Mrp') IS NOT NULL ALTER TABLE [inventory].[CatalogProducts] DROP COLUMN [Mrp];
                """);
        }
    }
}
