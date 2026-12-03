// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Diagnostics;
using Newtonsoft.Json;
using Txt = Periapsis.Data.Localization.OwnText;

namespace Periapsis.Sim.Updates;

/// <summary>The <c>update-manifest.json</c> every release archive carries (plan 718): what the archive holds, so a staged update can be checked against what was asked for.</summary>
public sealed class UpdateManifest
{
    public const string FileName = "update-manifest.json";

    [JsonProperty("version")]
    public string Version { get; set; } = "";

    [JsonProperty("platform")]
    public string Platform { get; set; } = "";

    /// <summary>Plan 1602: the experimental channel the build belongs to; empty (or absent) for an ordinary weekly build, which is Stable or Dev by its release's flag.</summary>
    [JsonProperty("channel")]
    public string Channel { get; set; } = "";
}

/// <summary>A staged update: the unpacked archive, checked.</summary>
/// <param name="StagedPath">What replaces the install: the staging folder itself (Windows, Linux) or the app bundle inside it (macOS).</param>
public sealed record StagedUpdate(string StagedPath, UpdateVersion Version);

/// <summary>
/// Unpacking, checking and swapping builds (plan 718). Pure file work, no Godot: the game's start-up code and the apply mode of its own executable call it, and the tests run it on temp
/// folders. Nothing in the install folder is touched until <see cref="Stage"/> has passed.
/// </summary>
public static class UpdateInstaller
{
    /// <summary>
    /// Unpacks <paramref name="archivePath"/> into the (new or empty) <paramref name="stagedDir"/> and checks it: the manifest names the expected version and this platform, and the main
    /// executable is there. Throws <see cref="UpdateException"/> otherwise.
    /// </summary>
    public static StagedUpdate Stage(string archivePath, string stagedDir, UpdatePlatform platform, UpdateVersion expected, string? expectedChannel = null)
    {
        if (Directory.Exists(stagedDir))
            Directory.Delete(stagedDir, recursive: true);
        Directory.CreateDirectory(stagedDir);
        try
        {
            UpdateArchive.Extract(archivePath, stagedDir, platform);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or NotSupportedException)
        {
            throw new UpdateException(Txt.Get("#PERI_upd_unpack_failed"), ex);
        }
        var manifestPath = Path.Combine(stagedDir, UpdateManifest.FileName);
        if (!File.Exists(manifestPath))
            throw new UpdateException(Txt.Get("#PERI_upd_no_manifest"));
        UpdateManifest? manifest;
        try
        {
            manifest = JsonConvert.DeserializeObject<UpdateManifest>(File.ReadAllText(manifestPath));
        }
        catch (JsonException)
        {
            manifest = null;
        }
        if (manifest is null || !UpdateVersion.TryParse(manifest.Version, out var version))
            throw new UpdateException(Txt.Get("#PERI_upd_manifest_unreadable"));
        if (version != expected)
            throw new UpdateException(Txt.Get("#PERI_upd_wrong_version", version.ToString(), expected.ToString()));
        if (!string.Equals(manifest.Platform, UpdatePlatforms.ManifestName(platform), StringComparison.OrdinalIgnoreCase))
            throw new UpdateException(Txt.Get("#PERI_upd_other_system"));
        if (expectedChannel is not null && !ManifestMatchesChannel(manifest.Channel, expectedChannel))
            throw new UpdateException(Txt.Get("#PERI_upd_wrong_channel", string.IsNullOrEmpty(manifest.Channel) ? "stable/dev" : manifest.Channel, expectedChannel));
        var unit = platform == UpdatePlatform.MacOS ? Path.Combine(stagedDir, UpdatePlatforms.MainExecutable(platform)) : stagedDir;
        if (FindExecutable(unit, platform) is null)
            throw new UpdateException(Txt.Get("#PERI_upd_no_program"));
        return new StagedUpdate(unit, version);
    }

    /// <summary>
    /// Plan 1602: true when a manifest's <c>channel</c> is what was asked for. An experimental id must be named by the manifest; <c>stable</c> and <c>dev</c> are the weekly line, whose builds name no
    /// channel (a channel build offered as Stable or Dev, or the reverse, is refused).
    /// </summary>
    public static bool ManifestMatchesChannel(string? manifestChannel, string expectedChannel)
    {
        var have = (manifestChannel ?? "").Trim();
        var want = UpdateChannelId.Normalize(expectedChannel);
        return UpdateChannelId.IsExperimental(want) ? string.Equals(have, want, StringComparison.Ordinal) : have.Length == 0;
    }

