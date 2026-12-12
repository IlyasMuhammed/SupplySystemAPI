using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using SMS.Modules.Onboarding.Data;

#nullable disable

namespace SMS.Modules.Onboarding.Migrations
{
    /// <summary>
    /// Industry presets - <c>onboarding.Industries.DefaultModuleCodes</c> (nvarchar(1000) NULL): the modules a new organization of
    /// that industry starts with. <b>Guarded and idempotent</b> (every API start migrates the shared, drifted database): the column
    /// is added only when missing. Additive only; the Pharmacy preset is set by <c>IndustrySeeder</c> at startup.
    /// </summary>
    [DbContext(typeof(OnboardingDbContext))]
    [Migration("20261211090000_IndustryDefaultModules")]
    public partial class IndustryDefaultModules : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                IF OBJECT_ID(N'[onboarding].[Industries]', N'U') IS NOT NULL AND COL_LENGTH(N'onboarding.Industries', N'DefaultModuleCodes') IS NULL
                    ALTER TABLE [onboarding].[Industries] ADD [DefaultModuleCodes] nvarchar(1000) NULL;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                IF COL_LENGTH(N'onboarding.Industries', N'DefaultModuleCodes') IS NOT NULL
                    ALTER TABLE [onboarding].[Industries] DROP COLUMN [DefaultModuleCodes];
                """);
        }
    }
}