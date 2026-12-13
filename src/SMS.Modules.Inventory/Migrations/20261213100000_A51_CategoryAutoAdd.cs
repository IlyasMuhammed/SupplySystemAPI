using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using SMS.Modules.Inventory.Data;

#nullable disable

namespace SMS.Modules.Inventory.Migrations
{
    /// <inheritdoc />
    [DbContext(typeof(InventoryDbContext))]
    [Migration("20261213100000_A51_CategoryAutoAdd")]
    public partial class A51_CategoryAutoAdd : Migration
    {
        /// <summary>
        /// D-39. Existing categories stay automatic, except pharmacy Medicine (P123 / PH123). That is set only when the column
        /// is first added, so a later choice by the super admin is never overwritten.
        /// </summary>
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
IF COL_LENGTH('inventory.CatalogCategories', 'AutoAddToNewOrganizations') IS NULL
BEGIN
    ALTER TABLE inventory.CatalogCategories ADD AutoAddToNewOrganizations bit NOT NULL
        CONSTRAINT DF_CC_AutoAddToNewOrganizations DEFAULT 1;
    EXEC('UPDATE inventory.CatalogCategories SET AutoAddToNewOrganizations = 0 WHERE IndustryCode = ''P123'' AND CategoryCode = ''PH123''');
END");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("ALTER TABLE inventory.CatalogCategories DROP CONSTRAINT DF_CC_AutoAddToNewOrganizations;");
            migrationBuilder.DropColumn(name: "AutoAddToNewOrganizations", schema: "inventory", table: "CatalogCategories");
        }
    }
}
