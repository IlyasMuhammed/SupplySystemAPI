using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace SMS.Shared.Licensing;

/// <summary>
/// What a licence is locked to: short fingerprints of four parts of one computer (Windows installation, mainboard id, mainboard
/// serial, system disk), written as 56 letters and digits the pharmacy copies and sends to us. Fingerprints only: the serial
/// numbers cannot be read back.
/// tools/licence-request (at the pharmacy) and tools/licence-maker (ours) compile this same file for .NET Framework 4.8, so it
/// keeps to what both frameworks have.
/// </summary>
public sealed class ComputerCode
{
    public const int Parts = 4;
    private const int PartBytes = 8;
    private const byte Version = 1;
    private const string Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";

    private readonly byte[][] _parts;

    private ComputerCode(byte[][] parts) => _parts = parts;

    /// <summary>A part that this computer does not report (null) stays empty and never matches.</summary>
    public static ComputerCode From(string? windowsId, string? boardId, string? boardSerial, string? diskSerial) => new(
    [
        Fingerprint("windows", windowsId), Fingerprint("board", boardId), Fingerprint("serial", boardSerial), Fingerprint("disk", diskSerial)
    ]);

    public int KnownParts => _parts.Count(IsKnown);

    /// <summary>
    /// The same computer? One changed part is forgiven when all four were known (a new disk, a reinstalled Windows); with fewer
    /// known parts every one must match, and with fewer than two nothing does.
    /// </summary>
    public bool IsSameComputerAs(ComputerCode current)
    {
        var known = KnownParts;
        if (known < 2) return false;
        var same = 0;
        for (var i = 0; i < Parts; i++)
            if (IsKnown(_parts[i]) && _parts[i].SequenceEqual(current._parts[i])) same++;
        return same >= (known == Parts ? Parts - 1 : known);
    }

    public override string ToString()
    {
        var body = new byte[1 + Parts * PartBytes];
        body[0] = Version;
        for (var i = 0; i < Parts; i++) _parts[i].CopyTo(body, 1 + i * PartBytes);
        var text = Base32(body.Concat(Sha256(body).Take(2)).ToArray());
        return string.Join("-", Enumerable.Range(0, text.Length / 7).Select(i => text.Substring(i * 7, 7)));
    }

    public static bool TryParse(string? text, out ComputerCode code)
    {
        code = null!;
        var clean = new string((text ?? "").ToUpperInvariant().Where(char.IsLetterOrDigit).ToArray());
        if (clean.Length != 56 || clean.Any(c => !Alphabet.Contains(c))) return false;
        var bytes = FromBase32(clean);
        var body = bytes.Take(bytes.Length - 2).ToArray();
        if (body[0] != Version || !Sha256(body).Take(2).SequenceEqual(bytes.Skip(body.Length))) return false;
        code = new ComputerCode(Enumerable.Range(0, Parts).Select(i => body.Skip(1 + i * PartBytes).Take(PartBytes).ToArray()).ToArray());
        return true;
    }

    private static bool IsKnown(byte[] part) => part.Any(b => b != 0);

    private static byte[] Fingerprint(string kind, string? value)
    {
        value = value?.Trim().ToUpperInvariant();
        return IsPlaceholder(value) ? new byte[PartBytes] : Sha256(Encoding.UTF8.GetBytes($"SMS|{kind}|{value}")).Take(PartBytes).ToArray();
    }

    private static byte[] Sha256(byte[] data)
    {
        using var sha = SHA256.Create();
        return sha.ComputeHash(data);
    }

    /// <summary>Values that makers leave the same on thousands of computers.</summary>
    internal static bool IsPlaceholder(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return true;
        var v = value!.Trim().ToUpperInvariant();
        var plain = new string(v.Where(char.IsLetterOrDigit).ToArray());
        return plain.Length < 4 || plain.Distinct().Count() < 3
            || plain is "03000200040005000006000700080009" or "123456789" or "0123456789" or "1234567890"
            || v.Contains("O.E.M") || v.Contains("OEM") || v.Contains("DEFAULT") || v.Contains("SERIAL") || v.Contains("NOT ") || v is "NONE" or "INVALID";
    }

    private static string Base32(byte[] bytes)
    {
        var sb = new StringBuilder();
        int buffer = 0, bits = 0;
        foreach (var b in bytes)
        {
            buffer = (buffer << 8) | b; bits += 8;
            while (bits >= 5) { sb.Append(Alphabet[(buffer >> (bits - 5)) & 31]); bits -= 5; }
            buffer &= (1 << bits) - 1;
        }
        return sb.ToString();
    }

    private static byte[] FromBase32(string text)
    {
        var bytes = new List<byte>();
        int buffer = 0, bits = 0;
        foreach (var c in text)
        {
            buffer = (buffer << 5) | Alphabet.IndexOf(c); bits += 5;
            if (bits >= 8) { bytes.Add((byte)(buffer >> (bits - 8))); bits -= 8; }
            buffer &= (1 << bits) - 1;
        }
        return bytes.ToArray();
    }
}
