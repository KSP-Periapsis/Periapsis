// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Godot;
using Periapsis.Data.Settings;
using Periapsis.GodotHead.Ui;
using Periapsis.Sim.Diagnostics;
using Periapsis.Sim.Updates;
using Txt = Periapsis.Data.Localization.OwnText;

namespace Periapsis.GodotHead.Updates;

/// <summary>
/// Where the updater runs and what it talks to (plan 718). A normal run reads the build (<see cref="BuildInfo"/>, the executable's own folder, the player's data folder, GitHub's API with the
/// build's token if it has one). A scripted run (<c>-harness</c>) never checks or installs unless it names a fake server with <c>-update-api</c>; it then also names the running version
/// (<c>-update-current</c>), the install folder to swap (<c>-update-install</c>), the updates folder (<c>-updates-root</c>) and optionally a token (<c>-update-token</c>), so it never touches
/// the player's own install, settings or data.
/// </summary>
public sealed class UpdateEnvironment
{
    public string ApiBase { get; init; } = UpdateClient.DefaultApiBase;

    public string? Token { get; init; }

    public string RepoSlug { get; init; } = UpdateClient.RepositorySlug(BugReport.DefaultRepositoryUrl) ?? "";

    /// <summary>The running build's version. Settable so a scripted run can pretend to restart into the build it installed.</summary>
    public string CurrentVersion { get; set; } = BuildInfo.Display;

    /// <summary>The experimental channel the running build was made for (plan 1602), or "" for an ordinary build. Settable for the same reason as <see cref="CurrentVersion"/>.</summary>
    public string CurrentChannel { get; set; } = BuildInfo.Channel;

    public UpdatePlatform Platform { get; init; } = UpdatePlatforms.Current;

    /// <summary>The folder (or macOS bundle) of the running build, or null when this is not an installed build (the editor): it cannot be replaced.</summary>
    public string? InstallUnit { get; init; }

    public string UpdatesRoot { get; init; } = "";

    /// <summary>True when the start-up check may run at all in this process.</summary>
    public bool ChecksAllowed { get; init; }

    /// <summary>True in a scripted run: the swap is prepared and recorded but no process is started and the game does not quit.</summary>
    public bool Scripted { get; init; }

    public static UpdateEnvironment Create(string[] args, SettingsService settings, bool scripted)
    {
        var platform = UpdatePlatforms.Current;
        if (scripted)
        {
            var api = Arg(args, "-update-api");
            return new UpdateEnvironment
            {
                ApiBase = api ?? UpdateClient.DefaultApiBase,
                Token = Arg(args, "-update-token"),
                CurrentVersion = Arg(args, "-update-current") ?? BuildInfo.Display,
                CurrentChannel = UpdateChannelId.IsExperimental(Arg(args, "-update-channel")) ? Arg(args, "-update-channel")! : "",
                InstallUnit = Arg(args, "-update-install"),
                UpdatesRoot = Arg(args, "-updates-root") ?? Path.Combine(OS.GetUserDataDir(), "Updates-harness"),
                ChecksAllowed = api is not null,
                Scripted = true,
            };
        }
        var editor = OS.HasFeature("editor");
        return new UpdateEnvironment
        {
            Token = BuildInfo.UpdateToken,
            RepoSlug = UpdateClient.RepositorySlug(settings.BugReportRepository) ?? UpdateClient.RepositorySlug(BugReport.DefaultRepositoryUrl) ?? "",
            InstallUnit = editor ? null : UpdateInstaller.InstallUnitOf(OS.GetExecutablePath(), platform),
            UpdatesRoot = Path.Combine(OS.GetUserDataDir(), "Updates"),
            ChecksAllowed = !editor && System.Environment.GetEnvironmentVariable("PERIAPSIS_NO_UPDATE_CHECK") is not ("1" or "true"),
        };
    }

    private static string? Arg(string[] args, string name)
    {
        var i = Array.FindIndex(args, a => string.Equals(a, name, StringComparison.OrdinalIgnoreCase));
        return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
    }
}

/// <summary>What the updater is doing.</summary>
public enum UpdatePhase
{
    Idle,
    Checking,
    Downloading,
    Preparing,
    Restarting,
    Failed,
}

