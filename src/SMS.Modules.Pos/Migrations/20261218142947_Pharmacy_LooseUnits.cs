using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SMS.Modules.Pos.Migrations
{
    /// <inheritdoc />
    public partial class Pharmacy_LooseUnits : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Loose-unit sales (strip / tablet out of a pack). Nullable columns, guarded: startup migrates shared
            // databases, a re-run must not fail.
            migrationBuilder.Sql("""
                IF COL_LENGTH(N'pos.product_pos_settings', N'LooseUnitsPerPack') IS NULL ALTER TABLE [pos].[product_pos_settings] ADD [LooseUnitsPerPack] int NULL;
                IF COL_LENGTH(N'pos.product_pos_settings', N'LooseUnitLabel') IS NULL ALTER TABLE [pos].[product_pos_settings] ADD [LooseUnitLabel] nvarchar(30) NULL;
                IF COL_LENGTH(N'pos.product_pos_settings', N'LoosePrice') IS NULL ALTER TABLE [pos].[product_pos_settings] ADD [LoosePrice] decimal(18,2) NULL;
                IF COL_LENGTH(N'pos.order_lines', N'UnitsPerPack') IS NULL ALTER TABLE [pos].[order_lines] ADD [UnitsPerPack] int NULL;
                IF COL_LENGTH(N'pos.order_lines', N'UnitLabel') IS NULL ALTER TABLE [pos].[order_lines] ADD [UnitLabel] nvarchar(30) NULL;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                IF COL_LENGTH(N'pos.product_pos_settings', N'LooseUnitsPerPack') IS NOT NULL ALTER TABLE [pos].[product_pos_settings] DROP COLUMN [LooseUnitsPerPack];
                IF COL_LENGTH(N'pos.product_pos_settings', N'LooseUnitLabel') IS NOT NULL ALTER TABLE [pos].[product_pos_settings] DROP COLUMN [LooseUnitLabel];
                IF COL_LENGTH(N'pos.product_pos_settings', N'LoosePrice') IS NOT NULL ALTER TABLE [pos].[product_pos_settings] DROP COLUMN [LoosePrice];
                IF COL_LENGTH(N'pos.order_lines', N'UnitsPerPack') IS NOT NULL ALTER TABLE [pos].[order_lines] DROP COLUMN [UnitsPerPack];
                IF COL_LENGTH(N'pos.order_lines', N'UnitLabel') IS NOT NULL ALTER TABLE [pos].[order_lines] DROP COLUMN [UnitLabel];
                """);
        }
    }
}
