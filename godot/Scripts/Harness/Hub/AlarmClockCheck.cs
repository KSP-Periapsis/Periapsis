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
using Periapsis.GodotHead.Ui;
using Periapsis.Mod.AlarmClock;
using Periapsis.Mod.AlarmClock.Head;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Save;

namespace Periapsis.GodotHead;

/// <summary>
/// The <c>alarm-clock</c> scenario (plan 1391): the alarm clock played as a player's hand would, by numbers, in one <c>-saves</c> folder (arguments as <c>inbox</c>). A new game; in the tracking station
/// the top bar's Alarms button opens the window, a manual alarm 90 s ahead is made through the form, the warp bar is stepped up and the warp must fall as the alarm nears and the clock stop on the alarm
/// (the universal time at the alarm is within 3 s of it, the warp is 1x, the message is posted, the alarm sound started as often as the settings say). Then the flight from the assembly building: the rail's
/// Alarms button, the form's refusals (no sphere-of-influence change, no apsis on the pad, no manoeuvre node), a manual alarm for the controlled vessel with a title and a delay, the Edit and Delete buttons,
/// a rails warp that is cut as the alarm nears and ends at it, the window opening itself when it fires and Dismiss. Last, <c>alarms.cfg</c> holds the scenario's own keys and a new flight from the game
/// reads the same clock back. Writes <c>harness-alarm-clock.json</c> and <c>alarm-clock-*.png</c>.
/// </summary>
public sealed partial class AlarmClockCheck : Node, IBootFlowCheck
{
    public const string Scenario = "alarm-clock";

    private const string GameName = "Alarm clock harness game";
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
    private string _slug = "";
    private GameFolder _folder = null!;
    private Boot? _oldFlight;
    private long _alarmId;
    private double _alarmUt;
    private double _maxRate;
    private int _soundsBefore;
    private int _countBeforeReload;
    private int _firedBeforeStation;
    private int _firedBeforeHub;

    private Boot Flight => _flow.Flight!;
    private Hud FlightHud => Flight.FlightHud!;
    private DemoFreePlaySession Session => Flight.Session!;
    private Viewport View => Flight.GetViewport();
    private string AlarmsPath => Path.Combine(_folder.GameDirectoryPath(_slug), AlarmClockMod.FileName);