/// <summary>
/// The self-updater (plan 718), a node owned by <see cref="BootFlow"/>. It checks GitHub Releases once per launch in the background (at most every 12 hours; never when the player
/// turned it off, in a developer build, in the editor or in a scripted run), keeps the offer for the start menu's Yes/No dialog and the Settings button, and installs: download, checksum,
/// unpack and check, then hands the swap to a copy of the running game in its apply mode and quits. Every network and file step runs on a worker thread; results are applied on the main
/// thread in <see cref="_Process"/>. A failed check is silent; only "Check now" and an install the player asked for report a reason.
/// </summary>
public sealed partial class UpdateService : Node
{
    /// <summary>The service of this process (the settings window reads it), or null before the boot flow made one.</summary>
    public static UpdateService? Instance { get; private set; }

    private readonly SettingsService _settings;
    private readonly UpdateEnvironment _env;
    private readonly ConcurrentQueue<Action> _mainThread = new();
    private CancellationTokenSource? _cancel;
    private UpdateOffer? _offer;
    private long _bytesDone;
    private long _bytesTotal;
    private bool _autoCheckStarted;

    public UpdateService(SettingsService settings, UpdateEnvironment env)
    {
        _settings = settings;
        _env = env;
        Instance = this;
    }

    /// <summary>Raised on the main thread when the phase, the offer, the message or the progress changed.</summary>
    public event Action? StateChanged;

    /// <summary>Raised on the main thread when a start-up check found a newer version the player has not declined.</summary>
    public event Action<UpdateOffer>? OfferFound;

    public UpdateEnvironment Environment => _env;

    public UpdatePhase Phase { get; private set; } = UpdatePhase.Idle;

    /// <summary>The newer release found, or null.</summary>
    public UpdateOffer? Offer => _offer;

    /// <summary>The latest thing worth telling the player (a check's result, a failure's reason, what is being done).</summary>
    public string Message { get; private set; } = "";

    public bool MessageIsError { get; private set; }

    /// <summary>What the last successful check learned about the channels (Stable, Dev, the experimental ones with their <c>channel.json</c>); empty before one. Plan 1602.</summary>
    public ChannelListing Listing { get; private set; } = ChannelListing.Empty;

    /// <summary>Set when the experimental channel the player follows has ended or vanished: the offer is then a switch to its successor (the start-up dialog says so).</summary>
    public ChannelEnd? EndNotice { get; private set; }

    /// <summary>The channel the player follows (the setting): <c>stable</c>, <c>dev</c> or an experimental id.</summary>
    public string FollowedChannel => _settings.Updates.Channel;

    /// <summary>What the installed build is: its own experimental channel, or "" for an ordinary weekly build.</summary>
    public string InstalledChannel => _env.CurrentChannel;

    /// <summary>The picker's rows for what the last check learned (listed channels, the followed one, and <paramref name="codeId"/> when a typed code found one).</summary>
    public System.Collections.Generic.IReadOnlyList<ChannelRow> ChannelRows(string? codeId = null) => Listing.Rows(FollowedChannel, codeId);

    /// <summary>What choosing a row does now (nothing, a preference change, or an install).</summary>
    public ChannelSwitchKind SwitchKindFor(string channelId) => ChannelListing.Decide(InstalledChannel, FollowedChannel, channelId);

    /// <summary>The apply request written by the last install (a scripted run reads it; a normal run has quit by then).</summary>
    public UpdateApplyRequest? LastRequest { get; private set; }

    /// <summary>Download progress, 0 to 1 (0 when the size is unknown).</summary>
    public double Progress => _bytesTotal > 0 ? Math.Clamp(_bytesDone / (double)_bytesTotal, 0.0, 1.0) : 0.0;

    /// <summary>True when this build may be offered updates: a release build with a calendar version, no uncommitted changes.</summary>
    public bool Updatable => UpdateVersion.IsUpdatable(_env.CurrentVersion);

    /// <summary>True when the running build can be replaced (it is an installed build in a folder the player can write).</summary>
    public bool CanInstall => _env.InstallUnit is not null && UpdateInstaller.CanReplace(_env.InstallUnit);

