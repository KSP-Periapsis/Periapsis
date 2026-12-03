// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Linq;
using Godot;
using Periapsis.Data.Craft;
using Periapsis.GodotHead.Ui;
using Periapsis.Sim.World;

namespace Periapsis.GodotHead;

/// <summary>
/// Plan 1639, <c>editor-part-mods -mods-career</c> (native mod layer on: <c>PERIAPSIS_MODHOST_NATIVE=1</c>, <c>PERIAPSIS_MODHOST_NATIVE_MODS</c> naming
/// <c>000_Harmony,ContractConfigurator,SCANsat</c>): a career game. In the space centre the head gives the provider the career (mode, funds, reputation,
/// science, world firsts); with no orbit of the home body yet the scanning pack's first tier is locked and nothing is offered; the game then reaches that
/// orbit (our contract engine's milestone), the head passes the changed career on, and the pack's contracts are offered and listed in the space centre's
/// mod layer. Picture: <c>hub-mod-contracts.png</c>.
/// </summary>
public sealed partial class EditorCheck
{
    private int _modsCareerStage;
    private int _modsCareerFrames;

    /// <summary>The New Game page in career mode before the game is made; true while the menu steps run.</summary>
    private bool ModsCareerMenuStep()
    {
        if (_menu is null || _frames < 6)
            return true;
        _modsCareerFrames++;
        switch (_modsCareerStage)
        {
            case 0:
                _menu.OpenNewGame();
                _menu.ModeButton("Career").EmitSignal(Godot.BaseButton.SignalName.Pressed);
                _modsCareerStage = 1;
                _modsCareerFrames = 0;
                return true;
            case 1 when _modsCareerFrames >= 3:
                _menu.Proceed(GameName);
                _modsCareerStage = 2;
                _modsCareerFrames = 0;
                return true;
            case 1:
                return true;
            case 2 when _modsCareerFrames < 3:
                return true;
            default:
                return false; // the game is made by the usual step
        }
    }

    private void AddModCareerScript()
    {
        var report = new System.Collections.Generic.Dictionary<string, object?>();
        _report["modCareer"] = report;
        Wait(3.0); // the provider's space centre: the contract loader runs, the pre-loader waits its start-up time
        Do(() =>
        {
            var provider = ExternalModules.Provider;
            Check(provider is not null, "the native mod layer must be on (PERIAPSIS_MODHOST_NATIVE=1)");
            report["mode"] = Flight!.Session!.GameMode;
            var host = Flight.ModSceneHub;
            Check(host is { Visible: true }, "the space centre's mod layer is shown");
            report["careerSuppliesBefore"] = host?.CareerSupplies;
            report["offeredBefore"] = provider?.OfferedContracts().Count;
            Check(host is { CareerSupplies: >= 1 }, "the career was given to the provider when the scene started");
            Check(provider?.OfferedContracts().Count == 0, "no orbit of the home body yet: the first tier is locked: " + provider?.OfferedContracts().Count);
            var home = Flight.Session.HomeBodyName;
            report["home"] = home;
            var reached = Flight.Session.Contracts?.ReachMilestone(Periapsis.Sim.Contracts.ContractEngine.Milestone.Orbit(home), home, Flight.Session.UniversalTime);
            report["milestoneReached"] = reached;
            Check(reached == true, "the home body's orbit is recorded as a world first");
        });
        // Its pre-loader generates 30 real seconds after its start at the soonest [C: plan 1636]; the offers come within that (or the check fails at 45 s).
        Add(() => (ExternalModules.Provider?.OfferedContracts().Count ?? 0) > 0 && _stepSeconds > 1.5 || _stepSeconds > 45);
        Do(() =>
        {
            var provider = ExternalModules.Provider;
            var host = Flight!.ModSceneHub;
            var offered = provider?.OfferedContracts() ?? System.Array.Empty<ExternalOfferedContract>();
            report["careerSuppliesAfter"] = host?.CareerSupplies;
            report["offered"] = offered.Select(o => $"{o.Type} [{o.Prestige}] {o.Title}").ToArray();
            Check(host is { CareerSupplies: >= 2 }, "the changed career was passed on");
            Check(offered.Count > 0, "the pack offers contracts once the orbit is reached");
            Check(offered.All(o => !o.Title.Contains("<<", System.StringComparison.Ordinal)), "the titles are filled");
            // Plan 2071: the offers are rows of our mission control, not a panel here.
            Check(host?.FindChild("ModContracts", true, false) is null, "plan 2071: the hub draws no panel of the mods' contracts");
        });
        Wait(0.3);
        Do(() => Shot("hub-mod-contracts.png"));
        if (RoundTripPhase == "play")
            AddRoundTripPlayScript();
    }

