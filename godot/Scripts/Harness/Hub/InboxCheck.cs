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
using Periapsis.Sim.Frames;
using Periapsis.Sim.Math;
using Periapsis.Sim.Messages;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Save;

namespace Periapsis.GodotHead;

/// <summary>
/// The <c>inbox</c> scenario (plan 364): the message system played with synthetic mouse events as a player's hand, in one <c>-saves</c> folder (arguments as <c>windows</c>). A new game; in the space centre
/// the message icon has no badge, three posted messages (the session's API) give it "3", a real click opens the window (three rows newest first, the date text, the header); a click on a Read button,
/// on a Delete button, on Read all and on Clear all each change the rows and the badge as the log does. Two more messages, then Kerbal X from the assembly building: the flight's rail button carries the
/// same count and opens the same window. The bail-out: the craft is put at 800 m over the ground at 60 m/s, the first crew member goes outside and opens the chute, the player returns to the space centre
/// (the tracking station still lists the craft: the hub freezes the world), resumes, and waits for the craft to be removed by the ground; the log then holds "Lost: Kerbal X" and the crew lost with it,
/// the rail's and the hub's badges count them, the hub window lists them, and the station no longer lists the craft. Then F5, a new flight from that save: the same messages and read flags come back
/// from the game's <c>messages.cfg</c>. A recovered vessel posts its message through the pause menu's Recover (the vessel at rest on the runway of a second launch). Writes <c>harness-inbox.json</c>
/// and <c>inbox-*.png</c>.
/// </summary>
public sealed partial class InboxCheck : Node, IBootFlowCheck
{
    public const string Scenario = "inbox";

    private const string GameName = "Inbox harness game";
    private const double Timeout = 1200.0;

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
    private string _crewName = "";
    private string _craftName = "";
    private string _titlesBefore = "";
    private int _unreadBeforeSave;

    private Boot Flight => _flow.Flight!;
    private Hud FlightHud => Flight.FlightHud!;
    private HubView HubUi => Flight.Hub!.View;
    private DemoFreePlaySession Session => Flight.Session!;
    private Viewport View => Flight.GetViewport();
    private string MessagesPath => Path.Combine(_folder.GameDirectoryPath(_slug), GameFolder.MessagesFileName);

