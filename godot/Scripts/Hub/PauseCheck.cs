// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Godot;
using Periapsis.Data.Content;
using Periapsis.Data.Craft;
using Periapsis.Data.Scene;
using Periapsis.Sim.Crew;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Save;

namespace Periapsis.GodotHead;

/// <summary>
/// The <c>pause</c> scenario (plan 324): the pause menu's reverts, its save prompts and its Main menu, played through the buttons a player presses. A new game is made in the start menu;
/// the Kerbal X is launched from the assembly building's editor; its launch file and the editor's autosave are then overwritten (the revert must not read them); the pause menu's
/// "Revert to launch" puts the craft on the pad again (same parts, the clock back at the launch UT); F5 and F9 save and reload the flight, and "Revert to VAB" opens the editor with the same
/// craft; launched again, the Quit prompt is cancelled, answered "Quit without saving" (the save file's time and bytes do not change) and answered "Save and quit" (the save is written);
/// the Aeris 4A is launched from the hangar and reverted to its runway launch ("Revert to SPH" is its other entry); a save with the revert record cut out (what a save written before
/// plan 324 looks like) loads with both revert entries hidden; and the Main menu with "Save and go to the main menu" lands on the start menu. Quit is counted, not performed.
/// Writes <c>harness-pause.json</c> and <c>pause-flight.png</c>, <c>pause-reverted-launch.png</c>, <c>pause-reverted-vab.png</c>, <c>pause-quit-prompt.png</c>, <c>pause-sph-flight.png</c>,
/// <c>pause-pre324.png</c>, <c>pause-main-menu.png</c>. Arguments as <c>hub</c>: <c>-install</c>, <c>-saves</c> and <c>-content-settings</c> are required (never the player's own), <c>-out</c>.
/// </summary>
public sealed partial class PauseCheck : Node, IBootFlowCheck
{
    public const string Scenario = "pause";

    private const string GameName = "Pause harness game";
    private const double Timeout = 900.0;

    private readonly List<Func<bool>> _steps = new();
    private readonly Dictionary<string, object?> _report = new();
    private readonly List<string> _failures = new();
    private BootFlow _flow = null!;
    private string _outDir = "";
    private StartMenu? _menu;
    private int _index;
    private int _frames;
    private double _stepSeconds;
    private double _seconds;
    private bool _done;
    private bool _stepStarted;

    // The numbers the steps carry from one to the next.
    private string _slug = "";
    private GameFolder _folder = null!;
    private Boot? _oldFlight;
    private int _vabEntries;
    private int _launchParts;
    private double _launchUt;
    private string _launchText = "";
    private int _quits;
    private int _quitsBeforeMainMenu;
    private string PersistentPath => Path.Combine(_folder.GameDirectoryPath(_slug), "persistent.sfs");
    private string EditorDirectory => _folder.EditorPath(_slug);

    private Boot Flight => _flow.Flight!;

    public static PauseCheck? Create(BootFlow flow, string[] args)
    {
        var install = FlowCheckInput.Arg(args, "-install");
        var settings = FlowCheckInput.Arg(args, "-content-settings");
        var saves = FlowCheckInput.Arg(args, "-saves");
        if (string.IsNullOrWhiteSpace(install) || string.IsNullOrWhiteSpace(settings) || string.IsNullOrWhiteSpace(saves))
        {
            GD.PushError("-harness pause needs -install <dir>, -saves <dir> and -content-settings <file>: it never runs against the player's own settings or games.");
            return null;
        }
        if (!InstallValidator.Validate(install).IsValid)
        {
            GD.PushError($"-install '{install}' is not a valid install folder.");
            return null;
        }
        var check = new PauseCheck { _flow = flow, _outDir = FlowCheckInput.Arg(args, "-out") ?? OS.GetUserDataDir() };
        Directory.CreateDirectory(check._outDir);
        Directory.CreateDirectory(saves);
        ContentRootSettingsStore.Save(ContentRootSettings.WithInstall(install), settings);
        check._report["savesRoot"] = Path.GetFullPath(saves);
        check._report["contentSettingsFile"] = Path.GetFullPath(settings);
        check.BuildSteps();
        return check;
    }

