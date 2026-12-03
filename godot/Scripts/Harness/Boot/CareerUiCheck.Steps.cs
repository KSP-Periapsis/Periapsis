// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Godot;
using Periapsis.Data.Craft;
using Periapsis.GodotHead.Ui;
using Periapsis.Sim.Career;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Save;

namespace Periapsis.GodotHead;

/// <summary>The steps of the <c>career-ui</c> scenario (plan 427).</summary>
public sealed partial class CareerUiCheck
{
    private readonly List<object> _windows = new();
    private string _discountStrategy = "";

    private CareerBar Bar => Flight.Hub!.View.ResourcePill;

    /// <summary>The words of an own-text key before its first value, in the active language (a check compares against the key, never an English literal).</summary>
    private static string Before(string key) => Periapsis.Data.Localization.OwnText.Get(key, "\u0001").Split('\u0001')[0];

    /// <summary>One career window: open, inside the screen, with a Close button; the shot is taken before it is closed.</summary>
    private void CheckWindow(string label, string shot, Control? window, bool escape)
    {
        if (window is not { Visible: true })
        {
            Check(false, $"{label} must be open");
            return;
        }
        var view = window.GetViewport().GetVisibleRect();
        var rect = window.GetGlobalRect();
        var inside = rect.Position.X >= -1 && rect.Position.Y >= -1 && rect.End.X <= view.Size.X + 1 && rect.End.Y <= view.Size.Y + 1;
        var close = window.FindChild("Close", true, false) as Button;
        var scrolls = window.FindChildren("*", "ScrollContainer", true, false).Count;
        // Plan 2021: the close X is a drawn cross in the window's title bar, at its top right.
        var bar = close?.GetParent() as Control;
        var closeRect = close?.GetGlobalRect() ?? new Rect2();
        var inTitleBar = bar is not null && bar.Name.ToString() == "TitleBar" && bar.GetGlobalRect().Encloses(closeRect);
        var topRight = inTitleBar && closeRect.GetCenter().X > rect.GetCenter().X && closeRect.Position.Y - rect.Position.Y < 60;
        var drawn = close is { Text.Length: 0 } && close.FindChild("Glyph", false, false) is not null;
        _windows.Add(new { label, x = (int)rect.Position.X, y = (int)rect.Position.Y, width = (int)rect.Size.X, height = (int)rect.Size.Y, inside, closeButton = close is not null, scrollAreas = scrolls, closeInTitleBar = inTitleBar, closeTopRight = topRight, closeDrawn = drawn });
        Check(inside, $"{label} must lie inside the screen (rect {rect}, screen {view.Size})");
        Check(close is not null, $"{label} must have a Close button");
        Check(inTitleBar, $"{label}: the close X must lie in the window's title bar ({close?.GetGlobalRect()} in {bar?.GetGlobalRect()})");
        Check(topRight, $"{label}: the close X must sit at the top right of the window");
        Check(drawn, $"{label}: the close X must be a drawn cross (no text, a Glyph child)");
        Shot(shot);
        // Closed by its X (a real click on it) or, for half of them, by Escape (the window takes the key before the space centre's pause menu does).
        if (escape)
            PressEscape();
        else if (close is not null)
            FlowCheckInput.Click(window.GetViewport(), closeRect.GetCenter());
    }

    private void Window(string label, string shot, Action open, Func<Control?> get, bool escape = false, Action<Control?>? extra = null)
    {
        DoThenWait(open, 2);
        WaitSeconds(0.9);
        Do(() =>
        {
            CheckWindow(label, shot, get(), escape);
            extra?.Invoke(get());
        });
        WaitSeconds(0.3);
        Do(() => Check(get() is not { Visible: true } && Flight.OpenPauseMenuWindow is null, $"{label}: {(escape ? "Escape" : "the Close button")} must close it and nothing else"));
    }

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

