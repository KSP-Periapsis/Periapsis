// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Godot;
using Periapsis.Data.Content;
using Periapsis.GodotHead.Ui;
using Periapsis.Sim.Contracts;
using Periapsis.Sim.Contracts.Config;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead;

/// <summary>
/// The <c>config-contracts</c> scenario (plan 1399): a new Career game on an install that holds Contract Configurator and its packs, played through Mission Control. A GrandTours contract is offered (its requirement,
/// reaching space, is granted first), read and accepted in the window, then completed by meeting its parameters (a vessel flown to each body, then home) through the engine's own observations; the window's rows, the
/// reward and the archive are checked. Writes <c>harness-config-contracts.json</c> and the <c>cc-offer</c>, <c>cc-active</c> and <c>cc-archive</c> screenshots. Arguments: <c>-install</c> (the modded copy), <c>-saves</c>,
/// <c>-content-settings</c> and <c>-out</c>; never the player's own.
/// </summary>
public sealed partial class ConfigContractsCheck : Node, IBootFlowCheck
{
    public const string Scenario = "config-contracts";

    private const string GameName = "Config contracts harness career";
    private const string ContractName = "inner_planets";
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
    private int _id;
    private double _tourStep;

    private Boot Flight => _flow.Flight!;

    private DemoFreePlaySession Session => Flight.Session!;

    private MissionControlWindow? Window => Flight.Hub?.View.MissionControl;

