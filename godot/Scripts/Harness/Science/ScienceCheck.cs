// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Periapsis.GodotHead.Ui;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Presentation.Mods;
using Periapsis.Sim.Science;
using Periapsis.Sim.World;

namespace Periapsis.GodotHead;

/// <summary>
/// The <c>science</c> scenario (plan 405): experiments, data, transmitting and recovering through the part windows and the science dialog, as the player meets them. Two scripts
/// (<c>-science-script pad|eva|archive|kits</c>, default pad; <c>kits</c> is in <c>ScienceCheck.Kits.cs</c>, plan 452):
/// <list type="bullet">
/// <item><c>pad</c> (Science Jr. on the pad): open the pod's window and run the crew report (the dialog opens with the result text, the data amount and its buttons; Keep closes it and
/// the data stays in the pod), run the goo and press Transmit (the packets go out, the data leaves the canister, the ledger records a transmission worth the goo's scalar), then recover
/// the vessel (the ledger records the crew report as recovered once).</item>
/// <item><c>eva</c> (the Aeris 4A, a plane whose cockpit is a short step above the ground): the person goes outside, runs the EVA report from their own window, takes it into their container, stores it in the cabin's container from the
/// cabin's window, takes it again, boards (the report is in the cabin), and the vessel is recovered (the ledger records it as recovered).</item>
/// </list>
/// Buttons are pressed by emitting their <c>pressed</c> signal, so the handlers a click runs are the ones exercised.
/// </summary>
public sealed partial class ScienceCheck
{
    public const string Scenario = "science";
    public const double ScenarioSeconds = 80.0;

    public static bool IsScenario(string? scenario) => string.Equals(scenario, Scenario, StringComparison.OrdinalIgnoreCase);

    private readonly DemoFreePlaySession _session;
    private readonly Hud _hud;
    private readonly FlightInput _input;
    private readonly Action _finish;
    private readonly Action<string> _saveShot;
    private readonly string _outDir;
    private readonly Action<string> _log;
    private readonly string _scriptName;
    private readonly List<Dictionary<string, object?>> _steps = new();
    private readonly List<(string Name, Func<int> Run)> _script = new();
    private int _next;
    private int _wait;
    private bool _done;
    private double _t;
    private double _stepStart;
    private string _pod = "", _goo = "", _person = "";

    /// <summary>True when a check failed (the exit code is then 1).</summary>
    public bool Failed { get; private set; }

    public ScienceCheck(DemoFreePlaySession session, Hud hud, FlightInput input, Action finish, Action<string> saveShot, string outDir, Action<string> log, string script)
    {
        _session = session;
        _hud = hud;
        _input = input;
        _finish = finish;
        _saveShot = saveShot;
        _outDir = outDir;
        _log = log;
        _scriptName = string.Equals(script, "eva", StringComparison.OrdinalIgnoreCase) ? "eva" : string.Equals(script, "kits", StringComparison.OrdinalIgnoreCase) ? "kits"
            : string.Equals(script, "archive", StringComparison.OrdinalIgnoreCase) ? "archive" : string.Equals(script, "transmit", StringComparison.OrdinalIgnoreCase) ? "transmit"
            : string.Equals(script, "transmitall", StringComparison.OrdinalIgnoreCase) ? "transmitall" : string.Equals(script, "lab", StringComparison.OrdinalIgnoreCase) ? "lab"
            : string.Equals(script, "construction", StringComparison.OrdinalIgnoreCase) ? "construction"
            : string.Equals(script, "modroundtrip", StringComparison.OrdinalIgnoreCase) ? "modroundtrip"
            : string.Equals(script, "evamenu", StringComparison.OrdinalIgnoreCase) ? "evamenu" : "pad";
        // Plan 1532: a script a mod head adds (mods/<ModName>/Head) takes its name; the built-in names above win.
        var modScript = _scriptName == "pad" && !string.Equals(script, "pad", StringComparison.OrdinalIgnoreCase) ? ModHeads.FindScienceScript(script) : null;
        if (modScript is not null)
        {
            _scriptName = modScript.Name;
            foreach (var step in modScript.Build(new ModScienceHost(this)))
                _script.Add((step.Name, step.Run));
        }
        else if (_scriptName == "construction")
            BuildConstructionScript();
        else if (_scriptName == "evamenu")
            BuildEvaMenuScript(); // plan 2167 (ScienceCheck.EvaMenu.cs)
        else if (_scriptName == "modroundtrip")
            BuildModRoundTripScript(); // plan 1647 (ScienceCheck.ModRoundTrip.cs)
        else if (_scriptName == "eva")
            BuildEvaScript();
        else if (_scriptName == "kits")
            BuildKitsScript();
        else if (_scriptName == "archive")
            BuildArchiveScript();
        else if (_scriptName == "transmit")
            BuildTransmitScript();
        else if (_scriptName == "transmitall")
            BuildTransmitAllScript();
        else if (_scriptName == "lab")
            BuildLabScript();
        else
            BuildPadScript();
    }

