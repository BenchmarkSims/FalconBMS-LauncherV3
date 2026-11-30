namespace FalconBMS.Launcher.Models;

/// <summary>
/// Container that holds information about a FalconBMS version installation
/// </summary>

public sealed class BmsInstall
{
    /// <summary>Registry key name of a legacy install, else the name from the locations file.</summary>
    public required string RegistryKeyName { get; init; }
    public required string BaseDir { get; init; }
    public required string FalconExePath { get; init; }
    public required string VersionDisplay { get; init; }

    public string DisplayName => VersionDisplay;
}