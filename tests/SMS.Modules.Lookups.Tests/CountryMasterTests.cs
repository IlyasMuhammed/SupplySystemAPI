using System.Security.Claims;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using SMS.Modules.Lookups.Controllers;
using SMS.Modules.Lookups.Data;
using SMS.Modules.Lookups.Domain;
using SMS.Modules.Lookups.Models;
using SMS.Modules.Lookups.Services;
using SMS.Shared.Authorization;
using SMS.Shared.Common;
using SMS.Shared.Exceptions;
using Xunit;

namespace SMS.Modules.Lookups.Tests;

/// <summary>A51 P1 — country master: idempotent seeding, CRUD rules, super-admin gating.</summary>
public sealed class CountryMasterTests
{
    private static LookupsDbContext NewDb() =>
        new(new DbContextOptionsBuilder<LookupsDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options, new StaticTenantContext());

    [Fact]
    public async Task Seeding_creates_the_four_countries_once_and_is_idempotent()
    {
        var db = NewDb();
        var seeder = new LookupsDataSeeder(db);
        await seeder.SeedCountryMasterAsync();
        await seeder.SeedCountryMasterAsync();
        await new LookupsDataSeeder(db).SeedCountryMasterAsync();

        var rows = await db.Countries.ToListAsync();
        rows.Should().HaveCount(4);
        var pk = rows.Single(c => c.Code == "PK");
        (pk.CurrencyCode, pk.DefaultTimezone, pk.FiscalYearStartMonth, pk.PhoneCode, pk.DateFormat, pk.IsActive)
            .Should().Be(("PKR", "Asia/Karachi", 7, "+92", "DD/MM/YYYY", true));
        var ae = rows.Single(c => c.Code == "AE");
        (ae.CurrencyCode, ae.DefaultTimezone, ae.FiscalYearStartMonth, ae.PhoneCode).Should().Be(("AED", "Asia/Dubai", 1, "+971"));
        var sa = rows.Single(c => c.Code == "SA");
        (sa.CurrencyCode, sa.DefaultTimezone, sa.FiscalYearStartMonth, sa.PhoneCode).Should().Be(("SAR", "Asia/Riyadh", 1, "+966"));
        var us = rows.Single(c => c.Code == "US");
        (us.CurrencyCode, us.DefaultTimezone, us.FiscalYearStartMonth, us.PhoneCode).Should().Be(("USD", "America/New_York", 1, "+1"));
    }

    [Fact]
    public async Task Seeding_updates_an_existing_row_by_code_or_by_name_and_never_duplicates()
    {
        var db = NewDb();
        db.Countries.Add(new Country { Id = Guid.NewGuid(), Name = "Pakistan", Code = "pk", IsActive = true });       // by code, any case
        db.Countries.Add(new Country { Id = Guid.NewGuid(), Name = "Saudi Arabia", Code = null, IsActive = true });   // legacy row without a code
        db.Countries.Add(new Country { Id = Guid.NewGuid(), Name = "United States", Code = "USA", IsActive = true }); // other code: left alone
        await db.SaveChangesAsync();

        await new LookupsDataSeeder(db).SeedCountryMasterAsync();
        var rows = await db.Countries.ToListAsync();

        rows.Count(c => c.Name == "Pakistan").Should().Be(1);
        rows.Single(c => c.Name == "Pakistan").CurrencyCode.Should().Be("PKR");
        rows.Single(c => c.Name == "Pakistan").FiscalYearStartMonth.Should().Be(7);
        rows.Single(c => c.Name == "Saudi Arabia").Code.Should().Be("SA");
        rows.Single(c => c.Name == "Saudi Arabia").CurrencyCode.Should().Be("SAR");
        rows.Single(c => c.Code == "USA").CurrencyCode.Should().BeNull("a row with a different code is not ours to configure");
        rows.Should().Contain(c => c.Code == "US", "the US row is added next to it");
        rows.Count(c => c.Code == "AE").Should().Be(1);
    }

    [Fact]
    public async Task Seeding_keeps_a_super_admins_edits()
    {
        var db = NewDb();
        await new LookupsDataSeeder(db).SeedCountryMasterAsync();
        var pk = await db.Countries.SingleAsync(c => c.Code == "PK");
        pk.CurrencyCode = "USD"; pk.FiscalYearStartMonth = 4; pk.DefaultTimezone = "Asia/Dubai"; pk.IsActive = false;
        await db.SaveChangesAsync();

        await new LookupsDataSeeder(db).SeedCountryMasterAsync();
        var after = await db.Countries.AsNoTracking().SingleAsync(c => c.Code == "PK");
        (after.CurrencyCode, after.FiscalYearStartMonth, after.DefaultTimezone, after.IsActive).Should().Be(("USD", 4, "Asia/Dubai", false));
    }

    // ── service ─────────────────────────────────────────────────────────────

    private static async Task<(LookupsDbContext Db, CountryAdminService Svc)> SeededAsync()
    {
        var db = NewDb();
        await new LookupsDataSeeder(db).SeedCountryMasterAsync();
        return (db, new CountryAdminService(db));
    }

