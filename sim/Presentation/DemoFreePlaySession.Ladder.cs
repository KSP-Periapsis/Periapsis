// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using System.Text;
using Periapsis.Data.Parts;
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Frames;
using Periapsis.Sim.Math;
using Periapsis.Sim.Physics;
using Periapsis.Sim.World;

namespace Periapsis.Sim.Presentation;

/// <summary>
/// Plan 214: a person outside grabs a vessel's ladder, climbs it, moves on to a touching ladder, rides along with the
/// vessel, boards from it and lets go (docs/28). The held state lives on the person's world record
/// (<see cref="WorldVessel.EvaHold"/>); every step the person's pose is the host's pose times the held point, so nothing
/// here is a body being simulated, and the host's mass is untouched.
/// </summary>
public sealed partial class DemoFreePlaySession
{
    private IReadOnlyDictionary<string, PartLadders>? _laddersByPartName;

    /// <summary>
    /// The ladder boxes of every part (plan 214), keyed by part name. The loader fills this from the install's models; a
    /// test or harness can set its own. Null means nothing can be grabbed.
    /// </summary>
    public IReadOnlyDictionary<string, PartLadders>? LaddersByPartName
    {
        get => _laddersByPartName;
        set => _laddersByPartName = value;
    }

    /// <summary>One ladder of a vessel, in the vessel's drawn body frame relative to its centre of mass (docs/23 §1.2).</summary>
    /// <param name="PartInstanceId">The part carrying it.</param>
    /// <param name="PartName">The part's name.</param>
    /// <param name="LadderIndex">Its index among the part's ladders.</param>
    /// <param name="Retractable">A telescopic ladder: usable only while extended.</param>
    /// <param name="Usable">False for a retractable ladder that is not fully extended.</param>
    /// <param name="Volume">The climbable box.</param>
    public readonly record struct LadderSite(
        string PartInstanceId, string PartName, int LadderIndex, bool Retractable, bool Usable, LadderVolume Volume);

    /// <summary>The part-window actions of a telescopic ladder (plan 214): extend and retract.</summary>
    public const string ActionExtendLadder = "ExtendLadder", ActionRetractLadder = "RetractLadder";

    /// <summary>Whether a part carries a <c>RetractableLadder</c> module (plan 214).</summary>
    public bool IsRetractableLadderPart(string partName) =>
        partName is not null && _partCatalogueByName is not null && _partCatalogueByName.TryGetValue(partName, out var def)
        && LadderData.IsRetractable(def);

    /// <summary>True while the controlled person holds a ladder.</summary>
    public bool EvaHeld => PrimaryKind == VesselKind.Eva && World.Vessels[PrimaryVesselIndex].EvaHold is not null;

    /// <summary>The ladder the controlled person holds, or null.</summary>
    public EvaLadderHold? EvaHold => PrimaryKind == VesselKind.Eva ? World.Vessels[PrimaryVesselIndex].EvaHold : null;

