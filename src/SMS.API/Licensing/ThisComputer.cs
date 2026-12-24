using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;
using SMS.Shared.Licensing;

namespace SMS.API.Licensing;

/// <summary>Reads the four parts of <see cref="ComputerCode"/> from Windows. No administrator rights and no WMI are needed.
/// tools/licence-request compiles this same file for .NET Framework 4.8, so both always read the same code.</summary>
#if NET
[SupportedOSPlatform("windows")]
#endif
internal static class ThisComputer
{
    public static ComputerCode Read()
    {
        var (boardId, boardSerial) = Try(ReadBoard);
        return ComputerCode.From(Try(ReadWindowsId), boardId, boardSerial, Try(ReadSystemDiskSerial));
    }

    private static T? Try<T>(Func<T> read)
    {
        try { return read(); }
        catch (Exception e) when (e is Win32Exception or IOException or UnauthorizedAccessException or System.Security.SecurityException or IndexOutOfRangeException or ArgumentException) { return default; }
    }

    private static string? ReadWindowsId()
    {
        using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
        using var key = root.OpenSubKey(@"SOFTWARE\Microsoft\Cryptography");
        return key?.GetValue("MachineGuid") as string;
    }

    /// <summary>SMBIOS: the computer's UUID (type 1) and the mainboard's serial (type 2, else the computer's own from type 1).</summary>
    private static (string?, string?) ReadBoard()
    {
        const uint rsmb = 0x52534D42;
        var size = GetSystemFirmwareTable(rsmb, 0, null, 0);
        if (size == 0) throw new Win32Exception();
        var raw = new byte[size];
        if (GetSystemFirmwareTable(rsmb, 0, raw, size) == 0) throw new Win32Exception();

        string? uuid = null, systemSerial = null, boardSerial = null;
        var at = 8; // after the RawSMBIOSData header
        while (at + 4 <= raw.Length)
        {
            int type = raw[at], length = raw[at + 1];
            if (type == 127 || length < 4) break;
            var strings = new List<string>();
            var p = at + length;
            while (p < raw.Length && raw[p] != 0)
            {
                var end = Array.IndexOf(raw, (byte)0, p);
                if (end < 0) end = raw.Length;
                strings.Add(Encoding.ASCII.GetString(raw, p, end - p));
                p = end + 1;
            }
            string? Text(int offset) => length > offset && raw[at + offset] is var n and > 0 && n <= strings.Count ? strings[n - 1] : null;
            if (type == 1 && uuid is null)
            {
                systemSerial = Text(7);
                if (length >= 24) uuid = BitConverter.ToString(raw, at + 8, 16).Replace("-", "");
            }
            else if (type == 2 && boardSerial is null) boardSerial = Text(7);
            at = strings.Count == 0 ? p + 2 : p + 1;
        }
        return (uuid, ComputerCode.From(null, null, boardSerial, null).KnownParts == 1 ? boardSerial : systemSerial);
    }

    private static string? ReadSystemDiskSerial()
    {
        var drive = Path.GetPathRoot(Environment.SystemDirectory)!.TrimEnd('\\');
        // Access 0: asks the drive about itself without opening its contents, so any user may.
        using var disk = CreateFile($@"\\.\{drive}", 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);
        if (disk.IsInvalid) throw new Win32Exception();
        const uint queryProperty = 0x002D1400;
        var query = new byte[12]; // StorageDeviceProperty, PropertyStandardQuery
        var answer = new byte[2048];
        if (!DeviceIoControl(disk, queryProperty, query, query.Length, answer, answer.Length, out var got, IntPtr.Zero)) throw new Win32Exception();
        var offset = BitConverter.ToInt32(answer, 24); // STORAGE_DEVICE_DESCRIPTOR.SerialNumberOffset
        if (offset <= 0 || offset >= got) return null;
        var end = Array.IndexOf(answer, (byte)0, offset);
        return Encoding.ASCII.GetString(answer, offset, (end < 0 ? got : end) - offset).Trim();
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern uint GetSystemFirmwareTable(uint provider, uint table, byte[]? buffer, uint size);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode, EntryPoint = "CreateFileW")]
    private static extern SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr security, uint disposition, uint flags, IntPtr template);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeviceIoControl(SafeFileHandle device, uint code, byte[] input, int inputSize, byte[] output, int outputSize, out int returned, IntPtr overlapped);
}