    public void OnScreen(Control screen)
    {
        if (screen is StartMenu menu)
            _menu = menu;
    }

    public override void _Process(double delta)
    {
        if (_done)
            return;
        _frames++;
        _seconds += delta;
        _stepSeconds += delta;
        try
        {
            if (_seconds > Timeout)
            {
                Fail($"the scenario timed out at step {_index}");
                return;
            }
            if (_index >= _steps.Count)
            {
                Finish();
                return;
            }
            if (_steps[_index]())
            {
                _index++;
                _frames = 0;
                _stepSeconds = 0;
                _stepStarted = false;
            }
        }
        catch (Exception ex)
        {
            GD.PushError($"[Periapsis.Godot] pause scenario step {_index} failed: {ex}");
            Fail($"step {_index} threw {ex.GetType().Name}: {ex.Message}");
        }
    }

    // ---- step helpers ------------------------------------------------------------------------------------------------------------

    /// <summary>A step that runs once, on its first frame.</summary>
    private void Do(Action action) => _steps.Add(() =>
    {
        action();
        return true;
    });

    /// <summary>A step that runs <paramref name="action"/> once and then waits <paramref name="frames"/> frames.</summary>
    private void DoThenWait(Action action, int frames = 3) => _steps.Add(() =>
    {
        if (!_stepStarted)
        {
            _stepStarted = true;
            action();
            return false;
        }
        return _frames >= frames;
    });

    private void WaitSeconds(double seconds) => _steps.Add(() => _stepSeconds >= seconds);

    private void WaitUntil(Func<bool> ready, double timeoutSeconds, string what) => _steps.Add(() =>
    {
        if (ready())
            return true;
        if (_stepSeconds > timeoutSeconds)
        {
            Fail($"timed out waiting for {what}");
            return true;
        }
        return false;
    });

    private void Check(bool ok, string what)
    {
        if (!ok)
            _failures.Add(what);
    }

    private void Shot(string name) => _flow.SaveShot(Path.Combine(_outDir, name));

    private void PressEscape()
    {
        FlowCheckInput.Key(Key.Escape, true);
        FlowCheckInput.Key(Key.Escape, false);
    }

    private static void Press(BaseButton? button) => button?.EmitSignal(BaseButton.SignalName.Pressed);

    private string InstallCraft(string folder, string name) => Path.Combine(_flow.InstallRoot, "Ships", folder, name + ".craft");

    /// <summary>A flight that is not the one before, with a vessel in it and out of the hub (after a quickload or a start from the flow).</summary>
    private bool NewFlightReady() =>
        _flow.Flight is { } f && !ReferenceEquals(f, _oldFlight) && f.Session is { VesselCount: > 0 } && !f.HubActive && f.Vessel is not null && _stepSeconds > 2.0;

    // ---- the script --------------------------------------------------------------------------------------------------------------

