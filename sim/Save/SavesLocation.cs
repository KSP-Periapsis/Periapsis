// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.IO;

namespace Periapsis.Sim.Save;

/// <summary>Which operating system's application-data convention <see cref="SavesLocation"/> follows.</summary>
public enum SavesPlatform
{
    Windows,
    MacOS,
    Linux,
}

/// <summary>
/// Where the saves root lives on each OS (ADR-015, plan 198). Pure path logic with the environment passed in, so
/// all three platforms are testable on any machine; the Unity host picks the platform with <c>UNITY_STANDALONE_*</c>
/// and supplies the real folders (<c>GameSaveService.SavesRoot</c>).
/// <list type="bullet">
/// <item>Windows: <c>%LOCALAPPDATA%\Periapsis\Saves</c></item>
/// <item>macOS: <c>~/Library/Application Support/Periapsis/Saves</c></item>
/// <item>Linux: <c>$XDG_DATA_HOME/Periapsis/Saves</c>, else <c>~/.local/share/Periapsis/Saves</c></item>
/// </list>
/// </summary>
public static class SavesLocation
{
    private const string ProductFolder = "Periapsis";
    private const string SavesFolder = "Saves";

    /// <param name="platform">The OS convention to follow.</param>
    /// <param name="home">The user's home directory (macOS and Linux).</param>
    /// <param name="localAppData">The per-user local application-data folder (Windows).</param>
    /// <param name="xdgDataHome"><c>$XDG_DATA_HOME</c>, null or empty when unset (Linux).</param>
    public static string Resolve(SavesPlatform platform, string home, string localAppData, string? xdgDataHome)
    {
        string baseDir;
        switch (platform)
        {
            case SavesPlatform.Windows:
                baseDir = localAppData;
                break;
            case SavesPlatform.MacOS:
                baseDir = Path.Combine(home, "Library", "Application Support");
                break;
            default:
                baseDir = string.IsNullOrEmpty(xdgDataHome)
                    ? Path.Combine(home, ".local", "share")
                    : xdgDataHome!;
                break;
        }
        return Path.Combine(baseDir, ProductFolder, SavesFolder);
    }
}
