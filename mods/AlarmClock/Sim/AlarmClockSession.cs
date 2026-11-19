// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Txt = Periapsis.Data.Localization.OwnText;
using Periapsis.Sim.Messages;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Transfer;
using Periapsis.Sim.Orbit;
using Periapsis.Sim.Vessel;

namespace Periapsis.Mod.AlarmClock;

/// <summary>
/// Plan 1391 / 1808: the alarm clock's session side, written as extension methods on <see cref="DemoFreePlaySession"/> so a flight, the map, the space centre and the tracking station call
/// them as before (<c>session.AddSoiAlarm(...)</c>, after <c>using Periapsis.Mod.AlarmClock;</c>). They belong to the mod, not the core: the session itself holds no alarm. Each one reads the clock of
/// its session through <see cref="Alarms"/> (kept by <see cref="AlarmClockMod"/>), and the session's public members for everything else (the vessels, the bodies, the manoeuvre plan, the messages).
/// </summary>
public static class AlarmClockSession
{
    /// <summary>The session's alarm clock: the one <see cref="AlarmClockMod.Attach"/> read from the game's folder (an empty clock for a run that belongs to no game).</summary>
    /// <param name="session">The session.</param>
    public static AlarmClock Alarms(this DemoFreePlaySession session) =>
        // The per-session state lives in the mod (a table keyed by the session), so two sessions in one process never share a clock.
        AlarmClockMod.StateOf(session).Clock;

    /// <summary>The alarms that fired since the last call, in time order (a copy each). The head plays the sound and shows them. Reads only this mod's requests, leaving the rest in the queue.</summary>
    /// <param name="session">The session.</param>
    public static IReadOnlyList<Alarm> TakeFiredAlarms(this DemoFreePlaySession session)
    {
        // The mod posted each fired alarm as a request of kind "fired" (see OnAlarmFired); this takes this mod's requests and keeps the alarms out of them.
        var fired = new List<Alarm>();
        foreach (var request in session.TakeModRequests(AlarmClockMod.ModId))
        {
            if (request.Kind == AlarmClockMod.FiredKind && request.Payload is Alarm alarm)
                fired.Add(alarm);
        }
        return fired;
    }

    /// <summary>The title prefix of the message an alarm posts (the words of the alarm clock).</summary>
    public static string AlarmMessageTitlePrefix => Txt.Get("#PERI_al_prefix") + " ";

    // ---- vessels ---------------------------------------------------------------------------------------------------------------------

    /// <summary>The id an alarm keeps for vessel <paramref name="index"/> (its <c>pid</c>), or null for no such vessel.</summary>
    /// <param name="session">The session.</param>
    /// <param name="index">The vessel's index in the world.</param>
    public static string? AlarmVesselId(this DemoFreePlaySession session, int index) =>
        // Inline: the vessel list is the world's; an out-of-range index means no vessel, so no id.
        index >= 0 && index < session.World.Vessels.Count ? session.World.Vessels[index].Pid : null;

    /// <summary>The index of the vessel an alarm is about, or -1 when it has none or the vessel is gone.</summary>
    /// <param name="session">The session.</param>
    /// <param name="alarm">The alarm.</param>
    public static int AlarmVesselIndex(this DemoFreePlaySession session, Alarm alarm)
    {
        // An alarm with no vessel (a space-centre alarm, a transfer window) is about no vessel at all.
        if (string.IsNullOrEmpty(alarm.VesselId))
            return -1;
        // Find the vessel by its id, not its index: the index changes when vessels are added or removed, the id does not.
        for (var i = 0; i < session.World.Vessels.Count; i++)
        {
            if (string.Equals(session.World.Vessels[i].Pid, alarm.VesselId, StringComparison.Ordinal))
                return i;
        }
        return -1;
    }