    private void BuildSteps()
    {
        // A new game in the start menu, and the hub.
        _steps.Add(() =>
        {
            if (_menu is null || _frames < 6)
                return false;
            _folder = new GameFolder(_flow.SavesRoot);
            _menu.CreateGame(GameName);
            _slug = _folder.FindGameByName(GameName)!.Slug;
            _report["gameSlug"] = _slug;
            return true;
        });
        WaitUntil(() => _flow.Flight is { HubActive: true, Site.Done: true, TerrainSettled: true }, 420, "the hub");

        // A. Launch the Kerbal X from the assembly building's editor.
        DoThenWait(() => OpenEditorAndLoad(CraftFacility.Vab, InstallCraft("VAB", "Kerbal X")), 2);
        WaitUntil(() => Flight.ActiveEditor?.InteriorReady == true, 120, "the assembly building interior");
        DoThenWait(() =>
        {
            _vabEntries = Flight.ActiveEditor!.Draft.Entries.Count;
            _report["vabDraftParts"] = _vabEntries;
            Flight.ActiveEditor.Launch();
        }, 2);
        WaitUntil(() => Flight is { HubActive: false, Session.VesselCount: 1 }, 60, "the launch from the editor");
        WaitSeconds(4.0);
        Do(CheckLaunchRecord);
        Do(CorruptLaunchFiles);
        WaitSeconds(3.0);

        // B. Pause, Revert to launch.
        Do(() => _report["utBeforeRevert"] = Flight.Session!.UniversalTime);
        DoThenWait(PressEscape, 3);
        Do(CheckPauseWithReverts);
        Do(() => Shot("pause-flight.png"));
        DoThenWait(() => Press(Flight.OpenPauseMenuWindow?.RevertToLaunchButton), 4);
        Do(CheckRevertedLaunchEarly);
        WaitSeconds(3.0);
        Do(CheckRevertedLaunch);
        Do(() => Shot("pause-reverted-launch.png"));

        // C. F5, F9: the record is in the save and in the flight loaded from it.
        DoThenWait(() => FlowCheckInput.Key(Key.F5, true), 2);
        DoThenWait(() => FlowCheckInput.Key(Key.F5, false), 3);
        Do(CheckQuicksave);
        Do(() => _oldFlight = Flight);
        DoThenWait(() => FlowCheckInput.Key(Key.F9, true), 2);
        DoThenWait(() => FlowCheckInput.Key(Key.F9, false), 2);
        WaitUntil(NewFlightReady, 120, "the quickload");
        WaitSeconds(2.0);
        Do(CheckLoadedRecord);

        // D. Revert to VAB from the loaded flight: the editor opens with the same craft.
        DoThenWait(PressEscape, 3);
        Do(CheckPauseWithReverts);
        DoThenWait(() => Press(Flight.OpenPauseMenuWindow?.RevertToEditorButton), 4);
        WaitUntil(() => Flight is { HubActive: true, ActiveEditor.InteriorReady: true }, 60, "the editor after the revert");
        WaitSeconds(1.0);
        Do(CheckRevertedToVab);
        Do(() => Shot("pause-reverted-vab.png"));

        // E. Launch again; the Quit prompt: cancel, without saving, with saving.
        DoThenWait(() => Flight.ActiveEditor!.Launch(), 2);
        WaitUntil(() => Flight is { HubActive: false, Session.VesselCount: 1 }, 60, "the second launch");
        WaitSeconds(3.0);
        DoThenWait(PressEscape, 3);
        Do(() => Flight.QuitAction = () => _quits++);
        DoThenWait(() => Press(Flight.OpenPauseMenuWindow?.QuitButton), 3);
        Do(CheckQuitPrompt);
        Do(() => Shot("pause-quit-prompt.png"));
        DoThenWait(() => Press(Flight.OpenPauseMenuWindow?.CancelButton), 3);
        Do(CheckCancelled);
        DoThenWait(StampPersistent, 2);
        DoThenWait(() => Press(Flight.OpenPauseMenuWindow?.QuitButton), 3);
        DoThenWait(() => Press(Flight.OpenPauseMenuWindow?.DiscardButton), 3);
        Do(CheckQuitWithoutSaving);
        DoThenWait(() => Press(Flight.OpenPauseMenuWindow?.QuitButton), 3);
        DoThenWait(() => Press(Flight.OpenPauseMenuWindow?.SaveButton), 3);
        Do(CheckQuitWithSaving);

        // F. The Aeris 4A from the hangar: the site and the second building's label.
        DoThenWait(() => Press(Flight.OpenPauseMenuWindow?.SpaceCentreButton), 6);
        WaitUntil(() => Flight is { HubActive: true }, 30, "the hub");
        DoThenWait(() => OpenEditorAndLoad(CraftFacility.Sph, InstallCraft("SPH", "Aeris 4A")), 2);
        WaitUntil(() => Flight.ActiveEditor?.InteriorReady == true, 120, "the hangar interior");
        DoThenWait(() => Flight.ActiveEditor!.Launch(), 2);
        WaitUntil(() => Flight is { HubActive: false, Session.VesselCount: 1 }, 60, "the hangar launch");
        WaitSeconds(4.0);
        DoThenWait(PressEscape, 3);
        Do(CheckSphPause);
        Do(() => Shot("pause-sph-flight.png"));
        DoThenWait(() => Press(Flight.OpenPauseMenuWindow?.RevertToLaunchButton), 4);
        WaitSeconds(4.0);
        Do(CheckRevertedRunway);

        // G. A save written before plan 324 (the record cut out) hides both reverts.
        Do(WriteOldSave);

        // I (plan 363). Recover vessel: the Aeris 4A sits at rest on the runway of the home body, so the pause menu offers it; the confirm is cancelled once, then answered; the crew
        // return to the roster, the game is autosaved and the space centre is shown with no vessel.
        DoThenWait(PressEscape, 3);
        Do(CheckRecoverOffered);
        Do(() => Shot("pause-recover.png"));
        DoThenWait(() => Press(Flight.OpenPauseMenuWindow?.RecoverButton), 3);
        Do(CheckRecoverConfirm);
        DoThenWait(() => Press(Flight.RecoverConfirm?.CancelButton), 3);
        Do(() => Check(Flight.RecoverConfirm is null && Flight.Session!.VesselCount == 1 && Flight.Paused, "cancelling the recover confirm must leave the vessel and the pause menu"));
        DoThenWait(() => Press(Flight.OpenPauseMenuWindow?.RecoverButton), 3);
        Do(StampPersistent);
        DoThenWait(() => Press(Flight.RecoverConfirm?.ConfirmButton), 4);
        WaitUntil(() => Flight is { HubActive: true }, 30, "the space centre after the recover");
        Do(CheckRecovered);
        Do(() => _oldFlight = Flight);
        Do(() => _flow.StartFlight(new BootRequest(_flow.InstallRoot, _flow.SavesRoot, _slug, "pre324", null)));
        WaitUntil(NewFlightReady, 120, "the pre-324 save");
        WaitSeconds(2.0);
        DoThenWait(PressEscape, 3);
        Do(CheckPre324);
        Do(() => Shot("pause-pre324.png"));

        // H. Main menu with "Save and go to the main menu".
        Do(() => Flight.QuitAction = () => _quits++);
        Do(() => _quitsBeforeMainMenu = _quits);
        DoThenWait(StampPersistent, 2);
        DoThenWait(() => Press(Flight.OpenPauseMenuWindow?.MainMenuButton), 3);
        Do(() => _report["mainMenuPrompt"] = Flight.OpenPauseMenuWindow?.PromptText);
        DoThenWait(() => Press(Flight.OpenPauseMenuWindow?.SaveButton), 3);
        WaitUntil(() => _flow.Flight is null && _flow.Screen is StartMenu, 30, "the start menu");
        WaitSeconds(1.0);
        Do(CheckMainMenu);
        Do(() => Shot("pause-main-menu.png"));
    }

