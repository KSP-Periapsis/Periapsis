// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using Txt = Periapsis.Data.Localization.OwnText;
using Periapsis.Data.Parts;
using Periapsis.Sim.CommNet;
using Periapsis.Sim.Math;
using Periapsis.Sim.Messages;
using Periapsis.Sim.World;

namespace Periapsis.Sim.Presentation;

/// <summary>What the signal indicator of the HUD shows (commnet step 07); see <see cref="DemoFreePlaySession.CommNetHud"/>.</summary>
/// <param name="Enabled">The network is on (off: the indicator is not drawn).</param>
/// <param name="Connected">The active vessel has a home connection.</param>
/// <param name="Strength">The path's signal strength, 0 to 1 (0 when not connected).</param>
/// <param name="Bars">Lit bars, 0 for no signal.</param>
/// <param name="BarCount">Bars in the indicator.</param>
/// <param name="Control">The active vessel's control state.</param>
/// <param name="Summary">"signal 62 %, path via Relay 3" or "no connection (blocked by Body)".</param>
/// <param name="PathText">The path as a tooltip line ("Probe -> Relay -> Station").</param>
public readonly record struct CommNetHudState(bool Enabled, bool Connected, double Strength, int Bars, int BarCount, ControlState Control, string Summary, string PathText)
{
    /// <summary>The indicator is not shown: the network is off.</summary>
    public static CommNetHudState Off { get; } = new(false, true, 1.0, 0, 0, ControlState.Full, "", "");
}

/// <summary>
/// Commnet step 05 in the session (plan 429): which vessels are controllable. The rule is <see cref="ControlRules"/>; this file supplies its three facts (the network option, whether a
/// command part has its minimum crew aboard, the stable connected flag of the <see cref="ConnectionWatcher"/>), applies the state to the commands the player gives the active vessel,
/// and posts the loss and regain of a connection. With the network off every vessel is <see cref="ControlState.Full"/> and nothing here changes the game.
/// </summary>
public sealed partial class DemoFreePlaySession
{
    private double? _commNetHeldThrottle;

    /// <summary>Raised when a vessel's stable connected state flips (it is not raised for a vessel's first sight, nor for an unstable flicker): the hook for contracts and the HUD.</summary>
    public event Action<ConnectionChange>? ConnectionChanged;

    /// <summary>
    /// Whether vessel <paramref name="vesselIndex"/> counts as crewed for the network: a person outside always does; a craft does when a command part whose <c>minimumCrew</c> is above zero
    /// has that many people aboard. A probe core states 0, so a probe is never crewed, whoever rides in a cabin beside it.
    /// </summary>
    public bool IsCrewedForControl(int vesselIndex)
    {
        if (vesselIndex < 0 || vesselIndex >= World.Vessels.Count)
            return true;
        var entry = World.Vessels[vesselIndex];
        if (entry.Kind != VesselKind.Craft)
            return true;
        if (entry.Crew is not { Count: > 0 } crew || entry.AssemblyParts is not { } parts)
            return false;
        foreach (var part in parts)
        {
            if (part.PartName is not { } name || !crew.TryGetValue(part.PartInstanceId, out var seated) || seated.Count == 0 || DefinitionOf(name) is not { } def)
                continue;
            // Plan 640: a tourist is a passenger, not crew: only the others seated count towards a command module's minimum crew.
            var operating = seated.Count(n => Roster.Find(n) is not { Role: Periapsis.Sim.Crew.CrewRole.Tourist });
            if (CommandModuleData.MinimumCrew(def) is { } minimum && minimum > 0 && operating >= minimum)
                return true;
        }
        return false;
    }

    /// <summary>The control state of vessel <paramref name="vesselIndex"/>: full when the network is off, a crew runs it or it is connected (held over the hysteresis); else partial or none by the option.</summary>
    public ControlState ControlStateOf(int vesselIndex)
    {
        if (!CommNetEnabled)
            return ControlState.Full;
        RefreshCommNet();
        var connected = _commNetWatcher.IsConnected(CommNetNodeId(vesselIndex));
        return ControlRules.Evaluate(true, IsCrewedForControl(vesselIndex), connected, _difficulty.CommNet.RequireSignalForControl);
    }

    /// <summary>The control state of the active vessel.</summary>
    public ControlState PrimaryControlState => World.Vessels.Count <= PrimaryVesselIndex ? ControlState.Full : ControlStateOf(PrimaryVesselIndex);

