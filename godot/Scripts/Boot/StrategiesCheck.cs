// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using Godot;
using Periapsis.Data.Content;
using Periapsis.GodotHead.Ui;
using Periapsis.Sim.Career;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Save;

namespace Periapsis.GodotHead;

/// <summary>
/// The <c>strategies</c> scenario (plan 424, career step 12): a new Career game, played through the controls. The Administration at level 1 allows one strategy at a commitment of at most 25 %; a real click
/// on the building opens its window with the install's eleven strategies. The Appreciation Campaign is chosen, the commitment slider is set to its end (25 %, the level's largest), and Activate takes
/// exactly the cost at that commitment (the install's range, worked by hand) and saves the strategy in <c>career.json</c>. A second strategy is refused with the reason (the level's one at a time), the
/// reward function pays a 100,000 funds contract reward as 75,000 funds and the converted share as reputation at the rate the install's range gives at that commitment, the Cancel button is off with the days
/// left until its least duration has passed, then on, and cancelling makes a reward whole again. Writes <c>harness-strategies.json</c> and <c>strategies-*.png</c>. Arguments: <c>-install</c>, <c>-saves</c>
/// and <c>-content-settings</c> are required (never the player's own), <c>-out</c>. Run it at 1600x900 and 1280x720.
/// </summary>
public sealed partial class StrategiesCheck : Node, IBootFlowCheck
{
    public const string Scenario = "strategies";

    private const string GameName = "Strategies harness career";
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
    private GameFolder _folder = null!;
    private string _slug = "";
    private string _sizeTag = "";
    private double _fundsBefore;

    private Boot Flight => _flow.Flight!;

    private AdministrationWindow? Window => Flight.Hub?.View.Administration;