    public static ConfigContractsCheck? Create(BootFlow flow, string[] args)
    {
        var install = FlowCheckInput.Arg(args, "-install");
        var settings = FlowCheckInput.Arg(args, "-content-settings");
        var saves = FlowCheckInput.Arg(args, "-saves");
        if (string.IsNullOrWhiteSpace(install) || string.IsNullOrWhiteSpace(settings) || string.IsNullOrWhiteSpace(saves))
        {
            GD.PushError("-harness config-contracts needs -install <dir>, -saves <dir> and -content-settings <file>: it never runs against the player's own settings or games.");
            return null;
        }
        if (!InstallValidator.Validate(install).IsValid)
        {
            GD.PushError($"-install '{install}' is not a valid install folder.");
            return null;
        }
        var check = new ConfigContractsCheck { _flow = flow, _outDir = FlowCheckInput.Arg(args, "-out") ?? OS.GetUserDataDir() };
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
            GD.PushError($"[Periapsis.Godot] config-contracts scenario step {_index} failed: {ex}");
            Fail($"step {_index} threw {ex.GetType().Name}: {ex.Message}");
        }
    }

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

    private static void Press(BaseButton? button) => button?.EmitSignal(BaseButton.SignalName.Pressed);

    private VesselObservation Ship(string body, ContractSituation situation, double altitude) =>
        new("Grand Tourer", body, situation, altitude, 0, 0, situation == ContractSituation.Orbiting ? altitude * 1.2 : null, situation == ContractSituation.Orbiting ? altitude * 0.9 : null,
            situation == ContractSituation.Orbiting ? 5.0 : null, false, new[] { "Jebediah Kerman" }, Array.Empty<PartRef>(), Array.Empty<PartRef>(), "Ship", 1, new[] { "Pilot" }, null, Array.Empty<string>(), null, null, Pid: "harness-tourer");

    private void BuildSteps()
    {
        Do(() => { });
        _steps.Add(() => _menu is not null && _frames >= 6);
        DoThenWait(() =>
        {
            _menu!.OpenNewGame();
            Press(_menu.ModeButton("Career"));
        }, 3);
        DoThenWait(() => _menu!.Proceed(GameName), 3);
        DoThenWait(() => _menu!.CreateGame(GameName), 2);
        WaitUntil(() => _flow.Flight is { HubActive: true, Site.Done: true, TerrainSettled: true }, 420, "the hub");
        WaitSeconds(1.0);
        Do(() =>
        {
            Check(Session.ContractsActive, "a career game must have contracts");
            var set = Session.Contracts!.ConfigContracts?.Value;
            _report["configContracts"] = set?.Types.Count ?? 0;
            Check(set is { Types.Count: > 0 }, "the install must hold Contract Configurator contracts");
            // Plan 1892: the scenario plays one named contract of its pack; without that pack the run ends here with the reason, not in a null reference.
            if (set?.Find(ContractName) is null)
            {
                Fail($"{ContractName} is not in the install: its contract pack is absent ({set?.Types.Count ?? 0} configured contract types loaded)");
                return;
            }
            // reaching space is what the contract's requirement reads
            Session.Contracts.Book.Milestones.Add(ContractEngine.Milestone.Launch);
            Session.Contracts.Book.Milestones.Add(ContractEngine.Milestone.Space);
            var offer = Session.Contracts.OfferConfigured(ContractName, Session.UniversalTime, out var skip);
            Check(offer is not null, $"{ContractName} must be offered ({skip})");
            _id = offer?.Id ?? 0;
            _report["rows"] = offer?.Parameters.Select(p => p.TitleKey).ToArray();
            Flight.ClickFacility("MissionControl");
        });
        WaitSeconds(0.8);
        Do(() =>
        {
            var window = Window;
            Check(window is { Visible: true }, "the Mission Control building must open its window");
            if (window is null)
                return;
            Check(window.RowIds.Contains(_id), "the offer list must hold the configured contract");
            Press(window.RowButton(_id));
        });
        WaitSeconds(0.4);
        Do(() =>
        {
            var window = Window!;
            _report["detail"] = window.DetailLines.ToArray();
            Check(window.SelectedId == _id && window.DetailLines.Any(l => l.Contains("Reach:", StringComparison.Ordinal)), "the detail must list the tree's rows");
            Shot("cc-offer.png");
            Press(window.AcceptButton);
            Check(Session.Contracts!.Active.Any(c => c.Id == _id), "pressing Accept must make the contract active");
            Press(window.TabButton(MissionControlTab.Active));
        });
        WaitSeconds(0.4);
        Do(() =>
        {
            var set = Session.Contracts!.ConfigContracts!.Value!;
            var targets = new List<string>();
            void Walk(ConfigContractNode n)
            {
                foreach (var c in n.Of(ConfigNodeKind.Parameter))
                {
                    if (c.Type == "ReachState" && c.Value("targetBody") is { } b && b != "Kerbin")
                        targets.Add(b);
                    Walk(c);
                }
            }
            Walk(set.Find(ContractName)!.Root);
            var ut = Session.UniversalTime;
            var funds = Session.Funds!.Balance;
            Session.Contracts.Observe(ut += 1, new[] { Ship("Kerbin", ContractSituation.Flying, 5000) });
            Session.Contracts.Observe(ut += 1, new[] { Ship(targets[0], ContractSituation.Orbiting, 100000) });
            var contract = Session.Contracts.Book.Find(_id)!;
            Check(contract.State == ContractState.Active, "half the tour must leave the contract active");
            _report["completeBeforeEnd"] = contract.Parameters.Count(p => p.State == ParameterState.Complete);
            _tourStep = ut;
        });
        DoThenWait(() => Press(Window!.TabButton(MissionControlTab.Available)), 4);
        DoThenWait(() => Press(Window!.TabButton(MissionControlTab.Active)), 4);
        DoThenWait(() => Press(Window!.RowButton(_id)), 6);
        Do(() => Shot("cc-active.png"));
        Do(() =>
        {
            var set = Session.Contracts!.ConfigContracts!.Value!;
            var targets = new List<string>();
            void Walk(ConfigContractNode n)
            {
                foreach (var c in n.Of(ConfigNodeKind.Parameter))
                {
                    if (c.Type == "ReachState" && c.Value("targetBody") is { } b && b != "Kerbin")
                        targets.Add(b);
                    Walk(c);
                }
            }
            Walk(set.Find(ContractName)!.Root);
            var ut = _tourStep;
            var funds = Session.Funds!.Balance;
            var contract = Session.Contracts.Book.Find(_id)!;
            foreach (var body in targets.Skip(1))
                Session.Contracts.Observe(ut += 1, new[] { Ship(body, ContractSituation.Orbiting, 100000) });
            Session.Contracts.Observe(ut += 1, new[] { Ship("Kerbin", ContractSituation.Landed, 70) });
            Check(contract.State == ContractState.Completed, "flying the tour and landing at home must complete the contract");
            Check(Session.Funds.Balance > funds, "completing must pay funds");
            _report["fundsGained"] = Session.Funds.Balance - funds;
            Press(Window!.TabButton(MissionControlTab.Archive));
        });
        WaitSeconds(0.4);
        Do(() =>
        {
            Check(Window!.RowIds.Contains(_id), "the archive must list the completed contract");
            Shot("cc-archive.png");
        });
        // plan 1417: a story dialog (the shape the AnomalySurveyor pack writes) is shown by the head, looked at, and closed again
        Do(() =>
        {
            var text = new DialogBlock(DialogBlockKind.Text, Text: "That totally looks like a Kerbal!", Color: "#CCCCCC", FontSize: 20);
            var dialog = new ContractDialog("Face", "Cydunia", "#FFFFFF", "LEFT", 0.8, new[] { new DialogBlock(DialogBlockKind.Instructor, Name: "Strategy_ScienceGuy", Caption: "Linus", Animation: "false_disagreeC", Color: "#BADA55"), text });
            Flight.ShowContractDialogs(new[] { dialog });
        });
        WaitSeconds(0.8);
        Do(() =>
        {
            var open = Flight.OpenContractDialog;
            Check(open is { Visible: true } && open.Dialog.Title == "Cydunia", "the story dialog must be on the screen");
            Shot("cc-dialog.png");
            Press(open?.FindChild("Ok", true, false) as BaseButton);
        });
        WaitSeconds(0.4);
        Do(() => Check(Flight.OpenContractDialog is null, "OK must close the dialog"));
    }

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
        _report["failures"] = _failures.ToArray();
        _report["passed"] = _failures.Count == 0;
        File.WriteAllText(Path.Combine(_outDir, "harness-config-contracts.json"), HarnessJson.Serialize(_report, new JsonSerializerOptions { WriteIndented = true }));
        GD.Print($"[Periapsis.Godot] config-contracts scenario {(_failures.Count == 0 ? "passed" : "FAILED: " + string.Join("; ", _failures))}: {_outDir}");
        _flow.GetTree().Quit(_failures.Count == 0 ? 0 : 1);
    }
}