    // ---- the steps' work ---------------------------------------------------------------------------------------------------------

    private void OpenEditorAndLoad(CraftFacility facility, string path)
    {
        var editor = Flight.OpenEditor(facility);
        Check(editor is not null, $"the {facility} editor must open");
        Check(editor?.LoadFile(path) == true, $"{Path.GetFileName(path)} must load into the {facility} editor");
    }

    private void CheckLaunchRecord()
    {
        var session = Flight.Session!;
        var record = session.Revert;
        _report["launchRecordPresent"] = record is not null;
        Check(record is not null, "a launch from the editor must leave a revert record");
        if (record is null)
            return;
        _launchUt = record.LaunchUt;
        _launchText = record.CraftText;
        _launchParts = session.World.Vessels[0].AssemblyParts?.Count ?? 0;
        _report["launchRecord"] = new Dictionary<string, object?>
        {
            ["craftName"] = record.CraftName, ["facility"] = record.Facility, ["site"] = record.Site, ["launchUt"] = record.LaunchUt,
            ["craftTextChars"] = record.CraftText.Length, ["crewManifest"] = record.CrewManifest?.Count, ["rosterBefore"] = record.RosterBefore?.Members.Count,
        };
        _report["launchParts"] = _launchParts;
        Check(record.Facility == "VAB" && record.Site == "Pad", $"the record must say VAB and Pad, got {record.Facility} and {record.Site}");
        Check(record.CraftText.Length > 100, "the record must hold the craft file");
        Check(session.IsLanded && session.PrimaryLaunchSite == "Pad", "the Kerbal X must stand on the pad");
    }

