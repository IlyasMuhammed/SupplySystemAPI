using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using SMS.Modules.Lookups.Data;
using SMS.Modules.Lookups.Domain;
using SMS.Modules.Lookups.Services;
using SMS.Shared.Common;
using Xunit;

namespace SMS.Modules.Lookups.Tests;

/// <summary>A51 P3 — ICountryLookup, the contract the Create Organization flow validates a country with.</summary>
public sealed class CountryLookupTests
{
    private static LookupsDbContext NewDb() =>
        new(new DbContextOptionsBuilder<LookupsDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options, new StaticTenantContext());

    [Fact]
    public async Task Finds_a_country_by_code_in_any_case_with_its_default_timezone()
    {
        await using var db = NewDb();
        db.Countries.AddRange(
            new Country { Id = Guid.NewGuid(), Name = "Pakistan", Code = "PK", IsActive = true, DefaultTimezone = " Asia/Karachi ", CurrencyCode = "PKR" },
            new Country { Id = Guid.NewGuid(), Name = "Old", Code = "OL", IsActive = false },
            new Country { Id = Guid.NewGuid(), Name = "No code", Code = null, IsActive = true });
        await db.SaveChangesAsync();
        ICountryLookup lookup = new CountryLookup(db);

        (await lookup.FindByCodeAsync("pk"))!.Should().Be(new CountryInfo("PK", "Pakistan", "Asia/Karachi", "PKR", true));
        (await lookup.FindByCodeAsync(" PK "))!.Name.Should().Be("Pakistan");
        (await lookup.FindByCodeAsync("OL"))!.IsActive.Should().BeFalse();
        (await lookup.FindByCodeAsync("OL"))!.DefaultTimezone.Should().BeNull();
        (await lookup.FindByCodeAsync("ZZ")).Should().BeNull();
        (await lookup.FindByCodeAsync("")).Should().BeNull();
    }
}
