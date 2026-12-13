using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SMS.Modules.Inventory.Migrations
{
    /// <inheritdoc />
    public partial class Pharmacy_MedicineDetails : Migration
    {
        /// <summary>Medicine details beside catalog and organization products. Guarded, so a database that already has the tables replays it.</summary>
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
IF OBJECT_ID(N'[inventory].[CatalogProductPharmaDetails]', N'U') IS NULL
BEGIN
    CREATE TABLE inventory.CatalogProductPharmaDetails (
        CatalogProductId int NOT NULL CONSTRAINT PK_CatalogProductPharmaDetails PRIMARY KEY,
        GenericName nvarchar(300) NULL,
        Strength nvarchar(100) NULL,
        DosageForm nvarchar(100) NULL,
        PackSize nvarchar(100) NULL,
        DrapRegNo nvarchar(50) NULL,
        CONSTRAINT FK_CatalogProductPharmaDetails_CatalogProducts_CatalogProductId FOREIGN KEY (CatalogProductId)
            REFERENCES inventory.CatalogProducts (Id) ON DELETE CASCADE
    );
END");

            migrationBuilder.Sql(@"
IF OBJECT_ID(N'[inventory].[ProductPharmaDetails]', N'U') IS NULL
BEGIN
    CREATE TABLE inventory.ProductPharmaDetails (
        ProductId int NOT NULL CONSTRAINT PK_ProductPharmaDetails PRIMARY KEY,
        OrganizationId uniqueidentifier NOT NULL,
        GenericName nvarchar(300) NULL,
        Strength nvarchar(100) NULL,
        DosageForm nvarchar(100) NULL,
        PackSize nvarchar(100) NULL,
        DrapRegNo nvarchar(50) NULL,
        CONSTRAINT FK_ProductPharmaDetails_Products_ProductId FOREIGN KEY (ProductId)
            REFERENCES inventory.Products (Id) ON DELETE CASCADE
    );
END");

            migrationBuilder.Sql(@"
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'IX_ProductPharmaDetails_OrganizationId' AND object_id = OBJECT_ID(N'[inventory].[ProductPharmaDetails]'))
    CREATE INDEX IX_ProductPharmaDetails_OrganizationId ON inventory.ProductPharmaDetails (OrganizationId);");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CatalogProductPharmaDetails",
                schema: "inventory");

            migrationBuilder.DropTable(
                name: "ProductPharmaDetails",
                schema: "inventory");
        }
    }
}
