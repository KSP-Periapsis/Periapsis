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
using Periapsis.GodotHead.Ui;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Save;
using Periapsis.Sim.World;

namespace Periapsis.GodotHead;

/// <summary>
/// The <c>pad-vessels</c> scenario (plan 2145): a new game; Kerbal X launched from the hub onto the launch pad; its first crew member goes outside (a person on the pad beside the
/// craft); the flight returns to the space centre (the autosave is the game's own save). A click on the launch pad with two vessels standing on it opens the vessels-on-site window
/// listing both (a PNG is taken of it); its Fly button on the person moves control to the person and the flight goes on with the person active. Writes <c>harness-pad-vessels.json</c>
/// and <c>pad-vessels-list.png</c>, <c>pad-vessels-flight.png</c>. The click is the hub's own facility click (<see cref="Boot.ClickFacility"/>), the path a pad click takes.
/// Arguments: <c>-install &lt;dir&gt;</c>, <c>-saves &lt;dir&gt;</c> and <c>-content-settings &lt;file&gt;</c> (all required: the scenario never touches the player's saves or settings),
/// <c>-out &lt;dir&gt;</c>. Exit 1 on a failed check.
/// </summary>
public sealed partial class PadVesselsCheck : Node, IBootFlowCheck
{
    public const string Scenario = "pad-vessels";

    private const string GameName = "Pad vessels harness game";
    private const string PadCraft = "Kerbal X";
    private const double Timeout = 600.0;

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
    private string _crewName = "";
    private int _personIndex = -1;
    private int _craftIndex = -1;

    private Boot Flight => _flow.Flight!;
    private DemoFreePlaySession Session => Flight.Session!;
    private Viewport View => Flight.GetViewport();

