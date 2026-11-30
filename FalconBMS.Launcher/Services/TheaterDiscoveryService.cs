using System.IO;
using System.Text;

namespace FalconBMS.Launcher.Services;

/// <summary>
/// Locates installed theaters and saves/populates the theater list used by the Launcher.
/// </summary>

public sealed class TheaterDiscoveryService
{
    public IReadOnlyList<string> PopulateAndSave(string installDir)
    {
        // Match legacy path exactly
        var theaterLstPath = Path.Combine(installDir, "Data", "Terrdata", "TheaterDefinition", "theater.lst");

        // User folders: the shipped list stays untouched.
        bool listed = BmsPaths.Get(installDir).Listed;
        if (!listed)
        {
            // Backup path (you observed User\Config\Backup exists)
            var backupDir = Path.Combine(BmsPaths.ConfigDir(installDir), "Backup");
            Directory.CreateDirectory(backupDir);
            var backupPath = Path.Combine(backupDir, "theater.lst");

            // Backup once (same behavior: only if backup doesn't exist yet)
            if (!File.Exists(backupPath) && File.Exists(theaterLstPath))
                File.Copy(theaterLstPath, backupPath, overwrite: false);

            // Clear read-only attribute if file exists
            if (File.Exists(theaterLstPath))
            {
                var attrs = File.GetAttributes(theaterLstPath);
                if ((attrs & FileAttributes.ReadOnly) != 0)
                    File.SetAttributes(theaterLstPath, attrs & ~FileAttributes.ReadOnly);
            }
            else
            {
                // Ensure directory exists before we write
                Directory.CreateDirectory(Path.GetDirectoryName(theaterLstPath)!);
            }
        }

        // Recursively scan all subdirectories under /Data for *.tdf
        var dataRoot = Path.Combine(installDir, "Data");
        var theaterFiles = Directory.GetFiles(dataRoot, "*.tdf", SearchOption.AllDirectories);

        // Korea KTO should be at the top
        Array.Sort(theaterFiles, (a, b) =>
        {
            if (a.EndsWith("\\Korea KTO.tdf", StringComparison.OrdinalIgnoreCase)) return -1;
            if (b.EndsWith("\\Korea KTO.tdf", StringComparison.OrdinalIgnoreCase)) return +1;
            return StringComparer.OrdinalIgnoreCase.Compare(a, b);
        });

        // Write relative paths for all TDFs to theater.lst (relative to /Data)
        var relPaths = theaterFiles
            .Select(t => t.Substring(dataRoot.Length).TrimStart('\\'))
            .ToArray();

        if (listed)
            WriteUserList(installDir, theaterLstPath, relPaths);
        else
            File.WriteAllLines(theaterLstPath, relPaths);

        // Extract "name " line from each TDF and return list (preserve order)
        var theaters = new List<string>(theaterFiles.Length);

        foreach (var tdf in theaterFiles)
        {
            // Hack: ignore output from F4Patch
            if (tdf.IndexOf("F4Patch", StringComparison.OrdinalIgnoreCase) >= 0)
                continue;

            foreach (var line in File.ReadLines(tdf, Encoding.UTF8))
            {
                if (line.StartsWith("name ", StringComparison.OrdinalIgnoreCase))
                {
                    // We already know the line starts with "name ", so remove that exact prefix directly.
                    theaters.Add(line.Substring(5).Trim());
                    break;
                }
            }
        }

        return theaters;
    }

    // Theaters missing from the shipped list go to the user's theater.lst, which the game reads after it.
    private static void WriteUserList(string installDir, string shippedPath, string[] relPaths)
    {
        static string Normal(string line) => line.Trim().Replace('/', '\\').ToLowerInvariant();

        var shipped = new HashSet<string>(
            File.Exists(shippedPath) ? File.ReadAllLines(shippedPath).Select(Normal) : Array.Empty<string>());
        string[] added = relPaths.Where(t => !shipped.Contains(Normal(t))).ToArray();

        string userPath = Path.Combine(BmsPaths.ConfigDir(installDir), "theater.lst");
        string[] current = File.Exists(userPath) ? File.ReadAllLines(userPath) : Array.Empty<string>();
        if (!current.SequenceEqual(added))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(userPath)!);
            File.WriteAllLines(userPath, added);
        }
    }
}
