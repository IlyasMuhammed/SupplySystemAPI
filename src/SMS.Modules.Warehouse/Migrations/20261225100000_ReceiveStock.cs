using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using SMS.Modules.Warehouse.Data;

#nullable disable

namespace SMS.Modules.Warehouse.Migrations
{
    /// <summary>
    /// Receive Stock: the bill's total, and per line what came free, the billed price, the new selling price and whether the line was
    /// not on the order. Guarded: startup migrates shared databases, a re-run must not fail.
    /// </summary>
    [DbContext(typeof(WarehouseDbContext))]
    [Migration("20261225100000_ReceiveStock")]
    public partial class ReceiveStock : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                IF OBJECT_ID(N'warehouse.grns') IS NOT NULL AND COL_LENGTH(N'warehouse.grns', N'BillTotal') IS NULL ALTER TABLE [warehouse].[grns] ADD [BillTotal] decimal(18,2) NULL;
                IF OBJECT_ID(N'warehouse.grn_lines') IS NOT NULL AND COL_LENGTH(N'warehouse.grn_lines', N'QtyFree') IS NULL ALTER TABLE [warehouse].[grn_lines] ADD [QtyFree] decimal(18,4) NOT NULL DEFAULT 0;
                IF OBJECT_ID(N'warehouse.grn_lines') IS NOT NULL AND COL_LENGTH(N'warehouse.grn_lines', N'BillPrice') IS NULL ALTER TABLE [warehouse].[grn_lines] ADD [BillPrice] decimal(18,2) NULL;
                IF OBJECT_ID(N'warehouse.grn_lines') IS NOT NULL AND COL_LENGTH(N'warehouse.grn_lines', N'SalePrice') IS NULL ALTER TABLE [warehouse].[grn_lines] ADD [SalePrice] decimal(18,2) NULL;
                IF OBJECT_ID(N'warehouse.grn_lines') IS NOT NULL AND COL_LENGTH(N'warehouse.grn_lines', N'AddedOnReceipt') IS NULL ALTER TABLE [warehouse].[grn_lines] ADD [AddedOnReceipt] bit NOT NULL DEFAULT 0;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // The columns stay: older code ignores them, and QtyFree is stock that was received.
        }
    }
}
