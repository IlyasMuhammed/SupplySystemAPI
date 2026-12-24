using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using SMS.Modules.Inventory.Data;

#nullable disable

namespace SMS.Modules.Inventory.Migrations
{
    /// <summary>Marks a product added while receiving stock, until its details are filled in. Guarded: a re-run must not fail.</summary>
    [DbContext(typeof(InventoryDbContext))]
    [Migration("20261225100000_ProductNeedsReview")]
    public partial class ProductNeedsReview : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                IF OBJECT_ID(N'inventory.Products') IS NOT NULL AND COL_LENGTH(N'inventory.Products', N'NeedsReview') IS NULL
                ALTER TABLE [inventory].[Products] ADD [NeedsReview] bit NOT NULL CONSTRAINT [DF_Products_NeedsReview] DEFAULT 0;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                IF COL_LENGTH(N'inventory.Products', N'NeedsReview') IS NOT NULL
                BEGIN
                    ALTER TABLE [inventory].[Products] DROP CONSTRAINT [DF_Products_NeedsReview];
                    ALTER TABLE [inventory].[Products] DROP COLUMN [NeedsReview];
                END
                """);
        }
    }
}
