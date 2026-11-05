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
using Periapsis.Data.Craft;
using Periapsis.Sim.Career;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Save;

namespace Periapsis.GodotHead;

/// <summary>
/// The <c>funds</c> scenario (plan 415, career step 02): a new Career game, played through the controls. The hub's pill shows the starting funds; in the assembly building the status line
/// shows the craft's cost and the funds, a part's tile and window say what it costs; with the funds short Launch refuses with a message and takes nothing; with enough the launch takes the
/// craft's cost; then the vessel is recovered from the pause menu (the confirm names the expected payout) and the recovery summary window lists the funds from the parts and the resources
/// with the distance share, the science each result brought and the crew's experience, and the hub's pill shows the new balance. Writes <c>harness-funds.json</c> and
/// <c>funds-editor.png</c>, <c>funds-refused.png</c>, <c>funds-summary.png</c>, <c>funds-hub.png</c>. Arguments: <c>-install</c>, <c>-saves</c> and <c>-content-settings</c> are required (never the player's own), <c>-out</c>.
/// Run it at 1600x900 and 1280x720.
/// </summary>
public sealed partial class FundsCheck : Node, IBootFlowCheck
{
    public const string Scenario = "funds";

    private const string GameName = "Funds harness career";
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
    private double _chargeExpected;
    private double _fundsAfterLaunch;
    private string _sizeTag = "";

    private Boot Flight => _flow.Flight!;

    public static FundsCheck? Create(BootFlow flow, string[] args)
    {
        var install = FlowCheckInput.Arg(args, "-install");
        var settings = FlowCheckInput.Arg(args, "-content-settings");
        var saves = FlowCheckInput.Arg(args, "-saves");
        if (string.IsNullOrWhiteSpace(install) || string.IsNullOrWhiteSpace(settings) || string.IsNullOrWhiteSpace(saves))
        {
            GD.PushError("-harness funds needs -install <dir>, -saves <dir> and -content-settings <file>: it never runs against the player's own settings or games.");
            return null;
        }
        if (!InstallValidator.Validate(install).IsValid)
        {
            GD.PushError($"-install '{install}' is not a valid install folder.");
            return null;
        }
        var check = new FundsCheck { _flow = flow, _outDir = FlowCheckInput.Arg(args, "-out") ?? OS.GetUserDataDir() };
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
            GD.PushError($"[Periapsis.Godot] funds scenario step {_index} failed: {ex}");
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

    private void PressEscape()
    {
        FlowCheckInput.Key(Key.Escape, true);
        FlowCheckInput.Key(Key.Escape, false);
    }

    private string InstallCraft(string folder, string name) => Path.Combine(_flow.InstallRoot, "Ships", folder, name + ".craft");

    private static string Money(double amount) => amount.ToString("N0", CultureInfo.InvariantCulture);

    private void BuildSteps()
    {
        // A. A new Career game.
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
            var view = Flight.Hub!.View;
            _report["hubFundsAtStart"] = view.FundsText;
            Check(view.FundsText == Money(Flight.Session!.Difficulty.StartingFunds), $"the hub pill must show the starting funds (read {view.FundsText})");
            Check(Flight.Session.FundsActive, "a career game must have funds");
            // The new game has only its start node: the stock craft needs the research the cheat gives.
            Flight.Session.UnlockAllTech();
            // Plan 427: the stock craft has 33 parts and a level 1 building (plan 423's figures) allows 30: the launch below needs the buildings at their top level.
            Flight.Session.UpgradeAllFacilities();
        });

        // B. The editor shows the cost and the funds; a short balance refuses Launch.
        DoThenWait(() => Flight.OpenEditor(CraftFacility.Vab)?.LoadFile(InstallCraft("VAB", "Science Jr")), 2);
        WaitUntil(() => Flight.ActiveEditor?.InteriorReady == true, 120, "the assembly building interior");
        WaitSeconds(1.0);
        Do(() =>
        {
            var editor = Flight.ActiveEditor!;
            var cost = editor.Cost;
            Check(cost is not null && cost.Total > 1000, "the editor must cost the loaded craft");
            _chargeExpected = cost?.LaunchCharge ?? 0.0;
            var status = editor.TopBar.StatusText;
            _report["editorStatus"] = status;
            Check(status.Contains("cost " + cost!.Text(), StringComparison.Ordinal), $"the status line must show the craft's cost (read '{status}')");
            _report["editorBarFunds"] = editor.TopBar.Career.FundsText;
            Check(editor.TopBar.Career.FundsText == Money(editor.FundsInHand ?? -1), $"the editor's career bar must show the funds in hand (read '{editor.TopBar.Career.FundsText}')");
            // A part's window and tile say what it costs.
            var entry = editor.Draft.Entries.First(e => e.PartName.StartsWith("fuelTank", StringComparison.Ordinal));
            Check(editor.EntryCostLine(entry.EntryId) is { } line && line.StartsWith("Cost ", StringComparison.Ordinal), "a part in the draft must show its cost");
            _report["tankLine"] = editor.EntryCostLine(entry.EntryId);
            Check(editor.PartCostLine(editor.Models.Definition(entry.PartName)!) is { } tile && tile.Contains("Cost ", StringComparison.Ordinal) && !tile.Contains("entry cost", StringComparison.Ordinal), "an unlocked part's tooltip must show its cost and no entry cost");
            Shot("funds-editor.png");
            // Funds short: Launch refuses and takes nothing.
            Flight.Session!.Funds!.SetBalance(_chargeExpected - 1.0, FundsReason.Cheat);
            Check(editor.Launch() is null, "Launch must be refused with the funds short");
            var refused = editor.TopBar.StatusText;
            _report["refusalStatus"] = refused;
            Check(refused.Contains("Cannot launch", StringComparison.Ordinal) && refused.Contains(Money(_chargeExpected), StringComparison.Ordinal), $"the refusal must name the cost (read '{refused}')");
            Check(Math.Abs(Flight.Session.Funds.Balance - (_chargeExpected - 1.0)) < 1e-6, "a refused launch must take nothing");
            Shot("funds-refused.png");
        });

