using System.Text.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace SMS.Modules.Pos.Tests;

/// <summary>Stored instants must come back marked UTC, or the till shows them as local time.</summary>
public class UtcTimestampTests
{
    [Fact]
    public async Task Timestamps_read_from_the_database_are_utc_and_business_date_is_not()
    {
        var h = new PosHarness();
        await h.OpenShiftAsync();
        var stored = await h.Db.Shifts.FirstAsync();
        // What SQL Server hands back: the right instant with no kind.
        stored.OpenedAt = new DateTime(2026, 12, 8, 11, 14, 58, DateTimeKind.Unspecified);
        stored.ClosedAt = new DateTime(2026, 12, 8, 11, 26, 24, DateTimeKind.Unspecified);
        stored.BusinessDate = new DateTime(2026, 12, 8);
        await h.Db.SaveChangesAsync();

        var read = await h.NewDb(h.Tenant).Shifts.FirstAsync();

        read.OpenedAt.Kind.Should().Be(DateTimeKind.Utc);
        read.ClosedAt!.Value.Kind.Should().Be(DateTimeKind.Utc);
        read.BusinessDate.Kind.Should().Be(DateTimeKind.Unspecified);
        JsonSerializer.Serialize(read.OpenedAt).Should().Be("\"2026-12-08T11:14:58Z\"");
    }
}