    /// <summary>
    /// The ladders of vessel <paramref name="vesselIndex"/> as boxes in its drawn body frame, centre-of-mass relative. A part's
    /// ladder is its model's box carried by the part's pose, then mirrored in X like every drawn part (docs/23 §1.2) so the
    /// person stands where the ladder is drawn.
    /// </summary>
    public IReadOnlyList<LadderSite> LadderSitesOf(int vesselIndex)
    {
        var sites = new List<LadderSite>();
        if (_laddersByPartName is not { Count: > 0 } ladders || vesselIndex < 0 || vesselIndex >= World.Vessels.Count)
            return sites;
        var entry = World.Vessels[vesselIndex];
        if (entry.Kind != VesselKind.Craft || entry.AssemblyParts is not { Count: > 0 } parts)
            return sites;
        var com = CraftAssembly.ComputeCom(parts);
        foreach (var part in parts)
        {
            if (part.PartName is null || !ladders.TryGetValue(part.PartName.Replace('.', '_'), out var partLadders))
                continue;
            var partPosition = CraftAssembly.AssemblyToBodyPosition(part.LocalPose.Position - com);
            var partRotation = CraftAssembly.AssemblyToBodyOrientation(part.LocalPose.Rotation);
            var extended = DeployStateOf(entry, part.PartInstanceId).IsExtended;
            for (var i = 0; i < partLadders.Boxes.Count; i++)
            {
                var box = partLadders.Boxes[i];
                var local = new LadderVolume(
                    new Vec3(box.Centre.X, box.Centre.Y, box.Centre.Z),
                    new Vec3(box.Climb.X, box.Climb.Y, box.Climb.Z),
                    new Vec3(box.SideA.X, box.SideA.Y, box.SideA.Z),
                    new Vec3(box.SideB.X, box.SideB.Y, box.SideB.Z),
                    box.HalfLength, box.HalfWidthA, box.HalfWidthB);
                sites.Add(new LadderSite(
                    part.PartInstanceId, part.PartName, i, box.Retractable, !box.Retractable || extended,
                    local.Transformed(partRotation, partPosition)));
            }
        }
        return sites;
    }

    /// <summary>A vessel's pose and motion at a time, in the inertial frame of its body.</summary>
    private readonly record struct HostFrame(Vec3 Position, Vec3 Velocity, Quat Attitude, Vec3 Omega);

    /// <summary>
    /// Where vessel <paramref name="index"/> is at <paramref name="ut"/>. A vessel held on the ground follows the turning
    /// body: its position and velocity are the surface point's, its attitude is its stored body-fixed attitude turned by the
    /// body, and it spins with the body (<c>ω × r</c> is then exactly the surface velocity). Any other vessel is where the
    /// bubble or its rails record has it, not rotating.
    /// </summary>
    private bool TryHostFrame(int index, BodyRecord body, double ut, out HostFrame frame)
    {
        frame = default;
        if (index < 0 || index >= World.Vessels.Count || index == PrimaryVesselIndex)
            return false;
        var entry = World.Vessels[index];
        if (entry.Kind != VesselKind.Craft || entry.AssemblyParts is not { Count: > 0 } || entry.Vessel.DominantBodyId != body.Id)
            return false;
        if (entry.LandedBodyFixed is { } fixedPoint)
        {
            var theta = body.RotationAngleAt(ut);
            var position = BodyFixedFrame.ToInertial(fixedPoint, theta);
            var attitude = _heldAttitudeBodyFixed.TryGetValue(index, out var stored)
                ? (Quat.FromAxisAngle(Vec3.UnitZ, theta) * stored).Normalized
                : entry.Attitude ?? Quat.Identity;
            var omega = body.RotationPeriod is double period && period > 0
                ? new Vec3(0, 0, 2.0 * System.Math.PI / period)
                : Vec3.Zero;
            frame = new HostFrame(position, BodyFixedFrame.SurfaceVelocity(position, body.RotationPeriod), attitude, omega);
            return true;
        }
        if (PositionOf(index, body) is not { } state)
            return false;
        frame = new HostFrame(state.Position, state.Velocity, entry.Attitude ?? Quat.Identity, Vec3.Zero);
        return true;
    }

    /// <summary>
    /// The pose of craft <paramref name="index"/> now, as a person holding its ladder sees it (plan 214): inertial position and
    /// velocity, attitude, and the angular velocity of a vessel held on the turning ground (zero otherwise). False for the
    /// controlled vessel, a vessel that is not a craft or one on another body.
    /// </summary>
    public bool TryHostPose(int index, out Vec3 position, out Vec3 velocity, out Quat attitude, out Vec3 omega)
    {
        position = velocity = omega = Vec3.Zero;
        attitude = Quat.Identity;
        if (!TryPrimaryPhys(out var phys, out var body) || !TryHostFrame(index, body, phys.UniversalTime, out var frame))
            return false;
        (position, velocity, attitude, omega) = (frame.Position, frame.Velocity, frame.Attitude, frame.Omega);
        return true;
    }

