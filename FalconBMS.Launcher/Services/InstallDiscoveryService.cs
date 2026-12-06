using FalconBMS.Launcher.Models;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;

namespace FalconBMS.Launcher.Services;

/// <summary>
/// Finds FalconBMS installs and builds install records for the UI.
/// </summary>
public sealed class InstallDiscoveryService
{
    public IReadOnlyList<BmsInstall> Discover()
    {
        DebugDiagnosticsService.Info("Start install discovery.");

        var installs = new List<BmsInstall>();

        // Locations files first, then the legacy registry keys. Best match first.
        foreach (var found in Benchmarksims.Falcon.BmsLocations.FindInstalls())
        {
            var exe = ResolveFalconExe(found.Path);
            string versionDisplay;
            if (exe is not null)
            {
                versionDisplay = BuildVersionDisplayFromExe(found.Name, exe);
            }
            else if (found.Listed)
            {
                // A locations-file entry with no game exe, e.g. a data checkout whose exe is
                // built elsewhere (the game then picks the "active" entry). Keep it to edit
                // controls; Launch is disabled for it.
                exe = "";
                versionDisplay = found.Version + (found.Internal ? " (Internal, configure only)" : " (configure only)");
                DebugDiagnosticsService.Info($"Install '{found.Name}' has no Falcon BMS.exe under {found.Path}: configure only.");
            }
            else
            {
                DebugDiagnosticsService.Warn($"Skipping install '{found.Name}' because Falcon BMS.exe was not found under: {found.Path}");
                continue;
            }

            BmsPaths.Get(found.Path); // FindListed knows it by name from here on
            installs.Add(new BmsInstall
            {
                RegistryKeyName = found.Name,
                BaseDir = found.Path,
                FalconExePath = exe,
                VersionDisplay = versionDisplay,
                IsActive = found.Active,
                IsLegacy = !found.Listed
            });

            DebugDiagnosticsService.Info($"Discovered install '{found.Name}' at '{found.Path}' using EXE '{exe}' | Active={found.Active} | Legacy={!found.Listed}");
            DebugDiagnosticsService.Info($"BMS EXE version info: {versionDisplay}");
        }

        DebugDiagnosticsService.Info($"Finished install discovery. Install count: {installs.Count}");
        return installs;
    }

    private static string? ResolveFalconExe(string baseDir)
    {
        var x64 = Path.Combine(baseDir, "Bin", "x64", "Falcon BMS.exe");
        if (File.Exists(x64)) return x64;

        var x86 = Path.Combine(baseDir, "Bin", "x86", "Falcon BMS.exe");
        if (File.Exists(x86)) return x86;

        var bin = Path.Combine(baseDir, "Bin", "Falcon BMS.exe");
        if (File.Exists(bin)) return bin;

        return null;
    }

    private static string BuildVersionDisplayFromExe(string registryKeyName, string falconExePath)
    {
        var isInternal = registryKeyName.IndexOf("(Internal)", StringComparison.OrdinalIgnoreCase) >= 0;

        try
        {
            var vi = FileVersionInfo.GetVersionInfo(falconExePath);

            var major = vi.FileMajorPart;
            var minor = vi.FileMinorPart;
            var build = vi.FileBuildPart;
            var patch = vi.FilePrivatePart;

            if (isInternal)
                return $"{major}.{minor}.{build} (Internal Build {patch})";

            return $"{major}.{minor}.{build}";
        }
        catch (Exception ex)
        {
            DebugDiagnosticsService.Exception(ex, $"Failed reading EXE version info from '{falconExePath}'");
            return registryKeyName;
        }
    }
}