    /// <summary>The launch file and the building's autosave are overwritten: a revert that read either would not get the craft back.</summary>
    private void CorruptLaunchFiles()
    {
        File.WriteAllText(Path.Combine(EditorDirectory, "launch.craft"), "ship = Wrong\n");
        File.WriteAllText(Path.Combine(EditorDirectory, "autosave-VAB.craft"), "ship = Wrong\n");
        _report["launchFilesOverwritten"] = true;
    }

    private void CheckPauseWithReverts()
    {
        var menu = Flight.OpenPauseMenuWindow;
        Check(Flight.Paused && menu is not null, "Escape must open the pause menu");
        Check(menu?.RevertToLaunchButton is not null && menu.RevertToLaunchButton.Text == "Revert to launch", "the pause menu must have Revert to launch");
        Check(menu?.RevertToEditorButton is { Text: "Revert to VAB" }, $"the pause menu must have Revert to VAB, got '{menu?.RevertToEditorButton?.Text}'");
        Check(menu?.MainMenuButton is not null, "the pause menu must have Main menu in a boot flow run");
        _report["pauseButtons"] = new[] { menu?.RevertToLaunchButton?.Text, menu?.RevertToEditorButton?.Text, menu?.MainMenuButton?.Text, menu?.QuitButton.Text };
    }

    private void CheckRevertedLaunchEarly()
    {
        var session = Flight.Session!;
        var utBefore = (double)_report["utBeforeRevert"]!;
        _report["utAfterRevertFewFrames"] = session.UniversalTime;
        Check(utBefore > _launchUt + 1.0, $"the flight must have run before the revert (UT {utBefore:F1}, launch UT {_launchUt:F1})");
        Check(session.UniversalTime >= _launchUt - 1e-6 && session.UniversalTime < _launchUt + 1.5, $"the clock must be back at the launch UT {_launchUt:F2}, got {session.UniversalTime:F2}");
        Check(!Flight.Paused, "the revert must close the pause menu");
    }

    private void CheckRevertedLaunch()
    {
        var session = Flight.Session!;
        var parts = session.World.Vessels[0].AssemblyParts?.Count ?? 0;
        _report["revertedParts"] = parts;
        _report["revertedLanded"] = session.IsLanded;
        _report["revertedSite"] = session.PrimaryLaunchSite;
        _report["revertCount"] = Flight.RevertCount;
        Check(session.VesselCount == 1, $"the revert must leave one vessel, got {session.VesselCount}");
        Check(parts == _launchParts && parts > 0, $"the reverted craft must have the launched parts ({_launchParts}), got {parts}");
        Check(session.IsLanded && session.PrimaryLaunchSite == "Pad", "the reverted craft must stand on the pad");
        Check(Flight.RevertCount == 1, "the revert must be counted");
        Check(session.Revert is { } r && r.CraftText == _launchText && Math.Abs(r.LaunchUt - _launchUt) < 1e-6, "the record must be the same after a revert to launch");
        var file = Path.Combine(EditorDirectory, "revert.craft");
        Check(File.Exists(file) && File.ReadAllText(file) == _launchText, "revert.craft must hold the craft as launched");
        _report["utAfterRevertSettled"] = session.UniversalTime;
    }

    private void CheckQuicksave()
    {
        var text = _folder.ReadSavePointSfs(_slug, GameFolder.QuicksaveName) ?? "";
        _report["quicksaveHasRevertNode"] = text.Contains("PERIAPSIS_REVERT", StringComparison.Ordinal);
        Check(text.Contains("PERIAPSIS_REVERT", StringComparison.Ordinal), "the quicksave must hold the revert record");
    }

