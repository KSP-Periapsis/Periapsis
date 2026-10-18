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
    /// <summary>
    /// Environment variable that replaces the saves root outright (tests and harness runs, so nothing touches the player's own games). Read by
    /// <see cref="ResolveForCurrentOs"/>; the Unity host reads it in <c>GameSaveService.SavesRoot</c> too.
    /// </summary>
    public const string EnvSavesRoot = "PERIAPSIS_SAVES_ROOT";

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

    /// <summary>
    /// The folder the player's own flag images go in (plan 350, docs/31): <c>Flags</c> beside the saves root, so
    /// <c>%LOCALAPPDATA%\Periapsis\Flags</c> on Windows. A test or harness run that points the saves root at a temp folder gets a
    /// <c>Flags</c> folder beside it, never the player's own.
    /// </summary>
    public static string UserFlagsFolder(string savesRoot)
    {
        var full = Path.GetFullPath(savesRoot).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        return Path.Combine(Path.GetDirectoryName(full) ?? full, "Flags");
    }

    /// <summary>
    /// The saves root for the OS this process runs on (plan 272, for heads that do not choose the platform with compile defines, such as the
    /// Godot head). <paramref name="overrideRoot"/>, else the environment variable <see cref="EnvSavesRoot"/>, else the OS convention.
    /// </summary>
    public static string ResolveForCurrentOs(string? overrideRoot = null)
    {
        if (!string.IsNullOrWhiteSpace(overrideRoot))
            return Path.GetFullPath(overrideRoot!.Trim());
        var env = Environment.GetEnvironmentVariable(EnvSavesRoot);
        if (!string.IsNullOrWhiteSpace(env))
            return Path.GetFullPath(env.Trim());
        var platform = System.Runtime.InteropServices.RuntimeInformation.IsOSPlatform(System.Runtime.InteropServices.OSPlatform.Windows)
            ? SavesPlatform.Windows
            : System.Runtime.InteropServices.RuntimeInformation.IsOSPlatform(System.Runtime.InteropServices.OSPlatform.OSX)
                ? SavesPlatform.MacOS
                : SavesPlatform.Linux;
        return Resolve(
            platform,
            Environment.GetFolderPath(Environment.SpecialFolder.Personal),
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            Environment.GetEnvironmentVariable("XDG_DATA_HOME"));
    }
}
