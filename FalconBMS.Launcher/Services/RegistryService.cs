using Microsoft.Win32;
using System.IO;
using System.Security;
using System.Text;
using System.Text.RegularExpressions;

namespace FalconBMS.Launcher.Services;

/// <summary>
/// Reads and writes per-install values: state.ini for an install listed in a locations file, else the
/// registry (legacy installs such as 4.38 and 4.38 Internal, which still keep their state there).
/// </summary>
public sealed class RegistryService
{
    // The game is 32-bit-registered: its keys live in the 32-bit view (WOW6432Node on 64-bit Windows).
    // Open that view explicitly so x64, ARM64 and x86 Launcher processes all see the same keys, as
    // BmsLocations does for discovery.
    private const string BaseKeyPath = @"SOFTWARE\Benchmark Sims";

    private static readonly Regex LegacyKeyName =
        new(@"^Falcon BMS (?<version>[0-9]+\.[0-9]+)(?<internal> \(Internal\))?$", RegexOptions.IgnoreCase);

    private static string InstallKeyPath(string installKeyName) => $@"{BaseKeyPath}\{installKeyName}";

    private static RegistryKey? OpenKey(string path, bool writable)
    {
        using var hive = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry32);
        return hive.OpenSubKey(path, writable);
    }

    private static (string Section, string Key) StateName(string valueName) => valueName switch
    {
        "curTheater" => ("Theater", "curTheater"),
        "PilotCallsign" => ("Pilot", "Callsign"),
        "PilotName" => ("Pilot", "Name"),
        _ => throw new ArgumentException(valueName)
    };

    private static object? ReadLegacy(string installKeyName, string valueName)
    {
        try
        {
            using var key = OpenKey(InstallKeyPath(installKeyName), writable: false);
            return key?.GetValue(valueName);
        }
        catch (Exception ex) when (ex is SecurityException or UnauthorizedAccessException or IOException)
        {
            DebugDiagnosticsService.Exception(ex, $@"Reading HKLM\{InstallKeyPath(installKeyName)}\{valueName} failed");
            return null;
        }
    }

    private static void WriteLegacy(string installKeyName, string valueName, object value, RegistryValueKind kind)
    {
        string path = InstallKeyPath(installKeyName);
        try
        {
            using var key = OpenKey(path, writable: true)
                ?? throw new InvalidOperationException($@"Registry key not found: HKLM\{path}");
            key.SetValue(valueName, value, kind);
        }
        catch (Exception ex) when (ex is SecurityException or UnauthorizedAccessException)
        {
            throw new InvalidOperationException($@"No write access to HKLM\{path}\{valueName}", ex);
        }
    }

    // A value not in state.ini yet comes from the newest legacy install of the same edition, as the game
    // does: an older version (e.g. 4.38 for a 4.42 install) whose key still points at an install folder.
    private static object? ReadFallback(Benchmarksims.Falcon.BmsInstall install, string valueName)
    {
        try
        {
            using var root = OpenKey(BaseKeyPath, writable: false);
            if (root is null)
                return null;

            string? name = root.GetSubKeyNames()
                .Select(n => (Name: n, Match: LegacyKeyName.Match(n)))
                .Where(x => x.Match.Success && x.Match.Groups["internal"].Success == install.Internal)
                .Select(x => (x.Name, Version: new Version(x.Match.Groups["version"].Value)))
                .Where(x => install.Version is null || x.Version < install.Version)
                .Where(x => HasBaseDir(root, x.Name))
                .OrderByDescending(x => x.Version)
                .Select(x => x.Name)
                .FirstOrDefault();

            return name is null ? null : ReadLegacy(name, valueName);
        }
        catch (Exception ex) when (ex is SecurityException or UnauthorizedAccessException or IOException)
        {
            DebugDiagnosticsService.Exception(ex, $"Reading the legacy fallback for {valueName} failed");
            return null;
        }
    }

    private static bool HasBaseDir(RegistryKey root, string name)
    {
        using var key = root.OpenSubKey(name, writable: false);
        return key?.GetValue("baseDir") is string dir && !string.IsNullOrWhiteSpace(dir);
    }

    public string? ReadString(string installKeyName, string valueName)
    {
        if (BmsPaths.FindListed(installKeyName) is { } install)
        {
            var (section, stateKey) = StateName(valueName);
            return BmsPaths.ReadState(install, section, stateKey) ?? ReadFallback(install, valueName) as string;
        }

        return ReadLegacy(installKeyName, valueName) as string;
    }

    public void WriteString(string installKeyName, string valueName, string value)
    {
        if (BmsPaths.FindListed(installKeyName) is { } install)
        {
            var (section, stateKey) = StateName(valueName);
            BmsPaths.WriteState(install, section, stateKey, value);
            return;
        }

        WriteLegacy(installKeyName, valueName, value, RegistryValueKind.String);
    }

    public byte[]? ReadBinary(string installKeyName, string valueName)
    {
        if (BmsPaths.FindListed(installKeyName) is { } install)
        {
            var (section, stateKey) = StateName(valueName);
            string? text = BmsPaths.ReadState(install, section, stateKey);
            return text is not null ? Encoding.ASCII.GetBytes(text) : ReadFallback(install, valueName) as byte[];
        }

        return ReadLegacy(installKeyName, valueName) as byte[];
    }

    public void WriteBinary(string installKeyName, string valueName, byte[] value)
    {
        if (BmsPaths.FindListed(installKeyName) is { } install)
        {
            var (section, stateKey) = StateName(valueName);
            BmsPaths.WriteState(install, section, stateKey, Encoding.ASCII.GetString(value).TrimEnd('\0'));
            return;
        }

        WriteLegacy(installKeyName, valueName, value, RegistryValueKind.Binary);
    }

    public string ReadZeroPaddedAsciiBinary(string installKeyName, string valueName, string fallback)
    {
        byte[]? bits = ReadBinary(installKeyName, valueName);
        if (bits is null || bits.Length == 0 || bits[0] == 0x00)
            return fallback;

        int n = Array.IndexOf(bits, (byte)0x00);
        if (n == -1)
            n = bits.Length;

        return Encoding.ASCII.GetString(bits, 0, n);
    }

    public void WriteZeroPaddedAsciiBinary(string installKeyName, string valueName, string value, int length)
    {
        byte[] buffer = new byte[length];
        byte[] ascii = Encoding.ASCII.GetBytes(value);

        int n = Math.Min(ascii.Length, buffer.Length);
        Array.Copy(ascii, buffer, n);

        WriteBinary(installKeyName, valueName, buffer);
    }
}