    private void CheckLoadedRecord()
    {
        var session = Flight.Session!;
        var record = session.Revert;
        _report["loadedRecordPresent"] = record is not null;
        Check(record is not null, "a flight loaded from a save with the record must be revertable");
        if (record is null)
            return;
        Check(record.CraftText == _launchText, "the loaded record must hold the craft as launched");
        Check(Math.Abs(record.LaunchUt - _launchUt) < 1e-6, $"the loaded record's launch UT must be {_launchUt:F2}, got {record.LaunchUt:F2}");
        Check(record.Facility == "VAB" && record.Site == "Pad", "the loaded record must say VAB and Pad");
    }

    private void CheckRevertedToVab()
    {
        var session = Flight.Session!;
        var editor = Flight.ActiveEditor;
        _report["editorOpen"] = editor is not null;
        _report["editorFacility"] = editor?.Facility.ToString();
        _report["editorParts"] = editor?.Draft.Entries.Count;
        _report["utAfterRevertToEditor"] = session.UniversalTime;
        _report["vesselsAfterRevertToEditor"] = session.VesselCount;
        Check(Flight.HubActive && editor is not null, "Revert to VAB must open the editor over the hub");
        Check(editor?.Facility == EditorFacility.VAB, "Revert to VAB must open the assembly building");
        Check(editor?.Draft.Entries.Count == _vabEntries && _vabEntries > 0, $"the editor must hold the launched craft ({_vabEntries} parts), got {editor?.Draft.Entries.Count}");
        Check(session.VesselCount == 0, "Revert to VAB must end the flight");
        Check(Math.Abs(session.UniversalTime - _launchUt) < 1e-6, $"Revert to VAB must put the clock at the launch UT {_launchUt:F2}, got {session.UniversalTime:F2}");
        Check(session.Revert is null, "after Revert to VAB there is no flight to revert");
    }

    private void CheckQuitPrompt()
    {
        var menu = Flight.OpenPauseMenuWindow;
        _report["quitPrompt"] = menu?.PromptText;
        _report["quitPromptButtons"] = new[] { menu?.SaveButton.Text, menu?.DiscardButton.Text, menu?.CancelButton.Text };
        Check(menu is { PromptShown: true }, "Quit must ask first");
        Check(menu?.SaveButton.Text == "Save and quit" && menu.DiscardButton.Text == "Quit without saving" && menu.CancelButton.Text == "Cancel", "the prompt must offer Save and quit, Quit without saving and Cancel");
        Check(_quits == 0, "asking must not quit");
    }

    private void CheckCancelled()
    {
        var menu = Flight.OpenPauseMenuWindow;
        _report["afterCancelQuits"] = _quits;
        Check(Flight.Paused && menu is { PromptShown: false }, "Cancel must go back to the pause menu");
        Check(_quits == 0, "Cancel must not quit");
        Check(Flight.Session!.VesselCount == 1, "Cancel must leave the flight alone");
    }

    private DateTime _stampTime = new(2001, 1, 1, 0, 0, 0, DateTimeKind.Utc);
    private string _stampText = "";

    /// <summary>The save file's time is set long ago and its bytes noted, so a write shows as both a newer time and other bytes.</summary>
    private void StampPersistent()
    {
        Check(File.Exists(PersistentPath), "the game must have a persistent save by now");
        _stampText = File.Exists(PersistentPath) ? File.ReadAllText(PersistentPath) : "";
        File.SetLastWriteTimeUtc(PersistentPath, _stampTime);
    }

    private void CheckQuitWithoutSaving()
    {
        var changed = File.GetLastWriteTimeUtc(PersistentPath) != _stampTime;
        _report["quitWithoutSavingFileTouched"] = changed;
        _report["quitWithoutSavingQuits"] = _quits;
        Check(!changed, "Quit without saving must not write the save");
        Check(File.ReadAllText(PersistentPath) == _stampText, "Quit without saving must leave the save's bytes as they were");
        Check(_quits == 1, $"Quit without saving must quit once, quit {_quits} times");
        // The stub left the game running; the menu is still open for the next answer.
        Check(Flight.Paused, "the pause menu is still open in the harness after the stubbed quit");
        StampPersistent();
    }