    private static Vec3 PointVelocity(in HostFrame host, Vec3 inertialPoint) =>
        host.Velocity + Vec3.Cross(host.Omega, inertialPoint - host.Position);

    /// <summary>The index of the vessel an <paramref name="hold"/> names, nearest <paramref name="near"/> when several share the name; -1 when none has the part.</summary>
    private int FindHostIndex(in EvaLadderHold hold, Vec3 near, BodyRecord body, double ut)
    {
        var best = -1;
        var bestDistance = double.MaxValue;
        for (var i = 0; i < World.Vessels.Count; i++)
        {
            if (i == PrimaryVesselIndex || World.Vessels[i].Kind != VesselKind.Craft
                || !string.Equals(World.Vessels[i].Vessel.Name, hold.HostName, StringComparison.Ordinal)
                || !HasPart(World.Vessels[i], hold.PartInstanceId)
                || !TryHostFrame(i, body, ut, out var frame))
                continue;
            var d = (frame.Position - near).SqrMagnitude;
            if (d < bestDistance)
            {
                bestDistance = d;
                best = i;
            }
        }
        return best;
    }

    /// <summary>
    /// Plan 420: whether a person who goes outside from a part with a ladder next to its hatch starts holding it (true, the game). A harness script that tests the plain hatch exit, the jetpack or the
    /// fall from a pod switches it off so its measurements do not depend on where the stock pod's ladder is.
    /// </summary>
    public bool EvaStartsOnLadder { get; set; } = true;

    /// <summary>
    /// Plan 1547: true makes a person who steps out while the head's camera direction is known (<see cref="EvaCameraForward"/>) aligned with the camera instead of starting on the ladder
    /// (<see cref="EvaStartsOnLadder"/>), whose pose faces the rungs. Plan 1549 (owner, 2026-11-07: "should start on the ladder"): false is the default, as in the original; the person holds the ladder
    /// and is aligned with the camera on letting go (0.2 deg, plan 1547).
    /// </summary>
    public bool EvaCameraBeforeLadder { get; set; }

    /// <summary>The ladder a person who leaves a part starts on (plan 420): where they are put, the hold, their attitude and the way they face.</summary>
    private readonly record struct LadderStart(Vec3 Position, EvaLadderHold Hold, Quat Attitude, Vec3 Facing);

    /// <summary>
    /// Plan 420: the ladder next to the hatch of part <paramref name="partId"/> of the controlled craft <paramref name="entry"/>, for a person stepping out of it. The hatch point (the part's
    /// <c>Airlock</c> object, plan 362) must lie within <see cref="EvaLadder.HatchLadderReachMetres"/> of a usable ladder box of the same part (the stock parts that have both are 0 to 0.09 m
    /// apart); the nearest wins and the person starts at its axis point nearest the hatch, on the outward face, up along the axis, facing the rungs. Null when the part has no hatch or no ladder
    /// near it, which leaves the exit of plan 362 as it was.
    /// </summary>
    private LadderStart? LadderAtHatch(WorldVessel entry, string partId, Quat attitude, Vec3 vesselPosition, Vec3 up)
    {
        if (_laddersByPartName is not { Count: > 0 } || HatchPoint(entry, partId, attitude, vesselPosition) is not { } hatch)
            return null;
        var relative = attitude.Inverse.Rotate(hatch.Position - vesselPosition);
        LadderSite? best = null;
        var bestDistance = EvaLadder.HatchLadderReachMetres;
        foreach (var site in LadderSitesOf(PrimaryVesselIndex))
        {
            if (site.PartInstanceId != partId || !site.Usable)
                continue;
            var distance = EvaLadder.DistanceTo(site.Volume, relative);
            if (distance <= bestDistance)
            {
                bestDistance = distance;
                best = site;
            }
        }
        if (best is not { } found)
            return null;
        var t = EvaLadder.AxisPositionNear(found.Volume, relative);
        var local = EvaLadder.HoldPoint(found.Volume, t, EvaLadder.OutwardFace);
        var climb = attitude.Rotate(found.Volume.Climb);
        var axisUp = (Vec3.Dot(climb, up) >= 0 ? climb : climb * -1).Normalized;
        var facing = attitude.Rotate(found.Volume.FaceDirection(EvaLadder.OutwardFace)) * -1;
        return new LadderStart(
            vesselPosition + attitude.Rotate(local),
            new EvaLadderHold(entry.Vessel.Name ?? "", found.PartInstanceId, found.LadderIndex, t, EvaLadder.OutwardFace),
            FacingAttitude(axisUp, facing),
            facing);
    }

