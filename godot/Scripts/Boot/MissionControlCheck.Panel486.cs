// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Periapsis.Sim.Contracts;

namespace Periapsis.GodotHead;

public sealed partial class MissionControlCheck
{
    private int _panelContractId;

    /// <summary>Plan 486: an accepted part test at the launch site with a speed limit, added to the book directly (the generator picks parts and places at random).</summary>
    private int InjectPadTest(string partName)
    {
        var book = Session.Contracts!.Book;
        var home = Session.Contracts!.HomeBody ?? "Kerbin";
        var contract = new Contract
        {
            Id = book.NextId++, TypeName = ContractTypes.Test, Body = home, State = ContractState.Active, Prestige = ContractPrestige.Significant,
            TitleKey = ContractTextKeys.TestTitle, TitleArgs = new List<string> { partName, home },
            AcceptedUt = Session.UniversalTime, DeadlineUt = Session.UniversalTime + 3600.0 * 24 * 30,
        };
        contract.Parameters.Add(new ContractParameter
        {
            Id = 1, Kind = ParameterKind.TestPart, PartName = partName, Body = home, TestSituation = ContractSituation.PreLaunch,
            TitleKey = ContractTextKeys.TestParameter, TitleArgs = new List<string> { partName },
            Constraints = new List<ParamConstraint> { new() { Type = "SPEEDENV", Test = "LT", Number = 5 }, new() { Type = "ALTITUDEENV", Test = "GT", Number = -100 } },
        });
        book.AssignNumber(contract);
        book.Contracts.Add(contract);
        return contract.Id;
    }

    /// <summary>The space centre: the Contracts button of the title panel opens the shared panel.</summary>
    private void BuildHubPanelSteps()
    {
        WaitSeconds(0.6);
        Do(() =>
        {
            var view = Flight.Hub!.View;
            Check(view.ContractsButton.Visible, "a career game's space centre must have the Contracts button");
            Press(view.ContractsButton);
        });
        WaitSeconds(0.6);
        Do(() =>
        {
            var view = Flight.Hub!.View;
            var panel = view.ContractsPanel;
            Check(panel is { Visible: true }, "the Contracts button must open the panel");
            if (panel is null)
                return;
            _report["hubPanelLines"] = panel.Lines.ToArray();
            Check(panel.Lines.Any(l => l.StartsWith("#", StringComparison.Ordinal)), "the hub's panel must list the active contract with its number");
            Check(Fits(panel), "the hub's panel must fit on screen");
            Shot("ec-hub.png");
            Press(view.ContractsButton);
            Check(!panel.Visible, "the Contracts button must close the panel again");
        });
    }

    /// <summary>The assembly building: the Contracts button, the panel beside the crew window's place, and the green tile of a part a contract tests.</summary>
    private void BuildEditorPanelSteps()
    {
        Do(() =>
        {
            var editor = Flight.ActiveEditor!;
            var part = editor.Catalogue.ListedPartNames.First();
            _panelContractId = InjectPadTest(part);
            Check(Session.ContractTestLabelOf(part) is { } label && label.StartsWith("Test for #", StringComparison.Ordinal), "the contract must label its part");
            Check(editor.TopBar.ContractsButton is not null, "the editor's top bar must have the Contracts button");
            editor.ToggleContracts();
        });
        WaitSeconds(1.3);
        Do(() =>
        {
            var editor = Flight.ActiveEditor!;
            var panel = editor.ContractsPanel;
            Check(panel is { Visible: true }, "the Contracts button must open the editor's panel");
            Check(editor.TopBar.ContractsButton is { Visible: true }, "the Contracts button must show in a career game");
            if (panel is not null)
            {
                _report["editorPanelLines"] = panel.Lines.ToArray();
                Check(panel.Lines.Any(l => l.Contains("Situation: at the launch site", StringComparison.Ordinal)), "the situation must be a row of its own");
                Check(Fits(panel), $"the editor's panel must fit on screen (rect {panel.GetGlobalRect()}, view {panel.GetViewportRect().Size})");
            }
            var part = editor.Catalogue.ListedPartNames.First();
            var tile = editor.Catalogue.ButtonFor(part);
            _report["testTileTooltip"] = tile?.TooltipText;
            Check(tile is not null && tile.HasMeta("contractTest") && tile.TooltipText.Contains("Test for #", StringComparison.Ordinal), "the tested part's tile must be marked with the contract's number in its tooltip");
            Shot("ec-editor.png");
            // Cancelled: the tile goes back to normal.
            Check(Session.CancelContract(_panelContractId) is null, "the injected test must be cancelled again");
            editor.ToggleContracts();
        });
        WaitSeconds(1.0);
        Do(() =>
        {
            var editor = Flight.ActiveEditor!;
            var tile = editor.Catalogue.ButtonFor(editor.Catalogue.ListedPartNames.First());
            Check(tile is not null && !tile.HasMeta("contractTest"), "a cancelled contract's part must lose its green tile");
        });
    }

    /// <summary>In flight on the pad: the test's situation and speed rows are green while they hold, and the row of the launch-site situation goes back when the vessel is not there.</summary>
    private void BuildFlightPanelSteps()
    {
        Do(() =>
        {
            _panelContractId = InjectPadTest("probeCoreOcto");
            var tracker = Flight.FlightHud!.ContractTracker!;
            tracker.Visible = true;
            tracker.Refresh();
        });
        WaitSeconds(0.8);
        Do(() =>
        {
            var tracker = Flight.FlightHud!.ContractTracker!;
            tracker.Refresh();
            _report["flightPanelLines"] = tracker.Lines.ToArray();
            _report["flightPanelGreen"] = tracker.GreenLines.ToArray();
            Check(tracker.GreenLines.Any(l => l.Contains("Situation: at the launch site", StringComparison.Ordinal)), "the situation row must be green while the vessel is on the pad");
            Check(tracker.GreenLines.Any(l => l.Contains("Speed below 5", StringComparison.Ordinal)), "the speed row must be green while the vessel is slow");
            Check(Fits(tracker), "the tracker must fit on screen");
            Shot("ec-flight.png");
            Check(Session.CancelContract(_panelContractId) is null, "the injected test must be cancelled again");
        });
        WaitSeconds(0.5);
    }
}
