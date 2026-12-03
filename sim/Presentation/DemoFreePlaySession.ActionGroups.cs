// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Craft;
using Periapsis.Data.Parts;
using Periapsis.Sim.Craft;
using Periapsis.Sim.World;

namespace Periapsis.Sim.Presentation;

/// <summary>One part action assigned to a group (plan 375): the part, its name and the catalogued action.</summary>
public readonly record struct ActionGroupEntry(string PartInstanceId, string PartName, CatalogueAction Action);

/// <summary>What pressing a group did (plan 375): the state it now has, how many actions ran and one message for the player (refusals joined), or null.</summary>
public readonly record struct ActionGroupResult(ActionGroupFlags Group, bool State, int Ran, string? Message);

/// <summary>
/// Plan 375: action groups in flight. A vessel keeps a state (on or off and the time of the last change) for each of the seventeen groups
/// and each part's assignments (overrides over the catalogue's defaults). <see cref="TriggerActionGroup"/> is the one trigger: the keys 1 to 0,
/// Backspace, G, U, R, T and the HUD buttons all come through it. The [P] rules the original's files do not show live in that function and
/// nowhere else (see its remarks).
/// </summary>
public sealed partial class DemoFreePlaySession
{
    private bool _abortSaidNone;

    // ── Reading assignments ────────────────────────────────────────────────────────────

    private PartDefinition? DefinitionOf(string partName) =>
        partName is not null && _partCatalogueByName is not null && _partCatalogueByName.TryGetValue(partName, out var def) ? def : null;

    /// <summary>The overrides stored for one part of a vessel, or null for the defaults.</summary>
    public ActionAssignments? AssignmentsOf(int vesselIndex, string partInstanceId) =>
        vesselIndex >= 0 && vesselIndex < World.Vessels.Count && partInstanceId is not null
        && World.Vessels[vesselIndex].ActionAssignmentsByPart is { } map && map.TryGetValue(partInstanceId, out var a)
            ? a : null;

    /// <summary>The actions a part offers for assignment and the groups each is in now, in the part's module order.</summary>
    public IReadOnlyList<(CatalogueAction Action, ActionGroupFlags Groups)> PartActionGroups(int vesselIndex, string partInstanceId)
    {
        if (vesselIndex < 0 || vesselIndex >= World.Vessels.Count)
            return Array.Empty<(CatalogueAction, ActionGroupFlags)>();
        var entry = World.Vessels[vesselIndex];
        if (!TryFindPart(entry, partInstanceId, out var part) || DefinitionOf(part.PartName) is not { } def)
            return Array.Empty<(CatalogueAction, ActionGroupFlags)>();
        var assignments = AssignmentsOf(vesselIndex, partInstanceId);
        var list = new List<(CatalogueAction, ActionGroupFlags)>();
        foreach (var a in ActionCatalogue.For(def))
            list.Add((a, ActionCatalogue.Effective(a, assignments)));
        return list;
    }

    /// <summary>Every part action of a vessel that sits in <paramref name="group"/>, in part order.</summary>
    public IReadOnlyList<ActionGroupEntry> ActionGroupEntries(int vesselIndex, ActionGroupFlags group)
    {
        var list = new List<ActionGroupEntry>();
        if (vesselIndex < 0 || vesselIndex >= World.Vessels.Count || World.Vessels[vesselIndex].AssemblyParts is not { } parts)
            return list;
        var entry = World.Vessels[vesselIndex];
        foreach (var part in parts)
        {
            if (part.PartName is null || DefinitionOf(part.PartName) is not { } def)
                continue;
            ActionAssignments? assignments = null;
            entry.ActionAssignmentsByPart?.TryGetValue(part.PartInstanceId, out assignments);
            foreach (var a in ActionCatalogue.InGroup(def, assignments, group))
                if (!ReplacedByExternal(vesselIndex, part.PartInstanceId, a))
                    list.Add(new ActionGroupEntry(part.PartInstanceId, part.PartName, a));
        }
        list.AddRange(ExternalGroupEntries(vesselIndex, group)); // plan 1612: nothing without an external module provider
        return list;
    }

