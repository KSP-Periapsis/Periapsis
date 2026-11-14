// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Txt = Periapsis.Data.Localization.OwnText;
using Periapsis.Sim.Alarms;
using Periapsis.Sim.Messages;
using Periapsis.Sim.Orbit;
using Periapsis.Sim.Vessel;

namespace Periapsis.Sim.Presentation;

/// <summary>
/// Plan 1391: the alarm clock in the session. The game's <see cref="AlarmClock"/> is kept per game by the head (<c>GameFolder.ReadAlarms</c>, handed in with <see cref="UseAlarmClock"/>); the session advances it
/// with the universal time (<see cref="TickAlarms"/>, from <see cref="Step"/>, so it runs in flight, the map, the tracking station and the space centre alike), cuts the warp before an alarm
/// (<see cref="ClampWarpRate"/>), and posts what fires. Alarms are for any vessel of the world, not only the controlled one.
/// </summary>
public sealed partial class DemoFreePlaySession
{
    /// <summary>The game's alarm clock (plan 1391).</summary>
    public AlarmClock Alarms { get; private set; } = new();

    /// <summary>Makes <paramref name="clock"/> the session's clock (the head keeps one per game, shared by every window and written to the game's folder). Alarms already set on the session's own clock are carried over.</summary>
    public void UseAlarmClock(AlarmClock clock)
    {
        if (ReferenceEquals(clock, Alarms))
            return;
        foreach (var alarm in Alarms.Alarms)
            clock.Add(alarm.Clone());
        Alarms = clock;
    }

    private readonly List<Alarm> _firedAlarms = new();
    private bool _warpKillRequested;
    private long _alarmPredictWallMs;

    /// <summary>The title of the message an alarm posts.</summary>
    public static string AlarmMessageTitlePrefix => Txt.Get("#PERI_al_prefix") + " ";

    /// <summary>The alarms that fired since the last call, in time order (a copy each; the list is emptied). The head plays the sound and shows them.</summary>
    public IReadOnlyList<Alarm> TakeFiredAlarms()
    {
        if (_firedAlarms.Count == 0)
            return Array.Empty<Alarm>();
        var taken = _firedAlarms.ToArray();
        _firedAlarms.Clear();
        return taken;
    }

    /// <summary>True once after an alarm that kills the warp fired: the head puts its own warp rate back to 1x (the flight's rate, the space centre's and the station's each keep their own).</summary>
    public bool TakeWarpKillRequest()
    {
        var asked = _warpKillRequested;
        _warpKillRequested = false;
        return asked;
    }

    /// <summary>The warp rate the alarms leave of <paramref name="rate"/> (for a head that keeps a warp the session does not clamp each frame: the space centre and the tracking station).</summary>
    public double AlarmLimitedRate(double rate) => Alarms.LimitWarpRate(rate, World.UniversalTime);

    /// <summary>The seconds of a step the alarms leave of <paramref name="seconds"/> (a skip to a time must not pass an alarm).</summary>
    public double AlarmLimitedStep(double seconds) => Alarms.LimitStepSeconds(seconds, World.UniversalTime);

    private void TickAlarms()
    {
        var now = World.UniversalTime;
        RepredictAlarms(now);
        if (!Alarms.AnyDue(now))
            return;
        foreach (var alarm in Alarms.Fire(now))
            OnAlarmFired(alarm);
    }

    private void OnAlarmFired(Alarm alarm)
    {
        _firedAlarms.Add(alarm);
        if (alarm.ActionWarp == AlarmWarpAction.KillWarp)
            _warpKillRequested = true;
        if (!alarm.ActionMessage)
            return;
        var when = alarm.EventOffset > 0.5
            ? AlarmTexts.EventIn(alarm.EventOffset, DateText(alarm.EventUt))
            : DateText(alarm.Ut);
        var vessel = VesselNameOfAlarm(alarm);
        var body = (vessel is null ? "" : vessel + ". ") + when + (alarm.Description.Length > 0 ? "\n" + alarm.Description : "");
        PostMessage(MessageCategory.General, MessageSeverity.Warning, AlarmMessageTitlePrefix + alarm.Title, body, toast: true);
    }

    // ---- vessels ---------------------------------------------------------------------------------------------------------------------

    /// <summary>The id an alarm keeps for vessel <paramref name="index"/> (its <c>pid</c>), or null for no such vessel.</summary>
    public string? AlarmVesselId(int index) => index >= 0 && index < World.Vessels.Count ? World.Vessels[index].Pid : null;