    // ── Grab, release, climb ─────────────────────────────────────────────────────────────────────

    /// <summary>
    /// Plan 214: grab the nearest usable ladder of another craft whose box is within <see cref="EvaLadder.GrabReachMetres"/> of
    /// the controlled person's centre, when they move slower than <see cref="BoardingMaxRelativeSpeedMetresPerSecond"/>
    /// relative to the ladder. Returns null, or why not.
    /// </summary>
    public string? GrabLadder()
    {
        if (PrimaryKind != VesselKind.Eva)
            return "not outside";
        if (_evaRagdoll.Limp)
            return "knocked out for the moment";
        if (EvaHeld)
            return "already holding a ladder";
        if (!TryPrimaryPhys(out var phys, out var body))
            return "no primary";

        var refusal = "no ladder in reach";
        (int Vessel, LadderSite Site, double Distance)? best = null;
        for (var i = 0; i < World.Vessels.Count; i++)
        {
            if (!TryHostFrame(i, body, phys.UniversalTime, out var host)
                || (host.Position - phys.Position).Magnitude > 200)
                continue;
            var relative = host.Attitude.Inverse.Rotate(phys.Position - host.Position);
            foreach (var site in LadderSitesOf(i))
            {
                var distance = EvaLadder.DistanceTo(site.Volume, relative);
                if (distance > EvaLadder.GrabReachMetres)
                    continue;
                if (!site.Usable)
                {
                    refusal = "the ladder is retracted";
                    continue;
                }
                var t = EvaLadder.AxisPositionNear(site.Volume, relative);
                var point = host.Position + host.Attitude.Rotate(site.Volume.AxisPoint(t));
                if ((phys.Velocity - PointVelocity(host, point)).Magnitude > BoardingMaxRelativeSpeedMetresPerSecond)
                {
                    refusal = "moving too fast relative to the vessel";
                    continue;
                }
                if (best is null || distance < best.Value.Distance)
                    best = (i, site, distance);
            }
        }
        if (best is not { } b)
            return refusal;

        var hostFrame = default(HostFrame);
        TryHostFrame(b.Vessel, body, phys.UniversalTime, out hostFrame);
        var rel = hostFrame.Attitude.Inverse.Rotate(phys.Position - hostFrame.Position);
        World.SetEvaHold(PrimaryVesselIndex, new EvaLadderHold(
            World.Vessels[b.Vessel].Vessel.Name ?? "", b.Site.PartInstanceId, b.Site.LadderIndex,
            EvaLadder.AxisPositionNear(b.Site.Volume, rel), EvaLadder.OutwardFace));
        _evaOnGround = false;
        IsLanded = false;
        LastCrewEvent = (UniversalTime, "grabbed a ladder");
        return null;
    }

