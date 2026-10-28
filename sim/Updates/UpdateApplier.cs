// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Diagnostics;
using Newtonsoft.Json;

namespace Periapsis.Sim.Updates;

/// <summary>What the game hands to its apply mode (plan 718): everything the swap needs, as absolute paths, in a JSON file.</summary>
public sealed class UpdateApplyRequest
{
    public const string FileName = "apply-request.json";

    /// <summary>The game's process id; the swap waits for it to exit. 0 or an unknown id: no wait.</summary>
    [JsonProperty("parentPid")]
    public int ParentPid { get; set; }

    /// <summary>The folder (Windows, Linux) or <c>.app</c> bundle (macOS) being replaced.</summary>
    [JsonProperty("installUnit")]
    public string InstallUnit { get; set; } = "";

    /// <summary>The build that takes its place (a staged update, or the kept previous build for a restore).</summary>
    [JsonProperty("newUnit")]
    public string NewUnit { get; set; } = "";

    [JsonProperty("backupRoot")]
    public string BackupRoot { get; set; } = "";

    /// <summary>The running build's version label (it names the kept backup).</summary>
    [JsonProperty("fromVersion")]
    public string FromVersion { get; set; } = "";

    [JsonProperty("toVersion")]
    public string ToVersion { get; set; } = "";

    [JsonProperty("platform")]
    public UpdatePlatform Platform { get; set; }

    /// <summary>The updater's folder in the player's data folder (<c>last-update.json</c> and <c>started-ok.json</c> live there).</summary>
    [JsonProperty("updatesRoot")]
    public string UpdatesRoot { get; set; } = "";

    /// <summary>How long a started build is watched for its start marker (seconds).</summary>
    [JsonProperty("watchSeconds")]
    public double WatchSeconds { get; set; } = 90;

    /// <summary>True for "restore the previous version": the same swap, and the new build is not watched for a failed start.</summary>
    [JsonProperty("restore")]
    public bool Restore { get; set; }

    public void Save(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        File.WriteAllText(path, JsonConvert.SerializeObject(this, Formatting.Indented));
    }

    public static UpdateApplyRequest? Load(string path)
    {
        try
        {
            return JsonConvert.DeserializeObject<UpdateApplyRequest>(File.ReadAllText(path));
        }
        catch (Exception ex) when (ex is IOException or JsonException)
        {
            return null;
        }
    }
}

/// <summary>The outcome of the last update, kept in <c>last-update.json</c> so the next start can tell the player.</summary>
public sealed class UpdateResult
{
    public const string FileName = "last-update.json";
    public const string Ok = "ok";
    public const string Failed = "failed";
    public const string Restored = "restored";

    [JsonProperty("from")]
    public string From { get; set; } = "";

    [JsonProperty("to")]
    public string To { get; set; } = "";

    [JsonProperty("timeUtc")]
    public string TimeUtc { get; set; } = "";

    [JsonProperty("result")]
    public string Result { get; set; } = "";

    [JsonProperty("message")]
    public string Message { get; set; } = "";

    public static UpdateResult? Load(string updatesRoot)
    {
        try
        {
            var path = Path.Combine(updatesRoot, FileName);
            return File.Exists(path) ? JsonConvert.DeserializeObject<UpdateResult>(File.ReadAllText(path)) : null;
        }
        catch (Exception ex) when (ex is IOException or JsonException)
        {
            return null;
        }
    }

    public void Save(string updatesRoot)
    {
        Directory.CreateDirectory(updatesRoot);
        File.WriteAllText(Path.Combine(updatesRoot, FileName), JsonConvert.SerializeObject(this, Formatting.Indented));
    }

    /// <summary>Removes the file once the player has been told.</summary>
    public static void Clear(string updatesRoot)
    {
        try
        {
            File.Delete(Path.Combine(updatesRoot, FileName));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }
}

/// <summary>
/// The swap itself (plan 718), run by the game's own executable in its apply mode from a copy outside the install: wait for the game to exit, exchange the builds
/// (<see cref="UpdateInstaller.Swap"/>), start the new one, and, unless this is a restore, watch it: a new build that exits without writing <c>started-ok.json</c> is rolled back and the
/// previous one started again. Every outcome is written to <c>last-update.json</c>.
/// </summary>
public static class UpdateApplier
{
    /// <summary>The file the new build writes (its version) when it reached its start menu.</summary>
    public const string StartedOkFileName = "started-ok.json";