    /// <summary>The keys of this frame: none are pressed, but the input is applied every frame as the eva scenario does (the person's controls come through it).</summary>
    public void DriveBeforeStep(double t)
    {
        var keys = new FlightKeyState();
        if (_goOutsideKey)
        {
            keys.GoOutside = true;
            _goOutsideKey = false;
        }
        _input.Apply(keys, Harness.FixedStepSeconds);
    }

    private bool _goOutsideKey;

    /// <summary>Runs the next step of the script when its wait is over. Called once per frame after the HUD was refreshed.</summary>
    public void Sample(double t)
    {
        _t = t;
        if (_done || t < 1.0)
            return;
        if (_wait > 0)
        {
            _wait--;
            return;
        }
        if (_next >= _script.Count)
        {
            _done = true;
            _finish();
            return;
        }
        var (name, run) = _script[_next++];
        try
        {
            _wait = run();
        }
        catch (Exception ex)
        {
            Check(name, false, ex.GetType().Name + ": " + ex.Message);
        }
    }

    private void Check(string name, bool ok, string detail)
    {
        _steps.Add(new Dictionary<string, object?> { ["step"] = name, ["ok"] = ok, ["detail"] = detail, ["t"] = Math.Round(_t, 2) });
        if (!ok)
        {
            Failed = true;
            _log($"[Periapsis.Godot] science: {name} FAILED: {detail}");
        }
    }

    // ---- helpers -------------------------------------------------------------------------------------------------------------------------

    private string FirstPart(int vessel, string startsWith) =>
        _session.World.Vessels[vessel].AssemblyParts!.FirstOrDefault(p => p.PartName.StartsWith(startsWith, StringComparison.Ordinal)).PartInstanceId ?? "";

    /// <summary>The part's window, opened when it is not, and drawn over the other windows (plan 1617: a shot of a part's window showed an older window on top).</summary>
    private PartWindow? OpenWindow(int vessel, string part)
    {
        var window = _hud.Windows!.Find(vessel, part) ?? (_hud.Windows.Open(vessel, part, new Vector2(320, 180)) == "opened" ? _hud.Windows.Find(vessel, part) : null);
        window?.MoveToFront();
        return window;
    }

    private static void Press(Button? button) => button?.EmitSignal(BaseButton.SignalName.Pressed);

    private ScienceDialog Dialog => _hud.Science!;

    private void Shot(string name) => _saveShot(System.IO.Path.Combine(_outDir, "science-" + name + ".png"));

    private string StepName(string module) => DemoFreePlaySession.ActionScienceRunPrefix + module;

    private int PollUntil(string name, Func<bool> done, double timeoutSeconds, Func<string> detail)
    {
        if (_stepStart <= 0)
            _stepStart = _t;
        if (!done() && _t - _stepStart < timeoutSeconds)
        {
            _next--; // run this step again
            return 10;
        }
        Check(name, done(), detail() + $" after {_t - _stepStart:F1} s");
        _stepStart = 0;
        return 0;
    }