    /// <summary>
    /// Plan 214: let go. The person flies free with the velocity of the held point (the vessel's velocity plus its spin times
    /// the lever arm); a jump adds <see cref="EvaLadder.JumpSpeedMetresPerSecond"/> away from the ladder. Returns null, or why not.
    /// </summary>
    public string? ReleaseLadder(bool jump = false)
    {
        if (PrimaryKind != VesselKind.Eva || World.Vessels[PrimaryVesselIndex].EvaHold is not { } hold)
            return "not holding a ladder";
        if (!TryPrimaryPhys(out var phys, out var body))
            return "no primary";
        var velocity = phys.Velocity;
        var position = phys.Position;
        var host = FindHostIndex(hold, phys.Position, body, phys.UniversalTime);
        if (host >= 0 && TryHostFrame(host, body, phys.UniversalTime, out var frame))
        {
            velocity = PointVelocity(frame, phys.Position);
            if (LadderSitesOf(host).FirstOrDefault(s => s.PartInstanceId == hold.PartInstanceId && s.LadderIndex == hold.LadderIndex)
                    is { PartInstanceId: not null } site)
            {
                var outward = frame.Attitude.Rotate(site.Volume.FaceDirection(hold.Face));
                if (jump)
                    velocity += outward * EvaLadder.JumpSpeedMetresPerSecond;
                // Plan 420: the person holds close to the rungs now, with their sphere inside the hull's box; let go with the sphere just clear of it, so the free step does not start in contact.
                position = ClearOfHost(World.Vessels[host], frame, position, outward);
            }
        }
        World.SetEvaHold(PrimaryVesselIndex, null);
        // Plan 575 (owner): letting go, the person takes the camera's orientation (head along the camera's up, back to the camera; over ground feet down, only the heading follows).
        // Instant, not smoothed. Without a camera direction (headless) the attitude is kept.
        var releasedAttitude = EffectiveAttitude;
        if (EvaCameraForward is { } camForward)
        {
            var overGround = host >= 0 && World.Vessels[host].LandedBodyFixed is not null;
            if (overGround || EvaCameraUp is not { } camUp)
                releasedAttitude = FacingAttitude(phys.Position.Normalized, camForward);
            else
                releasedAttitude = FacingAttitudeAbout(camUp, camForward, releasedAttitude);
        }
        _flight = FlightSession.FromPhysics(phys with { Position = position, Velocity = velocity }, _flight?.Policy, World.Vessels[PrimaryVesselIndex].Vessel.Name)
            .WithAttitude(new AttitudeState(releasedAttitude.Normalized, Vec3.Zero));
        _attitude = new AttitudeState(releasedAttitude.Normalized, Vec3.Zero);
        _controls = _controls with { Attitude = _attitude.Value.Orientation };
        CommitFlightToWorld();
        LastCrewEvent = (UniversalTime, jump ? "jumped off a ladder" : "let go of the ladder");
        return null;
    }

    /// <summary>
    /// Plan 420: <paramref name="point"/> moved out along <paramref name="outward"/> (a unit vector) until a person's sphere stands <see cref="AirlockClearanceMetres"/> clear of every part box
    /// of <paramref name="host"/>, at most a metre; unchanged when it already does.
    /// </summary>
    private Vec3 ClearOfHost(WorldVessel host, in HostFrame frame, Vec3 point, Vec3 outward)
    {
        var boxes = CollisionBoxesOf(host.AssemblyParts, frame.Attitude);
        var clearance = EvaMotion.RadiusMetres + AirlockClearanceMetres;
        for (var t = 0.0; t <= 1.0; t += 0.02)
        {
            var candidate = point + outward * t;
            if (DistanceToBoxes(candidate, frame.Position, boxes) >= clearance)
                return candidate;
        }
        return point + outward;
    }

