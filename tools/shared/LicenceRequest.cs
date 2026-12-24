using System.Text.RegularExpressions;
using SMS.Shared.Licensing;

namespace SMS.LicenceTools;

/// <summary>The text a pharmacy sends us: written by SMS-Licence.exe, read by SMS-Licence-Maker.exe.</summary>
internal static class LicenceRequest
{
    public static string Write(string pharmacy, ComputerCode computer) =>
        $"SMS LICENCE REQUEST\r\nPharmacy: {Regex.Replace(pharmacy, @"\s+", " ").Trim()}\r\nComputer: {computer}\r\n";

    /// <summary>Forgives lost line breaks and text around it, as messages often have. The code alone (from the SMS screen) is fine too.</summary>
    public static bool TryRead(string text, out string pharmacy, out ComputerCode computer)
    {
        var name = Regex.Match(text, @"Pharmacy:\s*(.*?)\s*(?:Computer:|[\r\n]|$)", RegexOptions.IgnoreCase | RegexOptions.Singleline);
        pharmacy = name.Success ? name.Groups[1].Value : "";
        var at = text.LastIndexOf("Computer:", System.StringComparison.OrdinalIgnoreCase);
        var code = Regex.Replace(at < 0 ? text : text.Substring(at + 9), "[^A-Za-z0-9]", "");
        return ComputerCode.TryParse(at >= 0 && code.Length > 56 ? code.Substring(0, 56) : code, out computer);
    }
}