    /// <summary>The name of the vessel an alarm is about, or null.</summary>
    /// <param name="session">The session.</param>
    /// <param name="alarm">The alarm.</param>
    public static string? VesselNameOfAlarm(this DemoFreePlaySession session, Alarm alarm) =>
        // The index is -1 when there is no such vessel; the name is then null too.
        session.AlarmVesselIndex(alarm) is var i and >= 0 ? session.World.Vessels[i].Vessel.Name : null;

    /// <summary>Why the head cannot take control of the vessel an alarm is about (null when it can; the alarm has no vessel or it is gone: a reason too).</summary>
    /// <param name="session">The session.</param>
    /// <param name="alarm">The alarm.</param>
    /// <param name="outsideFlight">
    /// Plan 1654: the window is at the space centre or the tracking station. No craft is flown there, and Switch is how the player goes to that craft's flight: the last flown
    /// vessel is still the primary, so it is not "already controlled". (The session's <c>Frozen</c> cannot tell: the hub's clock unfreezes it for the step an alarm fires in.)
    /// </param>
    public static string? AlarmSwitchRefusal(this DemoFreePlaySession session, Alarm alarm, bool outsideFlight = false)
    {
        // Step 1: find the vessel the alarm names. Not found is refused with the reason for it.
        var index = session.AlarmVesselIndex(alarm);
        if (index < 0)
            return Txt.Get(string.IsNullOrEmpty(alarm.VesselId) ? "#PERI_al_no_vessel_reason" : "#PERI_al_vessel_gone");
        // Step 2: the primary vessel is the one already controlled, unless the window is outside the flight (then Switch goes to its flight).
        if (index == DemoFreePlaySession.PrimaryVesselIndex)
            return outsideFlight ? null : Txt.Get("#PERI_al_controlled");
        // Step 3: any other vessel is switched to by the session's own rule (which says why it cannot be).
        return session.SwitchRefusal(index);
    }

    /// <summary>Plan 1566: why the clock cannot be warped to <paramref name="alarm"/> now (null when it can): it already fired, it is due, or the craft kept in the session bars rails warp.</summary>
    /// <param name="session">The session.</param>
    /// <param name="alarm">The alarm.</param>
    public static string? AlarmWarpRefusal(this DemoFreePlaySession session, Alarm alarm)
    {
        // Step 1: an alarm that has already fired has nothing to warp to.
        if (alarm.Triggered)
            return Txt.Get("#PERI_al_fired");
        // Step 2: one due now (within a hundredth of a second) is the same: the time is already there.
        if (alarm.Ut <= session.World.UniversalTime + 0.01)
            return Txt.Get("#PERI_al_due");
        // Step 3: the warp itself is refused when the session's craft keeps it on the ground or in atmosphere (the session's rule, not the alarm's).
        return session.CanWarpOnRails() ? null : Txt.Get("#PERI_al_no_warp");
    }

    /// <summary>The rails state of vessel <paramref name="index"/> now (the primary's, or a later vessel's), or null.</summary>
    private static RailsVessel? AlarmRails(DemoFreePlaySession session, int index) =>
        // The primary is read through the session (its rails depend on its state); other vessels are stored as they are.
        index == DemoFreePlaySession.PrimaryVesselIndex ? session.PrimaryRailsNow()
        : index > DemoFreePlaySession.PrimaryVesselIndex && index < session.World.Vessels.Count ? session.World.Vessels[index].Vessel : null;