        // B. The bar in the space centre: a strategy that converts, then a gain and a loss.
        Do(() =>
        {
            var session = Flight.Session!;
            session.UnlockAllTech();
            session.AddFunds(2_000_000.0);
            session.Strategies!.MaxActive = () => 3;
            session.Strategies.MaxCommitmentPercent = () => 100.0;
            var refusal = session.Strategies.Activate("AppreciationCampaignCfg", 0.25);
            Check(refusal is null, "the converting strategy must activate: " + refusal);
            // A strategy that discounts the launch (the editor's cost line): any the install has.
            // The discounting strategy needs some reputation (the start has none); the cheat is not a reward, so no strategy touches it.
            session.Reputation!.Add(50.0, ReputationReason.Cheat, "harness", scale: false);
            var refusals = new List<string>();
            foreach (var def in session.StrategyCatalogue!.Strategies.Where(s => s.Effects.Any(e => e.Reasons.Contains("VesselRollout"))))
            {
                var why = session.Strategies.Activate(def.Name, session.Strategies.Snap(def, def.FactorDefault));
                if (why is null)
                {
                    _discountStrategy = def.Name;
                    break;
                }
                refusals.Add(def.Name + ": " + why);
            }
            _report["discountRefusals"] = refusals;
            _report["discountStrategy"] = _discountStrategy;
            Check(_discountStrategy.Length > 0, "a strategy that discounts the launch must activate");
        });
        WaitSeconds(5.0);
        Do(() =>
        {
            var bar = Bar;
            _report["hubBar"] = new[] { bar.ScienceText, bar.FundsText, bar.ReputationText, bar.StrategyText };
            Check(bar.Visible && bar.ScienceText is not null && bar.FundsText is not null && bar.ReputationText is not null, "the career hub must show science, funds and reputation");
            Check(bar.DeltaText(CareerCurrency.Funds) is null, "a change is held a few seconds and then gone");
            Check(bar.StrategyText is { } marker && marker.StartsWith(Periapsis.Data.Localization.OwnText.Get("#PERI_cs_converting"), StringComparison.Ordinal), $"the converting marker must show (read '{bar.StrategyText}')");
            Check(bar.StrategyTooltip.Contains("Appreciation Campaign", StringComparison.Ordinal) && bar.StrategyTooltip.Contains(Periapsis.Data.Localization.OwnText.Get("#PERI_l4_cur_funds"), StringComparison.Ordinal) && bar.StrategyTooltip.Contains(Periapsis.Data.Localization.OwnText.Get("#PERI_l4_cur_reputation"), StringComparison.Ordinal), $"the marker's tooltip must name the strategy and what it does (read '{bar.StrategyTooltip}')");
            var rect = bar.GetGlobalRect();
            var view = bar.GetViewport().GetVisibleRect();
            Check(Math.Abs(rect.End.X - (view.Size.X - UiTheme.Px(UiTheme.Margin))) < 4 && rect.Position.Y < view.Size.Y * 0.2 && rect.Position.X >= 0, "the bar is in the top right corner and inside the screen (plan 485)");
            _valueXBefore = BarValueXs(bar);
            // A gain in the three currencies (the cheat reason is not a strategy's).
            Flight.Session!.Rewards!.Apply(new CareerReward(RewardReason.Cheat, "harness gain", Funds: 1200.0, Science: 3.5, Reputation: 4.0));
        });
        WaitSeconds(0.6);
        Do(() =>
        {
            var bar = Bar;
            var gains = new[] { bar.DeltaText(CareerCurrency.Funds), bar.DeltaText(CareerCurrency.Science), bar.DeltaText(CareerCurrency.Reputation) };
            _report["gainDeltas"] = gains;
            Check(gains[0] == "+1,200" && gains[1] == "+3.5" && gains[2] == "+4", $"the gains must show with their sign (read {string.Join(" / ", gains)})");
            Check(bar.DeltaColor(CareerCurrency.Funds) == UiTheme.Gain, "a gain is drawn in the gain colour");
            Check(bar.TrendDirection == 1, "reputation went up: the arrow points up");
            // Plan 491: the gain text must not push the numbers sideways (nor the bar's right edge, which is anchored).
            var xsDuring = BarValueXs(bar);
            _report["valueXBeforeGain"] = _valueXBefore;
            _report["valueXDuringGain"] = xsDuring;
            Check(_valueXBefore.Length == xsDuring.Length && _valueXBefore.Zip(xsDuring).All(p => Math.Abs(p.First - p.Second) < 0.5f), $"the values must not move while a gain shows (before {string.Join(",", _valueXBefore)}, during {string.Join(",", xsDuring)})");
            Check(bar.ReputationTooltip.Contains("harness gain", StringComparison.Ordinal), $"the reputation tooltip must carry the log (read '{bar.ReputationTooltip}')");
            Shot("career-ui-hub-gain.png");
            Flight.Session!.Rewards!.Apply(new CareerReward(RewardReason.Cheat, "harness loss", Funds: -300.0, Reputation: -2.0));
        });
        WaitSeconds(0.6);
        Do(() =>
        {
            var bar = Bar;
            _report["lossDeltas"] = new[] { bar.DeltaText(CareerCurrency.Funds), bar.DeltaText(CareerCurrency.Reputation) };
            // The loss adds to the change still showing: +1,200 - 300.
            Check(bar.DeltaText(CareerCurrency.Funds) == "+900", $"a second change adds to the one showing (read {bar.DeltaText(CareerCurrency.Funds)})");
            Check(bar.TrendDirection == -1, "reputation went down: the arrow points down");
        });
        WaitSeconds(5.0);
        Do(() => Flight.Session!.Rewards!.Apply(new CareerReward(RewardReason.Cheat, "harness loss", Funds: -300.0)));
        WaitSeconds(0.6);
        Do(() =>
        {
            var bar = Bar;
            Check(bar.DeltaText(CareerCurrency.Funds) == "-300" && bar.DeltaColor(CareerCurrency.Funds) == UiTheme.Loss, $"a loss shows with its sign in the loss colour (read {bar.DeltaText(CareerCurrency.Funds)})");
            Shot("career-ui-hub-loss.png");
        });

