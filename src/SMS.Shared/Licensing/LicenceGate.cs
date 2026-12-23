namespace SMS.Shared.Licensing;

/// <summary>Decides whether this computer may run SMS now. Used only where the program was built with our public key inside
/// (the pharmacy package); the hosted service has no licence check.</summary>
public sealed class LicenceGate
{
    public const int GraceDays = 7;
    public const int WarnDays = 30;

    private static readonly TimeSpan Recheck = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan RememberEvery = TimeSpan.FromMinutes(10);
    /// <summary>A clock corrected by a time server, or a day's difference between two time zones, is not "turned back".</summary>
    private static readonly TimeSpan ClockSlack = TimeSpan.FromDays(1);

    private readonly ILicenceStore _store;
    private readonly string _publicKeyXml;
    private readonly ComputerCode _computer;
    private readonly TimeProvider _time;
    private readonly object _lock = new();

    private LicenceRecord? _record;
    private LicenceStatus? _status;
    private long _checkedAt;

    public LicenceGate(ILicenceStore store, string publicKeyXml, ComputerCode computer, TimeProvider? time = null)
    {
        _store = store;
        _publicKeyXml = publicKeyXml;
        _computer = computer;
        _time = time ?? TimeProvider.System;
    }

    public LicenceStatus Current()
    {
        lock (_lock)
        {
            // Elapsed time, not the clock: turning the clock back must not keep an old answer alive.
            if (_status is not null && _time.GetElapsedTime(_checkedAt) < Recheck) return _status;
            return Check();
        }
    }

    /// <summary>Loads a licence file. Returns null when it was accepted, otherwise why not; a refused file changes nothing.</summary>
    public string? Activate(string? text)
    {
        lock (_lock)
        {
            var record = _record ??= _store.Load();
            var licence = Licence.Read(text, _publicKeyXml);
            if (licence is null) return "This is not a valid SMS licence file. Ask us to send it again.";
            if (!licence.Computer.IsSameComputerAs(_computer)) return "This licence is for another computer. Send us the code of this computer.";

            var now = _time.GetUtcNow().UtcDateTime;
            var today = Today();
            if (today > licence.Expires) return $"This licence ended on {licence.Expires:dd MMM yyyy}. Ask us for a new one.";
            if (today < licence.Issued.AddDays(-1)) return "The date of this computer is wrong. Correct it and load the licence again.";

            // A date that was once wrongly in the future would lock the computer for good; only a licence never loaded before clears it.
            var isNew = !record.UsedIds.Contains(licence.Id);
            var seen = isNew ? now : Later(record.LastSeenUtc, now);
            if (!isNew && seen - now > ClockSlack) return ClockMessage;

            _record = new LicenceRecord(text, seen, isNew ? [.. record.UsedIds, licence.Id] : record.UsedIds);
            _store.Save(_record);
            Check();
            return null;
        }
    }

    private const string ClockMessage = "The date of this computer is earlier than it was before. Correct the date and time, then open SMS again.";

    private LicenceStatus Check()
    {
        var record = _record ??= _store.Load();
        var now = _time.GetUtcNow().UtcDateTime;
        _status = Evaluate(record, now);
        _checkedAt = _time.GetTimestamp();

        if (_status.CanRead && (record.LastSeenUtc is null || now - record.LastSeenUtc > RememberEvery))
        {
            _record = record with { LastSeenUtc = now };
            _store.Save(_record);
        }
        return _status;
    }

    private LicenceStatus Evaluate(LicenceRecord record, DateTime now)
    {
        var code = _computer.ToString();
        if (string.IsNullOrWhiteSpace(record.Text) || Licence.Read(record.Text, _publicKeyXml) is not { } licence)
            return new LicenceStatus(LicenceState.NotActivated, "SMS needs a licence for this computer.", code);

        LicenceStatus With(LicenceState state, string message, int? days = null) => new(state, message, code, licence.Pharmacy, licence.Expires, days);

        if (!licence.Computer.IsSameComputerAs(_computer))
            return With(LicenceState.WrongComputer, "This licence is for another computer. Send us the code of this computer.");

        var today = Today();
        if (record.LastSeenUtc - now > ClockSlack || today < licence.Issued.AddDays(-1))
            return With(LicenceState.ClockTurnedBack, ClockMessage);

        var left = licence.Expires.DayNumber - today.DayNumber;
        if (left >= 0)
            return With(LicenceState.Active, left <= WarnDays ? $"Your SMS licence ends on {licence.Expires:dd MMM yyyy}." : "The licence is active.", left);
        return -left <= GraceDays
            ? With(LicenceState.Grace, $"Your SMS licence ended on {licence.Expires:dd MMM yyyy}. Sales stop in {GraceDays + left + 1} day(s).", left)
            : With(LicenceState.Expired, $"Your SMS licence ended on {licence.Expires:dd MMM yyyy}. You can see your records, but new sales and entries need a new licence.", left);
    }

    private DateOnly Today() => DateOnly.FromDateTime(_time.GetLocalNow().DateTime);

    private static DateTime Later(DateTime? a, DateTime b) => a is { } x && x > b ? x : b;
}
