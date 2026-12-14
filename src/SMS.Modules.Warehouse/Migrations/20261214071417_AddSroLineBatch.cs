using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SMS.Modules.Warehouse.Migrations
{
    /// <inheritdoc />
    public partial class AddSroLineBatch : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "BatchNumber",
                schema: "warehouse",
                table: "supplier_return_order_lines",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "VariantUuid",
                schema: "warehouse",
                table: "supplier_return_order_lines",
                type: "uniqueidentifier",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "BatchNumber",
                schema: "warehouse",
                table: "supplier_return_order_lines");

            migrationBuilder.DropColumn(
                name: "VariantUuid",
                schema: "warehouse",
                table: "supplier_return_order_lines");
        }
    }
}