        // C. Every career window in the space centre.
        // Plan 2072: the window's header holds the contract limit alone (the career bar is what shows the reputation).
        Window("Mission Control", "career-ui-mission-control.png", () => Flight.ClickFacility("MissionControl"), () => Flight.Hub!.View.MissionControl,
            extra: window => Check(window is MissionControlWindow mc && mc.LimitText == Flight.Session!.MissionControl.LimitLine,
                $"Mission Control's header must be the limit line alone, with no reputation (read '{(window as MissionControlWindow)?.LimitText}')"));
        Window("R&D", "career-ui-tech-tree.png", () => Flight.ClickFacility("ResearchAndDevelopment"), () => Flight.Hub!.View.TechTree);
        Window("Science archive", "career-ui-archive.png", () => Flight.Hub!.View.OpenScienceArchive(Flight.Session!, true), () => Flight.Hub!.View.Archive, escape: true);
        Window("Administration", "career-ui-administration.png", () => Flight.ClickFacility("Administration"), () => Flight.Hub!.View.Administration);
        Window("Astronaut Complex", "career-ui-astronaut-complex.png", () => Flight.ClickFacility("AstronautComplex"), () => Flight.Hub!.View.Complex, escape: true);
        Window("Facility panel", "career-ui-facility-panel.png", () => Flight.OpenFacilityInfo("Administration"), () => Flight.Hub!.View.FacilityInfo, escape: true);
        // Plan 1666: each building's level count (a facility-level mod may give one more than three) and the tracking station's panel, which names it.
        Do(() =>
        {
            if (Flight.Session!.Facilities is { } levels)
                _report["facilityLevelCounts"] = FacilityBuildings.All.ToDictionary(b => b, levels.MaxLevelOf);
            _report["trackingStationLevelLine"] = FacilityInfoModel.Build(Flight.Session, FacilityBuildings.TrackingStation)?.LevelLine;
        });
        Window("Tracking station panel", "career-ui-facility-panel-tracking.png", () => Flight.OpenFacilityInfo(FacilityBuildings.TrackingStation), () => Flight.Hub!.View.FacilityInfo, escape: true);