    /// <summary>
    /// One step of a person holding a ladder: pose = the host's pose times the held point, with the climb input moving the point
    /// along the axis (and on to a touching ladder at an end). Returns false when the hold ended without using the step (the host
    /// or ladder is gone, the ladder retracted, or the person jumped): the ordinary step then flies them free.
    /// </summary>
    private bool StepEvaHeld(double deltaTime, bool onRails = false)
    {
        var entry = World.Vessels[PrimaryVesselIndex];
        if (entry.EvaHold is not { } hold || !TryPrimaryPhys(out var phys, out var body) || IsCrashed)
            return false;
        // Plan 1020: under rails warp the person keeps holding the ladder and rides with the host, but does not climb (a climb step of seconds would be a leap) and cannot jump.
        var input = onRails ? EvaInput.None : CurrentEvaInput();

        // Up (the jetpack key) is the jump.
        if (input.Up > 0)
        {
            ReleaseLadder(jump: true);
            return false;
        }

        var ut1 = phys.UniversalTime + deltaTime;
        var host = FindHostIndex(hold, phys.Position, body, phys.UniversalTime);
        if (onRails && host >= 0)
        {
            // The rails step first, so the host's record is at ut1 and its pose needs no extrapolation (a long step is a curve, not a line). The nearby vessels are on rails too:
            // none is kept as a physics piece through a warp.
            var vesselsBefore = World.Vessels.Count;
            _unpacked.Clear();
            AdvanceRailsWithGround(new HashSet<int> { PrimaryVesselIndex }, deltaTime, RailsMaxStep);
            if (World.Vessels.Count != vesselsBefore)
                host = FindHostIndex(hold, phys.Position, body, ut1);
        }
        if (host < 0 || !TryHostFrame(host, body, ut1, out var frame))
        {
            ReleaseLadder();
            LastCrewEvent = (UniversalTime, "lost the ladder");
            return false;
        }
        // A vessel in the bubble moves while this step runs; extrapolate it, a held one is exact at ut1.
        if (!onRails && World.Vessels[host].LandedBodyFixed is null)
            frame = frame with { Position = frame.Position + frame.Velocity * deltaTime };

        var sites = LadderSitesOf(host);
        var current = -1;
        for (var i = 0; i < sites.Count; i++)
            if (sites[i].PartInstanceId == hold.PartInstanceId && sites[i].LadderIndex == hold.LadderIndex)
                current = i;
        if (current < 0 || !sites[current].Usable)
        {
            ReleaseLadder();
            LastCrewEvent = (UniversalTime, "lost the ladder");
            return false;
        }

        // Which way is up the axis: toward local up, so W climbs.
        var site = sites[current];
        var up = frame.Position.Normalized;
        var direction = Vec3.Dot(frame.Attitude.Rotate(site.Volume.Climb), up) >= 0 ? 1 : -1;
        var t = EvaLadder.Climb(hold.AxisPosition, input.Forward, direction, deltaTime, site.Volume.HalfLength, out var end);
        if (end != 0)
        {
            var usable = new List<LadderVolume>();
            var map = new List<int>();
            for (var i = 0; i < sites.Count; i++)
            {
                if (!sites[i].Usable)
                    continue;
                usable.Add(sites[i].Volume);
                map.Add(i);
            }
            var found = EvaLadder.FindTransfer(usable, map.IndexOf(current), end, out var otherEnd);
            if (found >= 0)
            {
                // The person moves on to the end of the next ladder, on its outward side (plan 420).
                site = sites[map[found]];
                t = otherEnd * site.Volume.HalfLength;
                hold = hold with
                {
                    PartInstanceId = site.PartInstanceId, LadderIndex = site.LadderIndex, AxisPosition = t,
                    Face = EvaLadder.OutwardFace,
                };
            }
        }
        hold = hold with { AxisPosition = t };
        World.SetEvaHold(PrimaryVesselIndex, hold);

        var point = EvaLadder.HoldPoint(site.Volume, t, hold.Face);
        var position = frame.Position + frame.Attitude.Rotate(point);
        var axisUp = frame.Attitude.Rotate(site.Volume.Climb) * (Vec3.Dot(frame.Attitude.Rotate(site.Volume.Climb), position.Normalized) >= 0 ? 1 : -1);
        var facing = frame.Attitude.Rotate(site.Volume.FaceDirection(hold.Face)) * -1;
        var attitude = FacingAttitude(axisUp.Normalized, facing);
        var velocity = PointVelocity(frame, position) + axisUp.Normalized * (EvaLadder.ClimbSpeedMetresPerSecond * System.Math.Clamp(input.Forward, -1.0, 1.0) * (end == 0 ? 1 : 0));

        var tankIndex = entry.Inventory?.IndexOf(EvaPropellantName) ?? -1;
        var propellant = tankIndex >= 0 ? entry.Inventory!.Tanks[tankIndex].Amount : 0;
        var next = new PhysicsState(body.Id, position, velocity, ut1, EvaMotion.MassKg(propellant));
        var state = new AttitudeState(attitude, Vec3.Zero);
        _flight = FlightSession.FromPhysics(next, _flight?.Policy, entry.Vessel.Name).WithAttitude(state);
        _attitude = state;
        _controls = _controls with { Attitude = attitude };
        _evaOnGround = false;
        IsLanded = false;
        LastEvaClearanceMetres = null;
        _crewMotion = new CrewMotion(
            OnGround: false, OnLadder: true,
            ClimbSpeed: EvaLadder.ClimbSpeedMetresPerSecond * System.Math.Clamp(input.Forward, -1.0, 1.0) * (end == 0 ? 1 : 0),
            TurnInput: 0, JetpackThrust: false);

        if (!onRails)
        {
            var skip = MaintainNearbyPhysics(deltaTime);
            skip.Add(PrimaryVesselIndex);
            AdvanceRailsWithGround(skip, deltaTime, RailsMaxStep);
        }
        CommitFlightToWorld();
        return true;
    }

