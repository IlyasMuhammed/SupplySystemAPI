using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace SMS.Shared.Licensing;

/// <summary>A licence for one pharmacy on one computer until one date. The file is "payload.signature" (Base64); only the holder of
/// the private key, which is on our own computer (tools/licence-maker), can sign one.</summary>
public sealed record Licence(string Id, string Pharmacy, DateOnly Issued, DateOnly Expires, ComputerCode Computer)
{
    /// <summary>Null when the text is not a licence signed by our key.</summary>
    public static Licence? Read(string? text, string publicKeyXml)
    {
        try
        {
            var parts = new string((text ?? "").Where(c => !char.IsWhiteSpace(c) && c != '\uFEFF').ToArray()).Split('.');
            if (parts.Length != 2) return null;
            var payload = Convert.FromBase64String(parts[0]);
            using var rsa = RSA.Create();
            rsa.FromXmlString(publicKeyXml);
            if (!rsa.VerifyData(payload, Convert.FromBase64String(parts[1]), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1)) return null;

            var json = JsonDocument.Parse(Encoding.UTF8.GetString(payload)).RootElement;
            string Get(string name) => json.GetProperty(name).GetString() ?? "";
            DateOnly Date(string name) => DateOnly.ParseExact(Get(name), "yyyy-MM-dd", CultureInfo.InvariantCulture);
            return ComputerCode.TryParse(Get("computer"), out var computer)
                ? new Licence(Get("id"), Get("pharmacy"), Date("issued"), Date("expires"), computer)
                : null;
        }
        catch (Exception e) when (e is FormatException or JsonException or KeyNotFoundException or InvalidOperationException or CryptographicException)
        {
            return null;
        }
    }
}

public enum LicenceState
{
    /// <summary>Everything works.</summary>
    Active,
    /// <summary>Past the end date, within <see cref="LicenceGate.GraceDays"/>: everything still works.</summary>
    Grace,
    /// <summary>Records can be seen, nothing can be entered or sold.</summary>
    Expired,
    NotActivated,
    WrongComputer,
    /// <summary>The computer's date is earlier than a date on which SMS already ran.</summary>
    ClockTurnedBack
}

public sealed record LicenceStatus(LicenceState State, string Message, string ComputerCode, string? Pharmacy = null, DateOnly? Expires = null, int? DaysLeft = null)
{
    public bool CanRead => State is LicenceState.Active or LicenceState.Grace or LicenceState.Expired;
    public bool CanWrite => State is LicenceState.Active or LicenceState.Grace;
}

/// <summary>What is remembered on the computer between starts.</summary>
public sealed record LicenceRecord(string? Text, DateTime? LastSeenUtc, IReadOnlyCollection<string> UsedIds)
{
    public static readonly LicenceRecord Empty = new(null, null, []);
}

public interface ILicenceStore
{
    LicenceRecord Load();
    void Save(LicenceRecord record);
}
