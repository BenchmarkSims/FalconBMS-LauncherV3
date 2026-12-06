namespace FalconBMS.Launcher.Models;

/// <summary>
/// Container that holds information about a FalconBMS version installation
/// </summary>

public sealed class BmsInstall
{
    /// <summary>Registry key name of a legacy install, else the name from the locations file.</summary>
    public required string RegistryKeyName { get; init; }
    public required string BaseDir { get; init; }
    /// <summary>Empty for a configure-only install (a data checkout with no game exe).</summary>
    public required string FalconExePath { get; init; }

    /// <summary>False for a data checkout the game exe is built for elsewhere: controls only, no Launch.</summary>
    public bool CanLaunch => FalconExePath.Length > 0;
    public required string VersionDisplay { get; init; }

    /// <summary>The "active" entry of its version in falcon_bms_locations.json.</summary>
    public bool IsActive { get; init; }

    /// <summary>
    /// Found only through the registry (e.g. 4.38 public and internal): state lives in its HKLM key and
    /// its files in [Install]\User.
    /// </summary>
    public bool IsLegacy { get; init; }

    public string DisplayName => VersionDisplay;
}