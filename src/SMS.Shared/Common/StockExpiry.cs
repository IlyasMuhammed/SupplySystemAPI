namespace SMS.Shared.Common;

/// <summary>
/// When stock counts as expired. An expiry date is a calendar date and stock is sellable through it, so "today" is the
/// date where the business is, not in UTC. Used by every path that picks stock out to a customer or a job.
/// </summary>
public sealed class ExpiryCalendar
{
    private readonly string? _timeZoneId;

    private ExpiryCalendar(DateTime utc, string? timeZoneId)
    {
        _timeZoneId = timeZoneId;
        Today       = LocalDate(utc, timeZoneId);
    }

    /// <summary>The calendar date the business is on. A stored expiry before this date has passed.</summary>
    public DateTime Today { get; }

    public bool IsExpired(DateTime? expiryDate) => expiryDate is { } expiry && ExpiryDay(expiry) < Today;

    /// <summary>The day printed on the pack, as this business reads a stored expiry.</summary>
    public DateOnly DayOf(DateTime stored) => DateOnly.FromDateTime(ExpiryDay(stored));

    /// <summary>
    /// The day printed on the pack. A date saved without a time is that day. A date saved with a time is a local midnight
    /// sent as UTC (the goods-receipt screens do this), so it is read back in the business's zone.
    /// </summary>
    private DateTime ExpiryDay(DateTime stored) =>
        stored.TimeOfDay == TimeSpan.Zero ? stored.Date : LocalDate(stored, _timeZoneId);

    /// <summary>The calendar as it stood at <paramref name="utc"/>; an empty or unknown zone means UTC.</summary>
    public static ExpiryCalendar At(DateTime utc, string? timeZoneId) => new(utc, timeZoneId);

    /// <summary>The calendar in the organization's own time zone, now or at <paramref name="asOfUtc"/>.</summary>
    public static async Task<ExpiryCalendar> ForOrganizationAsync(
        IOrganizationTimeZoneLookup? zones, Guid organizationId, CancellationToken ct = default, DateTime? asOfUtc = null) =>
        At(asOfUtc ?? DateTime.UtcNow, zones is null ? null : await zones.GetTimeZoneAsync(organizationId, ct));

    private static DateTime LocalDate(DateTime utc, string? timeZoneId) =>
        !string.IsNullOrWhiteSpace(timeZoneId) && TimeZoneInfo.TryFindSystemTimeZoneById(timeZoneId.Trim(), out var zone)
            ? TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), zone).Date
            : utc.Date;
}