    // ---- the pad script ------------------------------------------------------------------------------------------------------------------

    private void BuildPadScript()
    {
        _script.Add(("find parts", () =>
        {
            _pod = FirstPart(0, "mk1pod_v2");
            _goo = FirstPart(0, "GooExperiment");
            Check("find parts", _pod.Length > 0 && _goo.Length > 0, $"pod {_pod}, goo {_goo}");
            return 0;
        }));
        _script.Add(("crew report: open", () =>
        {
            OpenWindow(0, _pod);
            return 3;
        }));
        _script.Add(("crew report: window", () =>
        {
            var window = OpenWindow(0, _pod);
            var run = window?.ButtonFor(StepName("0"));
            // Plan 494: in a science game the run button carries the science still to gain after its label (a middle dot and a plus, no bracket); a sandbox game shows none.
            var badge = run?.Text.Contains('·') == true;
            Check("the run button shows the science still to gain in a science game and none in sandbox", badge == _session.ScienceEnabled, $"'{run?.Text}', science game {_session.ScienceEnabled}");
            Shot("crew-report-window");
            Check("the pod's window offers the crew report", run is { Disabled: false } && window!.InfoLines.Any(l => l.Value.Contains(Periapsis.Data.Localization.OwnText.Get("#PERI_sd_st_ready"))),
                $"buttons [{string.Join(",", window?.ButtonIds ?? Array.Empty<string>())}]");
            Press(run);
            return 4;
        }));
        _script.Add(("crew report: toast", () =>
        {
            // Plan 648: running an experiment opens no dialog; a toast says what was recorded and the data stays in the part.
            Check("no dialog opened by the run", !Dialog.IsOpen, $"open {Dialog.IsOpen}");
            Check("a message recorded the result", _session.Messages.NewestFirst().Any(m => m.Title.EndsWith(Periapsis.Data.Localization.OwnText.Get("#PERI_sci_recorded", "").Trim(), StringComparison.Ordinal) || m.Title.StartsWith(Periapsis.Data.Localization.OwnText.Get("#PERI_sci_recorded", "").Trim(), StringComparison.Ordinal)), string.Join(" / ", _session.Messages.NewestFirst().Select(m => m.Title)));
            Check("the data stays in the pod", _session.ScienceStateOf(0, _pod).Module(0).Data is not null, "no data held");
            Shot("toast");
            return 2;
        }));
        _script.Add(("crew report: same situation refused", () =>
        {
            // Plan 760: one report per situation, so the run button is disabled while this situation's report is held.
            var window = OpenWindow(0, _pod);
            var run = window?.ButtonFor(StepName("0"));
            Check("the crew report button is disabled while this situation's report is held", run is { Disabled: true },
                $"'{run?.Text}' disabled {run?.Disabled}, tooltip '{run?.TooltipText}'");
            return 2;
        }));
        _script.Add(("crew report: review", () =>
        {
            var window = OpenWindow(0, _pod);
            var review = window?.ButtonFor(DemoFreePlaySession.ActionScienceReviewPrefix + "0");
            Check("the pod's window offers Review data", review is { Disabled: false }, $"buttons [{string.Join(",", window?.ButtonIds ?? Array.Empty<string>())}]");
            Press(review);
            return 4;
        }));
        _script.Add(("crew report: dialog", () =>
        {
            var d = Dialog;
            Check("the dialog opened for the result", d.IsOpen && d.TitleText == Periapsis.Data.Localization.OwnText.Get("#PERI_sd_title"), $"open {d.IsOpen}, title '{d.TitleText}'");
            Check("the result text is the install's, resolved", d.ResultTexts.Count == 1 && d.ResultTexts[0].Length > 5 && !d.ResultTexts[0].StartsWith("#autoLOC", StringComparison.Ordinal),
                string.Join(" | ", d.ResultTexts));
            Check("the dialog has Keep, Transmit and Reset", d.ButtonFor("keep") is not null && d.ButtonFor("transmit") is not null && d.ButtonFor("reset") is not null,
                string.Join(",", d.Buttons.Select(b => b.Id)));
            return 2;
        }));
        _script.Add(("crew report: shot", () =>
        {
            Shot("crew-report");
            return 1;
        }));
        _script.Add(("crew report: keep", () =>
        {
            Press(Dialog.ButtonFor("keep"));
            return 3;
        }));
        _script.Add(("crew report: kept", () =>
        {
            // Plan 418: Keep on a result run from inside a crewed part moves it into that part's own container, which frees the experiment for the next run.
            var state = _session.ScienceStateOf(0, _pod);
            var held = state.Stored.Count > 0 ? state.Stored[0] : null;
            Check("Keep closes the dialog and the pod's container keeps the data", !Dialog.IsOpen && held is { Amount: > 4.9 and < 5.1 } && state.Module(0).Data is null,
                $"open {Dialog.IsOpen}, stored {state.Stored.Count} ({held?.SubjectId}), experiment holds {state.Module(0).Data?.SubjectId}");
            return 2;
        }));
        _script.Add(("goo: run", () =>
        {
            var window = OpenWindow(0, _goo);
            var run = window?.ButtonFor(StepName("0"));
            Check("the goo's window offers the run", run is { Disabled: false }, $"buttons [{string.Join(",", window?.ButtonIds ?? Array.Empty<string>())}]");
            Press(run);
            return 4;
        }));
        _script.Add(("goo: review", () =>
        {
            Press(OpenWindow(0, _goo)?.ButtonFor(DemoFreePlaySession.ActionScienceReviewPrefix + "0"));
            return 4;
        }));
        _script.Add(("goo: dialog", () =>
        {
            var d = Dialog;
            Check("the dialog opened for the goo", d.IsOpen && d.ButtonFor("transmit") is { Disabled: false } && d.ButtonFor("reset") is { Disabled: true },
                $"open {d.IsOpen}; reset disabled (the goo needs a person outside) {d.ButtonFor("reset")?.Disabled}");
            Shot("goo");
            Press(d.ButtonFor("transmit"));
            return 3;
        }));
        _script.Add(("goo: transmitting", () =>
        {
            Check("Transmit starts a transmission", _session.ScienceTransmissionsInProgress == 1, $"{_session.ScienceTransmissionsInProgress} under way");
            return 0;
        }));
        _script.Add(("goo: sent", () => PollUntil("the packets went out and the goo is empty",
            () => _session.ScienceTransmissionsInProgress == 0 && _session.ScienceStateOf(0, _goo).Module(0).Data is null, 40.0,
            () => $"{_session.ScienceTransmissionsInProgress} under way")));
        _script.Add(("goo: dialog closes", () => PollUntil("the dialog closed itself when its data was gone", () => !Dialog.IsOpen, 5.0, () => $"open {Dialog.IsOpen}")));
        _script.Add(("goo: ledger", () =>
        {
            var sent = _session.StubLedger!.Events.Where(e => e.Kind == ScienceEventKind.Transmitted).ToList();
            Check("the ledger got one transmission of the goo's amount", sent.Count == 1 && Math.Abs(sent[0].DataMits - 10.0) < 1e-6 && sent[0].ValueEstimate > 0,
                string.Join("; ", sent.Select(e => e.SubjectId + " " + e.DataMits + " Mits, value " + e.ValueEstimate)));
            return 1;
        }));
        _script.Add(("recover", () =>
        {
            var refusal = _session.ActiveRecoverRefusal();
            Check("the vessel can be recovered", refusal is null, refusal ?? "ok");
            Check("recover", _session.RemoveVessel(0, VesselRemoval.Recover) is null, "removed");
            return 2;
        }));
        _script.Add(("recovered", () =>
        {
            var got = _session.StubLedger!.Events.Where(e => e.Kind == ScienceEventKind.Recovered).ToList();
            Check("recovery handed the crew report to the ledger once", got.Count == 1 && got[0].ExperimentId == "crewReport" && _session.LastRecoveredScience.Count == 1,
                string.Join("; ", got.Select(e => e.SubjectId + " " + e.DataMits + " Mits, value " + e.ValueEstimate)));
            return 1;
        }));
    }