    /// <summary>Null when the active vessel accepts a command of <paramref name="action"/>, else why not (the text a head shows).</summary>
    public string? ControlRefusal(ControlAction action) =>
        HasLostCommand ? NoCommandNoControlMessage : ControlRules.Refusal(PrimaryControlState, action); // plan 727

    /// <summary>
    /// Applies the control state to this step's controls (called from <see cref="ApplyControlAuthority"/> while the vessel has power): with partial control the throttle, staging, translation
    /// and wheel steering are ignored; with none every pilot input is. An engine that is burning keeps burning (the throttle holds where the last full-control step left it), the stability
    /// assist keeps holding its attitude, and warp and the map are not touched.
    /// </summary>
    private void ApplyCommNetControl()
    {
        var state = PrimaryControlState;
        if (state == ControlState.Full)
        {
            _commNetHeldThrottle = _controls.Throttle;
            return;
        }
        if (_controls.StageRequested)
            PostControlMessage(ControlRules.Refusal(state, ControlAction.Stage)!);
        var held = _commNetHeldThrottle ?? 0.0;
        if (state == ControlState.Partial)
        {
            // Plan 444: partial control takes a throttle of zero or full only. An unchanged throttle stays where the last full-control step left it (a burn at 60 % keeps 60 % until the
            // pilot asks for full or cut); any other value is snapped.
            held = System.Math.Abs(_controls.Throttle - held) < 1e-9 ? held : ControlRules.PartialThrottle(_controls.Throttle);
            _commNetHeldThrottle = held;
        }
        var keepAttitude = ControlRules.Allows(state, ControlAction.Attitude);
        _controls = _controls with
        {
            Throttle = held,
            PitchRate = keepAttitude ? _controls.PitchRate : 0,
            YawRate = keepAttitude ? _controls.YawRate : 0,
            RollRate = keepAttitude ? _controls.RollRate : 0,
            TranslateRight = 0,
            TranslateUp = 0,
            TranslateForward = 0,
            StageRequested = false,
            WheelSteer = 0,
            Brake = state == ControlState.None ? 0 : _controls.Brake,
        };
    }

    /// <summary>
    /// Null when the active vessel can create and delete manoeuvre nodes, else why not (plan 444, the wiki's rules): partial control and none take every node, and a crewed vessel with
    /// no connection needs a pilot aboard.
    /// </summary>
    public string? ManeuverControlRefusal()
    {
        if (!CommNetEnabled || World.Vessels.Count <= PrimaryVesselIndex || World.Vessels[PrimaryVesselIndex].Kind != VesselKind.Craft)
            return null;
        var index = PrimaryVesselIndex;
        var crewed = IsCrewedForControl(index);
        var connected = _commNetWatcher.IsConnected(CommNetNodeId(index));
        return ControlRules.NodeRefusal(ControlStateOf(index), true, crewed, connected, crewed && HasPilotAboard(index));
    }

    private bool HasPilotAboard(int vesselIndex)
    {
        if (World.Vessels[vesselIndex].Crew is not { } aboard)
            return false;
        foreach (var names in aboard.Values)
            foreach (var name in names)
                if (Roster.Find(name) is { Role: Periapsis.Sim.Crew.CrewRole.Pilot })
                    return true;
        return false;
    }

    private void PostConnectionChanges(IReadOnlyList<ConnectionChange> changes)
    {
        if (changes.Count == 0)
            return;
        var primaryId = World.Vessels.Count > PrimaryVesselIndex ? CommNetNodeId(PrimaryVesselIndex) : null;
        foreach (var change in changes)
        {
            ConnectionChanged?.Invoke(change);
            if (change.NodeId != primaryId)
                continue;
            if (change.Connected)
            {
                PostMessage(MessageCategory.Vessel, MessageSeverity.Good, Txt.Get("#PERI_msg_signal_regained", change.Name), Txt.Get("#PERI_msg_signal_regained_text"));
            }
            else
            {
                var state = PrimaryControlState;
                var what = state == ControlState.None ? Txt.Get("#PERI_msg_ctl_none") : state == ControlState.Partial ? Txt.Get("#PERI_msg_ctl_partial") : Txt.Get("#PERI_msg_ctl_crew");
                PostMessage(MessageCategory.Vessel, MessageSeverity.Warning, Txt.Get("#PERI_msg_signal_lost", change.Name), what);
            }
        }
    }