        // Plan 2021: the hub's message and contract windows are opened by their rail buttons; the button lights while the window is shown, its X closes the window
        // and the button goes dark again.
        DoThenWait(() => Flight.Hub!.View.ToggleInbox(true), 2);
        WaitSeconds(0.9);
        Do(() => Check(UiKit.LookOf(Flight.Hub!.View.MessageButton) == UiKit.ButtonLook.Active, "the message button must light while its window is open"));
        Do(() => CheckWindow("Messages", "career-ui-messages.png", Flight.Hub!.View.Inbox, false));
        WaitSeconds(0.3);
        Do(() => Check(Flight.Hub!.View.Inbox is not { Visible: true } && UiKit.LookOf(Flight.Hub!.View.MessageButton) == UiKit.ButtonLook.Idle, "the X of the messages window must close it and the message button must go dark"));
        DoThenWait(() => Flight.Hub!.View.ToggleContracts(Flight.Session!, true), 2);
        WaitSeconds(0.9);
        Do(() => Check(UiKit.LookOf(Flight.Hub!.View.ContractsButton) == UiKit.ButtonLook.Active, "the contracts button must light while its window is open"));
        Do(() => CheckWindow("Contracts", "career-ui-contracts.png", Flight.Hub!.View.ContractsPanel, false));
        WaitSeconds(0.3);
        Do(() => Check(Flight.Hub!.View.ContractsPanel is not { Visible: true } && UiKit.LookOf(Flight.Hub!.View.ContractsButton) == UiKit.ButtonLook.Idle, "the X of the contracts window must close it and the contracts button must go dark"));

        // Plan 2021: the hub's message and contract windows are opened by their rail buttons; the button lights while the window is shown, its X closes the window
        // and the button goes dark again.
        DoThenWait(() => Flight.Hub!.View.ToggleInbox(true), 2);
        WaitSeconds(0.9);
        Do(() => Check(UiKit.LookOf(Flight.Hub!.View.MessageButton) == UiKit.ButtonLook.Active, "the message button must light while its window is open"));
        Do(() => CheckWindow("Messages", "career-ui-messages.png", Flight.Hub!.View.Inbox, false));
        WaitSeconds(0.3);
        Do(() => Check(Flight.Hub!.View.Inbox is not { Visible: true } && UiKit.LookOf(Flight.Hub!.View.MessageButton) == UiKit.ButtonLook.Idle, "the X of the messages window must close it and the message button must go dark"));
        DoThenWait(() => Flight.Hub!.View.ToggleContracts(Flight.Session!, true), 2);
        WaitSeconds(0.9);
        Do(() => Check(UiKit.LookOf(Flight.Hub!.View.ContractsButton) == UiKit.ButtonLook.Active, "the contracts button must light while its window is open"));
        Do(() => CheckWindow("Contracts", "career-ui-contracts.png", Flight.Hub!.View.ContractsPanel, false));
        WaitSeconds(0.3);
        Do(() => Check(Flight.Hub!.View.ContractsPanel is not { Visible: true } && UiKit.LookOf(Flight.Hub!.View.ContractsButton) == UiKit.ButtonLook.Idle, "the X of the contracts window must close it and the contracts button must go dark"));