    /// <summary>Whether the controlled vessel has any action in a group.</summary>
    public bool HasActionGroupActions(ActionGroupFlags group) =>
        World.Vessels.Count > PrimaryVesselIndex && ActionGroupEntries(PrimaryVesselIndex, group).Count > 0;

    // ── Reading state ──────────────────────────────────────────────────────────────────

    /// <summary>
    /// The state of a group on the controlled vessel. SAS and RCS are the assist and thruster switches themselves, Brakes is the brake as
    /// applied (key held or latched), Gear and Light follow the parts (a leg moved by hand still shows right, plan 340); every other group is its
    /// stored latch. Never stored twice.
    /// </summary>
    public bool ActionGroupState(ActionGroupFlags group)
    {
        switch (group)
        {
            case ActionGroupFlags.SAS: return StabilityAssistEnabled;
            case ActionGroupFlags.RCS: return RcsEnabled;
            case ActionGroupFlags.Brakes: return BrakesApplied;
            case ActionGroupFlags.Gear when GearDown is { } down: return down;
            case ActionGroupFlags.Light when LightsOn is { } on: return on;
        }
        return World.Vessels.Count > PrimaryVesselIndex && World.Vessels[PrimaryVesselIndex].ActionGroups is { } stored && stored.IsOn(group);
    }

    /// <summary>The groups that are on, as a flag set (the HUD snapshot's mask).</summary>
    public ActionGroupFlags ActionGroupsOn()
    {
        var on = ActionGroupFlags.None;
        foreach (var g in ActionGroups.All)
            if (ActionGroupState(g))
                on |= g;
        return on;
    }

    // ── The trigger ────────────────────────────────────────────────────────────────────

