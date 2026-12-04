using System;
using System.Collections.Generic;
using System.Linq;

namespace FalconBMS.Launcher.Models.Legacy;

public sealed class LegacyImportScanResult
{
    public string ConfigDirectory { get; init; } = "";

    /// <summary>
    /// AUTO key file found for each supported aircraft, keyed by aircraft profile
    /// (e.g. "F-16" -> "...\BMS - Auto.key"). Aircraft without one are absent.
    /// </summary>
    public Dictionary<string, string> AutoKeyPaths { get; } =
        new(StringComparer.OrdinalIgnoreCase);

    public string? DeviceSortingPath { get; init; }

    public string? UserCfgPath { get; init; }

    public List<LegacyImportDeviceScanResult> Devices { get; } = new();

    public List<string> Warnings { get; } = new();

    public bool HasAnyAutoKey =>
        AutoKeyPaths.Count > 0;

    public int ConfiguredDeviceCount => Devices.Count;

    public int StockFallbackCount =>
        Devices.Count(device => device.WillUseStockFallback);

    public int UnusableDeviceCount =>
        Devices.Count(device => device.CannotImport);
}