        // D. The assembly building: the top bar and the summary strip inside the screen and between the side panels; the launch cost with the strategy's discount.
        DoThenWait(() => Flight.OpenEditor(CraftFacility.Vab)?.LoadFile(InstallCraft("VAB", "Science Jr")), 2);
        WaitUntil(() => Flight.ActiveEditor?.InteriorReady == true, 120, "the assembly building interior");
        WaitSeconds(1.5);
        Do(() =>
        {
            var editor = Flight.ActiveEditor!;
            var view = editor.GetViewport().GetVisibleRect();
            var top = editor.TopBar.FindChild("TopBar", true, false) as Control;
            var topRect = top!.GetGlobalRect();
            _report["editorTopBar"] = new { x = (int)topRect.Position.X, width = (int)topRect.Size.X };
            Check(topRect.Position.X >= -1 && topRect.End.X <= view.Size.X + 1, $"the editor's top bar must lie inside the screen (x {topRect.Position.X} to {topRect.End.X} of {view.Size.X})");
            var bar = editor.TopBar.Career;
            var barRect = bar.GetGlobalRect();
            Check(bar.Visible && bar.FundsText is not null && barRect.Position.X >= 0 && barRect.End.X <= view.Size.X, "the editor shows the career bar inside the screen");
            // Plan 491: the facility limits are the second line of the craft summary pill, top left, compact.
            var stats = editor.TopBar.FindChild("StatsPill", true, false) as Control;
            var limitsText = editor.TopBar.LimitsText;
            _report["limitsLine"] = limitsText;
            _report["limitsTooltip"] = editor.TopBar.LimitsTooltip;
            Check(limitsText.StartsWith(Before("#PERI_ed_lim_pill_parts"), StringComparison.Ordinal) && !limitsText.Contains(Periapsis.Data.Localization.OwnText.Get("#PERI_hudt_fac_vab"), StringComparison.Ordinal), $"the limits line is compact and has no building name (read '{limitsText}')");
            Check(editor.TopBar.LimitsTooltip.Contains(Periapsis.Data.Localization.OwnText.Get("#PERI_hudt_fac_vab"), StringComparison.Ordinal), "the tooltip keeps the building and its level");
            if (stats is { Visible: true })
            {
                var statsRect = stats.GetGlobalRect();
                _report["statsPill"] = new { x = (int)statsRect.Position.X, width = (int)statsRect.Size.X, height = (int)statsRect.Size.Y };
                Check(statsRect.Position.X >= 0 && statsRect.End.X <= view.Size.X - UiTheme.Px(UiTheme.EditorStagingWidth) && statsRect.End.X <= barRect.Position.X, "the summary pill lies in the top left, clear of the career bar");
            }
            // Plan 716: the tool row (Place, Move, Rotate, Re-root, Clear, CoM, CoT, CoL) overlaps neither the summary pill nor the career bar.
            var toolPanel = editor.ToolStrip.FindChild("ToolStripPanel", true, false) as Control;
            if (toolPanel is { Visible: true } && stats is { Visible: true })
            {
                var toolRect = toolPanel.GetGlobalRect();
                _report["toolRow"] = new { x = (int)toolRect.Position.X, right = (int)toolRect.End.X, y = (int)toolRect.Position.Y, bottom = (int)toolRect.End.Y };
                Check(!toolRect.Intersects(stats.GetGlobalRect()), $"the tool row must not overlap the summary pill (tools {toolRect}, pill {stats.GetGlobalRect()})");
                Check(!toolRect.Intersects(barRect), $"the tool row must not overlap the career bar (tools {toolRect}, bar {barRect})");
                Check(toolRect.Position.X >= 0 && toolRect.End.X <= view.Size.X, $"the tool row lies inside the screen ({toolRect})");
                if (toolRect.Position.Y > UiTheme.Px(UiTheme.EditorToolStripTop) + 1)
                    Check(toolRect.Position.X >= UiTheme.Px(UiTheme.Margin + UiTheme.EditorCatalogueWidth), $"the dropped tool row must lie right of the parts catalogue ({toolRect})");
                if (editor.FindChild("StagingPanel", true, false) is Control { Visible: true } staging)
                    Check(!toolRect.Intersects(staging.GetGlobalRect()), $"the tool row must not overlap the staging column ({toolRect} vs {staging.GetGlobalRect()})");
            }
            Shot("career-ui-editor-limits.png");
        });
        // At the top level the craft is inside every limit; the cost readout then shows the launch charge with the strategy's discount.
        Do(() => Flight.Session!.UpgradeAllFacilities());
        WaitSeconds(1.0);
        Do(() =>
        {
            var editor = Flight.ActiveEditor!;
            var status = editor.TopBar.StatusText;
            var cost = editor.Cost;
            Check(cost is not null && Flight.Session!.LaunchChargeOf(cost) < cost.LaunchCharge - 1.0, "the strategy must discount the launch charge");
            Check(status.Contains(Before("#PERI_ed_summary_launch"), StringComparison.Ordinal) && status.Contains(Before("#PERI_st_charge") + "-", StringComparison.Ordinal), $"the cost readout must show the launch charge with the strategy's discount (read '{status}')");
            var tank = editor.Draft.Entries.First(e => e.PartName.StartsWith("fuelTank", StringComparison.Ordinal));
            _report["tankTile"] = editor.PartCostLine(editor.Models.Definition(tank.PartName)!);
            Shot("career-ui-editor.png");
        });