    // ---- plan 1644: accept a mod contract in our mission control, save, quit, resume -----------------------------------------------------

    /// <summary><c>-mods-roundtrip play|resume</c> (plan 1644), or null.</summary>
    private static string? RoundTripPhase => FlowCheckInput.Arg(OS.GetCmdlineUserArgs(), "-mods-roundtrip");

    /// <summary>What the play run saw, for the resume run (in the <c>-saves</c> folder, which both runs share).</summary>
    private static string RoundTripFile => System.IO.Path.Combine(FlowCheckInput.Arg(OS.GetCmdlineUserArgs(), "-saves") ?? System.IO.Path.GetTempPath(), "mods-roundtrip.json");

    private int _resumeStage;
    private int _resumeFrames;

    /// <summary>The resume run's menu: the game the play run made, continued from its newest save point (or opened at its space centre when it has none).</summary>
    private bool RoundTripResumeMenuStep()
    {
        if (_menu is null || _frames < 6)
            return true;
        _resumeFrames++;
        switch (_resumeStage)
        {
            case 0:
                _menu.OpenLoad();
                _report["resumeGames"] = _menu.ListedGames.ToArray();
                _menu.Continue();
                _resumeStage = 1;
                _resumeFrames = 0;
                return true;
            case 1 when Flight is { HubActive: true }:
                _report["resumedBy"] = "continue";
                return false;
            case 1 when _resumeFrames > 120 && _menu.ListedGames.FirstOrDefault() is { } slug:
                _report["resumedBy"] = "start-unsaved";
                _menu.StartUnsaved(slug);
                _resumeStage = 2;
                return false;
            default:
                return _resumeFrames <= 240;
        }
    }