    /// <summary>
    /// Press a group: flip its state, record the time, and run every action assigned to it on the controlled craft once, passing the new
    /// state. Refusals (a leg carrying load, no charge for a light) are collected and returned as one message. A group with no assigned
    /// action still flips (the HUD and the save see it), except Gear and Light, which say there is nothing to switch, and Abort, which says so once.
    /// </summary>
    /// <remarks>
    /// The rules the shipped files do not show ([P], plan 375), all here: (1) a toggle action flips its part, each by its own state, except
    /// Gear and Light, which switch together to one target (any leg up: lower all, else raise all; any light on: all off, else all on), the rule
    /// plan 340 settled for G and U; (2) the group latch never gates a toggle; (3) engine, parachute, panel and similar actions run only where
    /// the part can do it now and are skipped quietly otherwise; (4) a wheel brake brakes its own wheel only (plan 397, see <see cref="WheelBrakeParts"/>); an air brake
    /// still follows the vessel-wide brake input, so one in a group other than Brakes latches that brake with the group.
    /// </remarks>
    public ActionGroupResult TriggerActionGroup(ActionGroupFlags group)
    {
        if (World.Vessels.Count <= PrimaryVesselIndex || PrimaryKind != VesselKind.Craft)
            return new ActionGroupResult(group, false, 0, "no craft controlled");
        var vi = PrimaryVesselIndex;
        // Plan 429: a vessel without a connection takes no action group (partial control keeps the stability assist).
        if (ControlRefusal(group == ActionGroupFlags.SAS ? Periapsis.Sim.CommNet.ControlAction.Assist : Periapsis.Sim.CommNet.ControlAction.ActionGroup) is { } noControl)
            return new ActionGroupResult(group, ActionGroupState(group), 0, noControl);
        var entries = ActionGroupEntries(vi, group);
        var refusals = new List<string>();
        var ran = 0;

        // Gear and Light: nothing to switch is said and the state is left alone, as the keys did before groups.
        if (group == ActionGroupFlags.Gear && entries.All(e => e.Action.Kind != PartActionKind.GearToggle))
            return new ActionGroupResult(group, ActionGroupState(group), 0, Periapsis.Data.Localization.OwnText.Get("#PERI_ag_msg_no_legs"));
        if (group == ActionGroupFlags.Light && entries.All(e => e.Action.Kind != PartActionKind.Light))
            return new ActionGroupResult(group, ActionGroupState(group), 0, Periapsis.Data.Localization.OwnText.Get("#PERI_ag_msg_no_lights"));
        if (group == ActionGroupFlags.Abort)
        {
            if (entries.Count == 0)
            {
                var say = !_abortSaidNone;
                _abortSaidNone = true;
                return new ActionGroupResult(group, ActionGroupState(group), 0, say ? Periapsis.Data.Localization.OwnText.Get("#PERI_ag_msg_no_abort") : null);
            }
            _abortSaidNone = false;
        }

        // Plan 408: no pilot and no SAS part, no assist: the switch stays where it is and says why.
        if (group == ActionGroupFlags.SAS && !SasAvailable)
            return new ActionGroupResult(group, ActionGroupState(group), 0, Periapsis.Data.Localization.OwnText.Get("#PERI_hud_sas_refusal", SasRefusal ?? ""));

        bool newState;
        switch (group)
        {
            case ActionGroupFlags.SAS: newState = ToggleStabilityAssist(); break;
            case ActionGroupFlags.RCS: newState = ToggleRcs(); break;
            case ActionGroupFlags.Brakes: newState = ToggleBrakeLatch(); break;
            default: newState = !ActionGroupState(group); break;
        }

        // Collective kinds first (Gear, Light), then every other action in part order.
        var legIds = entries.Where(e => e.Action.Kind == PartActionKind.GearToggle).Select(e => e.PartInstanceId).Distinct().ToList();
        if (legIds.Count > 0)
        {
            var (lowering, refusal) = ToggleLegs(vi, legIds);
            if (refusal is not null)
                refusals.Add(refusal);
            else
            {
                ran += legIds.Count;
                newState = lowering;
            }
        }
        var lightIds = entries.Where(e => e.Action.Kind == PartActionKind.Light).Select(e => e.PartInstanceId).Distinct().ToList();
        if (lightIds.Count > 0)
        {
            var anyOn = lightIds.Any(id => IsLightOn(vi, id));
            foreach (var id in lightIds)
            {
                var err = SetLight(vi, id, !anyOn);
                if (err is null)
                    ran++;
                else
                    refusals.Add(err);
            }
            if (refusals.Count == 0)
                newState = !anyOn;
        }
        // A decoupler or an undock splits the craft, so it runs after everything else (an escape tower shuts its engine, then lets go).
        foreach (var e in entries.OrderBy(x => x.Action.Kind is PartActionKind.Decouple or PartActionKind.Undock ? 1 : 0))
        {
            switch (e.Action.Kind)
            {
                case PartActionKind.GearToggle:
                case PartActionKind.Light:
                    continue;
                case PartActionKind.WheelBrake:
                    // Plan 397: a wheel brake in another group brakes that wheel alone while the group is on (WheelBrakeParts); no vessel-wide latch.
                    if (group != ActionGroupFlags.Brakes)
                        ran++;
                    continue;
                case PartActionKind.AirBrake:
                    if (group != ActionGroupFlags.Brakes)
                    {
                        BrakeLatched = newState;
                        ran++;
                    }
                    continue;
            }
            // A cut or a decoupler can have split the vessel: only parts still on the controlled one run.
            if (World.Vessels.Count <= PrimaryVesselIndex || !HasPart(World.Vessels[PrimaryVesselIndex], e.PartInstanceId))
                continue;
            var err = e.Action.Kind == PartActionKind.External ? RunExternalGroupAction(PrimaryVesselIndex, e, newState) : RunCatalogueAction(PrimaryVesselIndex, e);
            if (err is null)
                ran++;
            else
                refusals.Add(err);
        }

        RecordActionGroup(group, newState);
        var message = refusals.Count > 0
            ? (group == ActionGroupFlags.Gear ? "Gear" : group == ActionGroupFlags.Light ? "Lights" : ActionGroups.Label(group)) + ": " + string.Join("; ", refusals.Distinct())
            : null;
        return new ActionGroupResult(group, newState, ran, message);
    }