    [Fact]
    public async Task List_includes_inactive_countries_in_sort_order()
    {
        var (db, svc) = await SeededAsync();
        (await db.Countries.SingleAsync(c => c.Code == "AE")).IsActive = false;
        await db.SaveChangesAsync();
        var list = await svc.ListAsync();
        list.Select(c => c.Code).Should().Equal("PK", "AE", "SA", "US");
        list.Single(c => c.Code == "AE").IsActive.Should().BeFalse();
    }

    [Fact]
    public async Task Create_normalizes_and_refuses_duplicate_code_or_name_and_bad_values()
    {
        var (_, svc) = await SeededAsync();
        var created = await svc.CreateAsync(new SaveCountryRequest
        {
            Code = " qa ", Name = " Qatar ", CurrencyCode = "qar", DefaultTimezone = "Asia/Qatar", FiscalYearStartMonth = 1, PhoneCode = "+974"
        });
        (created.Code, created.Name, created.CurrencyCode, created.IsActive, created.DateFormat).Should().Be(("QA", "Qatar", "QAR", true, "DD/MM/YYYY"));

        await svc.Invoking(s => s.CreateAsync(new SaveCountryRequest { Code = "pk", Name = "Another" })).Should().ThrowAsync<ConflictException>();
        await svc.Invoking(s => s.CreateAsync(new SaveCountryRequest { Code = "XX", Name = "pakistan" })).Should().ThrowAsync<ConflictException>();
        await svc.Invoking(s => s.CreateAsync(new SaveCountryRequest { Code = "1", Name = "Bad code" })).Should().ThrowAsync<BadRequestException>();
        await svc.Invoking(s => s.CreateAsync(new SaveCountryRequest { Code = "XY", Name = "" })).Should().ThrowAsync<BadRequestException>();
        await svc.Invoking(s => s.CreateAsync(new SaveCountryRequest { Code = "XY", Name = "Ok", FiscalYearStartMonth = 13 })).Should().ThrowAsync<BadRequestException>();
        await svc.Invoking(s => s.CreateAsync(new SaveCountryRequest { Code = "XY", Name = "Ok", CurrencyCode = "12" })).Should().ThrowAsync<BadRequestException>();
        await svc.Invoking(s => s.CreateAsync(new SaveCountryRequest { Code = "XY", Name = "Ok", PhoneCode = "abc" })).Should().ThrowAsync<BadRequestException>();
        // A timezone must be a real one: "Egypt" and "Asia/Karachee" are refused, "Africa/Cairo" is kept.
        await svc.Invoking(s => s.CreateAsync(new SaveCountryRequest { Code = "XY", Name = "Ok", DefaultTimezone = "Egypt Time" })).Should().ThrowAsync<BadRequestException>();
        await svc.Invoking(s => s.CreateAsync(new SaveCountryRequest { Code = "XY", Name = "Ok", DefaultTimezone = "Asia/Karachee" })).Should().ThrowAsync<BadRequestException>();
        (await svc.CreateAsync(new SaveCountryRequest { Code = "XZ", Name = "Cairoland", DefaultTimezone = " Africa/Cairo " })).DefaultTimezone.Should().Be("Africa/Cairo");
    }