    private void AddRoundTripPlayScript()
    {
        var report = new System.Collections.Generic.Dictionary<string, object?>();
        _report["roundTripPlay"] = report;
        MissionControlWindow? mc = null;
        ExternalOfferedContract? pick = null;
        Do(() =>
        {
            mc = Flight!.Hub!.View.OpenMissionControl(Flight.Session!, true);
            mc.ShowTab(Periapsis.Sim.Presentation.MissionControlTab.Available);
        });
        Wait(0.5);
        // Plan 2077: a decline. The first offer is declined: it leaves Available, is listed as declined on the Archived tab, and logs no mod error.
        // The accept below takes the offer that is left.
        ExternalOfferedContract? declined = null;
        var errorsBeforeDecline = 0;
        var groupsBeforeDecline = 0;
        Do(() =>
        {
            var offers = ExternalModules.Provider?.OfferedContracts() ?? System.Array.Empty<ExternalOfferedContract>();
            Check(offers.Count >= 2, "two offers, so one can be declined and another accepted: " + offers.Count);
            declined = offers.FirstOrDefault();
            if (ExternalModules.Provider is Periapsis.ModHost.Native.NativeModuleProvider before)
            {
                errorsBeforeDecline = before.ErrorLines;
                groupsBeforeDecline = before.Digest.Groups.Count;
            }
            var row = declined is null ? null : mc!.ModRowButton(declined.Id);
            Check(row is not null, "the offer to decline is a row of our own list");
            row?.EmitSignal(Godot.BaseButton.SignalName.Pressed); // the player's click on the row
        });
        Wait(0.5);
        Do(() =>
        {
            Check(declined is not null && mc!.SelectedModId == declined.Id, "the decline: the row shows the offer in the detail pane");
            Check(mc!.DeclineButton.Visible, "the decline: an offer shows Decline");
            mc.DeclineButton.EmitSignal(Godot.BaseButton.SignalName.Pressed); // the player's click on Decline
        });
        Wait(0.5);
        Do(() =>
        {
            var provider = ExternalModules.Provider;
            var native = provider as Periapsis.ModHost.Native.NativeModuleProvider;
            var stillOffered = provider?.OfferedContracts().Any(o => o.Id == declined?.Id) == true;
            var newErrors = (native?.ErrorLines ?? 0) - errorsBeforeDecline;
            var newGroups = (native?.Digest.Groups.Count ?? 0) - groupsBeforeDecline;
            report["declined"] = declined?.Title;
            report["declineErrors"] = newErrors;
            report["declineGroups"] = newGroups;
            Check(declined is not null && !stillOffered, "the declined offer leaves Available");
            Check(declined is not null && mc!.ModRowButton(declined.Id) is null, "its row leaves the Available list");
            Check(newErrors == 0 && newGroups == 0, "the decline logs no mod error: " + newErrors + " lines, " + newGroups + " groups");
            mc!.ShowTab(Periapsis.Sim.Presentation.MissionControlTab.Archive);
        });
        Wait(0.5);
        Do(() =>
        {
            var finished = ExternalModules.Provider?.FinishedContracts() ?? System.Array.Empty<ExternalActiveContract>();
            var mine = finished.FirstOrDefault(f => f.Id == declined?.Id);
            report["archived"] = finished.Select(f => f.Title + " [" + f.State + "]").ToArray();
            report["archivedRows"] = mc!.ModRowTexts.ToArray();
            Check(mine is { State: "Declined" }, "the declined contract is finished, as Declined: " + (mine?.State ?? "none"));
            Check(declined is not null && mc.ModRowButton(declined.Id) is not null, "the Archived list lists the declined contract");
            Shot("mc-mod-archived.png");
            mc.SelectMod(declined?.Id ?? "");
        });
        Wait(0.5);
        Do(() =>
        {
            Check(mc!.SelectedModId == declined?.Id, "the archived contract's detail opens");
            report["archivedRewards"] = mc.RewardLines.ToArray();
            Shot("mc-mod-archived-selected.png");
            mc.ShowTab(Periapsis.Sim.Presentation.MissionControlTab.Available);
        });
        Wait(0.5);
        Do(() =>
        {
            pick = ExternalModules.Provider?.OfferedContracts().FirstOrDefault();
            Check(pick is not null, "a mod contract is offered");
            report["offeredRows"] = mc!.ModRowTexts.ToArray();
            Check(mc.ModRowTexts.Count > 0, "our mission control lists the mods' offers: " + mc.ModRowTexts.Count);
            var row = pick is null ? null : mc.ModRowButton(pick.Id);
            Check(row is not null, "the offer is a row of our own list (plan 2071)");
            Shot("mc-mod-offered.png");
            row?.EmitSignal(Godot.BaseButton.SignalName.Pressed); // the player's click on the row
        });
        Wait(0.5);
        Do(() =>
        {
            Check(pick is not null && mc!.SelectedModId == pick.Id, "the row shows the offer in the detail pane");
            report["offerRewards"] = mc!.RewardLines.ToArray();
            Check(mc.RewardLines.Count >= 2, "the offer's rewards are in the detail pane: " + mc.RewardLines.Count);
            Shot("mc-mod-selected.png");
            mc!.AcceptButton.EmitSignal(Godot.BaseButton.SignalName.Pressed); // the player's click on Accept
        });
        Wait(0.5);
        Do(() =>
        {
            var active = ExternalModules.Provider?.ActiveContracts() ?? System.Array.Empty<ExternalActiveContract>();
            var mine = active.FirstOrDefault(a => a.Id == pick?.Id);
            report["accepted"] = pick?.Title;
            report["active"] = active.Select(a => a.Title + ": " + string.Join("; ", a.Parameters.Select(p => p.Title + "=" + p.State))).ToArray();
            Check(mine is not null, "the accepted contract is active");
            Check(mine is { Parameters.Count: > 0 }, "its parameters are tracked");
            Check(ExternalModules.Provider?.OfferedContracts().All(o => o.Id != pick?.Id) == true, "it is no longer offered");
            mc!.ShowTab(Periapsis.Sim.Presentation.MissionControlTab.Active);
            if (mine is not null)
                System.IO.File.WriteAllText(RoundTripFile, System.Text.Json.JsonSerializer.Serialize(new RoundTripState(mine.Id, mine.Title,
                    mine.Parameters.Select(p => p.Title + "=" + p.State).ToArray())));
        });
        Wait(0.5);
        Do(() =>
        {
            report["activeRows"] = mc!.ModRowTexts.ToArray();
            Check(mc.ModRowTexts.Count >= 1, "the Active tab lists the mod contract: " + mc.ModRowTexts.Count);
            mc.SelectMod(pick?.Id ?? "");
        });
        Wait(0.5);
        Do(() =>
        {
            report["activeDetail"] = mc!.DetailLines.ToArray();
            Check(mc.DetailLines.Any(l => l.Contains("[ ]", System.StringComparison.Ordinal) || l.Contains("[x]", System.StringComparison.Ordinal)), "its detail lists the parameters");
            Shot("mc-mod-active.png");
            mc.Toggle(false);
        });
        // A scene change writes the mods' scenarios into the game's folder (the editor and back, as a player would before quitting).
        OpenAndWait(CraftFacility.Vab);
        Do(() => Flight!.ActiveEditor!.TopBar.ReturnButton!.EmitSignal(Godot.BaseButton.SignalName.Pressed));
        Add(() => Flight is { HubActive: true } && _stepSeconds > 2.0);
        Do(() =>
        {
            if (ExternalModules.Provider is Periapsis.ModHost.Native.NativeModuleProvider native)
            {
                report["modErrorLines"] = native.ErrorLines;
                report["modLogGroups"] = native.Digest.Groups.Select(g => new { g.Count, g.Type, g.Site, g.ModFrame }).ToList();
            }
        });
    }