    /// <summary>
    /// The signal indicator's state for the active vessel (commnet step 07): off with the network off or a person controlled; else the bars, the strength, the control state and the path text.
    /// </summary>
    public CommNetHudState CommNetHud()
    {
        if (!CommNetEnabled || World.Vessels.Count <= PrimaryVesselIndex || PrimaryKind != VesselKind.Craft)
            return CommNetHudState.Off;
        var solution = CommNetNow();
        var id = CommNetNodeId(PrimaryVesselIndex);
        var connection = solution.Of(id);
        var tuning = CommNetTuning.Current;
        var connected = connection is { Connected: true };
        var strength = connection?.SignalStrength ?? 0.0;
        return new CommNetHudState(true, connected, strength, SignalDisplay.Bars(strength, connected, tuning), tuning.SignalBars, PrimaryControlState,
            connection is null ? "no antenna" : _plasmaBlackout ? "no connection: " + PlasmaBlackoutRules.Reason : NetworkOverlayModel.Summarise(solution, id), connection is null ? "" : solution.DescribePath(id));
    }

    /// <summary>
    /// What the map draws of the network (commnet step 07): the links by mode, their strength bands and the active vessel's path, from the current solve with every end at its live position
    /// (the solve is up to a game second old; a vessel in orbit moves kilometres in that time). Empty with the network off or the mode off. A station's body and centre are in it so the head
    /// can hide a station on the far side of its body. The model is rebuilt only when the solve, the mode or the active vessel changes.
    /// </summary>
    public NetworkOverlayModel NetworkOverlayNow(NetworkOverlayMode mode)
    {
        if (!CommNetEnabled || mode == NetworkOverlayMode.Off)
            return NetworkOverlayModel.Empty;
        var solution = CommNetNow();
        var active = World.Vessels.Count > PrimaryVesselIndex && PrimaryKind == VesselKind.Craft ? CommNetNodeId(PrimaryVesselIndex) : null;
        if (_overlayBase is null || !ReferenceEquals(solution, _overlaySolution) || mode != _overlayMode || active != _overlayActive)
        {
            Dictionary<string, (int, Vec3)>? stations = null;
            foreach (var station in GroundStations.Active(_difficulty.CommNet.ExtraGroundStations))
            {
                if (!World.BodyPositions.TryGetValue(station.BodyId, out var centre))
                    continue;
                stations ??= new Dictionary<string, (int, Vec3)>(StringComparer.Ordinal);
                stations["station-" + station.Id] = (station.BodyId, centre);
            }
            _overlayBase = NetworkOverlayModel.Build(solution, active, mode, stations);
            _overlaySolution = solution;
            _overlayMode = mode;
            _overlayActive = active;
        }
        var ut = World.UniversalTime;
        return _overlayBase.Reposition(id => LiveCommNetPosition(id, ut), bodyId => World.BodyPositions.TryGetValue(bodyId, out var c) ? c : null);
    }

    private NetworkOverlayModel? _overlayBase;
    private CommNetSolution? _overlaySolution;
    private NetworkOverlayMode _overlayMode;
    private string? _overlayActive;

    /// <summary>A node's position in the world's common frame now: a vessel from its live state, a station turned with its body; null for an id that is neither.</summary>
    private Vec3? LiveCommNetPosition(string nodeId, double ut)
    {
        if (nodeId.StartsWith("vessel-", StringComparison.Ordinal) && int.TryParse(nodeId.AsSpan(7), NumberStyles.Integer, CultureInfo.InvariantCulture, out var index)
            && index >= 0 && index < World.Vessels.Count)
            return TryCommNetPosition(index, out var position) ? position : null;
        if (nodeId.StartsWith("station-", StringComparison.Ordinal))
        {
            foreach (var station in GroundStations.Stations)
            {
                if (!string.Equals("station-" + station.Id, nodeId, StringComparison.Ordinal))
                    continue;
                var body = World.Bodies.FirstOrDefault(b => b.Id == station.BodyId);
                if (body.EquatorialRadius is not null && World.BodyPositions.TryGetValue(body.Id, out var centre))
                    return centre + station.InertialPosition(body, ut);
            }
        }
        return null;
    }

    /// <summary>The percent text of a strength ("62 %"), the one format the overlay and the indicator share.</summary>
    public static string SignalPercent(double strength) => (System.Math.Clamp(strength, 0.0, 1.0) * 100.0).ToString("F0", CultureInfo.InvariantCulture) + " %";
}
