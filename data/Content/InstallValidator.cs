// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Data.Content;

/// <summary>
/// Read-only structure checks for a player-owned reference install.
/// Never writes; does not copy or extract content.
/// </summary>
/// <remarks>
/// <para>
/// Marker: a child directory named <c>GameData</c>. On Windows and other case-insensitive
/// file systems, <see cref="Directory.Exists"/> accepts alternate casing. On case-sensitive
/// systems (typical Linux), the directory name must match <c>GameData</c> as stored on disk
/// (the original game uses that exact casing).
/// </para>
/// <para>
/// This brief validates structure only (empty <c>GameData/</c> is enough). Stock PART/mesh
/// load is out of scope.
/// </para>
/// </remarks>
public static class InstallValidator
{
    public const string GameDataDirectoryName = "GameData";

    /// <summary>The physics settings file at the install root (plan 1637: part of the validity check).</summary>
    public const string PhysicsConfigFileName = "Physics.cfg";

    /// <summary>
    /// Validate an optional install root. Null/empty → <see cref="InstallValidationCode.PathEmpty"/>
    /// (not “ok”; callers treating install as optional should branch on empty separately).
    /// </summary>
    public static InstallValidationResult Validate(string? installRoot)
    {
        if (string.IsNullOrWhiteSpace(installRoot))
        {
            return InstallValidationResult.Fail(
                InstallValidationCode.PathEmpty,
                "No reference install path configured (demo-only).");
        }

        string full;
        try
        {
            full = Path.GetFullPath(installRoot.Trim());
        }
        catch (Exception ex)
        {
            return InstallValidationResult.Fail(
                InstallValidationCode.PathNotFound,
                $"Invalid reference install path: {ex.Message}",
                installRoot);
        }

        if (!Directory.Exists(full) && !File.Exists(full))
        {
            return InstallValidationResult.Fail(
                InstallValidationCode.PathNotFound,
                $"Reference install path not found: {full}",
                full);
        }

        if (File.Exists(full) && !Directory.Exists(full))
        {
            return InstallValidationResult.Fail(
                InstallValidationCode.NotADirectory,
                $"Reference install path is not a directory: {full}",
                full);
        }

        if (!Directory.Exists(full))
        {
            return InstallValidationResult.Fail(
                InstallValidationCode.PathNotFound,
                $"Reference install path not found: {full}",
                full);
        }

        var gameData = TryResolveGameDataDirectory(full);
        if (gameData is null)
        {
            return InstallValidationResult.Fail(
                InstallValidationCode.MissingGameData,
                $"No '{GameDataDirectoryName}' directory under reference install: {full}. " +
                "Select the install root (folder that contains GameData), not an arbitrary path.",
                full);
        }

        if (!File.Exists(Path.Combine(full, PhysicsConfigFileName)))
        {
            return InstallValidationResult.Fail(
                InstallValidationCode.MissingPhysicsConfig,
                $"No '{PhysicsConfigFileName}' file in the reference install: {full}. Select the install root.",
                full);
        }

        var data = InstallLayout.ResolveDataDirectory(full);
        if (data is null)
        {
            return InstallValidationResult.Fail(
                InstallValidationCode.MissingDataFolder,
                $"No player data folder (KSP_x64_Data, KSP_Data or KSP.app/Contents/Resources/Data) in the reference install: {full}.",
                full);
        }

        return InstallValidationResult.Ok(full, gameData, data);
    }

    /// <summary>
    /// Locate <c>GameData</c> under <paramref name="installRoot"/>.
    /// Prefers exact name; on failure enumerates children with ordinal-ignore-case match
    /// (helps when the host FS is case-sensitive but the folder was renamed oddly).
    /// </summary>
    public static string? TryResolveGameDataDirectory(string installRoot)
    {
        if (string.IsNullOrWhiteSpace(installRoot) || !Directory.Exists(installRoot))
            return null;

        var direct = Path.Combine(installRoot, GameDataDirectoryName);
        if (Directory.Exists(direct))
            return Path.GetFullPath(direct);

        try
        {
            foreach (var dir in Directory.EnumerateDirectories(installRoot))
            {
                var name = Path.GetFileName(dir);
                if (string.Equals(name, GameDataDirectoryName, StringComparison.OrdinalIgnoreCase))
                    return Path.GetFullPath(dir);
            }
        }
        catch (IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }

        return null;
    }
}
