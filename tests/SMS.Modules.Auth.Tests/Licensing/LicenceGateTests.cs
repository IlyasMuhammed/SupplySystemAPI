using System.Security.Cryptography;
using System.Text;
using FluentAssertions;
using SMS.Shared.Licensing;
using Xunit;

namespace SMS.Modules.Auth.Tests.Licensing;

public class LicenceGateTests
{
    private static readonly RSA Ours = RSA.Create(2048);
    private static readonly string PublicKey = Ours.ToXmlString(false);

    private static readonly ComputerCode Shop = ComputerCode.From("win-1111-aaaa", "BOARD-2222-BBBB", "MB3333CCCC", "DISK4444DDDD");
    private static readonly ComputerCode Other = ComputerCode.From("win-9999-zzzz", "BOARD-8888-YYYY", "MB7777XXXX", "DISK6666WWWW");

    private sealed class Clock(DateTime now) : TimeProvider
    {
        public DateTime Now = now;
        public long Elapsed;
        public void Go(DateTime to) { Now = to; Elapsed += TimeSpan.FromHours(1).Ticks; }
        public override DateTimeOffset GetUtcNow() => new(DateTime.SpecifyKind(Now, DateTimeKind.Utc));
        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
        public override long GetTimestamp() => Elapsed;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
    }

    private sealed class Store : ILicenceStore
    {
        public LicenceRecord Record = LicenceRecord.Empty;
        public LicenceRecord Load() => Record;
        public void Save(LicenceRecord record) => Record = record;
    }

    private static string Issue(ComputerCode computer, string issued = "2026-12-23", string expires = "2027-12-23", string id = "L1", RSA? key = null)
    {
        var payload = Encoding.UTF8.GetBytes($$"""{"id":"{{id}}","pharmacy":"Al-Shifa","issued":"{{issued}}","expires":"{{expires}}","computer":"{{computer}}"}""");
        return Convert.ToBase64String(payload) + "." + Convert.ToBase64String((key ?? Ours).SignData(payload, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1));
    }

    private readonly Clock _clock = new(new DateTime(2026, 12, 23, 9, 0, 0));
    private readonly Store _store = new();
    private LicenceGate On(ComputerCode computer) => new(_store, PublicKey, computer, _clock);

    [Fact]
    public void Without_a_licence_nothing_is_allowed()
    {
        var s = On(Shop).Current();
        s.State.Should().Be(LicenceState.NotActivated);
        s.CanRead.Should().BeFalse();
        s.CanWrite.Should().BeFalse();
        s.ComputerCode.Should().Be(Shop.ToString());
    }

    [Fact]
    public void A_licence_for_this_computer_opens_SMS_and_survives_a_restart()
    {
        On(Shop).Activate(Issue(Shop)).Should().BeNull();
        var s = On(Shop).Current();
        s.State.Should().Be(LicenceState.Active);
        s.Pharmacy.Should().Be("Al-Shifa");
        s.DaysLeft.Should().Be(365);
    }

    [Fact]
    public void Another_computer_refuses_the_file_and_changes_nothing()
    {
        On(Other).Activate(Issue(Shop)).Should().Contain("another computer");
        _store.Record.Should().Be(LicenceRecord.Empty);
    }

    [Fact]
    public void The_whole_database_copied_to_another_computer_is_refused()
    {
        On(Shop).Activate(Issue(Shop));
        var s = On(Other).Current();
        s.State.Should().Be(LicenceState.WrongComputer);
        s.CanRead.Should().BeFalse();
    }

    [Fact]
    public void A_changed_date_or_another_key_is_refused()
    {
        var parts = Issue(Shop).Split('.');
        var longer = Encoding.UTF8.GetString(Convert.FromBase64String(parts[0])).Replace("2027-12-23", "2099-12-23");
        On(Shop).Activate(Convert.ToBase64String(Encoding.UTF8.GetBytes(longer)) + "." + parts[1]).Should().Contain("not a valid");
        using var stranger = RSA.Create(2048);
        On(Shop).Activate(Issue(Shop, key: stranger)).Should().Contain("not a valid");
    }

    [Theory]
    [InlineData("")]
    [InlineData("hello")]
    [InlineData("a.b")]
    [InlineData("e30=.e30=")]
    [InlineData(null)]
    public void Rubbish_is_refused_without_an_error(string? text) => On(Shop).Activate(text).Should().Contain("not a valid");

