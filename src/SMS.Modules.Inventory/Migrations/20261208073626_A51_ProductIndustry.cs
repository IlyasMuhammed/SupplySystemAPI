using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SMS.Modules.Inventory.Migrations
{
    /// <inheritdoc />
    public partial class A51_ProductIndustry : Migration
    {
        /// <summary>Guarded: every API start runs migrations against a shared database that may already hold parts of this.</summary>
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("IF COL_LENGTH('inventory.Products', 'IndustryCode') IS NULL ALTER TABLE inventory.Products ADD IndustryCode nvarchar(30) NULL;");
            migrationBuilder.Sql("IF COL_LENGTH('inventory.CatalogSuggestions', 'IndustryCode') IS NULL ALTER TABLE inventory.CatalogSuggestions ADD IndustryCode nvarchar(30) NULL;");
            // Products already copied from the catalog take their category's industry.
            migrationBuilder.Sql(@"
EXEC(N'UPDATE p SET p.IndustryCode = c.IndustryCode
       FROM inventory.Products p
       JOIN inventory.CatalogProducts cp ON cp.Id = p.CatalogProductId
       JOIN inventory.CatalogCategories c ON c.Id = cp.CatalogCategoryId
       WHERE p.IndustryCode IS NULL;');");
        }
        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "IndustryCode",
                schema: "inventory",
                table: "Products");

            migrationBuilder.DropColumn(
                name: "IndustryCode",
                schema: "inventory",
                table: "CatalogSuggestions");
        }
    }
}