    private IReadOnlyDictionary<string, ActionAssignments>? _brakeWheelsFor;
    private List<(string PartId, ActionGroupFlags Groups)> _brakeWheels = new();

    /// <summary>
    /// Plan 397: the wheels that brake now, per wheel, once any part carries an assignment; null (every wheel follows the brake input) when none does.
    /// A wheel brakes with the Brakes group (key B, latch, button) when its brake action is in it, and with any other group it was put in while that group is on.
    /// </summary>
    private ISet<string>? WheelBrakeParts()
    {
        if (World.Vessels.Count <= PrimaryVesselIndex)
            return null;
        var entry = World.Vessels[PrimaryVesselIndex];
        var map = entry.ActionAssignmentsByPart;
        if (map is null || entry.AssemblyParts is not { } parts)
            return null;
        if (!ReferenceEquals(map, _brakeWheelsFor))
        {
            _brakeWheelsFor = map;
            _brakeWheels = new List<(string, ActionGroupFlags)>();
            foreach (var part in parts)
            {
                if (part.PartName is null || DefinitionOf(part.PartName) is not { } def)
                    continue;
                map.TryGetValue(part.PartInstanceId, out var assignments);
                foreach (var a in ActionCatalogue.For(def))
                    if (a.Kind == PartActionKind.WheelBrake)
                        _brakeWheels.Add((part.PartInstanceId, ActionCatalogue.Effective(a, assignments)));
            }
        }
        var braked = new HashSet<string>(StringComparer.Ordinal);
        var applied = BrakesApplied;
        var stored = entry.ActionGroups;
        foreach (var (id, groups) in _brakeWheels)
        {
            if (applied && (groups & ActionGroupFlags.Brakes) != 0)
            {
                braked.Add(id);
                continue;
            }
            foreach (var g in ActionGroups.All)
                if (g != ActionGroupFlags.Brakes && (groups & g) != 0 && stored is not null && stored.IsOn(g))
                {
                    braked.Add(id);
                    break;
                }
        }
        return braked;
    }

    /// <summary>Store a group's state and the time on the controlled vessel's record (SAS, RCS, Gear, Light and Brakes are read live; the record keeps what a save writes).</summary>
    private void RecordActionGroup(ActionGroupFlags group, bool on)
    {
        if (World.Vessels.Count <= PrimaryVesselIndex)
            return;
        var states = World.Vessels[PrimaryVesselIndex].ActionGroups ?? ActionGroupStates.AllOff;
        World.SetActionGroups(PrimaryVesselIndex, states.With(group, on, World.UniversalTime));
    }

    /// <summary>A stage fired: the original's Stage group flips with every press, so a saved vessel carries the field (plan 375).</summary>
    private void NoteStageFired()
    {
        if (World.Vessels.Count <= PrimaryVesselIndex)
            return;
        var states = World.Vessels[PrimaryVesselIndex].ActionGroups ?? ActionGroupStates.AllOff;
        World.SetActionGroups(PrimaryVesselIndex, states.With(ActionGroupFlags.Stage, !states.IsOn(ActionGroupFlags.Stage), World.UniversalTime));
    }