    /// <summary>
    /// The channel the build in <paramref name="unit"/> says it belongs to, read from its <c>update-manifest.json</c>: the experimental id, "" for an ordinary build, null when the build has no readable
    /// manifest (macOS keeps it beside the bundle, not inside it, and an older build has none).
    /// </summary>
    public static string? ReadManifestChannel(string unit)
    {
        try
        {
            var path = Path.Combine(unit, UpdateManifest.FileName);
            if (!File.Exists(path))
                return null;
            var manifest = JsonConvert.DeserializeObject<UpdateManifest>(File.ReadAllText(path));
            return manifest is null ? null : UpdateChannelId.IsExperimental(manifest.Channel) ? manifest.Channel : "";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    /// <summary>The executable of a build in <paramref name="unit"/> (the install folder, or the macOS app bundle), or null when there is none.</summary>
    public static string? FindExecutable(string unit, UpdatePlatform platform)
    {
        if (platform == UpdatePlatform.MacOS)
        {
            var macos = Path.Combine(unit, "Contents", "MacOS");
            return Directory.Exists(macos) ? Directory.EnumerateFiles(macos).OrderBy(f => f, StringComparer.Ordinal).FirstOrDefault() : null;
        }
        var exe = Path.Combine(unit, UpdatePlatforms.MainExecutable(platform));
        return File.Exists(exe) ? exe : null;
    }

    /// <summary>The install unit a running executable belongs to: its folder (Windows, Linux), or the <c>.app</c> bundle above it (macOS). Null when a macOS path is in no bundle.</summary>
    public static string? InstallUnitOf(string executablePath, UpdatePlatform platform)
    {
        var full = Path.GetFullPath(executablePath);
        if (platform != UpdatePlatform.MacOS)
            return Path.GetDirectoryName(full);
        var dir = Path.GetDirectoryName(full);
        while (!string.IsNullOrEmpty(dir))
        {
            if (dir!.EndsWith(".app", StringComparison.OrdinalIgnoreCase))
                return dir;
            dir = Path.GetDirectoryName(dir);
        }
        return null;
    }

    /// <summary>True when the player can write the folder holding the install unit (and so the swap can rename it).</summary>
    public static bool CanReplace(string installUnit)
    {
        var parent = Path.GetDirectoryName(Path.GetFullPath(installUnit).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        if (string.IsNullOrEmpty(parent) || !Directory.Exists(installUnit))
            return false;
        try
        {
            var probe = Path.Combine(parent!, ".periapsis-write-test-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(probe);
            Directory.Delete(probe);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>
    /// Exchanges the build at <paramref name="installUnit"/> with <paramref name="newUnit"/>: the installed build goes to <c>&lt;backupRoot&gt;/&lt;fromLabel&gt;/</c> (kept as the one previous
    /// build, any older backup is deleted once the swap worked) and the new one takes its place. A failure puts the installed build back and throws <see cref="UpdateException"/>. The
    /// new unit is moved, so it is gone from where it was. Retries a few seconds on Windows, where antivirus or an open window can hold a folder for a moment.
    /// </summary>
    public static void Swap(string installUnit, string newUnit, string backupRoot, string fromLabel, int attempts = 20, int waitMilliseconds = 500)
    {
        installUnit = installUnit.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var unitName = Path.GetFileName(installUnit);
        var holding = Path.Combine(backupRoot, "_swap");
        var heldCopy = Path.Combine(holding, unitName);
        Directory.CreateDirectory(backupRoot);
        if (Directory.Exists(holding))
            Directory.Delete(holding, recursive: true);
        Directory.CreateDirectory(holding);

        Retry(() => MoveDirectory(installUnit, heldCopy), attempts, waitMilliseconds, Txt.Get("#PERI_upd_move_failed"));
        try
        {
            MoveDirectory(newUnit, installUnit);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Back to how it was: a half-made install goes, the old build returns.
            TryDeleteDirectory(installUnit);
            MoveDirectory(heldCopy, installUnit);
            TryDeleteDirectory(holding);
            throw new UpdateException(Txt.Get("#PERI_upd_put_failed"), ex);
        }
        foreach (var old in Directory.EnumerateDirectories(backupRoot).Where(d => !string.Equals(Path.GetFileName(d), "_swap", StringComparison.Ordinal)))
            TryDeleteDirectory(old);
        var label = string.IsNullOrWhiteSpace(fromLabel) ? "previous" : SafeName(fromLabel);
        var kept = Path.Combine(backupRoot, label);
        if (Directory.Exists(kept))
            TryDeleteDirectory(kept);
        Directory.Move(holding, kept);
    }

    /// <summary>The previous build kept by <see cref="Swap"/> (the unit inside its folder), its version label, or null when there is none.</summary>
    public static (string Unit, string Label)? FindBackup(string backupRoot, string unitName)
    {
        if (!Directory.Exists(backupRoot))
            return null;
        foreach (var dir in Directory.EnumerateDirectories(backupRoot).OrderBy(d => d, StringComparer.Ordinal))
        {
            var label = Path.GetFileName(dir);
            if (string.Equals(label, "_swap", StringComparison.Ordinal))
                continue;
            var unit = Path.Combine(dir, unitName);
            if (Directory.Exists(unit))
                return (unit, label);
        }
        return null;
    }

    /// <summary>Moves a directory, by copy and delete when it is on another volume. A macOS bundle is copied with <c>ditto</c>, which keeps links and attributes.</summary>
    public static void MoveDirectory(string source, string destination)
    {
        try
        {
            Directory.Move(source, destination);
            return;
        }
        catch (IOException) when (Directory.Exists(source) && !Directory.Exists(destination))
        {
            // another volume: fall through to the copy
        }
        if (UpdatePlatforms.Current == UpdatePlatform.MacOS)
        {
            RunTool("ditto", new[] { source, destination });
        }
        else
        {
            CopyDirectory(source, destination);
        }
        Directory.Delete(source, recursive: true);
    }

    /// <summary>Copies a build (an install folder, or a macOS bundle with <c>ditto</c>) to a new place; the destination must not exist. Used to make the swap's own copy of the running game.</summary>
    public static void CopyUnit(string source, string destination, UpdatePlatform platform)
    {
        if (platform == UpdatePlatform.MacOS)
            RunTool("ditto", new[] { source, destination });
        else
            CopyDirectory(source, destination);
    }

    private static void CopyDirectory(string source, string destination)
    {
        Directory.CreateDirectory(destination);
        foreach (var file in Directory.EnumerateFiles(source))
            File.Copy(file, Path.Combine(destination, Path.GetFileName(file)), overwrite: true);
        foreach (var dir in Directory.EnumerateDirectories(source))
            CopyDirectory(dir, Path.Combine(destination, Path.GetFileName(dir)));
    }

    /// <summary>Runs a command-line tool and throws <see cref="UpdateException"/> when it fails (used for <c>ditto</c> and <c>xattr</c> on macOS).</summary>
    public static void RunTool(string tool, IEnumerable<string> arguments, bool ignoreFailure = false)
    {
        var info = new ProcessStartInfo(tool) { UseShellExecute = false, RedirectStandardError = true, RedirectStandardOutput = true, CreateNoWindow = true };
        // Each argument is passed as its own argv entry (no shell, no joined command line), so a path cannot add options or commands.
        foreach (var argument in arguments)
            info.ArgumentList.Add(argument);
        using var process = Process.Start(info) ?? throw new UpdateException(Txt.Get("#PERI_upd_tool_start", tool));
        process.StandardOutput.ReadToEnd();
        process.StandardError.ReadToEnd();
        process.WaitForExit();
        if (process.ExitCode != 0 && !ignoreFailure)
            throw new UpdateException(Txt.Get("#PERI_upd_tool_failed", tool, process.ExitCode.ToString(System.Globalization.CultureInfo.InvariantCulture)));
    }

    private static void Retry(Action action, int attempts, int waitMilliseconds, string failure)
    {
        for (var i = 1; ; i++)
        {
            try
            {
                action();
                return;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                if (i >= attempts)
                    throw new UpdateException(failure, ex);
                Thread.Sleep(waitMilliseconds);
            }
        }
    }

    private static void TryDeleteDirectory(string path)
    {
        try
        {
            if (Directory.Exists(path))
                Directory.Delete(path, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }

    private static string SafeName(string label)
    {
        var chars = label.Select(c => char.IsLetterOrDigit(c) || c is '.' or '-' ? c : '_').ToArray();
        return new string(chars);
    }
}
