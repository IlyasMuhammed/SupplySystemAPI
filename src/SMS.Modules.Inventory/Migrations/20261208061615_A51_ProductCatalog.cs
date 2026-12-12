using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SMS.Modules.Inventory.Migrations
{
    /// <inheritdoc />
    public partial class A51_ProductCatalog : Migration
    {
        // A51 Product Catalog. Additive and guarded: every API start replays migrations on the drifted shared database.
        // The seed (FSD Appendix A, PKR) runs once with the migration, only for rows that are not there.
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                IF COL_LENGTH('inventory.Products', 'CatalogProductId') IS NULL
                    ALTER TABLE [inventory].[Products] ADD [CatalogProductId] int NULL;
                IF COL_LENGTH('inventory.Products', 'IsCatalogImport') IS NULL
                    ALTER TABLE [inventory].[Products] ADD [IsCatalogImport] bit NOT NULL CONSTRAINT [DF_Products_IsCatalogImport] DEFAULT 0;
                IF COL_LENGTH('inventory.Products', 'SuggestedToCatalog') IS NULL
                    ALTER TABLE [inventory].[Products] ADD [SuggestedToCatalog] bit NOT NULL CONSTRAINT [DF_Products_SuggestedToCatalog] DEFAULT 0;
                IF COL_LENGTH('inventory.Products', 'SuggestedAt') IS NULL
                    ALTER TABLE [inventory].[Products] ADD [SuggestedAt] datetime2 NULL;
                """);

            migrationBuilder.Sql("""
                IF OBJECT_ID('inventory.CatalogCategories', 'U') IS NULL
                BEGIN
                    CREATE TABLE [inventory].[CatalogCategories] (
                        [Id] int IDENTITY(1,1) NOT NULL CONSTRAINT [PK_CatalogCategories] PRIMARY KEY,
                        [IndustryCode] nvarchar(30) NOT NULL,
                        [CategoryCode] nvarchar(20) NOT NULL,
                        [CategoryName] nvarchar(100) NOT NULL,
                        [ParentCategoryCode] nvarchar(20) NULL,
                        [Description] nvarchar(200) NULL,
                        [IconName] nvarchar(50) NULL,
                        [ProductCount] int NOT NULL CONSTRAINT [DF_CatalogCategories_ProductCount] DEFAULT 0,
                        [IsActive] bit NOT NULL CONSTRAINT [DF_CatalogCategories_IsActive] DEFAULT 1,
                        [SortOrder] int NOT NULL CONSTRAINT [DF_CatalogCategories_SortOrder] DEFAULT 0,
                        [CreatedAt] datetime2 NOT NULL CONSTRAINT [DF_CatalogCategories_CreatedAt] DEFAULT SYSUTCDATETIME(),
                        [CreatedBy] nvarchar(100) NOT NULL,
                        [ModifiedAt] datetime2 NULL);
                    CREATE UNIQUE INDEX [UQ_CC_IndustryCategory] ON [inventory].[CatalogCategories] ([IndustryCode], [CategoryCode]);
                    CREATE INDEX [IX_CC_Industry] ON [inventory].[CatalogCategories] ([IndustryCode]);
                END
                """);

            migrationBuilder.Sql("""
                IF OBJECT_ID('inventory.CatalogProducts', 'U') IS NULL
                BEGIN
                    CREATE TABLE [inventory].[CatalogProducts] (
                        [Id] int IDENTITY(1,1) NOT NULL CONSTRAINT [PK_CatalogProducts] PRIMARY KEY,
                        [Uuid] uniqueidentifier NOT NULL CONSTRAINT [DF_CatalogProducts_Uuid] DEFAULT NEWID(),
                        [CatalogCategoryId] int NOT NULL CONSTRAINT [FK_CatalogProducts_CatalogCategories_CatalogCategoryId]
                            REFERENCES [inventory].[CatalogCategories] ([Id]),
                        [Code] nvarchar(30) NOT NULL,
                        [Name] nvarchar(200) NOT NULL,
                        [Description] nvarchar(500) NULL,
                        [DefaultUomCode] nvarchar(10) NOT NULL,
                        [DefaultSalePrice] decimal(18,2) NULL,
                        [DefaultCostPrice] decimal(18,2) NULL,
                        [CurrencyCode] nvarchar(3) NULL,
                        [DefaultTaxCode] nvarchar(10) NULL,
                        [DefaultBarcode] nvarchar(50) NULL,
                        [Brand] nvarchar(100) NULL,
                        [Manufacturer] nvarchar(100) NULL,
                        [Tags] nvarchar(500) NULL,
                        [DefaultMinStock] int NULL,
                        [DefaultReorderQty] int NULL,
                        [ImportCount] int NOT NULL CONSTRAINT [DF_CatalogProducts_ImportCount] DEFAULT 0,
                        [SourceSuggestionId] int NULL,
                        [SourceTenantName] nvarchar(200) NULL,
                        [Status] nvarchar(20) NOT NULL CONSTRAINT [DF_CatalogProducts_Status] DEFAULT 'Active',
                        [IsActive] bit NOT NULL CONSTRAINT [DF_CatalogProducts_IsActive] DEFAULT 1,
                        [CreatedAt] datetime2 NOT NULL CONSTRAINT [DF_CatalogProducts_CreatedAt] DEFAULT SYSUTCDATETIME(),
                        [CreatedBy] nvarchar(100) NOT NULL,
                        [ModifiedAt] datetime2 NULL,
                        [ModifiedBy] nvarchar(100) NULL,
                        [DeletedAt] datetime2 NULL,
                        [DeletedBy] nvarchar(100) NULL,
                        CONSTRAINT [CK_CP_Status] CHECK ([Status] IN ('Active','Draft','Deprecated','Deleted')));
                    CREATE UNIQUE INDEX [UQ_CP_Uuid] ON [inventory].[CatalogProducts] ([Uuid]);
                    CREATE UNIQUE INDEX [UQ_CP_CategoryCode] ON [inventory].[CatalogProducts] ([CatalogCategoryId], [Code]);
                    CREATE INDEX [IX_CP_Category] ON [inventory].[CatalogProducts] ([CatalogCategoryId]);
                    CREATE INDEX [IX_CP_Name] ON [inventory].[CatalogProducts] ([Name]);
                END
                """);

            migrationBuilder.Sql("""
                IF OBJECT_ID('inventory.CatalogProductImports', 'U') IS NULL
                BEGIN
                    CREATE TABLE [inventory].[CatalogProductImports] (
                        [Id] int IDENTITY(1,1) NOT NULL CONSTRAINT [PK_CatalogProductImports] PRIMARY KEY,
                        [OrganizationId] uniqueidentifier NOT NULL,
                        [CatalogProductId] int NOT NULL CONSTRAINT [FK_CatalogProductImports_CatalogProducts_CatalogProductId]
                            REFERENCES [inventory].[CatalogProducts] ([Id]),
                        [TenantProductId] int NOT NULL CONSTRAINT [FK_CatalogProductImports_Products_TenantProductId]
                            REFERENCES [inventory].[Products] ([Id]) ON DELETE CASCADE,
                        [ImportedAt] datetime2 NOT NULL CONSTRAINT [DF_CatalogProductImports_ImportedAt] DEFAULT SYSUTCDATETIME(),
                        [ImportedBy] nvarchar(100) NOT NULL);
                    CREATE UNIQUE INDEX [UQ_CPI_OrgCatalog] ON [inventory].[CatalogProductImports] ([OrganizationId], [CatalogProductId]);
                    CREATE INDEX [IX_CPI_CatalogProduct] ON [inventory].[CatalogProductImports] ([CatalogProductId]);
                    CREATE INDEX [IX_CPI_TenantProduct] ON [inventory].[CatalogProductImports] ([TenantProductId]);
                END
                """);

            migrationBuilder.Sql("""
                IF OBJECT_ID('inventory.CatalogSuggestions', 'U') IS NULL
                BEGIN
                    CREATE TABLE [inventory].[CatalogSuggestions] (
                        [Id] int IDENTITY(1,1) NOT NULL CONSTRAINT [PK_CatalogSuggestions] PRIMARY KEY,
                        [SourceOrgId] uniqueidentifier NOT NULL,
                        [SourceOrgName] nvarchar(200) NOT NULL,
                        [SourceProductId] int NOT NULL,
                        [ProductName] nvarchar(200) NOT NULL,
                        [ProductCode] nvarchar(30) NULL,
                        [ProductDescription] nvarchar(500) NULL,
                        [CategoryCode] nvarchar(20) NOT NULL,
                        [UomCode] nvarchar(20) NOT NULL,
                        [Barcode] nvarchar(50) NULL,
                        [Brand] nvarchar(100) NULL,
                        [SuggestedCatalogCategoryId] int NULL,
                        [Status] nvarchar(20) NOT NULL CONSTRAINT [DF_CatalogSuggestions_Status] DEFAULT 'Pending',
                        [ReviewedAt] datetime2 NULL,
                        [ReviewedBy] nvarchar(100) NULL,
                        [ReviewNote] nvarchar(500) NULL,
                        [ApprovedCatalogProductId] int NULL CONSTRAINT [FK_CatalogSuggestions_CatalogProducts_ApprovedCatalogProductId]
                            REFERENCES [inventory].[CatalogProducts] ([Id]),
                        [CreatedAt] datetime2 NOT NULL CONSTRAINT [DF_CatalogSuggestions_CreatedAt] DEFAULT SYSUTCDATETIME(),
                        CONSTRAINT [CK_CS_Status] CHECK ([Status] IN ('Pending','Approved','Rejected','Duplicate','Ignored')));
                    CREATE INDEX [IX_CS_Status] ON [inventory].[CatalogSuggestions] ([Status], [CreatedAt] DESC);
                    CREATE INDEX [IX_CS_Category] ON [inventory].[CatalogSuggestions] ([CategoryCode]);
                    CREATE INDEX [IX_CS_SourceOrg] ON [inventory].[CatalogSuggestions] ([SourceOrgId]);
                    CREATE UNIQUE INDEX [UQ_CS_SourceProduct] ON [inventory].[CatalogSuggestions] ([SourceOrgId], [SourceProductId]);
                    CREATE INDEX [IX_CatalogSuggestions_ApprovedCatalogProductId] ON [inventory].[CatalogSuggestions] ([ApprovedCatalogProductId]);
                END
                """);

            migrationBuilder.Sql("""
                IF OBJECT_ID('inventory.CatalogOrgSettings', 'U') IS NULL
                BEGIN
                    CREATE TABLE [inventory].[CatalogOrgSettings] (
                        [Id] int IDENTITY(1,1) NOT NULL CONSTRAINT [PK_CatalogOrgSettings] PRIMARY KEY,
                        [OrganizationId] uniqueidentifier NOT NULL,
                        [ShareSuggestions] bit NOT NULL CONSTRAINT [DF_CatalogOrgSettings_ShareSuggestions] DEFAULT 0,
                        [ModifiedAt] datetime2 NULL,
                        [ModifiedBy] nvarchar(100) NULL);
                    CREATE UNIQUE INDEX [IX_CatalogOrgSettings_OrganizationId] ON [inventory].[CatalogOrgSettings] ([OrganizationId]);
                END
                """);

            migrationBuilder.Sql("""
                INSERT INTO [inventory].[CatalogCategories] ([IndustryCode], [CategoryCode], [CategoryName], [SortOrder], [CreatedBy], [ProductCount], [IsActive], [CreatedAt])
                SELECT 'TRADING', v.[Code], v.[Name], v.[Sort], N'seed', 0, 1, SYSUTCDATETIME()
                FROM (VALUES ('OFF-FURN', N'Office Furniture', 1), ('OFF-SUPP', N'Office Supplies', 2), ('ELEC', N'Electronics', 3)) v([Code], [Name], [Sort])
                WHERE NOT EXISTS (SELECT 1 FROM [inventory].[CatalogCategories] c WHERE c.[IndustryCode] = 'TRADING' AND c.[CategoryCode] = v.[Code]);

                INSERT INTO [inventory].[CatalogProducts] ([CatalogCategoryId], [Code], [Name], [DefaultUomCode], [DefaultSalePrice], [DefaultCostPrice], [CurrencyCode], [CreatedBy], [Uuid], [ImportCount], [Status], [IsActive], [CreatedAt])
                SELECT c.[Id], v.[Code], v.[Name], v.[Uom], v.[Sale], v.[Cost], 'PKR', N'seed', NEWID(), 0, 'Active', 1, SYSUTCDATETIME()
                FROM (VALUES
                    ('OFF-FURN', 'OFT-001', N'Executive Table 4x2.5 ft',        'PCS', 25000, 18000),
                    ('OFF-FURN', 'OFT-002', N'Office Chair — Mesh Back',        'PCS', 15000, 10000),
                    ('OFF-FURN', 'OFT-003', N'Computer Desk — L-Shape',         'PCS', 32000, 22000),
                    ('OFF-FURN', 'OFT-004', N'Filing Cabinet — 4 Drawer',       'PCS', 18000, 12000),
                    ('OFF-FURN', 'OFT-005', N'Bookshelf — 5 Tier',              'PCS', 12000,  8000),
                    ('OFF-FURN', 'OFT-006', N'Conference Table — 8 Seater',     'PCS', 45000, 30000),
                    ('OFF-FURN', 'OFT-007', N'Reception Desk',                  'PCS', 35000, 24000),
                    ('OFF-FURN', 'OFT-008', N'Visitor Chair — Cushioned',       'PCS',  8000,  5500),
                    ('OFF-SUPP', 'OFS-001', N'A4 Paper Ream (500 sheets)',      'PCS',  1200,   900),
                    ('OFF-SUPP', 'OFS-002', N'Whiteboard Marker Set (4 colors)','PCS',   350,   220),
                    ('OFF-SUPP', 'OFS-003', N'Stapler — Heavy Duty',            'PCS',   800,   500),
                    ('OFF-SUPP', 'OFS-004', N'Paper Clip Box (100 pcs)',        'BOX',   150,    90),
                    ('OFF-SUPP', 'OFS-005', N'Printer Toner — Universal',       'PCS',  4500,  3200),
                    ('ELEC',     'ELE-001', N'LED Monitor 24 inch',             'PCS', 35000, 26000),
                    ('ELEC',     'ELE-002', N'Wireless Keyboard + Mouse',       'PCS',  3500,  2200),
                    ('ELEC',     'ELE-003', N'UPS 1000VA',                      'PCS', 12000,  8500),
                    ('ELEC',     'ELE-004', N'Network Switch 8-Port',           'PCS',  5500,  3800),
                    ('ELEC',     'ELE-005', N'Webcam HD 1080p',                 'PCS',  4000,  2800)
                ) v([Category], [Code], [Name], [Uom], [Sale], [Cost])
                JOIN [inventory].[CatalogCategories] c ON c.[IndustryCode] = 'TRADING' AND c.[CategoryCode] = v.[Category]
                WHERE NOT EXISTS (SELECT 1 FROM [inventory].[CatalogProducts] p WHERE p.[CatalogCategoryId] = c.[Id] AND p.[Code] = v.[Code]);

                UPDATE c SET [ProductCount] = (SELECT COUNT(*) FROM [inventory].[CatalogProducts] p WHERE p.[CatalogCategoryId] = c.[Id] AND p.[Status] <> 'Deleted')
                FROM [inventory].[CatalogCategories] c;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CatalogOrgSettings",
                schema: "inventory");

            migrationBuilder.DropTable(
                name: "CatalogProductImports",
                schema: "inventory");

            migrationBuilder.DropTable(
                name: "CatalogSuggestions",
                schema: "inventory");

            migrationBuilder.DropTable(
                name: "CatalogProducts",
                schema: "inventory");

            migrationBuilder.DropTable(
                name: "CatalogCategories",
                schema: "inventory");

            migrationBuilder.DropColumn(
                name: "CatalogProductId",
                schema: "inventory",
                table: "Products");

            migrationBuilder.DropColumn(
                name: "IsCatalogImport",
                schema: "inventory",
                table: "Products");

            migrationBuilder.DropColumn(
                name: "SuggestedAt",
                schema: "inventory",
                table: "Products");

            migrationBuilder.DropColumn(
                name: "SuggestedToCatalog",
                schema: "inventory",
                table: "Products");
        }
    }
}