    /// <summary>The name of a body for an alarm's words, by its id (a fallback text when it has none).</summary>
    private static string AlarmBodyName(DemoFreePlaySession session, int id)
    {
        // A body with a name shows it; one without shows the generic "body <id>" text.
        foreach (var body in session.World.Bodies)
        {
            if (body.Id == id)
                return string.IsNullOrEmpty(body.Name) ? Txt.Get("#PERI_al_body", id.ToString(System.Globalization.CultureInfo.InvariantCulture)) : body.Name!;
        }
        return Txt.Get("#PERI_al_body", id.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    /// <summary>The name of a body for an alarm's words (public for the head's transfer lines).</summary>
    /// <param name="session">The session.</param>
    /// <param name="bodyId">The body's id.</param>
    public static string AlarmBodyNameOf(this DemoFreePlaySession session, int bodyId) => AlarmBodyName(session, bodyId);

    // ---- making alarms ---------------------------------------------------------------------------------------------------------------

    /// <summary>A manual alarm <paramref name="secondsFromNow"/> ahead (the original's raw alarm), optionally about a vessel.</summary>
    /// <param name="session">The session.</param>
    /// <param name="title">The alarm's title (the default when blank).</param>
    /// <param name="secondsFromNow">Seconds from the session's universal time (not negative).</param>
    /// <param name="vesselIndex">The vessel it is about, or -1 for none.</param>
    public static Alarm AddManualAlarm(this DemoFreePlaySession session, string title, double secondsFromNow, int vesselIndex = -1) =>
        // The clock makes the alarm; the title falls back to the default text when the player left it blank.
        session.Alarms().AddRaw(string.IsNullOrWhiteSpace(title) ? Txt.Get("#PERI_al_default") : title.Trim(), session.World.UniversalTime + System.Math.Max(0.0, secondsFromNow),
            session.AlarmVesselId(vesselIndex));

    /// <summary>
    /// An alarm for manoeuvre node <paramref name="nodeIndex"/> of the plan (the controlled vessel's), <paramref name="marginSeconds"/> before the node, or before the burn's start with
    /// <paramref name="useBurnTimeMargin"/> (the node's time less half the burn, <c>ManoeuvreBurnStartUt</c>). Null with the reason when there is no such node.
    /// </summary>
    /// <param name="session">The session.</param>
    /// <param name="nodeIndex">The node in the plan.</param>
    /// <param name="marginSeconds">The margin before the node or its burn.</param>
    /// <param name="useBurnTimeMargin">True: the margin is before the burn's start.</param>
    /// <param name="reason">Why there is no alarm, when there is none.</param>
    public static Alarm? AddManoeuvreAlarm(this DemoFreePlaySession session, int nodeIndex, double marginSeconds, bool useBurnTimeMargin, out string? reason)
    {
        reason = null;
        // Step 1: the node must exist in the plan, and the controlled vessel must be there to name.
        if (nodeIndex < 0 || nodeIndex >= session.ManoeuvrePlan.Count || session.World.Vessels.Count <= DemoFreePlaySession.PrimaryVesselIndex)
        {
            reason = Txt.Get("#PERI_al_no_node");
            return null;
        }
        // Step 2: the node's time and the burn's start (the session knows the burn length; the alarm only stores the times).
        var node = session.ManoeuvrePlan.Nodes[nodeIndex];
        var vessel = session.World.Vessels[DemoFreePlaySession.PrimaryVesselIndex].Vessel.Name;
        var margin = System.Math.Max(0.0, marginSeconds);
        var burnStart = session.ManoeuvreBurnStartUt(node);
        // Step 3: the title names the vessel, or uses the generic word when the vessel has no name.
        var title = Txt.Get("#PERI_al_manoeuvre", string.IsNullOrWhiteSpace(vessel) ? Txt.Get("#PERI_al_vessel") : vessel);
        return session.Alarms().AddManeuver(title, node.UniversalTime, burnStart, margin, useBurnTimeMargin, session.AlarmVesselId(DemoFreePlaySession.PrimaryVesselIndex),
            AlarmTexts.ManeuverDescription(node.DeltaVPrograde, node.DeltaVNormal, node.DeltaVRadial));
    }

    /// <summary>The next sphere-of-influence crossing on the predicted path of vessel <paramref name="index"/>, or null (a closed orbit, a landed vessel).</summary>
    /// <param name="session">The session.</param>
    /// <param name="index">The vessel's index.</param>
    public static SoiCrossing? PredictedSoiCrossing(this DemoFreePlaySession session, int index)
    {
        // Step 1: no rails state means no path to predict (a landed craft, a missing vessel).
        if (AlarmRails(session, index) is not { } rails)
            return null;
        try
        {
            // Step 2: sample the predicted path (180 points, the same as the repredict loop uses) and find the first boundary it crosses.
            var path = ForwardOrbitPath.Sample(rails, session.World.Bodies, session.World.BodyPositions, session.World.BodyVelocities, session.World.UniversalTime, 180,
                session.World.Bodies.FirstOrDefault(b => b.Id == rails.DominantBodyId).EquatorialRadius ?? 0.0);
            return OrbitEvents.NextSoiCrossing(path, session.World.Bodies, rails.DominantBodyId, session.World.UniversalTime);
        }
        catch (ArgumentException)
        {
            // A path the sampler rejects (a degenerate orbit) has no crossing to report.
            return null;
        }
    }

    /// <summary>The next apoapsis or periapsis of vessel <paramref name="index"/>, or null (an open or circular orbit).</summary>
    /// <param name="session">The session.</param>
    /// <param name="index">The vessel's index.</param>
    /// <param name="apoapsis">True for the apoapsis, false for the periapsis.</param>
    public static double? PredictedApsisUt(this DemoFreePlaySession session, int index, bool apoapsis)
    {
        if (AlarmRails(session, index) is not { } rails)
            return null;
        foreach (var body in session.World.Bodies)
        {
            if (body.Id != rails.DominantBodyId)
                continue;
            var now = session.World.UniversalTime;
            // Step 1: the apsis of the vessel's own conic (its orbit now).
            var own = OrbitEvents.NextApsisUt(rails.Elements, body.Mu, now, apoapsis);
            // Plan 1562: the apsis of the path ahead, not only of the conic the vessel is on now. One the path leaves the sphere before (an escape to the star, an encounter) is not reached:
            // the next patch's is, and an open orbit that has passed its periapsis has the next patch's too.
            if (own is double ownUt && !SphereChangesBefore(session, body, rails, now, ownUt))
                return ownUt;
            // Step 2: otherwise the first apsis of a later patch of the path.
            return PatchApsisUt(session, rails, body, apoapsis);
        }
        return null;
    }

    /// <summary>True when the path leaves or enters a sphere between <paramref name="from"/> and <paramref name="until"/>.</summary>
    private static bool SphereChangesBefore(DemoFreePlaySession session, Periapsis.Sim.Bodies.BodyRecord body, RailsVessel rails, double from, double until)
    {
        // Scratch tables the propagation fills (keyed by body id); a fresh pair per call keeps two callers apart.
        var pos = new Dictionary<int, Periapsis.Sim.Math.Vec3>(session.World.Bodies.Count);
        var vel = new Dictionary<int, Periapsis.Sim.Math.Vec3>(session.World.Bodies.Count);
        try
        {
            return PatchedPropagation.TryNextChange(session.World.Bodies, body, rails.Elements, from, until, session.World.BodyPositions, session.World.BodyVelocities, pos, vel, out _, out _);
        }
        catch (ArgumentException)
        {
            // A propagation the maths refuses is treated as no change, so the vessel's own apsis stands.
            return false;
        }
    }

    /// <summary>Plan 1562: the first apsis (periapsis or apoapsis) on a patch after the vessel's own conic, in the order the path meets them, or null.</summary>
    private static double? PatchApsisUt(DemoFreePlaySession session, RailsVessel rails, Periapsis.Sim.Bodies.BodyRecord body, bool apoapsis)
    {
        try
        {
            var path = ForwardOrbitPath.Sample(rails, session.World.Bodies, session.World.BodyPositions, session.World.BodyVelocities, session.World.UniversalTime, 180, body.EquatorialRadius ?? 0.0);
            foreach (var patch in path.Patches)
            {
                // Step 1: the body the patch orbits (its mu is needed for the apsis).
                Periapsis.Sim.Bodies.BodyRecord? patchBody = null;
                foreach (var b in session.World.Bodies)
                {
                    if (b.Id == patch.BodyId)
                        patchBody = b;
                }
                if (patchBody is not { } pb)
                    continue;
                // Step 2: the apsis of the patch; an apoapsis counts only inside the patch's own span.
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
            // A path the sampler refuses has no later patch to read, so the answer is none.
        }
        return null;
    }

    /// <summary>An alarm for the next sphere-of-influence change of vessel <paramref name="index"/>, <paramref name="marginSeconds"/> before it. Null with the reason when the path has none.</summary>
    /// <param name="session">The session.</param>
    /// <param name="index">The vessel's index.</param>
    /// <param name="marginSeconds">The margin before the crossing.</param>
    /// <param name="reason">Why there is no alarm, when there is none.</param>
    public static Alarm? AddSoiAlarm(this DemoFreePlaySession session, int index, double marginSeconds, out string? reason)
    {
        reason = null;
        // Step 1: the path must have a crossing, else say so.
        if (session.PredictedSoiCrossing(index) is not { } crossing)
        {
            reason = Txt.Get("#PERI_al_no_soi");
            return null;
        }
        // Step 2: the title names the vessel and the body it enters or leaves.
        var title = OrbitEvents.SoiTitle(session.World.Vessels[index].Vessel.Name, crossing, id => AlarmBodyName(session, id));
        return session.Alarms().AddEvent(AlarmType.Soi, title, crossing.Ut, System.Math.Max(0.0, marginSeconds), session.AlarmVesselId(index));
    }

    /// <summary>An alarm for the next apoapsis (or periapsis) of vessel <paramref name="index"/>, <paramref name="marginSeconds"/> before it. Null with the reason when the orbit has none.</summary>
    /// <param name="session">The session.</param>
    /// <param name="index">The vessel's index.</param>
    /// <param name="apoapsis">True for the apoapsis.</param>
    /// <param name="marginSeconds">The margin before the apsis.</param>
    /// <param name="reason">Why there is no alarm, when there is none.</param>
    public static Alarm? AddApsisAlarm(this DemoFreePlaySession session, int index, bool apoapsis, double marginSeconds, out string? reason)
    {
        reason = null;
        // Step 1: the orbit must have that apsis.
        if (session.PredictedApsisUt(index, apoapsis) is not double ut)
        {
            reason = Txt.Get(apoapsis ? "#PERI_al_no_apo" : "#PERI_al_no_peri");
            return null;
        }
        // Step 2: the title names the vessel (or uses the generic word when it has no name).
        var name = session.World.Vessels[index].Vessel.Name;
        var title = Txt.Get(apoapsis ? "#PERI_al_apo" : "#PERI_al_peri", string.IsNullOrWhiteSpace(name) ? Txt.Get("#PERI_al_vessel") : name);
        return session.Alarms().AddEvent(apoapsis ? AlarmType.Apoapsis : AlarmType.Periapsis, title, ut, System.Math.Max(0.0, marginSeconds), session.AlarmVesselId(index));
    }

    /// <summary>Plan 1566: the planets a transfer-window alarm can lead to from the home body (the other bodies of its primary).</summary>
    /// <param name="session">The session.</param>
    public static IReadOnlyList<int> TransferDestinations(this DemoFreePlaySession session) => TransferWindows.Destinations(session.World.Bodies, session.PadBodyId);

    /// <summary>
    /// Plan 1566: an alarm for the next transfer window from the home body to <paramref name="destinationBodyId"/>, <paramref name="marginSeconds"/> before the departure. No vessel is needed (the space
    /// centre sets it). Null with the reason when there is none.
    /// </summary>
    /// <param name="session">The session.</param>
    /// <param name="destinationBodyId">The planet the transfer goes to.</param>
    /// <param name="marginSeconds">The margin before the departure.</param>
    /// <param name="reason">Why there is no alarm, when there is none.</param>
    public static Alarm? AddTransferWindowAlarm(this DemoFreePlaySession session, int destinationBodyId, double marginSeconds, out string? reason)
    {
        // Step 1: the next window from now (the margin pushes the search past it so the alarm is never already due).
        if (TransferWindows.Next(session.World.Bodies, session.PadBodyId, destinationBodyId, session.World.UniversalTime + System.Math.Max(0.0, marginSeconds), out reason) is not { } window)
            return null;
        // Step 2: the title names the two bodies; the description gives the arrival date.
        var title = Txt.Get("#PERI_al_window", AlarmBodyName(session, session.PadBodyId), AlarmBodyName(session, destinationBodyId));
        return session.Alarms().AddEvent(AlarmType.TransferWindow, title, window.DepartureUt, System.Math.Max(0.0, marginSeconds), null,
            Txt.Get("#PERI_al_hohmann", session.DateText(window.ArrivalUt)));
    }

    // ---- keeping predicted alarms right ----------------------------------------------------------------------------------------------

    /// <summary>
    /// A vessel's SOI, apoapsis and periapsis alarms follow the vessel's present path: a burn or a manoeuvre moves the event, and the alarm moves with it (the margin kept). An alarm whose event
    /// the path no longer has keeps its last time. Called by the mod's end-of-step hook; at most once every <see cref="AlarmClockMod.RepredictWallMilliseconds"/>.
    /// </summary>
    internal static void RepredictAlarms(DemoFreePlaySession session, AlarmClock clock, double now)
    {
        if (clock.Count == 0)
            return;
        foreach (var alarm in clock.Alarms)
        {
            // Step 1: only the predicted kinds (apsis and SOI) follow the path; a raw, a manoeuvre or a transfer alarm keeps its time.
            if (alarm.Triggered || alarm.Type is AlarmType.Raw or AlarmType.Maneuver or AlarmType.TransferWindow)
                continue;
            var index = session.AlarmVesselIndex(alarm);
            if (index < 0)
                continue;
            // Step 2: ask the path for the event's new time (the apsis or the SOI crossing nearest the old one).
            double? eventUt = alarm.Type switch
            {
                AlarmType.Apoapsis => session.PredictedApsisUt(index, apoapsis: true),
                AlarmType.Periapsis => session.PredictedApsisUt(index, apoapsis: false),
                _ => NearestSoiCrossingUt(session, index, alarm.EventUt),
            };
            // Step 3: move the event only when the new time is still ahead; the clock keeps the margin.
            if (eventUt is double ut && ut > now)
                clock.MoveEvent(alarm.Id, ut);
        }
    }

    /// <summary>The time of the sphere-of-influence crossing of vessel <paramref name="index"/> nearest to <paramref name="aroundUt"/>, or null.</summary>
    private static double? NearestSoiCrossingUt(DemoFreePlaySession session, int index, double aroundUt)
    {
        if (AlarmRails(session, index) is not { } rails)
            return null;
        try
        {
            // Step 1: sample the path as the other SOI code does.
            var path = ForwardOrbitPath.Sample(rails, session.World.Bodies, session.World.BodyPositions, session.World.BodyVelocities, session.World.UniversalTime, 180,
                session.World.Bodies.FirstOrDefault(b => b.Id == rails.DominantBodyId).EquatorialRadius ?? 0.0);
            // Step 2: keep the crossing closest to the alarm's current time, so the alarm follows its own event and not another one.
            double? best = null;
            foreach (var crossing in OrbitEvents.SoiCrossings(path, session.World.Bodies, rails.DominantBodyId))
            {
                if (best is null || System.Math.Abs(crossing.Ut - aroundUt) < System.Math.Abs(best.Value - aroundUt))
                    best = crossing.Ut;
            }
            return best;
        }
        catch (ArgumentException)
        {
            // A path the sampler refuses has no crossing to follow; the alarm keeps its time.
            return null;
        }
    }
}