    /// <param name="request">What to do.</param>
    /// <param name="launch">Starts the executable at the path and returns its process (null when it could not be started, or in a test).</param>
    public static UpdateResult Apply(UpdateApplyRequest request, Func<string, Process?> launch, Action<string>? log = null)
    {
        log ??= _ => { };
        var result = new UpdateResult { From = request.FromVersion, To = request.ToVersion, TimeUtc = DateTime.UtcNow.ToString("o", System.Globalization.CultureInfo.InvariantCulture) };
        WaitForExit(request.ParentPid, TimeSpan.FromSeconds(30));
        var markerPath = Path.Combine(request.UpdatesRoot, StartedOkFileName);
        try
        {
            File.Delete(markerPath);
        }
        catch (IOException)
        {
        }

        try
        {
            UpdateInstaller.Swap(request.InstallUnit, request.NewUnit, request.BackupRoot, request.FromVersion);
        }
        catch (UpdateException ex)
        {
            log("swap failed: " + ex.Message);
            result.Result = UpdateResult.Failed;
            result.Message = ex.Message;
            result.Save(request.UpdatesRoot);
            StartInstalled(request, launch);
            return result;
        }
        if (request.Platform == UpdatePlatform.MacOS)
            UpdateInstaller.RunTool("xattr", new[] { "-dr", "com.apple.quarantine", request.InstallUnit }, ignoreFailure: true);
        result.Result = UpdateResult.Ok;
        result.Message = "Updated to " + request.ToVersion + ".";
        result.Save(request.UpdatesRoot);

        var process = StartInstalled(request, launch);
        if (request.Restore || process is null)
            return result;
        if (!WatchStart(process, markerPath, request.ToVersion, request.WatchSeconds))
        {
            log("the new build did not start; rolling back");
            try
            {
                var backup = UpdateInstaller.FindBackup(request.BackupRoot, Path.GetFileName(request.InstallUnit.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)));
                if (backup is { } kept)
                {
                    UpdateInstaller.Swap(request.InstallUnit, kept.Unit, request.BackupRoot, request.ToVersion);
                    result.Result = UpdateResult.Restored;
                    result.Message = "Version " + request.ToVersion + " did not start, so version " + request.FromVersion + " was restored.";
                    result.Save(request.UpdatesRoot);
                    StartInstalled(request, launch);
                }
            }
            catch (UpdateException ex)
            {
                log("rollback failed: " + ex.Message);
                result.Result = UpdateResult.Failed;
                result.Message = "Version " + request.ToVersion + " did not start and the previous version could not be restored: " + ex.Message;
                result.Save(request.UpdatesRoot);
            }
        }
        return result;
    }

    private static Process? StartInstalled(UpdateApplyRequest request, Func<string, Process?> launch)
    {
        var exe = UpdateInstaller.FindExecutable(request.InstallUnit, request.Platform);
        return exe is null ? null : launch(exe);
    }

    // True when the marker for this version appeared; false when the process ended first (or the time ran out with the process gone).
    private static bool WatchStart(Process process, string markerPath, string version, double seconds)
    {
        var until = DateTime.UtcNow.AddSeconds(seconds);
        while (DateTime.UtcNow < until)
        {
            if (MarkerSays(markerPath, version))
                return true;
            if (process.HasExited)
                return MarkerSays(markerPath, version);
            Thread.Sleep(500);
        }
        return true;
    }

    private static bool MarkerSays(string markerPath, string version)
    {
        try
        {
            return File.Exists(markerPath) && File.ReadAllText(markerPath).Contains(version, StringComparison.Ordinal);
        }
        catch (IOException)
        {
            return false;
        }
    }

    private static void WaitForExit(int pid, TimeSpan timeout)
    {
        if (pid <= 0)
            return;
        try
        {
            using var parent = Process.GetProcessById(pid);
            parent.WaitForExit((int)timeout.TotalMilliseconds);
        }
        catch (ArgumentException)
        {
            // already gone
        }
        catch (InvalidOperationException)
        {
        }
    }
}