    [Fact]
    public async Task Update_changes_the_fields_but_not_the_code()
    {
        var (db, svc) = await SeededAsync();
        var id = (await db.Countries.SingleAsync(c => c.Code == "US")).Id;
        var updated = await svc.UpdateAsync(id, new SaveCountryRequest
        {
            Code = "us", Name = "United States of America", CurrencyCode = "USD", DefaultTimezone = "America/Chicago", FiscalYearStartMonth = 10, DateFormat = "MM/DD/YYYY", SortOrder = 7
        });
        (updated.Name, updated.DefaultTimezone, updated.FiscalYearStartMonth, updated.DateFormat, updated.SortOrder)
            .Should().Be(("United States of America", "America/Chicago", 10, "MM/DD/YYYY", 7));
        updated.IsActive.Should().BeTrue("IsActive is untouched when not sent");

        await svc.Invoking(s => s.UpdateAsync(id, new SaveCountryRequest { Code = "UK", Name = "x" })).Should().ThrowAsync<BadRequestException>();
        await svc.Invoking(s => s.UpdateAsync(id, new SaveCountryRequest { Name = "Pakistan" })).Should().ThrowAsync<ConflictException>();
        await svc.Invoking(s => s.UpdateAsync(Guid.NewGuid(), new SaveCountryRequest { Name = "x" })).Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task Activate_and_deactivate_toggle_the_flag()
    {
        var (db, svc) = await SeededAsync();
        var id = (await db.Countries.SingleAsync(c => c.Code == "SA")).Id;
        (await svc.SetActiveAsync(id, false)).IsActive.Should().BeFalse();
        (await svc.SetActiveAsync(id, true)).IsActive.Should().BeTrue();
    }

    [Fact]
    public async Task Delete_is_refused_while_the_country_has_cities()
    {
        var (db, svc) = await SeededAsync();
        var pk = await db.Countries.SingleAsync(c => c.Code == "PK");
        db.Cities.Add(new City { Id = Guid.NewGuid(), Name = "Karachi", CountryId = pk.Id, IsActive = true });
        await db.SaveChangesAsync();

        await svc.Invoking(s => s.DeleteAsync(pk.Id)).Should().ThrowAsync<ConflictException>();
        var us = await db.Countries.SingleAsync(c => c.Code == "US");
        await svc.DeleteAsync(us.Id);
        (await db.Countries.AnyAsync(c => c.Code == "US")).Should().BeFalse();
    }

    // ── gating ──────────────────────────────────────────────────────────────

    [Fact]
    public void The_admin_controller_is_super_admin_only_and_an_org_user_gets_403()
    {
        var type = typeof(CountriesAdminController);
        var attr = type.GetCustomAttributes(typeof(RequireSuperAdminAttribute), true).Should().ContainSingle().Subject.As<RequireSuperAdminAttribute>();
        type.GetCustomAttributes(typeof(RequirePermissionAttribute), true).Should().ContainSingle();
        type.GetCustomAttributes(typeof(RouteAttribute), true).Cast<RouteAttribute>().Single().Template.Should().Be("api/system/countries");
        type.GetConstructors().Should().NotBeEmpty("MVC activates controllers through public constructors");

        FilterContext orgUser = new(superAdmin: false);
        attr.OnAuthorization(orgUser.Context);
        orgUser.Context.Result.Should().BeOfType<ObjectResult>().Which.StatusCode.Should().Be(403);

        FilterContext admin = new(superAdmin: true);
        attr.OnAuthorization(admin.Context);
        admin.Context.Result.Should().BeNull();
    }

    private sealed class FilterContext
    {
        public AuthorizationFilterContext Context { get; }
        public FilterContext(bool superAdmin)
        {
            var claims = superAdmin ? new[] { new Claim("is_super_admin", "true") } : Array.Empty<Claim>();
            var http = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(claims, "test")) };
            Context = new AuthorizationFilterContext(new ActionContext(http, new RouteData(), new ActionDescriptor()), []);
        }
    }
}

/// <summary>A51 P1 on real SQL Server (LocalDB only): the guarded column SQL over a legacy-shaped Countries table.</summary>
[Trait("Category", "LocalDb")]
public sealed class CountryMasterLocalDbTests : IDisposable
{
    private readonly string _db = "A51_LookupsCountry_" + Guid.NewGuid().ToString("N")[..12];
    private static string Conn(string db) => $"Server=(localdb)\\MSSQLLocalDB;Database={db};Trusted_Connection=True;TrustServerCertificate=True";

    private static async Task ExecAsync(string db, string sql)
    {
        await using var c = new SqlConnection(Conn(db));
        await c.OpenAsync();
        await using var cmd = new SqlCommand(sql, c);
        await cmd.ExecuteNonQueryAsync();
    }

    [Fact]
    public async Task Guarded_column_sql_and_seed_run_twice_on_a_legacy_table_without_duplicates()
    {
        await ExecAsync("master", $"CREATE DATABASE [{_db}]");
        await ExecAsync(_db, "CREATE SCHEMA [lookups];");
        await ExecAsync(_db, """
            CREATE TABLE [lookups].[Countries] ([Id] uniqueidentifier NOT NULL PRIMARY KEY, [Name] nvarchar(200) NOT NULL, [Code] nvarchar(10) NULL, [IsActive] bit NOT NULL);
            INSERT INTO [lookups].[Countries] VALUES (NEWID(), N'Pakistan', N'PK', 1), (NEWID(), N'Germany', N'DE', 1);
            """);

        for (var i = 0; i < 2; i++)
        {
            await using var db = new LookupsDbContext(new DbContextOptionsBuilder<LookupsDbContext>().UseSqlServer(Conn(_db)).Options, new StaticTenantContext());
            var seeder = new LookupsDataSeeder(db);
            await seeder.EnsureCountryMasterColumnsAsync();
            await seeder.SeedCountryMasterAsync();
        }
        await ExecAsync(_db, CountryMasterSql.Up); // and the migration's SQL once more

        await using var check = new LookupsDbContext(new DbContextOptionsBuilder<LookupsDbContext>().UseSqlServer(Conn(_db)).Options, new StaticTenantContext());
        var rows = await check.Countries.AsNoTracking().ToListAsync();
        rows.Should().HaveCount(5); // PK, DE (untouched), AE, SA, US
        rows.Single(c => c.Code == "PK").FiscalYearStartMonth.Should().Be(7);
        var de = rows.Single(c => c.Code == "DE");
        (de.CurrencyCode, de.FiscalYearStartMonth, de.DateFormat, de.SortOrder).Should().Be((null, 1, "DD/MM/YYYY", 0));
    }

    public void Dispose()
    {
        SqlConnection.ClearAllPools();
        using var c = new SqlConnection(Conn("master"));
        c.Open();
        using var cmd = new SqlCommand($"IF DB_ID('{_db}') IS NOT NULL BEGIN ALTER DATABASE [{_db}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{_db}]; END", c);
        cmd.ExecuteNonQuery();
    }
}