    /// <summary>The resume run: the game's mod contract is active again, with the same parameters, and listed in our mission control.</summary>
    private void AddRoundTripResumeScript()
    {
        var report = new System.Collections.Generic.Dictionary<string, object?>();
        _report["roundTripResume"] = report;
        Wait(3.0);
        MissionControlWindow? mc = null;
        RoundTripState? saved = null;
        Do(() =>
        {
            saved = System.IO.File.Exists(RoundTripFile) ? System.Text.Json.JsonSerializer.Deserialize<RoundTripState>(System.IO.File.ReadAllText(RoundTripFile)) : null;
            Check(saved is not null, "the play run's record is there: " + RoundTripFile);
            var active = ExternalModules.Provider?.ActiveContracts() ?? System.Array.Empty<ExternalActiveContract>();
            var back = active.FirstOrDefault(a => a.Id == saved?.Id);
            report["saved"] = saved;
            report["active"] = active.Select(a => a.Title + ": " + string.Join("; ", a.Parameters.Select(p => p.Title + "=" + p.State))).ToArray();
            Check(back is not null, "the accepted mod contract is active after the resume");
            Check(back?.Title == saved?.Title, "same title");
            Check(back is not null && saved is not null && back.Parameters.Select(p => p.Title + "=" + p.State).SequenceEqual(saved.Parameters), "same parameters and states");
            mc = Flight!.Hub!.View.OpenMissionControl(Flight.Session!, true);
            mc.ShowTab(Periapsis.Sim.Presentation.MissionControlTab.Active);
        });
        Wait(0.5);
        Do(() =>
        {
            report["activeRows"] = mc!.ModRowTexts.ToArray();
            Check(mc.ModRowTexts.Count >= 1, "the resumed game's Active tab lists it");
            Shot("mc-mod-resumed.png");
            if (ExternalModules.Provider is Periapsis.ModHost.Native.NativeModuleProvider native)
            {
                report["modErrorLines"] = native.ErrorLines;
                report["modLogGroups"] = native.Digest.Groups.Select(g => new { g.Count, g.Type, g.Site, g.ModFrame }).ToList();
                Check(native.Digest.Groups.Count == 0, "no mod exception after the resume: " + native.Digest.Total);
            }
        });
    }

    private sealed record RoundTripState(string Id, string Title, string[] Parameters);
}