    /// <summary>True when the player said No to this offer's version (or a newer one): the start-up dialog is not shown for it.</summary>
    public bool OfferDeclined => _offer is not null && UpdateVersion.TryParse(_settings.Updates.DeclinedVersion, out var declined) && _offer.Version <= declined;

    /// <summary>The version label of the kept previous build, or null when there is none.</summary>
    public string? PreviousVersion => BackupUnit()?.Label;

    private string BackupRoot => Path.Combine(_env.UpdatesRoot, "backup");

    private (string Unit, string Label)? BackupUnit() =>
        _env.InstallUnit is null ? null : UpdateInstaller.FindBackup(BackupRoot, Path.GetFileName(_env.InstallUnit.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)));

    public override void _Ready()
    {
        // The update's watcher waits for this: the build got as far as running its first frame (a crash before it, or an exit without it, rolls the update back).
        Directory.CreateDirectory(_env.UpdatesRoot);
        try
        {
            File.WriteAllText(Path.Combine(_env.UpdatesRoot, UpdateApplier.StartedOkFileName), BuildInfo.Display);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            GD.PushWarning("[Periapsis.Godot] updater: could not write the start marker: " + ex.Message);
        }
    }

    public override void _ExitTree()
    {
        _cancel?.Cancel();
        if (ReferenceEquals(Instance, this))
            Instance = null;
    }

    public override void _Process(double delta)
    {
        var changed = false;
        while (_mainThread.TryDequeue(out var action))
        {
            action();
            changed = true;
        }
        if (changed || Phase == UpdatePhase.Downloading)
            StateChanged?.Invoke();
    }

    /// <summary>Called when the start menu is on screen: tells the player how the last update went, marks this build as started, and starts the once-per-launch check.</summary>
    public void OnMenuShown(StartMenu? menu)
    {
        if (UpdateResult.Load(_env.UpdatesRoot) is { } last)
        {
            menu?.ShowMessage(last.Message, last.Result != UpdateResult.Ok);
            UpdateResult.Clear(_env.UpdatesRoot);
        }
        if (!_autoCheckStarted)
        {
            _autoCheckStarted = true;
            CleanUp();
            if (_env.ChecksAllowed && Updatable && _settings.Updates.CheckDue(DateTime.UtcNow))
                Check(manual: false);
        }
    }

    /// <summary>Asks the repository for a newer release in the background. <paramref name="manual"/> (the Check now button) reports a failure and offers a version the player declined before.</summary>
    public void Check(bool manual)
    {
        if (Phase is UpdatePhase.Checking or UpdatePhase.Downloading or UpdatePhase.Preparing or UpdatePhase.Restarting)
            return;
        if (!Updatable)
        {
            if (manual)
                Say(Txt.Get("#PERI_upd_dev_build"), false);
            return;
        }
        if (!_env.ChecksAllowed && manual)
        {
            Say(Txt.Get("#PERI_upd_switched_off"), false);
            return;
        }
        Phase = UpdatePhase.Checking;
        if (manual)
            Say(Txt.Get("#PERI_upd_checking"), false);
        var channel = _settings.Updates.Channel;
        var platform = _env.Platform;
        var current = _env.CurrentVersion;
        var cts = new CancellationTokenSource(TimeSpan.FromSeconds(8));
        Task.Run(async () =>
        {
            using var client = NewClient();
            var result = await client.CheckAsync(_env.RepoSlug, channel, platform, current, cts.Token).ConfigureAwait(false);
            cts.Dispose();
            _mainThread.Enqueue(() => OnChecked(result, manual));
        });
    }

    private void OnChecked(UpdateCheckResult result, bool manual)
    {
        Phase = UpdatePhase.Idle;
        if (result.Status == UpdateCheckStatus.Failed)
        {
            GD.Print("[Periapsis.Godot] updater: check failed: " + result.Message);
            if (manual)
                Say(result.Message, true);
            else
                Message = "";
            return;
        }
        _settings.SetUpdates(_settings.Updates.WithLastCheck(DateTime.UtcNow));
        _offer = result.Offer;
        if (result.Listing is not null)
            Listing = result.Listing;
        EndNotice = result.End;
        if (result.End is { } end)
        {
            GD.Print("[Periapsis.Godot] updater: channel " + end.ChannelId + " has " + (end.Kind == ChannelEndKind.Ended ? "ended" : "gone"));
            Say(Txt.Get(_offer is null ? "#PERI_upd_channel_ended" : "#PERI_upd_channel_ended_return", end.ChannelId), false);
            if (_offer is not null && (manual || !OfferDeclined))
                OfferFound?.Invoke(_offer);
            return;
        }
        if (_offer is null)
        {
            if (manual)
                Say(result.Message, false);
            else
                StateChanged?.Invoke();
            return;
        }
        GD.Print("[Periapsis.Godot] updater: version " + _offer.Version + " is available (" + (_offer.Channel.Length > 0 ? _offer.Channel : _offer.Prerelease ? "dev" : "stable") + ")");
        Say(result.Message, false);
        if (manual || !OfferDeclined)
            OfferFound?.Invoke(_offer);
    }

    /// <summary>The player's No: this version is not asked about again, a newer one is.</summary>
    public void Decline()
    {
        if (_offer is null)
            return;
        _settings.SetUpdates(_settings.Updates.WithDeclined(_offer.Version.ToString()));
        StateChanged?.Invoke();
    }

    /// <summary>Downloads, checks and unpacks the offered build, then restarts into it. Does nothing without an offer or while busy.</summary>
    public void BeginInstall() => Install(_offer);

    /// <summary>
    /// Plan 1602: the player's choice of a channel. A row that is already followed and installed does nothing; Stable and Dev are one release line, so choosing between them only changes the preference
    /// (and asks for what is newer); anything else replaces the installed build with the channel's newest one (download, checksum, unpack, manifest check for the channel, swap, restart),
    /// whatever the version, so it can go back to an older Stable. The previous build is kept as the one backup. Returns what was done.
    /// </summary>
    public ChannelSwitchKind SwitchTo(string channelId)
    {
        var id = UpdateChannelId.Normalize(channelId);
        var kind = SwitchKindFor(id);
        if (kind == ChannelSwitchKind.None || Phase is UpdatePhase.Checking or UpdatePhase.Downloading or UpdatePhase.Preparing or UpdatePhase.Restarting)
            return ChannelSwitchKind.None;
        if (kind == ChannelSwitchKind.Preference)
        {
            _settings.SetUpdates(_settings.Updates.WithChannel(id));
            _offer = null;
            EndNotice = null;
            Check(manual: true);
            StateChanged?.Invoke();
            return kind;
        }
        var offer = Listing.OfferFor(id);
        if (offer is null)
        {
            Say(Txt.Get("#PERI_upd_channel_unavailable"), true);
            return ChannelSwitchKind.None;
        }
        Install(offer);
        return kind;
    }

    /// <summary>
    /// Looks a typed channel code up in the releases the last check fetched (no new release request). A channel whose <c>channel.json</c> was not fetched then is fetched now, in the background, so the row
    /// can show its title. <paramref name="done"/> runs on the main thread with the channel's id, or null when the code is not a channel id or finds no release.
    /// </summary>
    public void LookUpCode(string code, Action<string?> done)
    {
        var found = Listing.Find(code);
        if (found is null)
        {
            done(null);
            return;
        }
        if (found.Info is not null || found.ChannelJsonUrl is null)
        {
            done(found.Id);
            return;
        }
        var cts = new CancellationTokenSource(TimeSpan.FromSeconds(8));
        Task.Run(async () =>
        {
            ChannelRelease updated;
            try
            {
                using var client = NewClient();
                updated = await client.FetchChannelInfoAsync(found, cts.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                updated = found;
            }
            finally
            {
                cts.Dispose();
            }
            _mainThread.Enqueue(() =>
            {
                Listing = Listing.WithChannel(updated);
                done(updated.Id);
            });
        });
    }

    private void Install(UpdateOffer? offer)
    {
        if (offer is null || Phase is UpdatePhase.Checking or UpdatePhase.Downloading or UpdatePhase.Preparing or UpdatePhase.Restarting)
            return;
        if (!CanInstall)
        {
            Say(Txt.Get(_env.Platform == UpdatePlatform.MacOS ? "#PERI_upd_read_only_mac" : "#PERI_upd_read_only"), true);
            ExternalOpen.Open(offer.PageUrl);
            return;
        }
        Phase = UpdatePhase.Downloading;
        _bytesDone = 0;
        _bytesTotal = offer.AssetSize;
        Say(Txt.Get("#PERI_upd_downloading", offer.Version.ToString()), false);
        _cancel = new CancellationTokenSource();
        var cancel = _cancel.Token;
        var progress = new Progress<(long Done, long Total)>(p =>
        {
            _bytesDone = p.Done;
            if (p.Total > 0)
                _bytesTotal = p.Total;
        });
        Task.Run(async () =>
        {
            try
            {
                var dir = Path.Combine(_env.UpdatesRoot, offer.Version.ToString());
                if (Directory.Exists(dir))
                    Directory.Delete(dir, recursive: true);
                Directory.CreateDirectory(dir);
                using var client = NewClient();
                if (offer.ChecksumsUrl is null)
                    throw new UpdateException(Txt.Get("#PERI_upd_no_checksum_file"));
                var sums = await client.GetAssetTextAsync(offer.ChecksumsUrl, cancel).ConfigureAwait(false);
                var expected = Checksums.Find(sums, offer.AssetName) ?? throw new UpdateException(Txt.Get("#PERI_upd_checksum_not_listed"));
                var archive = Path.Combine(dir, offer.AssetName);
                await client.DownloadAssetAsync(offer.AssetUrl, archive, offer.AssetSize, progress, cancel).ConfigureAwait(false);
                _mainThread.Enqueue(() =>
                {
                    Phase = UpdatePhase.Preparing;
                    Say(Txt.Get("#PERI_upd_checking_download"), false);
                });
                if (!Checksums.Matches(archive, expected))
                {
                    File.Delete(archive);
                    throw new UpdateException(Txt.Get("#PERI_upd_damaged"));
                }
                var staged = UpdateInstaller.Stage(archive, Path.Combine(dir, "staged"), _env.Platform, offer.Version, offer.Channel.Length > 0 ? offer.Channel : null);
                File.Delete(archive);
                var request = MakeRequest(staged.StagedPath, offer.Version.ToString(), restore: false);
                var helper = PrepareHelper();
                _mainThread.Enqueue(() =>
                {
                    // The player's choice is remembered once the build is ready to go in: from the restart on, the game follows the channel it was switched to.
                    if (offer.Channel.Length > 0)
                        _settings.SetUpdates(_settings.Updates.WithChannel(offer.Channel));
                    Hand(request, helper);
                });
            }
            catch (OperationCanceledException)
            {
                _mainThread.Enqueue(() =>
                {
                    Phase = UpdatePhase.Idle;
                    Say(Txt.Get("#PERI_upd_cancelled"), false);
                });
            }
            catch (Exception ex) when (ex is UpdateException or IOException or UnauthorizedAccessException)
            {
                _mainThread.Enqueue(() => Fail(ex.Message));
            }
        });
    }

    /// <summary>Stops a download in progress.</summary>
    public void CancelInstall() => _cancel?.Cancel();

    /// <summary>Swaps the kept previous build back in and restarts into it.</summary>
    public void RestorePrevious()
    {
        var backup = BackupUnit();
        if (backup is null || _env.InstallUnit is null || Phase is not (UpdatePhase.Idle or UpdatePhase.Failed))
            return;
        if (!CanInstall)
        {
            Say(Txt.Get("#PERI_upd_cannot_change"), true);
            return;
        }
        Phase = UpdatePhase.Preparing;
        Say(Txt.Get("#PERI_upd_restoring", backup.Value.Label), false);
        var request = MakeRequest(backup.Value.Unit, backup.Value.Label, restore: true);
        // The kept build says which channel it belongs to (its manifest, where the platform keeps one beside the program): the player follows that channel again. An ordinary build leaves
        // an experimental choice and follows Stable.
        var restoredChannel = UpdateInstaller.ReadManifestChannel(backup.Value.Unit);
        Task.Run(() =>
        {
            try
            {
                var helper = PrepareHelper();
                _mainThread.Enqueue(() =>
                {
                    if (restoredChannel is not null)
                        _settings.SetUpdates(_settings.Updates.WithChannel(restoredChannel.Length > 0 ? restoredChannel : _settings.Updates.ExperimentalChannel ? UpdateChannelId.Stable : _settings.Updates.Channel));
                    Hand(request, helper);
                });
            }
            catch (Exception ex) when (ex is UpdateException or IOException or UnauthorizedAccessException)
            {
                _mainThread.Enqueue(() => Fail(ex.Message));
            }
        });
    }

    /// <summary>Deletes what an earlier update left behind except the kept previous build: downloads, staging and the swap's copy of the game.</summary>
    public void CleanUp()
    {
        if (!Directory.Exists(_env.UpdatesRoot))
            return;
        // One folder at a time: the swap's copy of the game may still be exiting (its files are locked on Windows); it goes at the next start.
        foreach (var dir in Directory.EnumerateDirectories(_env.UpdatesRoot))
        {
            if (string.Equals(Path.GetFileName(dir), "backup", StringComparison.Ordinal))
                continue;
            try
            {
                Directory.Delete(dir, recursive: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                GD.Print("[Periapsis.Godot] updater: clean-up of " + Path.GetFileName(dir) + " skipped: " + ex.Message);
            }
        }
    }

    private UpdateApplyRequest MakeRequest(string newUnit, string toVersion, bool restore) => new()
    {
        ParentPid = Process.GetCurrentProcess().Id,
        InstallUnit = _env.InstallUnit ?? "",
        NewUnit = newUnit,
        BackupRoot = BackupRoot,
        FromVersion = UpdateVersion.TryParse(_env.CurrentVersion, out var v) ? v.ToString() : _env.CurrentVersion,
        ToVersion = toVersion,
        Platform = _env.Platform,
        UpdatesRoot = _env.UpdatesRoot,
        Restore = restore,
    };

    // The swap runs from a copy of the running build outside the install folder (the install's files are locked while the game runs, on Windows).
    private string PrepareHelper()
    {
        var helperUnit = Path.Combine(_env.UpdatesRoot, "helper", Path.GetFileName(_env.InstallUnit!.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)));
        if (Directory.Exists(Path.GetDirectoryName(helperUnit)!))
            Directory.Delete(Path.GetDirectoryName(helperUnit)!, recursive: true);
        Directory.CreateDirectory(Path.GetDirectoryName(helperUnit)!);
        UpdateInstaller.CopyUnit(_env.InstallUnit!, helperUnit, _env.Platform);
        return UpdateInstaller.FindExecutable(helperUnit, _env.Platform) ?? throw new UpdateException(Txt.Get("#PERI_upd_copy_failed"));
    }

    private void Hand(UpdateApplyRequest request, string helperExecutable)
    {
        LastRequest = request;
        var requestFile = Path.Combine(_env.UpdatesRoot, UpdateApplyRequest.FileName);
        request.Save(requestFile);
        Phase = UpdatePhase.Restarting;
        Say(Txt.Get("#PERI_upd_restarting"), false);
        if (_env.Scripted)
        {
            GD.Print("[Periapsis.Godot] updater: scripted run, the swap is recorded but not started: " + requestFile);
            Phase = UpdatePhase.Idle;
            return;
        }
        try
        {
            var info = new ProcessStartInfo(helperExecutable) { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Path.GetDirectoryName(helperExecutable)! };
            foreach (var arg in new[] { "--headless", "--", UpdateApplyMode.Argument, requestFile })
                info.ArgumentList.Add(arg);
            using var process = Process.Start(info);
            if (process is null)
                throw new IOException("the helper did not start");
        }
        catch (Exception ex) when (ex is IOException or System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            Fail(Txt.Get("#PERI_upd_start_failed", ex.Message));
            return;
        }
        GetTree().Quit();
    }

    private void Fail(string message)
    {
        Phase = UpdatePhase.Failed;
        Say(message, true);
    }

    private void Say(string text, bool error)
    {
        Message = text;
        MessageIsError = error;
        StateChanged?.Invoke();
    }

    private UpdateClient NewClient() => new(_env.ApiBase, _env.Token, "Periapsis/" + (UpdateVersion.TryParse(_env.CurrentVersion, out var v) ? v.ToString() : "dev"), handler: null);
}