        // C. Enough funds: the launch takes the cost.
        Do(() =>
        {
            var funds = Flight.Session!.Funds!;
            funds.SetBalance(_chargeExpected + 5000.0, FundsReason.Cheat);
            _fundsAfterLaunch = 5000.0;
            Check(Flight.ActiveEditor!.Launch() is not null, "Launch must go ahead with the funds in hand");
        });
        WaitUntil(() => Flight is { HubActive: false, Session.VesselCount: 1 }, 60, "the launch");
        WaitSeconds(3.0);
        Do(() =>
        {
            var balance = Flight.Session!.Funds!.Balance;
            _report["fundsAfterLaunch"] = balance;
            Check(Math.Abs(balance - _fundsAfterLaunch) < 1e-6, $"the launch must have taken the craft's cost {Money(_chargeExpected)}; the balance is {Money(balance)}, expected {Money(_fundsAfterLaunch)}");
            var saved = CareerStore.Load(_folder.GameDirectoryPath(_slug));
            Check(Math.Abs(saved.Funds - _fundsAfterLaunch) < 1e-6, "career.json must hold the balance after the launch");
        });

        // D. Recover from the pause menu: the confirm names the payout, the summary lists the funds, the science and the crew.
        DoThenWait(PressEscape, 3);
        DoThenWait(() => Press(Flight.OpenPauseMenuWindow?.RecoverButton), 3);
        Do(() =>
        {
            var confirm = Flight.RecoverConfirm;
            Check(confirm is not null, "the recover confirm must open");
            _report["recoverConfirm"] = confirm?.Message;
            Check(confirm?.Message.Contains("Expected payout", StringComparison.Ordinal) == true, "the confirm must name the expected payout");
        });
        DoThenWait(() => Press(Flight.RecoverConfirm?.ConfirmButton), 4);
        WaitUntil(() => Flight is { HubActive: true }, 30, "the space centre after the recover");
        WaitSeconds(1.0);
        Do(() =>
        {
            var window = Flight.RecoverySummaryView;
            Check(window is not null, "the recovery summary must open after the recover");
            var summary = Flight.Session!.LastRecovery!;
            var lines = summary.Lines();
            _report["summaryLines"] = lines;
            Check(summary.Funds is not null && summary.Funds.Total > 0, "a career recovery must pay funds");
            Check(window is not null && window.RowTexts.SequenceEqual(lines), "the window must show the summary's lines");
            Check(lines.Any(l => l.StartsWith("Funds from recovered resources", StringComparison.Ordinal)) && lines.Any(l => l.StartsWith("Distance from the space centre", StringComparison.Ordinal)), "the summary must list the resources refund and the distance share");
            Check(summary.Crew.Count >= 1, "the summary must list the crew");
            var sections = (summary.Funds is not null ? 1 : 0) + (summary.ScienceShown ? 1 : 0) + (summary.Crew.Count > 0 ? 1 : 0);
            var dividers = window?.SectionDividers ?? Array.Empty<Godot.ColorRect>();
            _report["sectionDividers"] = dividers.Select(d => $"{d.Size.X:0}x{d.Size.Y:0} visible={d.IsVisibleInTree()}").ToArray();
            _report["scienceCaptions"] = summary.Science.Select(s => s.Caption).ToArray();
            Check(dividers.Count == sections - 1, $"a divider must sit between the {sections} sections (read {dividers.Count})");
            Check(dividers.All(d => d.IsVisibleInTree() && d.Size.X > 100 && d.Size.Y >= 2), "every section divider must be visible with a width and a height");
            Check(summary.Science.All(s => s.Where.Length > 0), "every recovered science result must name its situation and biome");
            var expected = _fundsAfterLaunch + summary.Funds!.Total;
            Check(Math.Abs(Flight.Session.Funds!.Balance - expected) < 1e-6, $"the balance must be the balance after the launch plus the payout (expected {Money(expected)}, read {Money(Flight.Session.Funds.Balance)})");
            _report["fundsAfterRecovery"] = Flight.Session.Funds.Balance;
            Shot("funds-summary.png");
        });
        DoThenWait(() => Press(Flight.RecoverySummaryView?.ContinueButton), 4);
        WaitSeconds(0.5);
        Do(() =>
        {
            Check(Flight.RecoverySummaryView is null, "Continue must close the summary");
            var view = Flight.Hub!.View;
            _report["hubFundsAfterRecovery"] = view.FundsText;
            Check(view.FundsText == Money(Flight.Session!.Funds!.Balance), $"the hub's pill must show the new balance (read {view.FundsText})");
            var saved = CareerStore.Load(_folder.GameDirectoryPath(_slug));
            Check(Math.Abs(saved.Funds - Flight.Session.Funds.Balance) < 1e-6, "career.json must hold the balance after the recovery");
            Shot("funds-hub.png");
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
        File.WriteAllText(Path.Combine(_outDir, "harness-funds.json"), HarnessJson.Serialize(_report, new JsonSerializerOptions { WriteIndented = true }));
        GD.Print($"[Periapsis.Godot] funds scenario {(_failures.Count == 0 ? "passed" : "FAILED: " + string.Join("; ", _failures))}: {_outDir}");
        _flow.GetTree().Quit(_failures.Count == 0 ? 0 : 1);
    }
}
