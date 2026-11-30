using Microsoft.Win32;
using System.Text;

namespace FalconBMS.Launcher.Services;

/// <summary>
/// Reads and writes per-install values: state.ini for an install listed in a locations file, else the registry.
/// </summary>
public sealed class RegistryService
{
    private const string BaseKeyPath = @"SOFTWARE\WOW6432Node\Benchmark Sims";

    private static string InstallKeyPath(string installKeyName) => $@"{BaseKeyPath}\{installKeyName}";

    private static (string Section, string Key) StateName(string valueName) => valueName switch
    {
        "curTheater" => ("Theater", "curTheater"),
        "PilotCallsign" => ("Pilot", "Callsign"),
        "PilotName" => ("Pilot", "Name"),
        _ => throw new ArgumentException(valueName)
    };

    private static object? ReadLegacy(string installKeyName, string valueName)
    {
        using var key = Registry.LocalMachine.OpenSubKey(InstallKeyPath(installKeyName), writable: false);
        return key?.GetValue(valueName);
    }

    // A value not in state.ini yet comes from the newest legacy install of the same edition, as the game does.
    private static object? ReadFallback(bool isInternal, string valueName)
    {
        using var root = Registry.LocalMachine.OpenSubKey(BaseKeyPath, writable: false);
        string? name = root?.GetSubKeyNames()
            .Where(n => n.StartsWith("Falcon BMS ", StringComparison.OrdinalIgnoreCase) &&
                        n.EndsWith("(Internal)", StringComparison.OrdinalIgnoreCase) == isInternal)
            .OrderByDescending(n => n, StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault();
        return name is null ? null : ReadLegacy(name, valueName);
    }

    public string? ReadString(string installKeyName, string valueName)
    {
        if (BmsPaths.FindListed(installKeyName) is { } install)
        {
            var (section, stateKey) = StateName(valueName);
            return BmsPaths.ReadState(install, section, stateKey) ?? ReadFallback(install.Internal, valueName) as string;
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

        using var key = Registry.LocalMachine.OpenSubKey(InstallKeyPath(installKeyName), writable: true);
        if (key is null)
            throw new InvalidOperationException($"Registry key not found: HKLM\\{InstallKeyPath(installKeyName)}");

        key.SetValue(valueName, value, RegistryValueKind.String);
    }

    public byte[]? ReadBinary(string installKeyName, string valueName)
    {
        if (BmsPaths.FindListed(installKeyName) is { } install)
        {
            var (section, stateKey) = StateName(valueName);
            string? text = BmsPaths.ReadState(install, section, stateKey);
            return text is not null ? Encoding.ASCII.GetBytes(text) : ReadFallback(install.Internal, valueName) as byte[];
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

        using var key = Registry.LocalMachine.OpenSubKey(InstallKeyPath(installKeyName), writable: true);
        if (key is null)
            throw new InvalidOperationException($"Registry key not found: HKLM\\{InstallKeyPath(installKeyName)}");

        key.SetValue(valueName, value, RegistryValueKind.Binary);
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