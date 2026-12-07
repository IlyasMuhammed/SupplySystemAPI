using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;
using FluentAssertions;

namespace SMS.Modules.Demand.Tests.A50;

/// <summary>
/// A50 TPL — "no template = byte-for-byte the current look". Goldens under <c>A50/Golden/</c> were rendered by the pre-A50
/// renderers (captured with <c>SMS_CAPTURE_GOLDEN=1</c>) from fixed data and a fixed clock; a render is compared byte for byte
/// after blanking the creation/modification timestamps and the document /ID that QuestPDF/Skia stamp from the wall clock.
/// After a QuestPDF upgrade re-capture from the pre-A50 code (git), never from the new code.
/// </summary>
internal static class PdfGolden
{
    private static readonly Regex Volatile = new(
        @"/(CreationDate|ModDate)\s*\(D:[^)]*\)|/ID\s*\[\s*<[0-9A-Fa-f]*>\s*<[0-9A-Fa-f]*>\s*\]", RegexOptions.Compiled);

    public static byte[] Normalize(byte[] pdf)
    {
        var latin1 = Encoding.Latin1;
        return latin1.GetBytes(Volatile.Replace(latin1.GetString(pdf), m => new string('#', m.Length)));
    }

    public static void ShouldMatch(byte[] pdf, string name, [CallerFilePath] string callerFile = "")
    {
        var dir  = Path.Combine(Path.GetDirectoryName(callerFile)!, "Golden");
        var path = Path.Combine(dir, name + ".pdf");
        if (Environment.GetEnvironmentVariable("SMS_CAPTURE_GOLDEN") == "1")
        {
            Directory.CreateDirectory(dir);
            File.WriteAllBytes(path, pdf);
            return;
        }
        File.Exists(path).Should().BeTrue($"the golden {name}.pdf is checked in next to this test");
        Normalize(pdf).SequenceEqual(Normalize(File.ReadAllBytes(path))).Should().BeTrue($"{name}: the PDF is the pre-A50 one, byte for byte");
    }
}

/// <summary>A clock fixed at a UTC instant, read in UTC (GetLocalNow = the same wall time on every machine).</summary>
internal sealed class FixedClock : TimeProvider
{
    public DateTimeOffset Now { get; set; } = new(2026, 9, 21, 14, 5, 0, TimeSpan.Zero);
    public override DateTimeOffset GetUtcNow() => Now;
    public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
}