    public static AlarmClockCheck? Create(BootFlow flow, string[] args)
    {
        var install = FlowCheckInput.Arg(args, "-install");
        var settings = FlowCheckInput.Arg(args, "-content-settings");
        var saves = FlowCheckInput.Arg(args, "-saves");
        if (string.IsNullOrWhiteSpace(install) || string.IsNullOrWhiteSpace(settings) || string.IsNullOrWhiteSpace(saves))
        {
            GD.PushError("-harness alarm-clock needs -install <dir>, -saves <dir> and -content-settings <file>: it never runs against the player's own settings or games.");
            return null;
        }
        if (!InstallValidator.Validate(install).IsValid)
        {
            GD.PushError($"-install '{install}' is not a valid install folder.");
            return null;
        }
        var check = new AlarmClockCheck { _flow = flow, _outDir = FlowCheckInput.Arg(args, "-out") ?? OS.GetUserDataDir() };
        Directory.CreateDirectory(check._outDir);
        Directory.CreateDirectory(saves);
        ContentRootSettingsStore.Save(ContentRootSettings.WithInstall(install), settings);
        check._report["savesRoot"] = Path.GetFullPath(saves);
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
            GD.PushError($"[Periapsis.Godot] alarm-clock scenario step {_index} failed: {ex}");
            Fail($"step {_index} threw {ex.GetType().Name}: {ex.Message}");
        }
    }

    // ---- step helpers ------------------------------------------------------------------------------------------------------------

    private void Do(Action action) => _steps.Add(() =>
    {
        action();
        return true;
    });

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

    private string InstallCraft(string folder, string name) => Path.Combine(_flow.InstallRoot, "Ships", folder, name + ".craft");

    private bool NewFlightReady() =>
        _flow.Flight is { } f && !ReferenceEquals(f, _oldFlight) && f.Session is { VesselCount: > 0 } && !f.HubActive && f.Vessel is not null && f.FlightHud is not null && _stepSeconds > 2.0;

    private void ClickOn(Control? control, string what)
    {
        if (control is null || !control.IsVisibleInTree())
        {
            _failures.Add($"{what} must be visible to be clicked");
            return;
        }
        FlowCheckInput.Click(View, control.GetGlobalRect().GetCenter());
    }

    /// <summary>The tool panels of the flight are not clamped to the screen: a tall window opened low at the harness's 648 px view reaches below it, so a click on its form would miss. Slide it up (a drag).</summary>
    private void KeepOnScreen(Control window)
    {
        var rect = window.GetGlobalRect();
        var height = View.GetVisibleRect().Size.Y;
        if (rect.End.Y > height)
            window.Position = new Vector2(window.Position.X, Math.Max(0f, window.Position.Y - (rect.End.Y - height) - 4f));
    }

    /// <summary>Fills the form's title and time boxes and presses Add (the typing itself is not simulated: the text is set, the button is a real click).</summary>
    private void MakeManual(AlarmClockWindow window, string title, string time, int vesselItem = -1)
    {
        KeepOnScreen(window);
        window.SetType(AlarmType.Raw);
        window.TitleField.Text = title;
        window.TimeField.Text = time;
        if (vesselItem >= 0)
            window.VesselChoice.Select(vesselItem);
        ClickOn(window.AddButton, "the Add alarm button");
    }

    // ---- the script --------------------------------------------------------------------------------------------------------------

    private void BuildSteps()
    {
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
        WaitSeconds(1.0);

        Do(() =>
        {
            Check(Session.Alarms().Count == 0, "a new game has no alarms");
            Check(Flight.Sound is not null, "the head has a sound player");
        });

        // ---- the space centre (plan 1566): the rail's button, the list with time left, Warp to, Delete --------------------------------
        Do(() =>
        {
            var view = Flight.Hub!.View;
            Check(view.AlarmsButton is { } alarmsButton && alarmsButton.IsVisibleInTree(), "the space centre's right-hand rail must show the Alarms button");
            Check(view.AlarmClock is { Visible: false }, "the hub's alarm window starts closed");
            Session.AddManualAlarm("Hub alarm", 120.0);
            _alarmId = Session.Alarms().Alarms.First().Id;
            _alarmUt = Session.Alarms().Alarms.First().Ut;
            _soundsBefore = Flight.AlarmSoundsStarted;
            _firedBeforeHub = Flight.AlarmsFired;
        });
        DoThenWait(() => ClickOn(Flight.Hub!.View.AlarmsButton!, "the hub's Alarms button"), 4); // the check runs with the bundled clock on
        Do(() =>
        {
            var window = Flight.Hub!.View.AlarmClock!;
            Check(window.Visible && window.RowCount == 1, $"the hub's Alarms button must open the window with the alarm: rows {window.RowCount}");
            Check(window.GetGlobalRect().End.X <= View.GetVisibleRect().Size.X + 0.5f && window.GetGlobalRect().Position.X >= 0, "the hub's window must be wholly on screen");
            _report["hubCountdownText"] = window.CountdownOf(_alarmId);
            Check((window.CountdownOf(_alarmId) ?? "").StartsWith("in "), $"the row shows the time left: {window.CountdownOf(_alarmId)}");
            Check(window.WarpButtonFor(_alarmId) is { Disabled: false }, "a pending alarm has an enabled Warp to button in the hub");
            Check(window.DeleteButtonFor(_alarmId) is not null, "the hub's row has Delete");
        });
        DoThenWait(() => ClickOn(Flight.Hub!.View.AlarmClock!.WarpButtonFor(_alarmId), "the hub's Warp to button"), 2);
        WaitUntil(() => Flight.AlarmsFired > _firedBeforeHub, 60, "the hub's warp to reach the alarm");
        Do(() =>
        {
            var overshoot = Session.UniversalTime - _alarmUt;
            _report["hubOvershootSeconds"] = Math.Round(overshoot, 3);
            Check(overshoot >= -0.01 && overshoot < 3.0, $"the hub's warp must end on the alarm: {overshoot} s late");
            Check(Flight.HubWarp <= 1.0 + 1e-9 && Flight.HubSkipTargetUt is null, "the hub's warp has stopped");
            Check(Session.Alarms().Find(_alarmId) is { Triggered: true }, "the hub's alarm fired");
            var window = Flight.Hub!.View.AlarmClock!;
            Check(window.Visible && (window.CountdownOf(_alarmId) ?? "").StartsWith("fired"), $"the hub's window shows it fired: {window.CountdownOf(_alarmId)}");
            Check(window.WarpButtonFor(_alarmId) is null, "a fired alarm has no Warp to button");
        });
        WaitUntil(() => (Flight.AlarmSoundsStarted) - _soundsBefore >= Session.Alarms().Settings.SoundRepeats, 20, "the hub's alarm sound repeats");
        DoThenWait(() => ClickOn(Flight.Hub!.View.AlarmClock!.DeleteButtonFor(_alarmId), "the hub's Delete button"), 4);
        Do(() =>
        {
            Check(Session.Alarms().Count == 0 && Flight.Hub!.View.AlarmClock!.RowCount == 0, "Delete in the hub must remove the alarm and its row");
            // Plan 1566: a transfer-window alarm from the home body to another planet, set through the form.
            var window = Flight.Hub!.View.AlarmClock!;
            window.SetType(AlarmType.TransferWindow);
            Check(window.DestinationChoice.ItemCount >= 1, $"the hub's form must list destination planets: {window.DestinationChoice.ItemCount}");
            _report["hubDestinations"] = Enumerable.Range(0, window.DestinationChoice.ItemCount).Select(i => window.DestinationChoice.GetItemText(i)).ToArray();
            ClickOn(window.AddButton, "Add (transfer window)");
        });
        DoThenWait(() => { }, 3);
        Do(() =>
        {
            var window = Flight.Hub!.View.AlarmClock!;
            var made = Session.Alarms().Alarms.FirstOrDefault(a => a.Type == AlarmType.TransferWindow);
            Check(made is not null, $"the form must make a transfer-window alarm: {window.StatusText}");
            if (made is not null)
            {
                _report["hubTransferAlarmTitle"] = made.Title;
                _report["hubTransferAlarmSecondsAhead"] = Math.Round(made.Ut - Session.UniversalTime, 1);
                _report["hubTransferAlarmDescription"] = made.Description;
                Check(made.Ut > Session.UniversalTime && made.VesselId is null, "the transfer window lies ahead and needs no vessel");
                Check(made.Title.Contains("transfer window"), $"title: {made.Title}");
                Check(window.WarpButtonFor(made.Id) is { Disabled: false }, "the transfer-window alarm has Warp to");
                Session.Alarms().Remove(made.Id);
            }
            window.SetType(AlarmType.Raw);
            Flight.Hub!.View.ToggleAlarms(false);
            _firedBeforeStation = Flight.AlarmsFired;
        });

        // ---- the tracking station: the button, the form, the warp that stops at the alarm -------------------------------------------
        DoThenWait(() => Flight.EnterTrackingStation(), 8);
        Do(() =>
        {
            var view = Flight.Tracking!.View;
            Check(view.AlarmsButton is { } b && b.IsVisibleInTree(), "the station's top bar must show the Alarms button");
            Check(view.AlarmClock is { Visible: false }, "the alarm window starts closed");
        });
        DoThenWait(() => ClickOn(Flight.Tracking!.View.AlarmsButton, "the station's Alarms button"), 4);
        Do(() =>
        {
            var window = Flight.Tracking!.View.AlarmClock!;
            Check(window.Visible, "the Alarms button must open the window");
            Check(window.HeaderText == "Nothing set", $"empty header: {window.HeaderText}");
            Check(window.GetGlobalRect().End.X <= View.GetVisibleRect().Size.X + 0.5f && window.GetGlobalRect().Position.X >= 0, "the window must be wholly on screen");
            MakeManual(window, "Station check", "90s");
        });
        DoThenWait(() => { }, 4);
        Do(() =>
        {
            var window = Flight.Tracking!.View.AlarmClock!;
            var alarm = Session.Alarms().Alarms.FirstOrDefault();
            Check(Session.Alarms().Count == 1 && alarm is not null, "Add must make one alarm");
            if (alarm is null)
                return;
            _alarmId = alarm.Id;
            _alarmUt = alarm.Ut;
            Check(Math.Abs(alarm.Ut - (Session.UniversalTime + 90.0)) < 2.0, $"the alarm must be 90 s ahead: {alarm.Ut - Session.UniversalTime}");
            Check(alarm.Title == "Station check" && alarm.Type == AlarmType.Raw && alarm.VesselId is null, "title, type and no vessel");
            Check(window.RowCount == 1 && (window.CountdownOf(alarm.Id) ?? "").StartsWith("in "), $"the row must count down: {window.CountdownOf(alarm.Id)}");
            Check(window.HeaderText == "1 alarm, 0 fired", $"header: {window.HeaderText}");
            _maxRate = 1.0;
            _soundsBefore = Flight.AlarmSoundsStarted;
        });
        // Step the warp bar up; the session cuts it as the alarm nears and the clock stops on the alarm.
        _steps.Add(() =>
        {
            _maxRate = Math.Max(_maxRate, Flight.HubWarp);
            if (Flight.AlarmsFired > _firedBeforeStation)
                return true;
            if (_frames % 15 == 0 && Flight.HubWarp < 50.0)
                ClickOn(Flight.Tracking!.View.WarpBar.Step(+1), "the station's warp step up");
            if (_stepSeconds > 150.0)
            {
                Fail("the station's alarm never fired");
                return true;
            }
            return false;
        });
        Do(() =>
        {
            var overshoot = Session.UniversalTime - _alarmUt;
            _report["stationMaxWarp"] = _maxRate;
            _report["stationOvershootSeconds"] = Math.Round(overshoot, 3);
            Check(_maxRate >= 10.0, $"the warp must have climbed with the bar: {_maxRate}");
            Check(overshoot >= -0.01 && overshoot < 3.0, $"the clock must stop on the alarm, not past it: {overshoot} s late");
            Check(Flight.HubWarp <= 1.0 + 1e-9, $"the warp must be 1x after the alarm: {Flight.HubWarp}");
            Check(Session.Alarms().Find(_alarmId) is { Triggered: true }, "the alarm must be marked fired");
            Check(Session.Messages.NewestFirst().Any(m => m.Title == AlarmClockSession.AlarmMessageTitlePrefix + "Station check"), "a message must be posted for it");
            Check(Flight.LastAlarmTitle == "Station check", $"the head took it: {Flight.LastAlarmTitle}");
            var window = Flight.Tracking!.View.AlarmClock!;
            Check(window.Visible && (window.CountdownOf(_alarmId) ?? "").StartsWith("fired"), $"the window shows it fired: {window.CountdownOf(_alarmId)}");
            Check(window.DismissButtonFor(_alarmId) is not null, "a fired alarm has a Dismiss button");
            _report["stationCountdownText"] = window.CountdownOf(_alarmId);
        });
        // The sound plays as often as the settings say: Classic from Squad/Alarms/Sounds, 3 times.
        WaitUntil(() => (Flight.AlarmSoundsStarted) - _soundsBefore >= Session.Alarms().Settings.SoundRepeats, 20, "the alarm sound repeats");
        Do(() =>
        {
            var started = (Flight.AlarmSoundsStarted) - _soundsBefore;
            _report["alarmSoundsStarted"] = started;
            _report["alarmSoundName"] = Session.Alarms().Settings.SoundName;
            Check(started == Session.Alarms().Settings.SoundRepeats, $"the sound must start {Session.Alarms().Settings.SoundRepeats} times, started {started}");
            Check(Flight.Sound?.ShotsWithClip("Squad/Alarms/Sounds/" + Session.Alarms().Settings.SoundName) > 0, "the alarm clip must have decoded and played");
        });
        DoThenWait(() => ClickOn(Flight.Tracking!.View.AlarmClock!.DismissButtonFor(_alarmId), "Dismiss"), 4);
        Do(() => Check(Session.Alarms().Find(_alarmId) is { Actioned: true } && Flight.Tracking!.View.AlarmClock!.DismissButtonFor(_alarmId) is null, "Dismiss must acknowledge the alarm"));
        Do(() =>
        {
            Check(File.Exists(AlarmsPath), "the game's folder must hold alarms.cfg");
            var text = File.Exists(AlarmsPath) ? File.ReadAllText(AlarmsPath) : "";
            _report["alarmsCfgAfterStation"] = text;
            Check(text.Contains("name = AlarmClockScenario") && text.Contains("type = AlarmTypeRaw") && text.Contains("triggered = True") && text.Contains("actioned = True"), "alarms.cfg must hold the scenario's keys and the fired state");
        });
        DoThenWait(() => Flight.LeaveTrackingStation(), 3);

        // ---- the flight: the rail ------------------------------------------------------------------------------------------------
        Do(() => _oldFlight = Flight);
        DoThenWait(() =>
        {
            var editor = Flight.OpenEditor(CraftFacility.Vab);
            Check(editor is not null, "the VAB editor must open");
            Check(editor?.LoadFile(InstallCraft("VAB", "Kerbal X")) == true, "Kerbal X must load into the editor");
        }, 2);
        WaitUntil(() => Flight.ActiveEditor?.InteriorReady == true, 120, "the assembly building interior");
        DoThenWait(() => Flight.ActiveEditor!.Launch(), 2);
        WaitUntil(() => Flight is { HubActive: false, Session.VesselCount: 1 } && Flight.FlightHud is not null, 60, "the launch");
        WaitSeconds(4.0);
        Do(() =>
        {
            Check(FlightHud.Rail is not null && FlightHud.Rail.ButtonFor(AlarmClockHead.Key) is not null, "the flight's tool rail must have the Alarms button");
            Check(FlightHud.AlarmClock is { Visible: false }, "the flight's alarm window starts closed");
            Check(Session.Alarms().Count == 1, $"the clock carries over from the station into the flight: {Session.Alarms().Count} alarm(s)");
        });
        DoThenWait(() => ClickOn(FlightHud.Rail!.ButtonFor(AlarmClockHead.Key), "the rail's Alarms button"), 4);
        Do(() =>
        {
            var window = FlightHud.AlarmClock!;
            Check(window.Visible && window.RowCount == 1, $"the rail button must open the window with the one alarm, rows {window.RowCount}");
            Check(window.GetGlobalRect().End.X <= View.GetVisibleRect().Size.X + 0.5f, "on screen");
            // The refusals of a craft on the pad.
            window.SetType(AlarmType.Soi);
            ClickOn(window.AddButton, "Add (SOI)");
        });
        DoThenWait(() => { }, 2);
        Do(() =>
        {
            var window = FlightHud.AlarmClock!;
            Check(window.StatusText.Contains("sphere of influence"), $"a craft on the pad has no SOI change: {window.StatusText}");
            _report["soiRefusal"] = window.StatusText;
            window.SetType(AlarmType.Maneuver);
            Check(window.NodeChoice.ItemCount == 0 && window.NodeChoice.GetParent<Control>().Visible, "no manoeuvre node: the node list is empty");
            ClickOn(window.AddButton, "Add (manoeuvre)");
        });
        DoThenWait(() => { }, 2);
        Do(() =>
        {
            var window = FlightHud.AlarmClock!;
            Check(window.StatusText.Contains("manoeuvre node"), $"no node, no manoeuvre alarm: {window.StatusText}");
            Check(Session.Alarms().Count == 1, "none of the refused alarms was made");
            // Plan 1566: the transfer-window alarm is in the flight's form too.
            window.SetType(AlarmType.TransferWindow);
            Check(window.DestinationChoice.ItemCount >= 1, "the flight's form lists destination planets");
        });
        DoThenWait(() => { }, 3);
        Do(() => KeepOnScreen(FlightHud.AlarmClock!));
        DoThenWait(() => { }, 3);
        Do(() => ClickOn(FlightHud.AlarmClock!.AddButton, "Add (transfer window, flight)"));
        DoThenWait(() => { }, 3);
        Do(() =>
        {
            var window = FlightHud.AlarmClock!;
            var made = Session.Alarms().Alarms.FirstOrDefault(a => a.Type == AlarmType.TransferWindow);
            Check(made is not null && made.Ut > Session.UniversalTime, $"the flight's form must make a transfer-window alarm: {window.StatusText}");
            if (made is not null)
                Session.Alarms().Remove(made.Id);
            window.SetType(AlarmType.Raw);
            Check(Session.Alarms().Count == 1, "back to the one carried-over alarm");
        });
        // A manual alarm for the controlled vessel, with a title and a delay.
        DoThenWait(() => MakeManual(FlightHud.AlarmClock!, "Flight check", "25s", vesselItem: 1), 4);
        Do(() =>
        {
            var window = FlightHud.AlarmClock!;
            var made = Session.Alarms().Alarms.FirstOrDefault(a => a.Title == "Flight check");
            Check(made is not null, "the form must make the flight alarm");
            if (made is null)
                return;
            _alarmId = made.Id;
            _alarmUt = made.Ut;
            Check(Math.Abs(made.Ut - (Session.UniversalTime + 25.0)) < 2.0, $"25 s ahead: {made.Ut - Session.UniversalTime}");
            Check(made.VesselId == Session.AlarmVesselId(DemoFreePlaySession.PrimaryVesselIndex), $"the alarm is about the controlled vessel: {made.VesselId}");
            var sw = window.SwitchButtonFor(made.Id);
            Check(sw is { Disabled: true }, "the controlled vessel cannot be switched to: the Switch button is disabled");
            Check(window.RowCount == Session.Alarms().Count, "one row per alarm");
        });
        // Edit: the form takes the alarm, Save moves it.
        DoThenWait(() => ClickOn(FlightHud.AlarmClock!.EditButtonFor(_alarmId), "the Edit button"), 3);
        Do(() =>
        {
            var window = FlightHud.AlarmClock!;
            Check(window.EditingId == _alarmId && window.TitleField.Text == "Flight check", "Edit must load the alarm into the form");
            window.TitleField.Text = "Flight check (edited)";
            window.TimeField.Text = "30s";
            ClickOn(window.AddButton, "Save");
        });
        DoThenWait(() => { }, 3);
        Do(() =>
        {
            var edited = Session.Alarms().Find(_alarmId)!;
            Check(edited.Title == "Flight check (edited)", $"the title must change: {edited.Title}");
            Check(Math.Abs(edited.Ut - (Session.UniversalTime + 30.0)) < 2.0, $"the time must move to 30 s ahead: {edited.Ut - Session.UniversalTime}");
            Check(FlightHud.AlarmClock!.EditingId == 0, "Save ends the editing");
            _alarmUt = edited.Ut;
        });
        // Delete: one more alarm, deleted.
        DoThenWait(() =>
        {
            var w = FlightHud.AlarmClock!;
            _report["flightWindowRect"] = w.GetGlobalRect().ToString();
            _report["flightAddButtonRect"] = w.AddButton.GetGlobalRect().ToString();
            _report["flightViewSize"] = View.GetVisibleRect().Size.ToString();
            MakeManual(w, "Delete me", "10m");
        }, 12);
        Do(() => Check(Session.Alarms().Alarms.Any(a => a.Title == "Delete me"), $"the third alarm must be made: {FlightHud.AlarmClock!.StatusText}"));
        DoThenWait(() => ClickOn(FlightHud.AlarmClock!.DeleteButtonFor(Session.Alarms().Alarms.First(a => a.Title == "Delete me").Id), "the Delete button"), 4);
        Do(() => Check(!Session.Alarms().Alarms.Any(a => a.Title == "Delete me") && FlightHud.AlarmClock!.RowCount == Session.Alarms().Count, "Delete must remove the alarm and its row"));
        DoThenWait(() => MakeManual(FlightHud.AlarmClock!, "Later", "2h"), 4);
        Do(() => Shot("alarm-clock-flight.png"));
        // A rails warp from the rail's bar: the rate is cut as the alarm nears and the warp ends at the alarm.
        DoThenWait(() =>
        {
            FlightHud.AlarmClock!.Visible = true;
            Flight.FlightKeys!.RequestWarp(100000.0);
            _maxRate = Flight.FlightKeys.Warp;
            _report["flightWarpGrantedAt30s"] = _maxRate;
            var remaining = _alarmUt - Session.UniversalTime;
            Check(_maxRate <= remaining / 1.2 + 0.5 && _maxRate > 5.0, $"the granted rate must be cut to about the time left over 1.2 ({remaining / 1.2}): {_maxRate}");
        }, 2);
        _steps.Add(() =>
        {
            var rate = Flight.FlightKeys!.Warp;
            var remaining = _alarmUt - Session.UniversalTime;
            if (remaining > 0.5 && rate > Math.Max(1.0, remaining / 1.2) + 0.5 + rate * 0.05)
                _failures.Add($"the warp must not stay above the cut: rate {rate}, {remaining} s left");
            if (Flight.AlarmsFired > _firedBeforeStation + 1)
                return true;
            if (_stepSeconds > 90.0)
            {
                Fail("the flight's alarm never fired");
                return true;
            }
            return false;
        });
        Do(() =>
        {
            var overshoot = Session.UniversalTime - _alarmUt;
            _report["flightOvershootSeconds"] = Math.Round(overshoot, 3);
            Check(overshoot >= -0.01 && overshoot < 3.0, $"the warp must end on the alarm: {overshoot} s late");
            Check(Flight.FlightKeys!.Warp <= 1.0 + 1e-9, $"the flight's warp is 1x after the alarm: {Flight.FlightKeys.Warp}");
            Check(FlightHud.AlarmClock!.Visible, "the window must open itself when an alarm fires");
            Check(FlightHud.AlarmClock.DismissButtonFor(_alarmId) is not null, "the fired alarm offers Dismiss");
            Check(Session.Messages.NewestFirst().Any(m => m.Title == AlarmClockSession.AlarmMessageTitlePrefix + "Flight check (edited)"), "the message");
        });
        DoThenWait(() => { }, 20);
        Do(() => Shot("alarm-clock-fired.png"));
        DoThenWait(() => ClickOn(FlightHud.AlarmClock!.DismissButtonFor(_alarmId), "Dismiss in flight"), 4);
        Do(() => Check(Session.Alarms().Find(_alarmId) is { Actioned: true }, "Dismiss in flight"));

        // ---- plan 1654: an alarm on the flown craft, warped to at the space centre, then Switch: the flight of that craft --------------
        Do(() =>
        {
            var made = Session.AddManualAlarm("Hub switch", 40.0, DemoFreePlaySession.PrimaryVesselIndex);
            _alarmId = made.Id;
            _alarmUt = made.Ut;
            _report["hubSwitchVesselId"] = made.VesselId;
            _firedBeforeHub = Flight.AlarmsFired;
        });
        DoThenWait(() => Flight.RequestSpaceCentre(), 4);
        WaitUntil(() => Flight.HubActive, 60, "the space centre");
        DoThenWait(() => Flight.Hub!.View.ToggleAlarms(true), 4);
        DoThenWait(() => ClickOn(Flight.Hub!.View.AlarmClock!.WarpButtonFor(_alarmId), "the hub's Warp to (the craft's alarm)"), 2);
        WaitUntil(() => Flight.AlarmsFired > _firedBeforeHub, 60, "the craft's alarm to fire at the space centre");
        DoThenWait(() => { }, 4);
        Do(() =>
        {
            var sw = Flight.Hub!.View.AlarmClock!.SwitchButtonFor(_alarmId);
            _report["hubSwitchButtonDisabled"] = sw?.Disabled;
            _report["hubSwitchButtonTip"] = sw?.TooltipText;
            Check(sw is { Disabled: false }, $"at the space centre the last flown craft's alarm must offer Switch: {sw?.TooltipText}");
            Shot("alarm-clock-hub-switch.png");
        });
        DoThenWait(() => ClickOn(Flight.Hub!.View.AlarmClock!.SwitchButtonFor(_alarmId), "the hub's Switch button"), 4);
        WaitUntil(() => !Flight.HubActive && Flight.FlightHud is not null, 60, "the flight of the alarm's craft");
        Do(() =>
        {
            var flown = Session.AlarmVesselId(DemoFreePlaySession.PrimaryVesselIndex);
            _report["hubSwitchFlownVesselId"] = flown;
            Check(!Flight.HubActive && !Session.Frozen, "Switch at the space centre must leave it for the flight");
            Check(flown == (string?)_report["hubSwitchVesselId"], $"the flight is the alarm's craft: {flown}");
        });

        // ---- the file and the reload -------------------------------------------------------------------------------------------------
        Do(() =>
        {
            Check(File.Exists(AlarmsPath), "alarms.cfg");
            var text = File.ReadAllText(AlarmsPath);
            _report["alarmsCfg"] = text;
            var onDisk = AlarmClock.Parse(text);
            Check(onDisk.Count == Session.Alarms().Count, "the file must hold what the clock holds");
            Check(text.Contains("warpChangeTimeSafteyMultiplier") && text.Contains("soundName = Classic") && text.Contains("vesselId = "), "the scenario's keys: warp multiplier, sound, vesselId");
            _countBeforeReload = Session.Alarms().Count;
        });
        Do(() => _oldFlight = Flight);
        Do(() => _flow.StartFlight(new BootRequest(_flow.InstallRoot, _flow.SavesRoot, _slug, GameFolder.PersistentName, null)));
        // The game's saved flight has no vessel (nothing was saved since the new game), so it opens at the space centre: the clock is per game, not per flight.
        WaitUntil(() => _flow.Flight is { } f && !ReferenceEquals(f, _oldFlight) && f.Session is not null && _stepSeconds > 6.0, 240, "the game loaded again");
        Do(() =>
        {
            Check(Session.Alarms().Count == _countBeforeReload, $"the alarms must come back: {Session.Alarms().Count} against {_countBeforeReload}");
            Check(Session.Alarms().Alarms.Any(a => a.Title == "Station check" && a.Triggered && a.Actioned), "the fired, acknowledged station alarm comes back as such");
            Check(Session.Alarms().Alarms.Any(a => a.Title == "Later" && !a.Triggered), "the pending alarm comes back pending");
            _report["reloadedAlarms"] = Session.Alarms().Alarms.Select(a => $"{a.Type}: {a.Title} ut {a.Ut:F1} triggered {a.Triggered}").ToArray();
        });
    }

    private void Fail(string reason)
    {
        _failures.Add(reason);
        Finish();
    }

    private void Finish()
    {
        if (_done)
            return;
        _done = true;
        _report["totalSeconds"] = Math.Round(_seconds, 1);
        _report["failures"] = _failures.ToArray();
        _report["passed"] = _failures.Count == 0;
        File.WriteAllText(Path.Combine(_outDir, "harness-alarm-clock.json"), HarnessJson.Serialize(_report, new JsonSerializerOptions { WriteIndented = true }));
        GD.Print($"[Periapsis.Godot] alarm-clock scenario {(_failures.Count == 0 ? "passed" : "FAILED: " + string.Join("; ", _failures))}: {_outDir}");
        _flow.GetTree().Quit(_failures.Count == 0 ? 0 : 1);
    }
}
