using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using SMS.Modules.Finance.Data;

#nullable disable

namespace SMS.Modules.Finance.Migrations
{
    /// <summary>
    /// Units per pack of a loose POS line, so its cost and the sales reports count packs. Nullable (null = whole packs) and
    /// guarded: startup migrates shared databases, a re-run must not fail. Lines posted before this stay as they were.
    /// </summary>
    [DbContext(typeof(FinanceDbContext))]
    [Migration("20261222120000_Pharmacy_LooseInvoiceLines")]
    public partial class Pharmacy_LooseInvoiceLines : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                IF OBJECT_ID(N'finance.sales_invoice_lines') IS NOT NULL AND COL_LENGTH(N'finance.sales_invoice_lines', N'UnitsPerPack') IS NULL
                ALTER TABLE [finance].[sales_invoice_lines] ADD [UnitsPerPack] int NULL;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                IF COL_LENGTH(N'finance.sales_invoice_lines', N'UnitsPerPack') IS NOT NULL
                ALTER TABLE [finance].[sales_invoice_lines] DROP COLUMN [UnitsPerPack];
                """);
        }
    }
}