    public static InboxCheck? Create(BootFlow flow, string[] args)
    {
        var install = FlowCheckInput.Arg(args, "-install");
        var settings = FlowCheckInput.Arg(args, "-content-settings");
        var saves = FlowCheckInput.Arg(args, "-saves");
        if (string.IsNullOrWhiteSpace(install) || string.IsNullOrWhiteSpace(settings) || string.IsNullOrWhiteSpace(saves))
        {
            GD.PushError("-harness inbox needs -install <dir>, -saves <dir> and -content-settings <file>: it never runs against the player's own settings or games.");
            return null;
        }
        if (!InstallValidator.Validate(install).IsValid)
        {
            GD.PushError($"-install '{install}' is not a valid install folder.");
            return null;
        }
        var check = new InboxCheck { _flow = flow, _outDir = FlowCheckInput.Arg(args, "-out") ?? OS.GetUserDataDir() };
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
            GD.PushError($"[Periapsis.Godot] inbox scenario step {_index} failed: {ex}");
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

    /// <summary>A real click: the cursor moves to the centre of the control and presses and releases through the viewport.</summary>
    private void ClickOn(Control? control, string what)
    {
        if (control is null || !control.IsVisibleInTree())
        {
            _failures.Add($"{what} must be visible to be clicked");
            return;
        }
        FlowCheckInput.Click(View, control.GetGlobalRect().GetCenter());
    }

    private static string Titles(IEnumerable<GameMessage> messages) => string.Join(" / ", messages.Select(m => m.Title));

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

        // ---- the space centre: the icon, the window, read, delete, clear --------------------------------------------------------
        Do(() =>
        {
            Check(HubUi.MessageButton.IsVisibleInTree(), "the space centre must show the message icon");
            Check(HubUi.MessageBadgeText is null, "a new game has no unread messages: the badge must be hidden");
            Check(HubUi.Inbox is { Visible: false }, "the message window starts closed");
            Check(Session.Messages.Count == 0, "a new game has no messages");
            Session.PostMessage(MessageCategory.Vessel, MessageSeverity.Good, "Recovered: Test craft", "Test craft was recovered at the space centre. Nobody was aboard.");
            Session.PostMessage(MessageCategory.Crew, MessageSeverity.Critical, "Crew lost: A and B (Test craft)", "A and B were lost with Test craft. Back in the roster at once.");
            Session.PostMessage(MessageCategory.Contract, MessageSeverity.Info, "Contract offered", "Reach 70 km.\nSecond line.");
        });
        DoThenWait(() => { }, 2);
        Do(() =>
        {
            Check(HubUi.MessageBadgeText == "3", $"three unread messages must show 3 on the hub icon, saw {HubUi.MessageBadgeText}");
            _report["hubBadgeAfterPosts"] = HubUi.MessageBadgeText;
        });
        DoThenWait(() => ClickOn(HubUi.MessageButton, "the hub's message icon"), 4);
        Do(() =>
        {
            var inbox = HubUi.Inbox!;
            Check(inbox.Visible, "a click on the icon must open the window");
            var rows = inbox.RowIds;
            Check(rows.Count == 3, $"the window must list three messages, listed {rows.Count}");
            var titles = rows.Select(id => inbox.TitleOf(id) ?? "").ToArray();
            _report["hubRowTitles"] = titles;
            Check(titles.Length == 3 && titles[0].EndsWith("Contract offered") && titles[1].EndsWith("Crew lost: A and B (Test craft)") && titles[2].EndsWith("Recovered: Test craft"), "the rows must be newest first");
            Check(inbox.HeaderText == "3 messages, 3 unread", $"header: {inbox.HeaderText}");
            var firstRow = inbox.FindChild("Row_" + rows[0], true, false);
            var date = firstRow?.FindChild("Date", true, false) as Label;
            Check(date?.Text == TrackingStationModel.FormatUniversalTime(Session.UniversalTime), $"the date must be the game date, saw {date?.Text}");
            var body = firstRow?.FindChild("Body", true, false) as Label;
            Check(body?.Text == "Reach 70 km.\nSecond line.", "the body must be shown");
            Check(inbox.GetGlobalRect().Position.X >= 0 && inbox.GetGlobalRect().End.X <= View.GetVisibleRect().Size.X + 0.5f, "the window must be wholly on screen");
        });
        Do(() => Shot("inbox-hub.png"));
        // Read one: the middle message.
        DoThenWait(() => ClickOn(HubUi.Inbox!.ReadButtonFor(HubUi.Inbox.RowIds[1]), "the Read button of the second row"), 4);
        Do(() =>
        {
            var inbox = HubUi.Inbox!;
            Check(Session.Messages.UnreadCount == 2 && HubUi.MessageBadgeText == "2", $"reading one must leave 2 unread, badge {HubUi.MessageBadgeText}");
            Check(inbox.ReadButtonFor(inbox.RowIds[1]) is null, "a read message has no Read button");
            Check(inbox.HeaderText == "3 messages, 2 unread", $"header: {inbox.HeaderText}");
        });
        // Delete one: the newest.
        DoThenWait(() => ClickOn(HubUi.Inbox!.DeleteButtonFor(HubUi.Inbox.RowIds[0]), "the Delete button of the first row"), 4);
        Do(() =>
        {
            var inbox = HubUi.Inbox!;
            Check(inbox.RowCount == 2 && Session.Messages.Count == 2, $"deleting one must leave two rows, left {inbox.RowCount}");
            Check(HubUi.MessageBadgeText == "1", $"the badge must follow: {HubUi.MessageBadgeText}");
            Check(!Session.Messages.NewestFirst().Any(m => m.Title == "Contract offered"), "the deleted message must be gone from the log");
        });
        DoThenWait(() => ClickOn(HubUi.Inbox!.ReadAllButton, "Read all"), 4);
        Do(() => Check(Session.Messages.UnreadCount == 0 && HubUi.MessageBadgeText is null, $"Read all must clear the badge: {HubUi.MessageBadgeText}"));
        DoThenWait(() => ClickOn(HubUi.Inbox!.ClearAllButton, "Clear all"), 4);
        Do(() =>
        {
            Check(Session.Messages.Count == 0 && HubUi.Inbox!.RowCount == 0, "Clear all must empty the log and the list");
            Check(HubUi.Inbox!.HeaderText == "Nothing to report", $"empty header: {HubUi.Inbox.HeaderText}");
            Check(File.Exists(MessagesPath) && MessageLog.Parse(File.ReadAllText(MessagesPath)).Count == 0, "the game's messages.cfg must follow every change");
            Session.PostMessage(MessageCategory.Science, MessageSeverity.Info, "Result: surface sample", "Kept for the science hook.");
            Session.PostMessage(MessageCategory.General, MessageSeverity.Warning, "A warning", "");
        });
        DoThenWait(() => ClickOn(HubUi.MessageButton, "the hub's message icon (toggles it shut)"), 3);
        Do(() => Check(HubUi.Inbox is { Visible: false }, "the message icon must close the window"));

        // ---- the flight: the rail's button -------------------------------------------------------------------------------------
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
            Check(FlightHud.Rail!.MessageBadgeText == "2", $"the rail's Messages button must carry the 2 unread messages, saw {FlightHud.Rail.MessageBadgeText}");
            _report["railBadge"] = FlightHud.Rail.MessageBadgeText;
        });
        DoThenWait(() => ClickOn(FlightHud.Rail!.ButtonFor(ToolRail.MessagesId), "the rail's Messages button"), 4);
        Do(() =>
        {
            var inbox = FlightHud.Inbox!;
            Check(inbox.Visible && inbox.RowCount == 2, $"the rail button must open the window with the two messages, rows {inbox.RowCount}");
            Check(inbox.TitleOf(inbox.RowIds[0])?.EndsWith("A warning") == true, "the newest first");
            Check(inbox.GetGlobalRect().End.X <= View.GetVisibleRect().Size.X + 0.5f, "on screen");
        });
        Do(() => Shot("inbox-flight.png"));
        DoThenWait(() => ClickOn(FlightHud.Inbox!.ReadAllButton, "Read all in flight"), 4);
        Do(() => Check(FlightHud.Rail!.MessageBadgeText is null, "Read all must clear the rail's badge"));
        DoThenWait(() => ClickOn(FlightHud.Rail!.ButtonFor(ToolRail.MessagesId), "the rail's Messages button (close)"), 3);
        Do(() => Check(!FlightHud.Inbox!.Visible, "the rail button closes the window again"));

        // ---- the bail-out ------------------------------------------------------------------------------------------------------
        Do(PutCraftInTheAir);
        DoThenWait(() =>
        {
            Check(Session.GoEva(_crewName) is null, "the first crew member must go outside");
            Session.ExecuteAction(DemoFreePlaySession.PrimaryVesselIndex, "", DemoFreePlaySession.ActionEvaChute);
            Session.Messages.Clear();
            Check(Session.Messages.Count == 0, "the log is cleared before the bail-out");
        }, 3);
        // Back to the space centre at once: the world is frozen there, the craft is still in the air and still listed.
        DoThenWait(() => FlightHud.RequestSpaceCentre(), 4);
        WaitUntil(() => Flight.HubActive, 30, "the space centre");
        DoThenWait(() => Flight.EnterTrackingStation(), 8);
        Do(() =>
        {
            var names = Flight.Tracking!.Rows.Select(r => r.Name).ToArray();
            _report["stationAfterBailOut"] = names;
            Check(names.Contains(_craftName), $"the station must still list the craft left in the air while the space centre holds the world still: {string.Join(", ", names)}");
        });
        DoThenWait(() => Flight.LeaveTrackingStation(), 3);
        DoThenWait(() => ClickOn(HubUi.ResumeButton, "Resume flight"), 4);
        WaitUntil(() => !Flight.HubActive, 20, "the flight to resume");
        WaitUntil(() => Session.VesselCount == 1 || Session.IsCrashed, 150, "the craft to be removed by the ground");
        Do(() =>
        {
            var messages = Session.Messages.NewestFirst();
            _report["afterBailOut"] = messages.Select(m => $"{m.Category}/{m.Severity}: {m.Title} | {m.Body}").ToArray();
            Check(!Session.IsCrashed, "the person under the canopy must live");
            var lost = messages.FirstOrDefault(m => m.Title == "Lost: " + _craftName);
            Check(lost is not null && lost.Body.Contains("unattended"), "the log must say the craft was lost while unattended: " + Titles(messages));
            Check(messages.Any(m => m.Category == MessageCategory.Crew && m.Title.StartsWith("Crew lost: ") && m.Title.EndsWith("(" + _craftName + ")")), "the crew left aboard must be reported lost: " + Titles(messages));
            Check(Session.PrimaryKind == Periapsis.Sim.World.VesselKind.Eva, "the person outside is the controlled vessel");
        });
        WaitSeconds(0.5);
        Do(() =>
        {
            Check(FlightHud.Rail!.MessageBadgeText == Session.Messages.UnreadCount.ToString(), $"the rail's badge must count the new messages: {FlightHud.Rail.MessageBadgeText}");
            _report["railBadgeAfterBailOut"] = FlightHud.Rail.MessageBadgeText;
        });
        DoThenWait(() => FlightHud.RequestSpaceCentre(), 4);
        WaitUntil(() => Flight.HubActive, 30, "the space centre");
        DoThenWait(() => { }, 2);
        Do(() =>
        {
            Check(HubUi.MessageBadgeText == Session.Messages.UnreadCount.ToString(), $"the hub icon must count them too: {HubUi.MessageBadgeText}");
        });
        DoThenWait(() => ClickOn(HubUi.MessageButton, "the hub's message icon"), 4);
        Do(() =>
        {
            var inbox = HubUi.Inbox!;
            var titles = inbox.RowIds.Select(id => inbox.TitleOf(id) ?? "").ToArray();
            Check(titles.Any(t => t.EndsWith("Lost: " + _craftName)), "the hub's window must list the loss: " + string.Join(" / ", titles));
            _titlesBefore = string.Join(" / ", titles);
            _unreadBeforeSave = Session.Messages.UnreadCount;
        });
        Do(() => Shot("inbox-lost.png"));
        DoThenWait(() => Flight.EnterTrackingStation(), 8);
        Do(() =>
        {
            var names = Flight.Tracking!.Rows.Select(r => r.Name).ToArray();
            _report["stationAfterLoss"] = names;
            Check(!names.Contains(_craftName), "the station no longer lists the removed craft: " + string.Join(", ", names));
        });
        DoThenWait(() => Flight.LeaveTrackingStation(), 3);

        // ---- persistence: F5 is not needed (the file follows every change); a new flight from the game reads it back ------------
        Do(() =>
        {
            Check(File.Exists(MessagesPath), "the game's folder must hold messages.cfg");
            var onDisk = MessageLog.Parse(File.ReadAllText(MessagesPath));
            _report["messagesCfg"] = File.ReadAllText(MessagesPath);
            Check(onDisk.Count == Session.Messages.Count && onDisk.UnreadCount == Session.Messages.UnreadCount, "the file must hold what the log holds");
        });
        DoThenWait(() => Session.Messages.SetRead(Session.Messages.NewestFirst()[0].Id), 2);
        Do(() => { _unreadBeforeSave = Session.Messages.UnreadCount; _titlesBefore = Titles(Session.Messages.NewestFirst()); });
        Do(() => _oldFlight = Flight);
        Do(() => _flow.StartFlight(new BootRequest(_flow.InstallRoot, _flow.SavesRoot, _slug, GameFolder.PersistentName, null)));
        // Plan 1511: loading the running game enters the space centre; the flight comes back with Resume.
        WaitUntil(() => _flow.Flight is { HubActive: true } f && !ReferenceEquals(f, _oldFlight) && f.Hub is not null && _stepSeconds > 2.0, 240, "the game loaded into the space centre");
        DoThenWait(() => (Flight.Hub!.View.FindChild("ResumeFlight", true, false) as Button)?.EmitSignal(BaseButton.SignalName.Pressed), 4);
        WaitUntil(NewFlightReady, 240, "the game loaded again");
        Do(() =>
        {
            Check(Titles(Session.Messages.NewestFirst()) == _titlesBefore, $"the messages must come back in the same order: {Titles(Session.Messages.NewestFirst())} against {_titlesBefore}");
            Check(Session.Messages.UnreadCount == _unreadBeforeSave, $"the read flags must come back: {Session.Messages.UnreadCount} against {_unreadBeforeSave}");
            Check(FlightHud.Rail!.MessageBadgeText == (_unreadBeforeSave == 0 ? null : _unreadBeforeSave.ToString()), $"the rail's badge must count them after the load: {FlightHud.Rail.MessageBadgeText}");
            _report["reloadedUnread"] = Session.Messages.UnreadCount;
        });
        DoThenWait(() => FlightHud.RequestSpaceCentre(), 4);
        WaitUntil(() => Flight.HubActive, 30, "the space centre");
        DoThenWait(() => { }, 2);
        Do(() => Check(HubUi.MessageBadgeText == (_unreadBeforeSave == 0 ? null : _unreadBeforeSave.ToString()), $"the hub icon must count them after the load: {HubUi.MessageBadgeText}"));
        DoThenWait(() => ClickOn(HubUi.MessageButton, "the hub's message icon after the load"), 4);
        Do(() =>
        {
            var inbox = HubUi.Inbox!;
            Check(inbox.RowCount == Session.Messages.Count && inbox.RowCount >= 2, $"the window must list the loaded messages: {inbox.RowCount}");
        });
        Do(() => Shot("inbox-reloaded.png"));
        // ---- a recovered vessel: Kerbal X launched again, at rest on the pad, recovered from the pause menu ---------------------------
        DoThenWait(() => ClickOn(HubUi.Inbox!.ClearAllButton, "Clear all before the recovery"), 4);
        Do(() => _oldFlight = Flight);
        DoThenWait(() =>
        {
            var editor = Flight.OpenEditor(CraftFacility.Vab);
            Check(editor is not null, "the VAB editor must open again");
            Check(editor?.LoadFile(InstallCraft("VAB", "Kerbal X")) == true, "Kerbal X must load into the editor again");
        }, 2);
        WaitUntil(() => Flight.ActiveEditor?.InteriorReady == true, 120, "the assembly building interior again");
        DoThenWait(() => Flight.ActiveEditor!.Launch(), 2);
        WaitUntil(() => Flight is { HubActive: false, Session.VesselCount: 1 } && Flight.FlightHud is not null, 60, "the second launch");
        WaitSeconds(5.0);
        Do(() =>
        {
            _craftName = Session.World.Vessels[DemoFreePlaySession.PrimaryVesselIndex].Vessel.Name ?? "";
            _crewName = string.Join(", ", Session.PrimaryCrew.Values.SelectMany(x => x));
            Check(Session.Messages.Count == 0, "the log was cleared before the recovery");
        });
        DoThenWait(() => FlowCheckInput.Key(Key.Escape, true), 2);
        DoThenWait(() => FlowCheckInput.Key(Key.Escape, false), 3);
        DoThenWait(() => ClickOn(Flight.OpenPauseMenuWindow?.RecoverButton, "Recover vessel"), 3);
        DoThenWait(() => ClickOn(Flight.RecoverConfirm?.ConfirmButton, "the recover confirm"), 5);
        WaitUntil(() => Flight.HubActive, 30, "the space centre after the recovery");
        DoThenWait(() => { }, 2);
        Do(() =>
        {
            var recovered = Session.Messages.NewestFirst().FirstOrDefault(m => m.Title == "Recovered: " + _craftName);
            Check(recovered is { Category: MessageCategory.Vessel, Severity: MessageSeverity.Good }, "the recovery must post a good vessel message: " + Titles(Session.Messages.NewestFirst()));
            Check(recovered is not null && recovered.Body.StartsWith(_craftName + " was recovered at the space centre. ") && recovered.Body.Contains("back in the roster"), "the message must say the crew are back: " + recovered?.Body);
            Check(HubUi.MessageBadgeText == "1", $"the hub icon must count the recovery: {HubUi.MessageBadgeText}");
            _report["recoveredMessage"] = recovered?.Body;
            _report["recoveredCrew"] = _crewName;
        });
        DoThenWait(() => { if (!HubUi.Inbox!.Visible) ClickOn(HubUi.MessageButton, "the hub's message icon (recovery)"); }, 4);
        Do(() => Check(HubUi.Inbox is { Visible: true, RowCount: 1 }, "the window must list the recovery"));
        Do(() => Shot("inbox-recovered.png"));
    }

    private void PutCraftInTheAir()
    {
        var session = Session;
        _crewName = session.PrimaryCrew.Values.SelectMany(x => x).First();
        _craftName = session.World.Vessels[DemoFreePlaySession.PrimaryVesselIndex].Vessel.Name ?? "";
        session.TryPrimaryPhys(out var phys, out var body);
        var theta = body.RotationAngleAt(session.UniversalTime);
        var up = BodyFixedFrame.FromInertial(phys.Position, theta).Normalized;
        var north = (Vec3.UnitZ - up * Vec3.Dot(Vec3.UnitZ, up)).Normalized;
        var east = Vec3.Cross(north, up).Normalized;
        var position = BodyFixedFrame.ToInertial(up * (body.EquatorialRadius!.Value + 800.0), theta);
        var velocity = BodyFixedFrame.ToInertial(east * 60.0, theta) + BodyFixedFrame.SurfaceVelocity(position, body.RotationPeriod);
        session.SetPrimaryPhysics(new PhysicsState(phys.DominantBodyId, position, velocity, session.UniversalTime, phys.Mass));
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
        File.WriteAllText(Path.Combine(_outDir, "harness-inbox.json"), HarnessJson.Serialize(_report, new JsonSerializerOptions { WriteIndented = true }));
        GD.Print($"[Periapsis.Godot] inbox scenario {(_failures.Count == 0 ? "passed" : "FAILED: " + string.Join("; ", _failures))}: {_outDir}");
        _flow.GetTree().Quit(_failures.Count == 0 ? 0 : 1);
    }
}
