// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;

namespace Periapsis.Data.Settings;

/// <summary>Texts and value mappings of the settings screens that are rules, not looks (plan 273): the same in every head.</summary>
public static class SettingsFormat
{
    /// <summary>
    /// A byte count for a screen: bytes under 1 KB, whole KB under 1 MB, one decimal in MB under 1 GB, two decimals in GB above. Invariant culture, so a
    /// comma-decimal locale cannot turn <c>1.08 GB</c> into <c>1,08 GB</c>.
    /// </summary>
    public static string FormatBytes(long bytes)
    {
        if (bytes < 1024L)
            return string.Format(CultureInfo.InvariantCulture, "{0} B", bytes);
        if (bytes < 1024L * 1024L)
            return string.Format(CultureInfo.InvariantCulture, "{0:0} KB", bytes / 1024.0);
        if (bytes < 1024L * 1024L * 1024L)
            return string.Format(CultureInfo.InvariantCulture, "{0:0.0} MB", bytes / (1024.0 * 1024.0));
        return string.Format(CultureInfo.InvariantCulture, "{0:0.00} GB", bytes / (1024.0 * 1024.0 * 1024.0));
    }

    /// <summary>A shadow distance for a screen, in whole metres: <c>600 m</c>.</summary>
    public static string FormatShadowDistance(double metres) =>
        metres.ToString("0", CultureInfo.InvariantCulture) + " m";

    /// <summary>A UI scale for a screen, in whole percent: <c>125 %</c>.</summary>
    public static string FormatUiScale(double scale) =>
        (UiSettings.ClampUiScale(scale) * 100.0).ToString("0", CultureInfo.InvariantCulture) + " %";
}