    public static PadVesselsCheck? Create(BootFlow flow, string[] args)
    {
        var install = FlowCheckInput.Arg(args, "-install");
        var settings = FlowCheckInput.Arg(args, "-content-settings");
        var saves = FlowCheckInput.Arg(args, "-saves");
        if (string.IsNullOrWhiteSpace(install) || string.IsNullOrWhiteSpace(settings) || string.IsNullOrWhiteSpace(saves))
        {
            GD.PushError("-harness pad-vessels needs -install <dir>, -saves <dir> and -content-settings <file>: it never runs against the player's own settings or games.");
            return null;
        }
        if (!InstallValidator.Validate(install).IsValid)
        {
            GD.PushError($"-install '{install}' is not a valid install folder.");
            return null;
        }
        var check = new PadVesselsCheck { _flow = flow, _outDir = FlowCheckInput.Arg(args, "-out") ?? OS.GetUserDataDir() };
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
            GD.PushError($"[Periapsis.Godot] pad-vessels scenario step {_index} failed: {ex}");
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

    // ---- the script --------------------------------------------------------------------------------------------------------------

    private void BuildSteps()
    {
        _steps.Add(() =>
        {
            if (_menu is null || _frames < 6)
                return false;
            _menu.CreateGame(GameName);
            return true;
        });
        WaitUntil(() => _flow.Flight is { HubActive: true, Site.Done: true, TerrainSettled: true }, 420, "the hub");
        WaitSeconds(1.0);

        // ---- Kerbal X onto the pad from the hub's craft list ----------------------------------------------------------------------
        DoThenWait(() =>
        {
            var entry = Flight.CraftFor(CraftFacility.Vab).FirstOrDefault(e => string.Equals(e.Name, PadCraft, StringComparison.OrdinalIgnoreCase));
            Check(entry is not null, $"{PadCraft} must be in the assembly building's list");
            if (entry is not null)
                Flight.LaunchCraft(entry, SpawnSite.Pad);
        }, 2);
        WaitUntil(() => Flight is { HubActive: false, Session.VesselCount: 1 } && Flight.FlightHud is not null, 60, "the launch");
        WaitSeconds(5.0);

        // ---- the first crew member goes outside: a person on the pad beside the craft ---------------------------------------------
        DoThenWait(() =>
        {
            _crewName = Session.PrimaryCrew.Values.SelectMany(x => x).FirstOrDefault() ?? "";
            Check(_crewName.Length > 0, "the craft must carry a crew member");
            Check(_crewName.Length == 0 || Session.GoEva(_crewName) is null, "the crew member must go outside");
        }, 2);
        WaitSeconds(4.0);
        Do(() =>
        {
            var vessels = Session.World.Vessels;
            _craftIndex = Enumerable.Range(0, vessels.Count).FirstOrDefault(i => vessels[i].Kind == VesselKind.Craft, -1);
            _personIndex = Enumerable.Range(0, vessels.Count).FirstOrDefault(i => vessels[i].Kind == VesselKind.Eva, -1);
            Check(_craftIndex >= 0 && _personIndex >= 0, "a craft and a person must both be in the world");
            Check(Session.VesselCount == 2, $"two vessels must stand in the world, {Session.VesselCount} counted");
            _report["craftName"] = _craftIndex >= 0 ? vessels[_craftIndex].Vessel.Name : null;
            _report["personName"] = _personIndex >= 0 ? vessels[_personIndex].Vessel.Name : null;
        });

        // ---- back to the space centre; the pad click offers both vessels -------------------------------------------------------------
        DoThenWait(() => Flight.RequestSpaceCentre(), 2);
        WaitUntil(() => Flight.HubActive, 60, "the space centre");
        WaitSeconds(2.0);
        DoThenWait(() => Flight.ClickFacility(FacilitySelection.LaunchPadNodeName), 4);
        Do(() =>
        {
            var window = Flight.VesselsOnSite;
            Check(window is { Visible: true }, "a click on the pad with vessels on it must open the vessels-on-site window");
            var listed = window?.Vessels.Select(v => v.Index).OrderBy(i => i).ToArray() ?? Array.Empty<int>();
            _report["listedIndices"] = listed;
            Check(listed.Length == 2 && listed.Contains(_craftIndex) && listed.Contains(_personIndex), $"the window must list both vessels on the pad, listed {string.Join(",", listed)}");
            Check(window?.FlyButtonFor(_personIndex) is { Disabled: false }, "the person's Fly button must be offered");
            Check(window?.FlyButtonFor(_personIndex)?.GetGlobalRect().End.X <= View.GetVisibleRect().Size.X + 0.5f, "the window must be on screen");
        });
        WaitSeconds(0.5);
        Do(() => Shot("pad-vessels-list.png"));

        // ---- Fly on the person: control moves to the person and the flight goes on with it -------------------------------------------
        DoThenWait(() => ClickOn(Flight.VesselsOnSite?.FlyButtonFor(_personIndex), "Fly on the person"), 4);
        WaitUntil(() => Flight is { HubActive: false } && Flight.FlightHud is not null, 60, "the flight of the person");
        WaitSeconds(2.0);
        Do(() =>
        {
            Check(Flight.VesselsOnSite is null, "the window must close once a vessel is chosen");
            Check(Session.PrimaryKind == VesselKind.Eva, $"the active vessel must be the person, its kind {Session.PrimaryKind}");
            Check(Session.EvaPerson == _crewName, $"the active person must be {_crewName}, was {Session.EvaPerson}");
            _report["activeVesselKind"] = Session.PrimaryKind.ToString();
            _report["activePerson"] = Session.EvaPerson;
        });
        Do(() => Shot("pad-vessels-flight.png"));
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
        File.WriteAllText(Path.Combine(_outDir, "harness-pad-vessels.json"), HarnessJson.Serialize(_report, new JsonSerializerOptions { WriteIndented = true }));
        GD.Print($"[Periapsis.Godot] pad-vessels scenario {(_failures.Count == 0 ? "passed" : "FAILED: " + string.Join("; ", _failures))}: {_outDir}");
        _flow.GetTree().Quit(_failures.Count == 0 ? 0 : 1);
    }
}