    [Theory]
    [InlineData("2027-11-20", LicenceState.Active, true, true)]
    [InlineData("2027-12-23", LicenceState.Active, true, true)]   // the end date itself still works
    [InlineData("2027-12-24", LicenceState.Grace, true, true)]
    [InlineData("2027-12-30", LicenceState.Grace, true, true)]
    [InlineData("2027-12-31", LicenceState.Expired, true, false)] // seven extra days are over: look, do not sell
    [InlineData("2029-01-01", LicenceState.Expired, true, false)]
    public void The_end_date_is_kept(string today, LicenceState state, bool read, bool write)
    {
        var gate = On(Shop);
        gate.Activate(Issue(Shop));
        _clock.Go(DateTime.Parse(today).AddHours(12));
        var s = gate.Current();
        s.State.Should().Be(state);
        s.CanRead.Should().Be(read);
        s.CanWrite.Should().Be(write);
    }

    [Fact]
    public void An_ended_licence_cannot_be_loaded()
    {
        _clock.Now = new DateTime(2028, 1, 5);
        On(Shop).Activate(Issue(Shop)).Should().Contain("ended on");
    }

    [Fact]
    public void Turning_the_clock_back_after_the_end_does_not_help()
    {
        var gate = On(Shop);
        gate.Activate(Issue(Shop));
        _clock.Go(new DateTime(2028, 2, 1));
        gate.Current().State.Should().Be(LicenceState.Expired);
        _clock.Go(new DateTime(2027, 6, 1));
        gate.Current().State.Should().Be(LicenceState.ClockTurnedBack);
        gate.Activate(Issue(Shop)).Should().Contain("earlier");
        _clock.Go(new DateTime(2028, 2, 1, 1, 0, 0)); // put right again
        gate.Current().State.Should().Be(LicenceState.Expired);
    }

    [Fact]
    public void A_clock_that_was_wrongly_in_the_future_is_cleared_by_a_new_licence()
    {
        var gate = On(Shop);
        gate.Activate(Issue(Shop));
        _clock.Go(new DateTime(2035, 1, 1));
        gate.Current();
        _clock.Go(new DateTime(2026, 12, 24));
        gate.Current().State.Should().Be(LicenceState.ClockTurnedBack);
        gate.Activate(Issue(Shop, issued: "2026-12-24", id: "L2")).Should().BeNull();
        gate.Current().State.Should().Be(LicenceState.Active);
    }

    [Fact]
    public void A_renewal_replaces_the_old_end_date()
    {
        var gate = On(Shop);
        gate.Activate(Issue(Shop));
        _clock.Go(new DateTime(2028, 1, 10));
        gate.Current().CanWrite.Should().BeFalse();
        gate.Activate(Issue(Shop, issued: "2028-01-10", expires: "2029-01-10", id: "L2")).Should().BeNull();
        gate.Current().CanWrite.Should().BeTrue();
    }

    [Fact]
    public void One_replaced_part_is_forgiven_two_are_not()
    {
        Shop.IsSameComputerAs(ComputerCode.From("win-1111-aaaa", "BOARD-2222-BBBB", "MB3333CCCC", "NEWDISK5555")).Should().BeTrue();
        Shop.IsSameComputerAs(ComputerCode.From("win-NEW-aaaa", "BOARD-2222-BBBB", "MB3333CCCC", "NEWDISK5555")).Should().BeFalse();
        // The shop's disk moved into another computer: the same Windows and disk, another mainboard.
        Shop.IsSameComputerAs(ComputerCode.From("win-1111-aaaa", "BOARD-8888-YYYY", "MB7777XXXX", "DISK4444DDDD")).Should().BeFalse();
    }

    [Fact]
    public void A_computer_that_reports_fewer_parts_must_match_on_all_of_them()
    {
        var three = ComputerCode.From("win-1111-aaaa", "BOARD-2222-BBBB", "To be filled by O.E.M.", "DISK4444DDDD");
        three.KnownParts.Should().Be(3);
        three.IsSameComputerAs(three).Should().BeTrue();
        three.IsSameComputerAs(ComputerCode.From("win-1111-aaaa", "BOARD-2222-BBBB", null, "NEWDISK5555")).Should().BeFalse();
        var one = ComputerCode.From("win-1111-aaaa", null, null, null);
        one.IsSameComputerAs(one).Should().BeFalse();
    }

    [Fact]
    public void The_code_survives_copying_and_a_typing_mistake_is_noticed()
    {
        var text = Shop.ToString();
        ComputerCode.TryParse(" " + text.ToLowerInvariant().Replace("-", " ") + "\r\n", out var again).Should().BeTrue();
        again.ToString().Should().Be(text);
        ComputerCode.TryParse((text[0] == 'A' ? 'B' : 'A') + text[1..], out _).Should().BeFalse();
        ComputerCode.TryParse(text[..^1], out _).Should().BeFalse();
    }
}
