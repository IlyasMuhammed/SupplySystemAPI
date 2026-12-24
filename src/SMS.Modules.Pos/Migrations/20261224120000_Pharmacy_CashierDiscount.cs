using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using SMS.Modules.Pos.Data;

#nullable disable

namespace SMS.Modules.Pos.Migrations
{
    /// <summary>
    /// The cashier's discount limit of a store and a regular customer's saved discount. Nullable and guarded: startup migrates
    /// shared databases, a re-run must not fail.
    /// </summary>
    [DbContext(typeof(PosDbContext))]
    [Migration("20261224120000_Pharmacy_CashierDiscount")]
    public partial class Pharmacy_CashierDiscount : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                IF OBJECT_ID(N'pos.stores') IS NOT NULL AND COL_LENGTH(N'pos.stores', N'CashierDiscountLimitPct') IS NULL ALTER TABLE [pos].[stores] ADD [CashierDiscountLimitPct] decimal(9,4) NULL;
                IF OBJECT_ID(N'pos.customer_pos_settings') IS NOT NULL AND COL_LENGTH(N'pos.customer_pos_settings', N'DefaultDiscountPct') IS NULL ALTER TABLE [pos].[customer_pos_settings] ADD [DefaultDiscountPct] decimal(9,4) NULL;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                IF COL_LENGTH(N'pos.stores', N'CashierDiscountLimitPct') IS NOT NULL ALTER TABLE [pos].[stores] DROP COLUMN [CashierDiscountLimitPct];
                IF COL_LENGTH(N'pos.customer_pos_settings', N'DefaultDiscountPct') IS NOT NULL ALTER TABLE [pos].[customer_pos_settings] DROP COLUMN [DefaultDiscountPct];
                """);
        }
    }
}