    public static StrategiesCheck? Create(BootFlow flow, string[] args)
    {
        var install = FlowCheckInput.Arg(args, "-install");
        var settings = FlowCheckInput.Arg(args, "-content-settings");
        var saves = FlowCheckInput.Arg(args, "-saves");
        if (string.IsNullOrWhiteSpace(install) || string.IsNullOrWhiteSpace(settings) || string.IsNullOrWhiteSpace(saves))
        {
            GD.PushError("-harness strategies needs -install <dir>, -saves <dir> and -content-settings <file>: it never runs against the player's own settings or games.");
            return null;
        }
        if (!InstallValidator.Validate(install).IsValid)
        {
            GD.PushError($"-install '{install}' is not a valid install folder.");
            return null;
        }
        var check = new StrategiesCheck { _flow = flow, _outDir = FlowCheckInput.Arg(args, "-out") ?? OS.GetUserDataDir() };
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
            GD.PushError($"[Periapsis.Godot] strategies scenario step {_index} failed: {ex}");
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

    private void Shot(string name) => _flow.SaveShot(Path.Combine(_outDir, name.Replace(".png", "-" + _sizeTag + ".png")));

    private static void Press(BaseButton? button) => button?.EmitSignal(BaseButton.SignalName.Pressed);

    private static string Money(double amount) => amount.ToString("N0", CultureInfo.InvariantCulture);

    private void BuildSteps()
    {
        // A. A new Career game: the Administration at level 1.
        Do(() => { });
        _steps.Add(() => _menu is not null && _frames >= 6);
        DoThenWait(() =>
        {
            _folder = new GameFolder(_flow.SavesRoot);
            var size = _menu!.GetViewport().GetVisibleRect().Size;
            _sizeTag = ((int)size.X) + "x" + ((int)size.Y);
            _report["windowSize"] = _sizeTag;
            _menu.OpenNewGame();
            Press(_menu.ModeButton("Career"));
        }, 3);
        DoThenWait(() => _menu!.Proceed(GameName), 3);
        DoThenWait(() => _menu!.CreateGame(GameName), 2);
        WaitUntil(() => _flow.Flight is { HubActive: true, Site.Done: true, TerrainSettled: true }, 420, "the hub");
        WaitSeconds(1.0);
        Do(() =>
        {
            _slug = _folder.FindGameByName(GameName)?.Slug ?? "";
            var session = Flight.Session!;
            Check(session.StrategiesActive, "a career game must have the strategy engine");
            var catalogue = session.StrategyCatalogue!;
            _report["departments"] = catalogue.Departments.Count;
            _report["strategies"] = catalogue.Strategies.Count;
            Check(catalogue.Departments.Count == 4 && catalogue.Strategies.Count == 11, $"the install holds 4 departments and 11 strategies (read {catalogue.Departments.Count} and {catalogue.Strategies.Count})");
            Check(session.ActiveStrategyLimit == 1 && session.MaxCommitmentPercent == 25.0, $"the Administration at level 1 allows 1 strategy and 25 % (read {session.ActiveStrategyLimit} and {session.MaxCommitmentPercent})");
            // Funds for the cost of the strategy (the start is far less than the dearest commitment).
            session.AddFunds(2_000_000.0);
            _fundsBefore = session.Funds!.Balance;
            // Reputation 50 below the start: Aggressive Negotiations needs at least -10, so it alone is locked (every other strategy needs -500 or less).
            session.Reputation!.Add(-50.0, ReputationReason.Cheat, "harness", scale: false);
            Flight.ClickFacility("Administration");
        });
        WaitUntil(() => Window is { Visible: true }, 10, "the Administration window");
        WaitSeconds(0.6);

        // B. The window: the install's strategies, nothing in force.
        Do(() =>
        {
            var window = Window!;
            _report["header"] = window.HeaderText;
            _report["strategyRows"] = window.StrategyTexts.ToArray();
            Check(window.StrategyTexts.Count == 11, $"the list must show the 11 strategies (read {window.StrategyTexts.Count})");
            Check(window.HeaderText.Contains("Strategies in force: 0 of 1", StringComparison.Ordinal) && window.HeaderText.Contains("Largest commitment: 25 %", StringComparison.Ordinal), $"the header must show 0 of 1 and 25 % (read '{window.HeaderText}')");
            Check(window.ActiveTexts.Count == 0, "nothing is in force at the start");
            Check(window.StrategyTexts.Any(t => t.StartsWith("Appreciation Campaign", StringComparison.Ordinal)), "the list must carry the install's title of the Appreciation Campaign");
            var locked = window.StrategyTexts.Where(t => t.Contains("[locked]", StringComparison.Ordinal)).ToArray();
            _report["lockedRows"] = locked;
            Check(locked.Length == 1 && locked[0].StartsWith("Aggressive Negotiations", StringComparison.Ordinal), $"only Aggressive Negotiations is locked at reputation -50 (read {string.Join("; ", locked)})");
            Shot("strategies-window.png");
            window.Select("AppreciationCampaignCfg");
        });
        WaitSeconds(0.4);

        // C. The detail and the slider at the level's largest commitment; Activate takes the cost.
        Do(() =>
        {
            var window = Window!;
            Check(window.DetailTitleText == "Appreciation Campaign", $"the detail must name the strategy (read '{window.DetailTitleText}')");
            Check(window.CommitmentSlider.MaxValue == 25.0 && window.CommitmentSlider.MinValue == 5.0, $"the slider must run from 5 to 25 % (read {window.CommitmentSlider.MinValue} to {window.CommitmentSlider.MaxValue})");
            window.CommitmentSlider.Value = 25.0;
        });
        WaitSeconds(0.4);
        Do(() =>
        {
            var window = Window!;
            _report["effectsAt25"] = window.EffectsText;
            _report["costAt25"] = window.CostText;
            // 35,000 to 750,000 funds: 35,000 + 715,000 x 0.25 = 213,750 at a quarter.
            Check(window.CostText.Contains("213,750 funds", StringComparison.Ordinal), $"the cost at 25 % must read 213,750 funds (read '{window.CostText}')");
            Check(window.EffectsText.Contains("25 % of the funds becomes reputation", StringComparison.Ordinal), $"the effect line must show the share at 25 % (read '{window.EffectsText}')");
            Check(!window.ActivateButton.Disabled, "Activate must be on: " + window.ReasonText);
            Shot("strategies-slider.png");
            Press(window.ActivateButton);
        });
        WaitSeconds(0.5);
        Do(() =>
        {
            var window = Window!;
            var session = Flight.Session!;
            Check(session.Strategies!.IsActive("AppreciationCampaignCfg"), "the strategy must be in force after Activate");
            Check(Math.Abs(session.Funds!.Balance - (_fundsBefore - 213750.0)) < 1e-6, $"Activate must take exactly 213,750 funds (balance {Money(session.Funds.Balance)}, before {Money(_fundsBefore)})");
            Check(window.HeaderText.Contains("Strategies in force: 1 of 1", StringComparison.Ordinal), $"the header must show 1 of 1 (read '{window.HeaderText}')");
            Check(window.ActiveTexts.Count == 1 && window.ActiveTexts[0].Contains("25 %", StringComparison.Ordinal), "the strip must show the strategy at 25 %");
            var saved = CareerStore.Load(_folder.GameDirectoryPath(_slug));
            Check(saved.Strategies.Count == 1 && saved.Strategies[0].Name == "AppreciationCampaignCfg" && Math.Abs(saved.Strategies[0].Commitment - 0.25) < 1e-9, "career.json must hold the strategy at 25 %");
            _report["statusAfterActivate"] = window.StatusText;
            Shot("strategies-active.png");
            // A second strategy is refused: the building holds one at level 1.
            window.Select("OutsourcedResearchCfg");
        });
        WaitSeconds(0.4);
        Do(() =>
        {
            var window = Window!;
            _report["refusalOneAtATime"] = window.ReasonText;
            Check(window.ActivateButton.Disabled && window.ReasonText.Contains("1 strategy", StringComparison.Ordinal), $"a second strategy must be refused with the level's limit (read '{window.ReasonText}')");
        });

        // D. A contract reward goes through the active strategy.
        Do(() =>
        {
            var session = Flight.Session!;
            var funds = session.Funds!.Balance;
            var reputation = session.Reputation!.Value;
            var applied = session.Rewards!.Apply(new CareerReward(RewardReason.ContractReward, "Harness reward", Funds: 100000.0));
            // The install's rate range for the Appreciation Campaign, 0.00015959268119807379 to 0.00019949085149759224, at a quarter: 25 % of 100,000 funds = 25,000 funds converted.
            var rate = 0.00015959268119807379 + (0.00019949085149759224 - 0.00015959268119807379) * 0.25;
            var expectedReputation = 25000.0 * rate;
            _report["rewardFunds"] = applied.Funds;
            _report["rewardReputation"] = applied.Reputation;
            Check(Math.Abs(applied.Funds - 75000.0) < 1e-6, $"a 100,000 reward must pay 75,000 funds at 25 % commitment (read {Money(applied.Funds)})");
            Check(Math.Abs(applied.Reputation - expectedReputation) < 1e-6, $"the converted 25,000 funds must come as {expectedReputation:0.####} reputation (read {applied.Reputation:0.####})");
            Check(Math.Abs(session.Funds.Balance - (funds + 75000.0)) < 1e-6, "the balance must hold the 75,000");
            Check(Math.Abs(session.Reputation.Value - (reputation + expectedReputation)) < 1e-6, "the reputation must hold the converted amount");
            Check(applied.Reward.Notes is { Count: 1 }, "the reward must carry the strategy's note for the log");
        });

        // E. Cancel: off until the least duration has passed, then on; a reward is whole again.
        Do(() => Window!.Select("AppreciationCampaignCfg"));
        WaitSeconds(0.4);
        Do(() =>
        {
            var window = Window!;
            _report["cancelReason"] = window.ReasonText;
            Check(window.CancelButton.Visible && window.CancelButton.Disabled && window.ReasonText.Contains("Cannot be cancelled for another", StringComparison.Ordinal), $"Cancel must be off with the days left (read '{window.ReasonText}')");
            // At 25 % the least duration is 60 + 40 x 0.25 = 70 days: put the clock 71 days on.
            var world = Flight.Session!.World;
            world.SetUniversalTime(world.UniversalTime + 71.0 * StrategyTuning.DaySeconds);
        });
        WaitSeconds(0.6);
        Do(() =>
        {
            var window = Window!;
            Check(!window.CancelButton.Disabled, $"Cancel must be on after 71 days (reason '{window.ReasonText}')");
            Press(window.CancelButton);
        });
        WaitSeconds(0.5);
        Do(() =>
        {
            var window = Window!;
            var session = Flight.Session!;
            Check(!session.Strategies!.IsActive("AppreciationCampaignCfg"), "the strategy must be gone after Cancel");
            Check(window.ActiveTexts.Count == 0 && window.HeaderText.Contains("Strategies in force: 0 of 1", StringComparison.Ordinal), "the window must show nothing in force");
            Check(CareerStore.Load(_folder.GameDirectoryPath(_slug)).Strategies.Count == 0, "career.json must hold no strategy");
            var preview = session.Rewards!.Preview(new CareerReward(RewardReason.ContractReward, "Harness reward", Funds: 100000.0));
            Check(Math.Abs(preview.Funds - 100000.0) < 1e-6 && Math.Abs(preview.Reputation) < 1e-9, "a reward must be whole again");
            _report["statusAfterCancel"] = window.StatusText;
            Shot("strategies-cancelled.png");
        });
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
        File.WriteAllText(Path.Combine(_outDir, "harness-strategies.json"), JsonSerializer.Serialize(_report, new JsonSerializerOptions { WriteIndented = true }));
        GD.Print($"[Periapsis.Godot] strategies scenario {(_failures.Count == 0 ? "passed" : "FAILED: " + string.Join("; ", _failures))}: {_outDir}");
        _flow.GetTree().Quit(_failures.Count == 0 ? 0 : 1);
    }
}
