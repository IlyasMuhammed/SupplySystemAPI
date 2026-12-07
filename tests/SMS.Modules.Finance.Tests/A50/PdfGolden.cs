using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;
using FluentAssertions;

namespace SMS.Modules.Finance.Tests.A50;

/// <summary>
/// A50 TPL — "no template = byte-for-byte the current look". The golden PDFs under <c>A50/Golden/</c> were rendered by the
/// renderers as they were BEFORE A50 touched them (captured with <c>SMS_CAPTURE_GOLDEN=1</c>), from fixed data and a fixed
/// clock. A render is compared with them byte for byte after blanking only what differs between any two renders of the same
/// document: the creation/modification timestamps and the document /ID, which QuestPDF/Skia stamp from the wall clock.
/// A QuestPDF upgrade may change every byte; re-capture the goldens from the pre-A50 code then (git), never from the new code.
/// </summary>
internal static class PdfGolden
{
    private static readonly Regex Volatile = new(
        @"/(CreationDate|ModDate)\s*\(D:[^)]*\)|/ID\s*\[\s*<[0-9A-Fa-f]*>\s*<[0-9A-Fa-f]*>\s*\]",
        RegexOptions.Compiled);

    public static byte[] Normalize(byte[] pdf)
    {
        // Latin-1 maps every byte to one char and back, so binary streams survive the round trip untouched.
        var latin1 = Encoding.Latin1;
        var text = latin1.GetString(pdf);
        text = Volatile.Replace(text, m => new string('#', m.Length));
        return latin1.GetBytes(text);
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
        var expected = Normalize(File.ReadAllBytes(path));
        var actual   = Normalize(pdf);
        actual.Length.Should().Be(expected.Length, $"{name}: the PDF is the pre-A50 one, byte for byte");
        actual.SequenceEqual(expected).Should().BeTrue($"{name}: the PDF is the pre-A50 one, byte for byte");
    }
}