    /// <summary>Run one catalogued action on its part through the part window's own code. Null when it ran or the part cannot do it now.</summary>
    private string? RunCatalogueAction(int vesselIndex, ActionGroupEntry e)
    {
        var offered = GetAvailableActions(vesselIndex, e.PartInstanceId);
        foreach (var id in ActionIdsFor(e.Action))
        {
            foreach (var pa in offered)
            {
                if (!string.Equals(pa.ActionId, id, StringComparison.Ordinal))
                    continue;
                return pa.Enabled ? ExecuteAction(vesselIndex, e.PartInstanceId, id) : null;
            }
        }
        return null;
    }

    /// <summary>The part-window action ids a catalogued action may stand for, in the order tried (the first one the part offers now is run).</summary>
    private static string[] ActionIdsFor(CatalogueAction a) => a.Kind switch
    {
        PartActionKind.EngineActivate => new[] { ActionActivatePart },
        PartActionKind.EngineShutdown => new[] { ActionShutdownEngine },
        PartActionKind.EngineToggle => new[] { ActionShutdownEngine, ActionActivatePart },
        PartActionKind.EngineMode => new[] { ActionToggleEngineMode },
        PartActionKind.Decouple => new[] { ActionDecoupleHere },
        PartActionKind.ParachuteDeploy => new[] { ActionParachuteDeploy },
        PartActionKind.ParachuteCut => new[] { ActionParachuteCut },
        PartActionKind.DeployToggle => new[] { ActionDeployPanel, ActionRetractPanel, ActionDeployAntenna, ActionRetractAntenna, ActionDeployRadiator, ActionRetractRadiator },
        PartActionKind.DeployExtend => new[] { ActionDeployPanel, ActionDeployAntenna, ActionDeployRadiator },
        PartActionKind.DeployRetract => new[] { ActionRetractPanel, ActionRetractAntenna, ActionRetractRadiator },
        PartActionKind.AnimationToggle => new[] { ActionToggleAnimation },
        PartActionKind.LadderToggle => new[] { ActionExtendLadder, ActionRetractLadder },
        PartActionKind.DrillDeployToggle => new[] { ActionDeployDrill, ActionRetractDrill },
        PartActionKind.ConverterToggle => a.Key.Ordinal == 0
            ? new[] { ActionToggleConverter, ActionToggleConverterPrefix + "0" }
            : new[] { ActionToggleConverterPrefix + a.Key.Ordinal.ToString(System.Globalization.CultureInfo.InvariantCulture) },
        PartActionKind.HibernateToggle => new[] { ActionToggleHibernation },
        PartActionKind.Undock => new[] { ActionUndockHere },
        PartActionKind.ExperimentRun => new[] { ActionScienceRunPrefix + a.Key.Ordinal.ToString(System.Globalization.CultureInfo.InvariantCulture) },
        PartActionKind.ExperimentReset => new[] { ActionScienceResetPrefix + a.Key.Ordinal.ToString(System.Globalization.CultureInfo.InvariantCulture) },
        PartActionKind.ContainerCollectAll => new[] { ActionScienceContainerCollect },
        PartActionKind.ServoMoveToTarget => new[] { ActionServoMoveToTarget },
        PartActionKind.ServoToggleLock => new[] { ActionServoToggleLock },
        PartActionKind.ServoToggleMotor => new[] { ActionServoToggleMotor },
        PartActionKind.ServoIncrement => new[] { ActionServoIncrement },
        PartActionKind.ServoDecrement => new[] { ActionServoDecrement },
        PartActionKind.ServoReverse => new[] { ActionServoReverse },
        PartActionKind.RotorPitchUp => new[] { ActionRotorPitchUp },
        PartActionKind.RotorPitchDown => new[] { ActionRotorPitchDown },
        PartActionKind.KalToggle => new[] { ActionKalToggle },
        PartActionKind.KalToggleLoopMode => new[] { ActionKalToggleLoopMode },
        PartActionKind.KalToggleDirection => new[] { ActionKalToggleDirection },
        PartActionKind.KalPlay => new[] { ActionKalPlay },
        PartActionKind.KalStop => new[] { ActionKalStop },
        PartActionKind.KalPlayForward => new[] { ActionKalPlayForward },
        PartActionKind.KalPlayReverse => new[] { ActionKalPlayReverse },
        PartActionKind.KalLoopOnce => new[] { ActionKalLoopOnce },
        PartActionKind.KalLoopRepeat => new[] { ActionKalLoopRepeat },
        PartActionKind.KalLoopPingPong => new[] { ActionKalLoopPingPong },
        PartActionKind.KalSpeedZero => new[] { ActionKalSpeedZero },
        PartActionKind.KalSpeedFull => new[] { ActionKalSpeedFull },
        PartActionKind.ModuleBehaviour => new[] { ActionModulePrefix + a.Key.Module + ":" + a.Key.Action },
        _ => Array.Empty<string>(),
    };