    // ---- the archive script (plan 406) ---------------------------------------------------------------------------------------------------

    private ScienceArchiveWindow? _archive;

    private void BuildArchiveScript()
    {
        // The pad script in a science game: the points are banked by the transmission and the recovery, the HUD shows the balance, and the archive window lists the two subjects.
        BuildPadScript();
        _script.Insert(0, ("mode", () =>
        {
            _session.GameMode = "Science";
            Check("the game is a science game and earns points", _session.ScienceEnabled && _session.ScienceBalance == 0.0, $"enabled {_session.ScienceEnabled}, balance {_session.ScienceBalance}");
            return 2;
        }));
        var at = _script.FindIndex(x => x.Name == "recover");
        _script.Insert(at, ("hud science", () =>
        {
            var balance = _session.ScienceBalance;
            var shown = _hud.Career?.ScienceText;
            Check("the transmission banked science and the flight HUD shows no career bar (plan 485)", balance > 0.0 && shown is null, $"balance {balance}, HUD '{shown}'");
            Check("a message announced the gain", _session.Messages.NewestFirst().Any(m => m.Title.StartsWith(Periapsis.Data.Localization.OwnText.Get("#PERI_sci_gained", "").Trim(), StringComparison.Ordinal)), string.Join(" / ", _session.Messages.NewestFirst().Select(m => m.Title)));
            Shot("hud");
            _transmitted = balance;
            return 1;
        }));
        _script.Add(("recovered: balance", () =>
        {
            Check("recovery banked more science", _session.ScienceBalance > _transmitted + 1e-9, $"{_transmitted} then {_session.ScienceBalance}");
            return 1;
        }));
        _script.Add(("archive: open", () =>
        {
            var host = new Control { Theme = UiKit.BuildTheme(), MouseFilter = Control.MouseFilterEnum.Ignore };
            host.SetAnchorsPreset(Control.LayoutPreset.FullRect);
            _hud.AddChild(host);
            _archive = new ScienceArchiveWindow(_session);
            host.AddChild(_archive);
            _archive.Position = new Vector2(40, 90);
            _archive.Toggle(true);
            return 4;
        }));
        _script.Add(("archive: rows", () =>
        {
            var a = _archive!;
            Check("the archive lists the crew report and the goo", a.RowCount == 2 && a.RowTexts.Any(t => t.Contains("Crew Report")) && a.RowTexts.Any(t => t.Contains("Mystery Goo")), string.Join(" || ", a.RowTexts));
            Check("the header carries the balance and the totals", a.HeaderText.StartsWith("Science ", StringComparison.Ordinal) && a.HeaderText.Contains("remaining"), a.HeaderText);
            var model = _session.BuildScienceArchive();
            Check("every row shows earned of cap and what remains", model.Rows.All(r => r.Cap > 0) && model.Rows.Sum(r => r.Earned) > 0.0, string.Join("; ", model.Rows.Select(r => ScienceArchiveModel.RowText(r))));
            var size = a.Size;
            var view = a.GetViewportRect().Size;
            Check("the window is on screen", a.GlobalPosition.X >= 0 && a.GlobalPosition.Y >= 0 && a.GlobalPosition.X + size.X <= view.X + 1 && a.GlobalPosition.Y + size.Y <= view.Y + 1, $"{a.GlobalPosition} {size} in {view}");
            Shot("archive");
            // Filter by experiment through the control as a click would.
            var choice = a.ExperimentChoice;
            var goo = Enumerable.Range(0, choice.ItemCount).First(i => choice.GetItemText(i).Contains("Mystery Goo"));
            choice.Select(goo);
            choice.EmitSignal(OptionButton.SignalName.ItemSelected, goo);
            return 3;
        }));
        _script.Add(("archive: filter", () =>
        {
            var a = _archive!;
            Check("the experiment filter leaves the goo only", a.RowCount == 1 && a.RowTexts[0].Contains("Mystery Goo") && a.Filter.ExperimentId == "mysteryGoo", string.Join(" || ", a.RowTexts));
            Shot("archive-filtered");
            return 1;
        }));
    }