    private void CheckQuitWithSaving()
    {
        var written = File.GetLastWriteTimeUtc(PersistentPath);
        var text = File.ReadAllText(PersistentPath);
        _report["quitWithSavingFileTouched"] = written != _stampTime;
        _report["quitWithSavingHoldsRecord"] = text.Contains("PERIAPSIS_REVERT", StringComparison.Ordinal);
        _report["quitWithSavingQuits"] = _quits;
        Check(written != _stampTime && written > _stampTime.AddYears(1), "Save and quit must write the save");
        Check(text.Contains("PERIAPSIS_REVERT", StringComparison.Ordinal), "the save written on quit must hold the revert record");
        Check(_quits == 2, $"Save and quit must quit, quit {_quits} times in all");
    }

    private void CheckSphPause()
    {
        var menu = Flight.OpenPauseMenuWindow;
        var record = Flight.Session!.Revert;
        _report["sphRecord"] = record is null ? null : new Dictionary<string, object?> { ["facility"] = record.Facility, ["site"] = record.Site, ["launchUt"] = record.LaunchUt };
        _report["sphButtons"] = new[] { menu?.RevertToLaunchButton?.Text, menu?.RevertToEditorButton?.Text };
        Check(record is { Facility: "SPH", Site: "Runway" }, "the hangar launch must be recorded as SPH and Runway");
        Check(menu?.RevertToEditorButton is { Text: "Revert to SPH" }, $"the pause menu must offer Revert to SPH, got '{menu?.RevertToEditorButton?.Text}'");
        Flight.Session.World.SetUniversalTime(Flight.Session.UniversalTime + 500.0);
        _report["sphUtAdvancedBy"] = 500.0;
    }

    private void CheckRecoverOffered()
    {
        var menu = Flight.OpenPauseMenuWindow;
        var session = Flight.Session!;
        var refusal = session.ActiveRecoverRefusal();
        _report["recoverRefusalAtRest"] = refusal;
        _report["recoverCrew"] = session.TrackingInfoFor(0)?.Crew.Count;
        Check(menu?.RecoverButton is not null, "the flight's pause menu must have Recover vessel");
        Check(refusal is null, $"a vessel at rest on the runway must be recoverable, got '{refusal}'");
        Check(menu?.RecoverButton is { Disabled: false }, "Recover vessel must be enabled for a vessel at rest on the home body");
        Check(menu?.ResetWindowsButton is not null, "the pause menu must have Reset window positions");
    }

    private void CheckRecoverConfirm()
    {
        var confirm = Flight.RecoverConfirm;
        _report["recoverConfirmText"] = confirm?.Message;
        Check(confirm is not null, "Recover vessel must open a confirm");
        Check(Flight.Session!.VesselCount == 1, "nothing may be recovered before the confirm is answered");
    }

    private void CheckRecovered()
    {
        var session = Flight.Session!;
        var persistent = new FileInfo(PersistentPath);
        _report["recoveredVessels"] = session.VesselCount;
        _report["recoveredLast"] = session.LastRemoval?.Name;
        _report["recoveredCrew"] = session.LastRemoval?.Crew.Count;
        _report["persistentAfterRecover"] = persistent.Exists ? persistent.Length : -1;
        Check(session.VesselCount == 0, $"the recovered vessel must be gone, {session.VesselCount} left");
        Check(session.LastRemoval is { How: VesselRemoval.Recover }, "the removal must be a recover");
        foreach (var person in session.LastRemoval?.Crew ?? new List<string>())
            Check(session.World.Roster.Find(person)?.Status == CrewStatus.Available, $"{person} must be back in the roster after a recover");
        Check(!Flight.Paused, "the pause menu must be closed once the space centre shows");
        Check(File.Exists(PersistentPath) && File.ReadAllBytes(PersistentPath).Length > 0 && File.GetLastWriteTimeUtc(PersistentPath) != _stampTime, "recovering must autosave the game");
    }

