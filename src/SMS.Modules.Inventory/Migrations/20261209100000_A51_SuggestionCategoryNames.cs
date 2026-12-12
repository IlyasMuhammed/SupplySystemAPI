using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using SMS.Modules.Inventory.Data;

#nullable disable

namespace SMS.Modules.Inventory.Migrations
{
    /// <inheritdoc />
    [DbContext(typeof(InventoryDbContext))]
    [Migration("20261209100000_A51_SuggestionCategoryNames")]
    public partial class A51_SuggestionCategoryNames : Migration
    {
        /// <summary>Guarded: every API start runs migrations against a shared database that may already hold parts of this.</summary>
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("IF COL_LENGTH('inventory.CatalogSuggestions', 'CategoryName') IS NULL ALTER TABLE inventory.CatalogSuggestions ADD CategoryName nvarchar(100) NULL;");
            migrationBuilder.Sql("IF COL_LENGTH('inventory.CatalogSuggestions', 'SubCategoryName') IS NULL ALTER TABLE inventory.CatalogSuggestions ADD SubCategoryName nvarchar(100) NULL;");
            migrationBuilder.Sql("IF COL_LENGTH('inventory.ProductCategories', 'CatalogCategoryId') IS NULL ALTER TABLE inventory.ProductCategories ADD CatalogCategoryId int NULL;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(name: "CategoryName", schema: "inventory", table: "CatalogSuggestions");
            migrationBuilder.DropColumn(name: "SubCategoryName", schema: "inventory", table: "CatalogSuggestions");
            migrationBuilder.DropColumn(name: "CatalogCategoryId", schema: "inventory", table: "ProductCategories");
        }
    }
}