    /// <summary>The index of the vessel an alarm is about, or -1 when it has none or the vessel is gone.</summary>
    public int AlarmVesselIndex(Alarm alarm)
    {
        if (string.IsNullOrEmpty(alarm.VesselId))
            return -1;
        for (var i = 0; i < World.Vessels.Count; i++)
        {
            if (string.Equals(World.Vessels[i].Pid, alarm.VesselId, StringComparison.Ordinal))
                return i;
        }
        return -1;
    }

    /// <summary>The name of the vessel an alarm is about, or null.</summary>
    public string? VesselNameOfAlarm(Alarm alarm) => AlarmVesselIndex(alarm) is var i and >= 0 ? World.Vessels[i].Vessel.Name : null;

    /// <summary>Why the head cannot take control of the vessel an alarm is about (null when it can; the alarm has no vessel or it is gone: a reason too).</summary>
    /// <param name="alarm">The alarm.</param>
    /// <param name="outsideFlight">
    /// Plan 1654: the window is at the space centre or the tracking station. No craft is flown there, and Switch is how the player goes to that craft's flight: the last flown
    /// vessel is still the primary, so it is not "already controlled". (The session's <see cref="Frozen"/> cannot tell: the hub's clock unfreezes it for the step an alarm fires in.)
    /// </param>
    public string? AlarmSwitchRefusal(Alarm alarm, bool outsideFlight = false)
    {
        var index = AlarmVesselIndex(alarm);
        if (index < 0)
            return Txt.Get(string.IsNullOrEmpty(alarm.VesselId) ? "#PERI_al_no_vessel_reason" : "#PERI_al_vessel_gone");
        if (index == PrimaryVesselIndex)
            return outsideFlight ? null : Txt.Get("#PERI_al_controlled");
        return SwitchRefusal(index);
    }

    /// <summary>Plan 1566: why the clock cannot be warped to <paramref name="alarm"/> now (null when it can): it already fired, it is due, or the craft kept in the session bars rails warp.</summary>
    public string? AlarmWarpRefusal(Alarm alarm)
    {
        if (alarm.Triggered)
            return Txt.Get("#PERI_al_fired");
        if (alarm.Ut <= World.UniversalTime + 0.01)
            return Txt.Get("#PERI_al_due");
        return CanWarpOnRails() ? null : Txt.Get("#PERI_al_no_warp");
    }

    private RailsVessel? AlarmRails(int index) =>
        index == PrimaryVesselIndex ? PrimaryRailsNow() : index > PrimaryVesselIndex && index < World.Vessels.Count ? World.Vessels[index].Vessel : null;