    private double _transmitted;

    // ---- the person script ---------------------------------------------------------------------------------------------------------------

    private void BuildEvaScript()
    {
        _script.Add(("go outside", () =>
        {
            // Settle first (the eva scenario's 1.5 s) and wait for the airlock table, which is read from the install's models.
            if (_t < 1.5 || (_session.AirlocksByPartName is null && _t < 20.0))
            {
                _next--;
                return 10;
            }
            _pod = _session.PrimaryCrew.FirstOrDefault(kv => kv.Value.Count > 0).Key ?? "";
            var crew = _session.PrimaryCrew.Values.SelectMany(n => n).FirstOrDefault();
            Check("a cockpit with a person aboard", _pod.Length > 0 && crew is not null, $"part {_pod}, crew {crew}");
            if (crew is null)
                return 0;
            _goOutsideKey = true; // the go-outside key, through FlightInput as a player's press is
            return 10;
        }));
        _script.Add(("outside", () =>
        {
            Check("go outside", _session.PrimaryKind == VesselKind.Eva, $"primary is {_session.PrimaryKind}");
            // Plan 420: a person who leaves a cockpit with a ladder at its hatch comes out holding it; this script works on the ground, so it lets go first.
            if (_session.EvaHeld)
                _session.ReleaseLadder();
            return 0;
        }));
        _script.Add(("standing", () => PollUntil("the person stands on the ground", () => _session.EvaOnGround, 15.0, () => $"on ground {_session.EvaOnGround}, situation {_session.CurrentScienceSituation()}")));
        _script.Add(("eva report: run", () =>
        {
            _person = _session.World.Vessels[0].AssemblyParts![0].PartInstanceId;
            var window = OpenWindow(0, _person);
            var report = window?.ButtonIds.FirstOrDefault(id => id.StartsWith(DemoFreePlaySession.ActionScienceRunPrefix, StringComparison.Ordinal) && (window.ButtonFor(id)?.Text ?? "").Contains("EVA Report"));
            Check("the person's window offers the EVA report", report is not null, $"buttons [{string.Join(",", window?.ButtonIds ?? Array.Empty<string>())}]");
            Press(report is null ? null : window!.ButtonFor(report));
            return 4;
        }));
        _script.Add(("eva report: review", () =>
        {
            // Plan 648: the run only notifies; Review data on the person's window opens the dialog.
            var w = OpenWindow(0, _person);
            var review = w?.ButtonFor(DemoFreePlaySession.ActionScienceReviewPrefix + "1"); // the EVA report is the person's module 1
            Check("the person's window offers Review data", review is not null, $"buttons [{string.Join(",", w?.ButtonIds ?? Array.Empty<string>())}]");
            Press(review);
            return 4;
        }));
        _script.Add(("eva report: dialog", () =>
        {
            var d = Dialog;
            Check("the dialog opened with the report and a Take data button", d.IsOpen && d.ButtonFor("take") is not null, $"open {d.IsOpen}, buttons {string.Join(",", d.Buttons.Select(b => b.Id))}");
            Shot("eva-report");
            Press(d.ButtonFor("take"));
            return 3;
        }));
        _script.Add(("eva report: taken", () =>
        {
            var carried = _session.ScienceStateOf(0, _person).Stored;
            Check("the report is in the person's container", carried.Count == 1 && carried[0].ExperimentId == "evaReport", string.Join(",", carried.Select(c => c.SubjectId)));
            return 1;
        }));
        _script.Add(("store", () =>
        {
            var craft = Enumerable.Range(0, _session.World.Vessels.Count).First(i => _session.World.Vessels[i].Kind == VesselKind.Craft);
            var window = OpenWindow(craft, _pod);
            var store = window?.ButtonFor(DemoFreePlaySession.ActionScienceContainerStore);
            Check("the cockpit's window offers Store experiments, enabled in reach", store is { Disabled: false }, $"buttons [{string.Join(",", window?.ButtonIds ?? Array.Empty<string>())}]");
            Press(store);
            return 3;
        }));
        _script.Add(("stored", () =>
        {
            var craft = Enumerable.Range(0, _session.World.Vessels.Count).First(i => _session.World.Vessels[i].Kind == VesselKind.Craft);
            Check("the cabin holds the report and the person nothing", _session.ScienceStateOf(craft, _pod).Stored.Count == 1 && _session.ScienceStateOf(0, _person).Stored.Count == 0,
                $"cabin {_session.ScienceStateOf(craft, _pod).Stored.Count}, person {_session.ScienceStateOf(0, _person).Stored.Count}");
            Press(_hud.Windows!.Find(craft, _pod)?.ButtonFor(DemoFreePlaySession.ActionScienceContainerCollect));
            return 3;
        }));
        _script.Add(("collected", () =>
        {
            Check("Take data brings it back to the person", _session.ScienceStateOf(0, _person).Stored.Count == 1, $"person {_session.ScienceStateOf(0, _person).Stored.Count}");
            _hud.Windows!.CloseAll();
            Check("board", _session.Board() is null, "aboard");
            return 10;
        }));
        _script.Add(("boarded", () =>
        {
            Check("boarding put the report in the cabin", _session.PrimaryKind == VesselKind.Craft && _session.ScienceStateOf(0, _pod).Stored.Count == 1,
                $"kind {_session.PrimaryKind}, cabin {_session.ScienceStateOf(0, _pod).Stored.Count}");
            var window = OpenWindow(0, _pod);
            Press(window?.ButtonFor(DemoFreePlaySession.ActionScienceContainerReview));
            return 4;
        }));
        _script.Add(("review", () =>
        {
            Check("the review dialog lists the report with Transmit and Discard", Dialog.IsOpen && Dialog.ButtonFor("discard") is not null && Dialog.ButtonFor("transmit") is not null,
                $"open {Dialog.IsOpen}, buttons {string.Join(",", Dialog.Buttons.Select(b => b.Id))}");
            Shot("review");
            Dialog.Dismiss();
            return 2;
        }));
        _script.Add(("recover", () =>
        {
            var refusal = _session.ActiveRecoverRefusal();
            Check("recover", refusal is null && _session.RemoveVessel(0, VesselRemoval.Recover) is null, refusal ?? "ok");
            return 2;
        }));
        _script.Add(("recovered", () =>
        {
            var got = _session.StubLedger!.Events.Where(e => e.Kind == ScienceEventKind.Recovered).ToList();
            Check("the ledger got the EVA report as recovered", got.Count == 1 && got[0].ExperimentId == "evaReport", string.Join("; ", got.Select(e => e.SubjectId)));
            return 1;
        }));
    }

    /// <summary>The scenario's report: every step with its detail, the ledger's totals and the verdict.</summary>
    public object Report()
    {
        var finished = _done && _next >= _script.Count;
        if (!finished)
            Failed = true;
        var pass = !Failed && finished;
        Failed |= !pass;
        var ledger = _session.StubLedger;
        return new Dictionary<string, object?>
        {
            ["script"] = _scriptName,
            ["scienceBalance"] = _session.ScienceBalance,
            ["finished"] = finished,
            ["events"] = ledger?.Events.Select(e => e.Kind + " " + e.SubjectId + " " + Math.Round(e.DataMits, 2) + " Mits, value " + Math.Round(e.ValueEstimate, 2)).ToList(),
            ["transmittedValue"] = ledger is null ? null : Math.Round(ledger.TransmittedValue, 3),
            ["recoveredValue"] = ledger is null ? null : Math.Round(ledger.RecoveredValue, 3),
            ["steps"] = _steps,
            ["pass"] = pass,
        };
    }
}