    // ── Harness seams ────────────────────────────────────────────────────────────────────────────

    /// <summary>
    /// Harness seam (plan 214): put the controlled person beside the ladder nearest them that is usable now: level with the
    /// lower end of its axis plus 0.4 m, <paramref name="standOffMetres"/> out from its face, moving with the host. Returns null
    /// or why not. Not a game action: walking up to a ladder is the player's path.
    /// </summary>
    public string? PlaceEvaNearLadder(double standOffMetres = 0.4)
    {
        if (PrimaryKind != VesselKind.Eva)
            return "not outside";
        if (!TryPrimaryPhys(out var phys, out var body))
            return "no primary";
        (int Vessel, LadderSite Site, double Distance)? best = null;
        for (var i = 0; i < World.Vessels.Count; i++)
        {
            if (!TryHostFrame(i, body, phys.UniversalTime, out var host))
                continue;
            var relative = host.Attitude.Inverse.Rotate(phys.Position - host.Position);
            foreach (var site in LadderSitesOf(i))
            {
                if (!site.Usable)
                    continue;
                var d = EvaLadder.DistanceTo(site.Volume, relative);
                if (best is null || d < best.Value.Distance)
                    best = (i, site, d);
            }
        }
        if (best is not { } b)
            return "no usable ladder on any vessel";
        TryHostFrame(b.Vessel, body, phys.UniversalTime, out var frame);
        var up = frame.Position.Normalized;
        // The lower end along local up, and 0.4 m up the axis from it.
        var lowSign = Vec3.Dot(frame.Attitude.Rotate(b.Site.Volume.Climb), up) >= 0 ? -1 : 1;
        var t = lowSign * System.Math.Max(b.Site.Volume.HalfLength - 0.4, 0.0);
        var face = EvaLadder.OutwardFace;
        var local = EvaLadder.HoldPoint(b.Site.Volume, t, face) + b.Site.Volume.FaceDirection(face) * standOffMetres;
        var position = frame.Position + frame.Attitude.Rotate(local);
        var facing = frame.Attitude.Rotate(b.Site.Volume.FaceDirection(face)) * -1;
        var attitude = FacingAttitude(up, facing);
        var state = new AttitudeState(attitude, Vec3.Zero);
        var moved = new PhysicsState(body.Id, position, PointVelocity(frame, position), phys.UniversalTime, phys.Mass);
        _flight = FlightSession.FromPhysics(moved, _flight?.Policy, World.Vessels[PrimaryVesselIndex].Vessel.Name).WithAttitude(state);
        _attitude = state;
        _controls = _controls with { Attitude = attitude };
        _evaOnGround = false;
        CommitFlightToWorld();
        return null;
    }