    private string AlarmBodyName(int id)
    {
        foreach (var body in World.Bodies)
        {
            if (body.Id == id)
                return string.IsNullOrEmpty(body.Name) ? Txt.Get("#PERI_al_body", id.ToString(System.Globalization.CultureInfo.InvariantCulture)) : body.Name!;
        }
        return Txt.Get("#PERI_al_body", id.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    // ---- making alarms ---------------------------------------------------------------------------------------------------------------

    /// <summary>A manual alarm <paramref name="secondsFromNow"/> ahead (the original's raw alarm), optionally about a vessel.</summary>
    public Alarm AddManualAlarm(string title, double secondsFromNow, int vesselIndex = -1) =>
        Alarms.AddRaw(string.IsNullOrWhiteSpace(title) ? Txt.Get("#PERI_al_default") : title.Trim(), World.UniversalTime + System.Math.Max(0.0, secondsFromNow), AlarmVesselId(vesselIndex));

    /// <summary>
    /// An alarm for manoeuvre node <paramref name="nodeIndex"/> of the plan (the controlled vessel's), <paramref name="marginSeconds"/> before the node, or before the burn's start with
    /// <paramref name="useBurnTimeMargin"/> (the node's time less half the burn, <see cref="ManoeuvreBurnStartUt"/>). Null with the reason when there is no such node.
    /// </summary>
    public Alarm? AddManoeuvreAlarm(int nodeIndex, double marginSeconds, bool useBurnTimeMargin, out string? reason)
    {
        reason = null;
        if (nodeIndex < 0 || nodeIndex >= ManoeuvrePlan.Count || World.Vessels.Count <= PrimaryVesselIndex)
        {
            reason = Txt.Get("#PERI_al_no_node");
            return null;
        }
        var node = ManoeuvrePlan.Nodes[nodeIndex];
        var vessel = World.Vessels[PrimaryVesselIndex].Vessel.Name;
        var margin = System.Math.Max(0.0, marginSeconds);
        var burnStart = ManoeuvreBurnStartUt(node);
        var title = Txt.Get("#PERI_al_manoeuvre", string.IsNullOrWhiteSpace(vessel) ? Txt.Get("#PERI_al_vessel") : vessel);
        return Alarms.AddManeuver(title, node.UniversalTime, burnStart, margin, useBurnTimeMargin, AlarmVesselId(PrimaryVesselIndex),
            AlarmTexts.ManeuverDescription(node.DeltaVPrograde, node.DeltaVNormal, node.DeltaVRadial));
    }

    /// <summary>The next sphere-of-influence crossing on the predicted path of vessel <paramref name="index"/>, or null (a closed orbit, a landed vessel).</summary>
    public SoiCrossing? PredictedSoiCrossing(int index)
    {
        if (AlarmRails(index) is not { } rails)
            return null;
        try
        {
            var path = ForwardOrbitPath.Sample(rails, World.Bodies, World.BodyPositions, World.BodyVelocities, World.UniversalTime, 180,
                World.Bodies.FirstOrDefault(b => b.Id == rails.DominantBodyId).EquatorialRadius ?? 0.0);
            return AlarmEvents.NextSoiCrossing(path, World.Bodies, rails.DominantBodyId, World.UniversalTime);
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    /// <summary>The next apoapsis or periapsis of vessel <paramref name="index"/>, or null (an open or circular orbit).</summary>
    public double? PredictedApsisUt(int index, bool apoapsis)
    {
        if (AlarmRails(index) is not { } rails)
            return null;
        foreach (var body in World.Bodies)
        {
            if (body.Id != rails.DominantBodyId)
                continue;
            var now = World.UniversalTime;
            var own = AlarmEvents.NextApsisUt(rails.Elements, body.Mu, now, apoapsis);
            // Plan 1562: the apsis of the path ahead, not only of the conic the vessel is on now. One the path leaves the sphere before (an escape to the star, an encounter) is not reached:
            // the next patch's is, and an open orbit that has passed its periapsis has the next patch's too.
            if (own is double ownUt && !SphereChangesBefore(body, rails, now, ownUt))
                return ownUt;
            return PatchApsisUt(rails, body, apoapsis);
        }
        return null;
    }

    private bool SphereChangesBefore(Periapsis.Sim.Bodies.BodyRecord body, RailsVessel rails, double from, double until)
    {
        var pos = new Dictionary<int, Periapsis.Sim.Math.Vec3>(World.Bodies.Count);
        var vel = new Dictionary<int, Periapsis.Sim.Math.Vec3>(World.Bodies.Count);
        try
        {
            return PatchedPropagation.TryNextChange(World.Bodies, body, rails.Elements, from, until, World.BodyPositions, World.BodyVelocities, pos, vel, out _, out _);
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    /// <summary>Plan 1562: the first apsis (periapsis or apoapsis) on a patch after the vessel's own conic, in the order the path meets them, or null.</summary>
    private double? PatchApsisUt(RailsVessel rails, Periapsis.Sim.Bodies.BodyRecord body, bool apoapsis)
    {
        try
        {
            var path = ForwardOrbitPath.Sample(rails, World.Bodies, World.BodyPositions, World.BodyVelocities, World.UniversalTime, 180, body.EquatorialRadius ?? 0.0);
            foreach (var patch in path.Patches)
            {
                Periapsis.Sim.Bodies.BodyRecord? patchBody = null;
                foreach (var b in World.Bodies)
                {
                    if (b.Id == patch.BodyId)
                        patchBody = b;
                }
                if (patchBody is not { } pb)
                    continue;
                double ut;
                var found = apoapsis
                    ? PatchGeometry.TryApoapsis(pb.Mu, patch, out _, out ut, out _) && ut <= (patch.ExitUt ?? double.PositiveInfinity)
                    : PatchGeometry.TryPeriapsis(pb.Mu, patch, out _, out ut, out _);
                if (found)
                    return ut;
            }
        }
        catch (ArgumentException)
        {
        }
        return null;
    }

    /// <summary>An alarm for the next sphere-of-influence change of vessel <paramref name="index"/>, <paramref name="marginSeconds"/> before it. Null with the reason when the path has none.</summary>
    public Alarm? AddSoiAlarm(int index, double marginSeconds, out string? reason)
    {
        reason = null;
        if (PredictedSoiCrossing(index) is not { } crossing)
        {
            reason = Txt.Get("#PERI_al_no_soi");
            return null;
        }
        var title = AlarmEvents.SoiTitle(World.Vessels[index].Vessel.Name, crossing, AlarmBodyName);
        return Alarms.AddEvent(AlarmType.Soi, title, crossing.Ut, System.Math.Max(0.0, marginSeconds), AlarmVesselId(index));
    }

    /// <summary>An alarm for the next apoapsis (or periapsis) of vessel <paramref name="index"/>, <paramref name="marginSeconds"/> before it. Null with the reason when the orbit has none.</summary>
    public Alarm? AddApsisAlarm(int index, bool apoapsis, double marginSeconds, out string? reason)
    {
        reason = null;
        if (PredictedApsisUt(index, apoapsis) is not double ut)
        {
            reason = Txt.Get(apoapsis ? "#PERI_al_no_apo" : "#PERI_al_no_peri");
            return null;
        }
        var name = World.Vessels[index].Vessel.Name;
        var title = Txt.Get(apoapsis ? "#PERI_al_apo" : "#PERI_al_peri", string.IsNullOrWhiteSpace(name) ? Txt.Get("#PERI_al_vessel") : name);
        return Alarms.AddEvent(apoapsis ? AlarmType.Apoapsis : AlarmType.Periapsis, title, ut, System.Math.Max(0.0, marginSeconds), AlarmVesselId(index));
    }

    /// <summary>Plan 1566: the planets a transfer-window alarm can lead to from the home body (the other bodies of its primary).</summary>
    public IReadOnlyList<int> TransferDestinations() => TransferWindows.Destinations(World.Bodies, PadBodyId);

    /// <summary>The name of a body for an alarm's words.</summary>
    public string AlarmBodyNameOf(int bodyId) => AlarmBodyName(bodyId);

    /// <summary>
    /// Plan 1566: an alarm for the next transfer window from the home body to <paramref name="destinationBodyId"/>, <paramref name="marginSeconds"/> before the departure. No vessel is needed (the space
    /// centre sets it). Null with the reason when there is none.
    /// </summary>
    public Alarm? AddTransferWindowAlarm(int destinationBodyId, double marginSeconds, out string? reason)
    {
        if (TransferWindows.Next(World.Bodies, PadBodyId, destinationBodyId, World.UniversalTime + System.Math.Max(0.0, marginSeconds), out reason) is not { } window)
            return null;
        var title = Txt.Get("#PERI_al_window", AlarmBodyName(PadBodyId), AlarmBodyName(destinationBodyId));
        var alarm = Alarms.AddEvent(AlarmType.TransferWindow, title, window.DepartureUt, System.Math.Max(0.0, marginSeconds), null,
            Txt.Get("#PERI_al_hohmann", DateText(window.ArrivalUt)));
        return alarm;
    }

    // ---- keeping predicted alarms right ----------------------------------------------------------------------------------------------

    /// <summary>The shortest wall time between two looks at the predicted alarms (a path sample costs a millisecond or more).</summary>
    public const long AlarmRepredictWallMilliseconds = 500;

    /// <summary>
    /// A vessel's SOI, apoapsis and periapsis alarms follow the vessel's present path: a burn or a manoeuvre moves the event, and the alarm moves with it (the margin kept). An alarm whose event
    /// the path no longer has keeps its last time.
    /// </summary>
    private void RepredictAlarms(double now)
    {
        if (Alarms.Count == 0)
            return;
        var wall = Environment.TickCount64;
        if (wall - _alarmPredictWallMs < AlarmRepredictWallMilliseconds)
            return;
        _alarmPredictWallMs = wall;
        foreach (var alarm in Alarms.Alarms)
        {
            if (alarm.Triggered || alarm.Type is AlarmType.Raw or AlarmType.Maneuver or AlarmType.TransferWindow)
                continue;
            var index = AlarmVesselIndex(alarm);
            if (index < 0)
                continue;
            double? eventUt = alarm.Type switch
            {
                AlarmType.Apoapsis => PredictedApsisUt(index, apoapsis: true),
                AlarmType.Periapsis => PredictedApsisUt(index, apoapsis: false),
                _ => NearestSoiCrossingUt(index, alarm.EventUt),
            };
            if (eventUt is double ut && ut > now)
                Alarms.MoveEvent(alarm.Id, ut);
        }
    }

    private double? NearestSoiCrossingUt(int index, double aroundUt)
    {
        if (AlarmRails(index) is not { } rails)
            return null;
        try
        {
            var path = ForwardOrbitPath.Sample(rails, World.Bodies, World.BodyPositions, World.BodyVelocities, World.UniversalTime, 180,
                World.Bodies.FirstOrDefault(b => b.Id == rails.DominantBodyId).EquatorialRadius ?? 0.0);
            double? best = null;
            foreach (var crossing in AlarmEvents.SoiCrossings(path, World.Bodies, rails.DominantBodyId))
            {
                if (best is null || System.Math.Abs(crossing.Ut - aroundUt) < System.Math.Abs(best.Value - aroundUt))
                    best = crossing.Ut;
            }
            return best;
        }
        catch (ArgumentException)
        {
            return null;
        }
    }
}