        // E. The flight: the bar and the launch toast.
        Do(() => Check(Flight.ActiveEditor!.Launch() is not null, "Launch must go ahead with the funds in hand"));
        WaitUntil(() => Flight is { HubActive: false, Session.VesselCount: 1 }, 60, "the launch");
        WaitSeconds(1.0);
        Do(() =>
        {
            var hud = Flight.FlightHud!;
            _report["launchToast"] = hud.Messages?.Current;
            Check(hud.Messages?.Current?.Contains(Before("#PERI_msg_launch_cost"), StringComparison.Ordinal) == true, $"the launch charge must be toasted in the flight (read '{hud.Messages?.Current}')");
            var pill = hud.Messages!.PillRect;
            var screen = hud.GetViewport().GetVisibleRect();
            Check(screen.Encloses(pill), $"the toast must lie on the screen ({pill})");
            var dataPanel = Periapsis.GodotHead.Mods.ModFlightPanels.RightOfCentreControl();
            var altitudeBox = Periapsis.GodotHead.Mods.ModFlightPanels.LeftOfCentreControl();
            Check((altitudeBox is null || !pill.Intersects(altitudeBox.GetGlobalRect())) && (dataPanel is null || !pill.Intersects(dataPanel.GetGlobalRect())) && !pill.Intersects(hud.Career!.GetGlobalRect()), "the toast must not cover the altitude box, the data panel or the career bar");
            Shot("career-ui-flight-toast.png");
        });
        WaitSeconds(2.0);
        Do(() =>
        {
            var bar = Flight.FlightHud!.Career!;
            _report["flightBar"] = new[] { bar.ScienceText, bar.FundsText, bar.ReputationText, bar.StrategyText };
            Check(!bar.Visible && bar.FundsText is null, "the flight shows no career bar (plan 485)");
            Shot("career-ui-flight.png");
        });

        // F. Recover: the summary in the windows' style, and no toast beside it (plan 477).
        DoThenWait(PressEscape, 3);
        DoThenWait(() => Press(Flight.OpenPauseMenuWindow?.RecoverButton), 3);
        DoThenWait(() => Press(Flight.RecoverConfirm?.ConfirmButton), 4);
        WaitUntil(() => Flight is { HubActive: true }, 30, "the space centre after the recover");
        WaitSeconds(1.0);
        Do(() =>
        {
            var window = Flight.RecoverySummaryView;
            Check(window is not null, "the recovery summary must open after the recover");
            if (window is not null)
            {
                Check(window.FindChild("Close", true, false) is Button, "the recovery summary has the windows' Close button");
                Check(window.FindChild("Heading", true, false) is not null, "the recovery summary has the windows' heading");
            }
            _report["recoveryToast"] = Flight.Hub!.View.Notice.Current;
            Check(Flight.Hub.View.Notice.Current?.Contains(Before("#PERI_rec_l_total"), StringComparison.Ordinal) != true, $"the recovery summary shows the funds, so no toast may say it again (read '{Flight.Hub.View.Notice.Current}')");
            Check(Flight.Hub.View.Notice.Current is null || Flight.Hub.View.GetViewport().GetVisibleRect().Encloses(Flight.Hub.View.Notice.PillRect), $"the toast in the space centre must lie on the screen ({Flight.Hub.View.Notice.PillRect})");
            Shot("career-ui-recovery.png");
        });
        DoThenWait(() => Press(Flight.RecoverySummaryView?.ContinueButton), 4);
        WaitSeconds(0.5);
        Do(() => Check(Flight.RecoverySummaryView is null, "Continue must close the summary"));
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
        _report["windows"] = _windows;
        _report["totalSeconds"] = Math.Round(_seconds, 1);
        _report["failures"] = _failures.ToArray();
        _report["passed"] = _failures.Count == 0;
        File.WriteAllText(Path.Combine(_outDir, "harness-career-ui.json"), HarnessJson.Serialize(_report, new JsonSerializerOptions { WriteIndented = true }));
        GD.Print($"[Periapsis.Godot] career-ui scenario {(_failures.Count == 0 ? "passed" : "FAILED: " + string.Join("; ", _failures))}: {_outDir}");
        _flow.GetTree().Quit(_failures.Count == 0 ? 0 : 1);
    }
}