    /// <summary>
    /// A text report (plan 214): per vessel with ladders, each ladder's part, shape, usability, centre and climb axis in the vessel's
    /// drawn body frame, the distance from the controlled person, and the hold if there is one.
    /// </summary>
    public string DescribeLadders()
    {
        var sb = new StringBuilder();
        TryPrimaryPhys(out var phys, out var body);
        if (EvaHold is { } hold)
            sb.Append("hold: host '").Append(hold.HostName).Append("' part ").Append(hold.PartInstanceId).Append(" ladder ")
              .Append(hold.LadderIndex.ToString(CultureInfo.InvariantCulture)).Append(" t=")
              .Append(hold.AxisPosition.ToString("0.000", CultureInfo.InvariantCulture)).Append(" face ")
              .Append(hold.Face.ToString(CultureInfo.InvariantCulture)).AppendLine();
        else
            sb.AppendLine("hold: none");
        if (EvaHold is { } held && FindHostIndex(held, phys.Position, body, phys.UniversalTime) is var hostIndex and >= 0
            && TryHostFrame(hostIndex, body, phys.UniversalTime, out var heldHost))
            sb.Append("  velocity relative to the held point ")
              .Append((phys.Velocity - PointVelocity(heldHost, phys.Position)).Magnitude.ToString("0.000", CultureInfo.InvariantCulture))
              .Append(" m/s; host speed ").Append(heldHost.Velocity.Magnitude.ToString("0.0", CultureInfo.InvariantCulture))
              .Append(" m/s; person at radial height ").Append((phys.Position.Magnitude - (body.EquatorialRadius ?? 0.0)).ToString("0.000", CultureInfo.InvariantCulture))
              .AppendLine(" m");
        for (var i = 0; i < World.Vessels.Count; i++)
        {
            var sites = LadderSitesOf(i);
            if (sites.Count == 0)
                continue;
            sb.Append("vessel ").Append(i.ToString(CultureInfo.InvariantCulture)).Append(" '").Append(World.Vessels[i].Vessel.Name)
              .Append("': ").Append(sites.Count.ToString(CultureInfo.InvariantCulture)).AppendLine(" ladder(s)");
            var havePerson = PrimaryKind == VesselKind.Eva && TryHostFrame(i, body, phys.UniversalTime, out _);
            foreach (var s in sites)
            {
                sb.Append("  ").Append(s.PartInstanceId).Append(' ').Append(s.PartName).Append('#').Append(s.LadderIndex.ToString(CultureInfo.InvariantCulture))
                  .Append(s.Retractable ? (s.Usable ? " [extended]" : " [retracted]") : "")
                  .Append(" centre ").Append(Fmt(s.Volume.Centre)).Append(" axis ").Append(Fmt(s.Volume.Climb))
                  .Append(" half ").Append(s.Volume.HalfLength.ToString("0.00", CultureInfo.InvariantCulture));
                if (havePerson && TryHostFrame(i, body, phys.UniversalTime, out var host))
                    sb.Append(" distance ").Append(EvaLadder.DistanceTo(s.Volume, host.Attitude.Inverse.Rotate(phys.Position - host.Position))
                        .ToString("0.00", CultureInfo.InvariantCulture)).Append(" m");
                sb.AppendLine();
            }
        }
        return sb.ToString();
    }

    private static string Fmt(Vec3 v) =>
        "(" + v.X.ToString("0.00", CultureInfo.InvariantCulture) + ", " + v.Y.ToString("0.00", CultureInfo.InvariantCulture)
        + ", " + v.Z.ToString("0.00", CultureInfo.InvariantCulture) + ")";
}