    private void CheckRevertedRunway()
    {
        var session = Flight.Session!;
        var record = session.Revert;
        _report["runwayRevertSite"] = session.PrimaryLaunchSite;
        _report["runwayRevertUt"] = session.UniversalTime;
        _report["runwayRevertLanded"] = session.IsLanded;
        Check(session.PrimaryLaunchSite == "Runway" && session.IsLanded, "Revert to launch must put the Aeris 4A on the runway");
        Check(record is not null && session.UniversalTime >= record.LaunchUt - 1e-6 && session.UniversalTime < record.LaunchUt + 10.0, "the clock must be back near the launch UT after the runway revert");
    }

    /// <summary>A save as plan 324 found them: the flight state with no revert node.</summary>
    private void WriteOldSave()
    {
        var text = _folder.ReadSavePointSfs(_slug, GameFolder.PersistentName) ?? "";
        var at = text.IndexOf("PERIAPSIS_REVERT", StringComparison.Ordinal);
        Check(at >= 0, "the game's save must hold a revert record before it is cut out");
        if (at < 0)
            return;
        var open = text.IndexOf('{', at);
        var depth = 0;
        var end = open;
        for (; end < text.Length; end++)
        {
            if (text[end] == '{')
                depth++;
            else if (text[end] == '}' && --depth == 0)
                break;
        }
        var stripped = text.Remove(at, end + 1 - at);
        Check(!stripped.Contains("PERIAPSIS_REVERT", StringComparison.Ordinal), "the cut must remove the record");
        _folder.WriteSavePoint(_slug, "pre324", stripped, new GameSave(Flight.Session!.UniversalTime, 1, "Flight"));
        _report["pre324SaveChars"] = stripped.Length;
    }

    private void CheckPre324()
    {
        var menu = Flight.OpenPauseMenuWindow;
        _report["pre324Revert"] = Flight.Session!.Revert is not null;
        _report["pre324Buttons"] = new[] { menu?.ResumeButton.Text, menu?.SettingsButton.Text, menu?.SpaceCentreButton.Text, menu?.MainMenuButton?.Text, menu?.QuitButton.Text };
        Check(Flight.Session.Revert is null, "a save written before plan 324 must load with no revert record");
        Check(Flight.Paused && menu is not null, "Escape must open the pause menu in the old save's flight");
        Check(menu?.RevertToLaunchButton is null && menu.RevertToEditorButton is null, "the revert entries must be hidden for an old save");
        Check(menu?.QuitButton is not null && menu.MainMenuButton is not null, "the other entries stay for an old save");
    }

    private void CheckMainMenu()
    {
        var written = File.GetLastWriteTimeUtc(PersistentPath);
        _report["mainMenuSaveWritten"] = written != _stampTime;
        _report["mainMenuScreen"] = _flow.Screen?.GetType().Name;
        _report["mainMenuFlightGone"] = _flow.Flight is null;
        Check(_flow.Screen is StartMenu && _flow.Flight is null, "Main menu must land on the start menu with the flight gone");
        Check(written != _stampTime, "Save and go to the main menu must write the save");
        Check(_quits == _quitsBeforeMainMenu, "the main menu must not quit the game");
    }

    // ---- bookkeeping -------------------------------------------------------------------------------------------------------------

    private void Fail(string what)
    {
        _failures.Add(what);
        Finish();
    }

    private void Finish()
    {
        if (_done)
            return;
        _done = true;
        _report["totalSeconds"] = Math.Round(_seconds, 1);
        _report["quitsCounted"] = _quits;
        _report["failures"] = _failures.ToArray();
        _report["passed"] = _failures.Count == 0;
        File.WriteAllText(Path.Combine(_outDir, "harness-pause.json"), JsonSerializer.Serialize(_report, new JsonSerializerOptions { WriteIndented = true }));
        GD.Print($"[Periapsis.Godot] pause scenario {(_failures.Count == 0 ? "passed" : "FAILED: " + string.Join("; ", _failures))}: {_outDir}");
        _flow.GetTree().Quit(_failures.Count == 0 ? 0 : 1);
    }
}