    // ── Persistence ────────────────────────────────────────────────────────────────────

    /// <summary>Plan 375: put the live group switches (SAS, RCS, Brakes, Gear, Light) onto the primary vessel's record so a save writes them.</summary>
    private void SyncActionGroupsToWorld()
    {
        if (World.Vessels.Count <= PrimaryVesselIndex || PrimaryKind != VesselKind.Craft)
            return;
        var states = World.Vessels[PrimaryVesselIndex].ActionGroups ?? ActionGroupStates.AllOff;
        foreach (var g in new[] { ActionGroupFlags.SAS, ActionGroupFlags.RCS, ActionGroupFlags.Brakes, ActionGroupFlags.Gear, ActionGroupFlags.Light })
        {
            var live = ActionGroupState(g);
            if (states.IsOn(g) != live)
                states = states.With(g, live, states.TimeOf(g));
        }
        World.SetActionGroups(PrimaryVesselIndex, states);
    }

    /// <summary>
    /// Plan 375: a loaded save that carries the original's <c>ACTIONGROUPS</c> node restores the switches the sim keeps itself, SAS, RCS and the brake
    /// latch (the original's behaviour, applied to a loaded save only, never to a fresh launch). A record with no node changes nothing. Called by the resume path (<c>FlightResume</c>), not by every change of control, whose record may be older than the live switches.
    /// </summary>
    public void RestoreActionGroupSwitches()
    {
        if (World.Vessels.Count <= PrimaryVesselIndex || World.Vessels[PrimaryVesselIndex].Kind != VesselKind.Craft
            || World.Vessels[PrimaryVesselIndex].ActionGroups is not { } stored)
            return;
        StabilityAssistEnabled = stored.IsOn(ActionGroupFlags.SAS);
        RcsEnabled = stored.IsOn(ActionGroupFlags.RCS);
        BrakeLatched = stored.IsOn(ActionGroupFlags.Brakes);
    }

    /// <summary>Plan 375: read a craft's assignments onto a new vessel's record (a spawn from a craft file).</summary>
    private static void ApplyCraftActionAssignments(Periapsis.Sim.World.World world, int vesselIndex, CraftDocument craft, IReadOnlyDictionary<string, PartDefinition> catalogue)
    {
        var assignments = CraftActionGroups.Read(craft, catalogue, out _);
        if (assignments.Count > 0)
            world.SetActionAssignments(vesselIndex, assignments);
    }

    /// <summary>
    /// Plan 375: a part's group labels for the part window, one line per assigned action: "Toggle light: Light, Custom 02". Empty when
    /// the part has no assigned action. Flight only reads; assigning is the editor's.
    /// </summary>
    public IReadOnlyList<string> PartGroupLines(int vesselIndex, string partInstanceId)
    {
        var lines = new List<string>();
        foreach (var (action, groups) in PartActionGroups(vesselIndex, partInstanceId))
            if (groups != ActionGroupFlags.None)
                lines.Add(action.Label + ": " + ActionGroups.Labels(groups));
        return lines;
    }
}
