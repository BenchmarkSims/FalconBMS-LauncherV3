using Benchmarksims.Falcon;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace FalconBMS.Launcher.Services;

/// <summary>
/// Folders and state of an install: user folders (locations file) or legacy (registry, [Install]\User).
/// </summary>
public static class BmsPaths
{
    private static readonly object _sync = new();
    private static readonly Dictionary<string, BmsInstall> _installs = new(StringComparer.OrdinalIgnoreCase);
    private static readonly HashSet<string> _seeded = new(StringComparer.OrdinalIgnoreCase);

    public static BmsInstall Get(string baseDir)
    {
        lock (_sync)
        {
            if (!_installs.TryGetValue(baseDir, out BmsInstall install))
                _installs[baseDir] = install = BmsLocations.FromPath(baseDir);
            return install;
        }
    }

    /// <summary>The install with this name if it comes from a locations file, else null.</summary>
    public static BmsInstall? FindListed(string name)
    {
        lock (_sync)
            return _installs.Values.FirstOrDefault(i => i.Listed && i.Name == name);
    }

    /// <summary>User config: every file the Launcher writes, and the user's own files.</summary>
    public static string ConfigDir(string baseDir)
    {
        BmsInstall install = Get(baseDir);
        string dir = install.ConfigDir;
        if (install.Listed && dir != install.InstallConfigDir)
            SeedOnce(install.InstallConfigDir, dir);
        return dir;
    }

    /// <summary>Shipped config files (FULL key files).</summary>
    public static string InstallConfigDir(string baseDir) => Get(baseDir).InstallConfigDir;

    /// <summary>Folder for the Launcher's log.</summary>
    public static string LogDir(string baseDir)
    {
        BmsInstall install = Get(baseDir);
        return install.Listed ? Path.Combine(install.CacheRoot, "Logs") : install.InstallConfigDir;
    }

    public static string? ReadState(BmsInstall install, string section, string key)
    {
        var buffer = new StringBuilder(260);
        GetPrivateProfileString(section, key, "", buffer, buffer.Capacity, StateFile(install));
        return buffer.Length > 0 ? buffer.ToString() : null;
    }

    public static void WriteState(BmsInstall install, string section, string key, string value)
    {
        string path = StateFile(install);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        if (!WritePrivateProfileString(section, key, value, path))
            throw new IOException($"Cannot write {path}");
    }

    private static string StateFile(BmsInstall install) => Path.Combine(install.UserRoot, "Config", "state.ini");

    // The game's migration skips the Launcher's own files: copy them once (never moved or overwritten).
    private static void SeedOnce(string from, string to)
    {
        lock (_sync)
        {
            if (!_seeded.Add(to))
                return;
        }

        try
        {
            string toJson = Path.Combine(to, "JSON");
            if (Directory.Exists(toJson))
                return;
            Directory.CreateDirectory(toJson);

            string fromJson = Path.Combine(from, "JSON");
            if (Directory.Exists(fromJson))
                CopyNew(Directory.GetFiles(fromJson), toJson);

            CopyNew(Directory.GetFiles(from, "Setup.v100.*.xml"), to);
            CopyNew(Directory.GetFiles(from, "DeviceSuppress.txt"), to);
        }
        catch (Exception ex)
        {
            DebugDiagnosticsService.Exception(ex, $"Copying Launcher files from {from} to {to} failed");
        }
    }

    private static void CopyNew(IEnumerable<string> files, string to)
    {
        foreach (string file in files)
        {
            string target = Path.Combine(to, Path.GetFileName(file));
            if (!File.Exists(target))
                File.Copy(file, target);
        }
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Ansi, EntryPoint = "GetPrivateProfileStringA")]
    private static extern int GetPrivateProfileString(string section, string key, string fallback, StringBuilder buffer, int size, string file);

    [DllImport("kernel32.dll", CharSet = CharSet.Ansi, EntryPoint = "WritePrivateProfileStringA", SetLastError = true)]
    private static extern bool WritePrivateProfileString(string section, string key, string value, string file);
}
