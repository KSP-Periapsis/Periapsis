// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Robotics;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Periapsis.Sim.Messages;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Robotics;
using Periapsis.Sim.World;

namespace Periapsis.Sim.Presentation;

/// <summary>
/// Plan 447, robotics step 5: articulated dynamics. With <see cref="ArticulatedServos"/> on, a servo in a physics step is a joint with a drive (the spring and damper of its multipliers, the motor's limit), a load (the vessel's
/// acceleration field on what it carries) and an inertia (the link's, reduced by the base's when the base is free), advanced in closed form (<see cref="ServoDynamicsStep"/>); the vessel's angular momentum is conserved
/// across the swing (the base turns the other way: <c>I w + sum B q' </c> stays what the external torque makes it), and the joint's reaction is judged against the part's limit (<see cref="JointLoadEvent"/>,
/// an overload latches the joint and says so once). Off, or in rails warp, a servo follows its command kinematically as before (robotics step 4).
/// </summary>
public sealed partial class DemoFreePlaySession
{
    private readonly List<JointLoadEvent> _jointLoadEvents = new();
    private Dictionary<string, JointLoadEvent> _jointLoads = new(StringComparer.Ordinal);
    private readonly Dictionary<string, LinkSnapshot> _linkSnapshots = new(StringComparer.Ordinal);

    /// <summary>An acceleration field (assembly frame, m/s^2) added to the vessel's specific force before it loads the joints: the way a harness or a test puts a load on a joint in a vacuum (a centrifuge, a hard burn) without the flight that makes it.</summary>
    public Vec3 ServoLoadFieldAssembly { get; set; }

    /// <summary>A joint rate (degrees or metres per second) under this is at rest for the momentum bookkeeping.</summary>
    private const double RateEpsilon = 1e-12;

    /// <summary>The joint rate (degrees or metres per second) a joint must have had the step before to be posed exactly where it comes to rest (plan 469): below it the joint only creeps and the pose tolerance decides.</summary>
    private const double RestCatchUpRate = 1e-6;

    /// <summary>Plan 447: servos run their joint dynamics in physics steps (the game sets it with the install's joint geometry; a fixture that wants the kinematic servos of step 4 leaves it off).</summary>
    public bool ArticulatedServos { get; set; }

    /// <summary>The joints that carried a load worth reporting (from <see cref="JointConstants.LoadWarningRatio"/> of their limit) in the last step, in joint order.</summary>
    public IReadOnlyList<JointLoadEvent> LastJointLoadEvents => _jointLoadEvents;

    /// <summary>How many times a joint's load went over its limit since the session began (one count per latch, not per step).</summary>
    public int JointOverloadCount { get; private set; }

    /// <summary>The load a servo carried in the last dynamic step, or false when it has not run one.</summary>
    public bool TryGetJointLoad(string partInstanceId, out JointLoadEvent load) => _jointLoads.TryGetValue(partInstanceId, out load);

    private sealed class LinkSnapshot
    {
        public IReadOnlyList<CraftAssemblyPart>? Parts;
        public LinkMass Link;
        public Vec3 Axis;
    }

    /// <summary>Gives the primary vessel an angular velocity (body frame, rad/s): a harness or a test setting a craft tumbling.</summary>
    public void SetPrimaryAngularVelocity(Vec3 bodyRates)
    {
        var orientation = _attitude?.Orientation ?? _controls.Attitude;
        _attitude = new AttitudeState(orientation, bodyRates);
        _flight = _flight?.WithAttitude(_attitude);
    }

    // ── Surroundings ──────────────────────────────────────────────────────────────────

    /// <summary>The ground, a clamp or a pad holds the vessel: its base cannot turn from a swinging link, and the weight is what loads the joints.</summary>
    private bool ServoBaseHeld() => IsLanded;

    /// <summary>The vessel's specific force (acceleration without gravity) in the assembly frame: the push of the ground while it stands, else thrust and aerodynamic acceleration of the last physics step.</summary>
    private Vec3 ServoSpecificForceAssembly()
    {
        var world = Vec3.Zero;
        if (IsLanded)
        {
            if (TryGetPrimaryRelativeState(out var state, out var body) && state.Position.SqrMagnitude > 0)
                world = state.Position.Normalized * (body.Mu / state.Position.SqrMagnitude);
        }
        else if (_flight is { Mode: FlightMode.Physics } flight)
        {
            world = flight.LastThrustAccelerationWorldFrame + flight.LastAeroAccelerationWorldFrame;
        }
        if (world.SqrMagnitude <= 0)
            return ServoLoadFieldAssembly;
        return CraftAssembly.BodyToAssemblyPosition(EffectiveAttitude.Inverse.Rotate(world)) + ServoLoadFieldAssembly;
    }

    private LinkSnapshot SnapshotOf(IReadOnlyList<CraftAssemblyPart> parts, ServoLink link, ServoPart servoPart)
    {
        if (_linkSnapshots.TryGetValue(link.ServoId, out var kept) && ReferenceEquals(kept.Parts, parts))
            return kept;
        var (pivot, axis) = ServoPose.JointInFrame(parts[link.ServoIndex].LocalPose, servoPart.Geometry);
        var snap = kept ?? new LinkSnapshot();
        snap.Parts = parts;
        snap.Link = LinkMass.Of(parts, link.Moving, pivot);
        snap.Axis = axis;
        _linkSnapshots[link.ServoId] = snap;
        return snap;
    }

    /// <summary>The vessel's scalar inertia and centre of mass for a part list, cached on the list (a list is replaced, never edited, when a mass or a pose changes).</summary>
    private (double Inertia, Vec3 Com) VesselInertiaAndCom(IReadOnlyList<CraftAssemblyPart> parts)
    {
        // Plan 476: the held sums of the primary list (the one the step reads), brought along block by block when a servo moved a few parts.
        var (com, inertia) = MassOf(parts);
        return (inertia, com);
    }

    /// <summary>The angular momentum of the links' motion about the vessel's centre of mass in the body frame: <c>sum B_j q'_j</c> over the joints with a rate (rad/s), as the parts stand now.</summary>
    private Vec3 InternalMomentumBody(IReadOnlyList<CraftAssemblyPart> parts, ServoRig rig, Dictionary<string, ServoPart> lookup, IReadOnlyDictionary<string, ServoState> states, Vec3 com)
    {
        var sum = Vec3.Zero;
        foreach (var link in rig.Links)
        {
            if (link.Locked || !states.TryGetValue(link.ServoId, out var state) || System.Math.Abs(state.Rate) < RateEpsilon || !lookup.TryGetValue(link.ServoId, out var servoPart))
                continue;
            var snap = SnapshotOf(parts, link, servoPart);
            var unit = servoPart.Spec.IsLinear ? 1.0 : System.Math.PI / 180.0;
            sum += snap.Link.MomentumBasis(snap.Axis, com, servoPart.Spec.IsLinear) * (state.Rate * unit);
        }
        return sum.SqrMagnitude <= 0.0 ? sum : CraftAssembly.AssemblyAxialToBody(sum);
    }

    // ── The step ──────────────────────────────────────────────────────────────────────

    /// <summary>
    /// The dynamic step of every servo of the controlled vessel (see the class summary). Order is fixed (the smallest links first, by part order, the order the rig keeps reversed), each joint reading the others' state of
    /// the last step, so a save and resume reproduces it bit for bit.
    /// </summary>
    private void StepServosDynamic(WorldVessel entry, IReadOnlyList<CraftAssemblyPart> parts, IReadOnlyDictionary<string, ServoState> states, double seconds)
    {
        var lapJ = Periapsis.Sim.Diagnostics.FrameProfiler.Mark();
        var lookup = LookupFor(parts);
        var rig = RigFor(entry, parts);
        Periapsis.Sim.Diagnostics.FrameProfiler.Lap("rob.rig", ref lapJ);
        var pool = ServoPoolFraction(entry);
        _jointLoadEvents.Clear();
        _jointLoads.Clear();
        var specific = ServoSpecificForceAssembly();
        // The vessel's inertia and centre of mass are only needed against a free base (a landed craft's joint carries its load and the ground holds the base).
        var baseFree = !ServoBaseHeld() && AttitudeDynamicsAvailable() && _attitude is not null;
        var inertia = 0.0;
        var com = Vec3.Zero;
        if (baseFree)
        {
            (inertia, com) = VesselInertiaAndCom(parts);
            baseFree = inertia > 0;
        }
        var forceFactor = _physicsConfig?.JointBreakForceFactor ?? Periapsis.Data.Physics.PhysicsConfig.DefaultJointBreakFactor;
        var torqueFactor = _physicsConfig?.JointBreakTorqueFactor ?? Periapsis.Data.Physics.PhysicsConfig.DefaultJointBreakFactor;

        // The motion of the links before the step, for the base's reaction.
        var momentumBefore = baseFree ? InternalMomentumBody(parts, rig, lookup, states, com) : Vec3.Zero;

        Dictionary<string, ServoState>? changed = null;
        Dictionary<string, double>? from = null, to = null;
        var draw = 0.0;
        var anyRate = false;
        List<(string PartName, IReadOnlyList<string> Cuts, ServoDynamicsResult Result)>? breakCuts = null;
        var links = rig.Links;
        for (var li = links.Count - 1; li >= 0; li--)
        {
            var link = links[li];
            if (!states.TryGetValue(link.ServoId, out var state) || !lookup.TryGetValue(link.ServoId, out var servo) || !servo.Spec.IsPositionServo)
                continue;
            var spec = servo.Spec;
            var snap = SnapshotOf(parts, link, servo);
            var momentumBasis = baseFree ? snap.Link.MomentumBasis(snap.Axis, com, spec.IsLinear) : Vec3.Zero;
            var breaking = servo.Definition.Robotics;
            var ctx = new ServoDynamicsContext(
                spec, snap.Link, snap.Axis, specific, momentumBasis, baseFree ? inertia : 0.0, pool, servo.Definition.Robotics?.AutoShift, link.Locked,
                (breaking?.BreakingForce ?? 0.0) * forceFactor * JointConstants.BreakingScale,
                (breaking?.BreakingTorque ?? 0.0) * torqueFactor * JointConstants.BreakingScale);
            var result = ServoDynamicsStep.Advance(state, ctx, seconds);

            draw += ServoMotion.ElectricChargeRate(spec, result.Speed);
            if (System.Math.Abs(state.Rate) >= RateEpsilon || System.Math.Abs(result.State.Rate) >= RateEpsilon)
                anyRate = true;
            if (anyRate || result.Speed > 0.0)
                _servoMovedInStep = true;
            if (result.Ratio >= JointConstants.LoadWarningRatio)
            {
                var load = new JointLoadEvent(link.ServoId, result.Force, result.Torque, result.Ratio);
                _jointLoadEvents.Add(load);
                _jointLoads[link.ServoId] = load;
            }
            if (result.NewOverload)
            {
                if (JointsBreak && JointSeparationCuts(parts, link) is { Count: > 0 } cuts)
                    (breakCuts ??= new List<(string, IReadOnlyList<string>, ServoDynamicsResult)>()).Add((parts[link.ServoIndex].PartName, cuts, result));
                else
                    AnnounceJointOverload(parts[link.ServoIndex].PartName, result);
            }

            var next = result.State;
            var posedBefore = state.PosedCoordinate;
            next = next with { Posed = posedBefore };
            var moved = System.Math.Abs(next.Coordinate - posedBefore);
            // A joint that comes to rest after a real swing is posed exactly where it stopped. One that only creeps under a steady load (rates of 1e-8 a second, dipping under the epsilon now and then) is not: that
            // re-posed the whole craft on one step in six and rebuilt every pose-reading cache with it (plan 469, 189 of 1,200 steps with 20 hinges at rest on the 600-part craft); the pose tolerance posed it anyway.
            if (!link.Locked && (moved > ServoMotion.PoseTolerance(spec) || (moved > 1e-12 && System.Math.Abs(result.State.Rate) < RateEpsilon && System.Math.Abs(state.Rate) >= RestCatchUpRate)))
            {
                (from ??= new Dictionary<string, double>(StringComparer.Ordinal))[link.ServoId] = posedBefore;
                (to ??= new Dictionary<string, double>(StringComparer.Ordinal))[link.ServoId] = next.Coordinate;
                next = next with { Posed = null };
            }
            else if (moved <= 1e-12)
            {
                next = next with { Posed = null };
            }
            if (next != state)
                (changed ??= new Dictionary<string, ServoState>(states, StringComparer.Ordinal))[link.ServoId] = next;
        }
        _servoDrawRate = draw;
        Periapsis.Sim.Diagnostics.FrameProfiler.Lap("rob.joints", ref lapJ);
        if (changed is null)
            return;
        // The cut runs on the way out of the step, whatever else the step did (the part lists below are the ones the joints were judged on).
        try
        {
            StepServosDynamicApply(rig, parts, lookup, changed, from, to, baseFree, anyRate, momentumBefore, inertia, seconds, ref lapJ);
        }
        finally
        {
            if (breakCuts is not null)
                BreakOverloadedJoints(breakCuts);
        }
    }

    private void StepServosDynamicApply(ServoRig rig, IReadOnlyList<CraftAssemblyPart> parts, Dictionary<string, ServoPart> lookup, Dictionary<string, ServoState> changed,
        Dictionary<string, double>? from, Dictionary<string, double>? to, bool baseFree, bool anyRate, Vec3 momentumBefore, double inertia, double seconds, ref long lapJ)
    {
        World.SetServoStates(PrimaryVesselIndex, changed);
        if (from is not null && to is not null)
        {
            var fresh = rig.Repose(parts, ServoParts, from, to, ignoreTolerance: true);
            Periapsis.Sim.Diagnostics.FrameProfiler.Lap("rob.repose", ref lapJ);
            if (!ReferenceEquals(fresh, parts))
                CommitFreshPrimaryParts(parts, fresh, posesChanged: true);
            Periapsis.Sim.Diagnostics.FrameProfiler.Lap("rob.commit", ref lapJ);
        }
        if (baseFree && anyRate)
            ApplyBaseReaction(rig, lookup, changed, momentumBefore, inertia, seconds);
        Periapsis.Sim.Diagnostics.FrameProfiler.Lap("rob.reaction", ref lapJ);
    }

    /// <summary>
    /// The base turns the other way from the swing: the vessel's angular momentum <c>I w + H</c> (<c>H</c> the links' motion about the centre of mass) is what the external torque of the step makes it, so the new
    /// angular velocity is <c>(L - H') / I'</c> with the inertia and the links' motion as the parts stand after the re-pose. The scalar inertia is the vessel's own (plan 020), so the conserved momentum is that of this model.
    /// </summary>
    private void ApplyBaseReaction(ServoRig rig, Dictionary<string, ServoPart> lookup, IReadOnlyDictionary<string, ServoState> statesAfter, Vec3 momentumBefore, double inertiaBefore, double seconds)
    {
        if (_attitude is not { } attitude || World.Vessels.Count <= PrimaryVesselIndex || World.Vessels[PrimaryVesselIndex].AssemblyParts is not { Count: > 0 } partsAfter)
            return;
        var (inertiaAfter, comAfter) = VesselInertiaAndCom(partsAfter);
        if (inertiaAfter <= 0)
            return;
        var momentumAfter = InternalMomentumBody(partsAfter, rig, lookup, statesAfter, comAfter);
        // L is constant in the inertial frame. The attitude integrator turns the body by w' over the step (<c>Orientation * dq(w')</c>), so the body-frame momentum the step ends with is the old one turned back by that
        // rotation: solve <c>I' w' + H' = dq(w')^-1 L</c> for w' by fixed point (the rotation moves the answer by a share of the step's turn, so a handful of iterations reach rounding).
        var total = attitude.AngularVelocity * inertiaBefore + momentumBefore;
        var omega = (total - momentumAfter) / inertiaAfter;
        for (var i = 0; i < 6; i++)
        {
            var angle = omega.Magnitude * seconds;
            var turned = angle > 0.0 ? Quat.FromAxisAngle(omega, angle).Inverse.Rotate(total) : total;
            omega = (turned - momentumAfter) / inertiaAfter;
        }
        _attitude = attitude with { AngularVelocity = omega };
        _flight = _flight?.WithAttitude(_attitude);
    }

    /// <summary>
    /// Plan 503: an overloaded servo joint comes apart (the part's <c>breakingForce</c>/<c>breakingTorque</c> times the physics factors are the limit, <see cref="ServoDynamicsStep"/> judges the load). Off, an overload only
    /// holds the joint and says so (plan 447). The game turns it on with <see cref="ArticulatedServos"/>.
    /// </summary>
    public bool JointsBreak { get; set; }

    /// <summary>How many joints have come apart under load since the session began.</summary>
    public int JointBreakCount { get; private set; }

    /// <summary>
    /// The parts whose parent edge is cut to separate a servo's moving side from the rest: every tree edge between a part of the link and one that is not (the child end of it, which travels with its subtree away from the root).
    /// Empty when the link has no part or touches nothing else.
    /// </summary>
    private static List<string> JointSeparationCuts(IReadOnlyList<CraftAssemblyPart> parts, ServoLink link)
    {
        var cuts = new List<string>();
        if (link.Moving.Count == 0)
            return cuts;
        var moving = new HashSet<int>(link.Moving);
        var index = new Dictionary<string, int>(parts.Count, StringComparer.Ordinal);
        for (var i = 0; i < parts.Count; i++)
            index[parts[i].PartInstanceId] = i;
        for (var i = 0; i < parts.Count; i++)
        {
            var parentId = parts[i].ParentInstanceId;
            if (string.IsNullOrEmpty(parentId) || !index.TryGetValue(parentId!, out var p))
                continue;
            if (moving.Contains(i) != moving.Contains(p))
                cuts.Add(parts[i].PartInstanceId);
        }
        return cuts;
    }

    private void BreakOverloadedJoints(List<(string PartName, IReadOnlyList<string> Cuts, ServoDynamicsResult Result)> breaks)
    {
        var ci = System.Globalization.CultureInfo.InvariantCulture;
        var all = new List<string>();
        foreach (var b in breaks)
            all.AddRange(b.Cuts);
        if (SplitAtParts(PrimaryVesselIndex, all, withEjection: false) is not null)
        {
            // Nothing came apart (the cut found no second piece): the joint holds as an overloaded one does.
            foreach (var b in breaks)
                AnnounceJointOverload(b.PartName, b.Result);
            return;
        }
        foreach (var b in breaks)
        {
            JointOverloadCount++;
            JointBreakCount++;
            PostMessage(MessageCategory.Vessel, MessageSeverity.Warning, Periapsis.Data.Localization.OwnText.Get("#PERI_msg_joint_broke", PartTitleOf(b.PartName)),
                Periapsis.Data.Localization.OwnText.Get("#PERI_msg_joint_broke_text", (b.Result.Ratio * 100.0).ToString("0", ci), (b.Result.Force / 1000.0).ToString("0.#", ci), (b.Result.Torque / 1000.0).ToString("0.#", ci)));
        }
    }

    private void AnnounceJointOverload(string partName, ServoDynamicsResult result)
    {
        JointOverloadCount++;
        var ci = System.Globalization.CultureInfo.InvariantCulture;
        PostMessage(MessageCategory.Vessel, MessageSeverity.Warning, Periapsis.Data.Localization.OwnText.Get("#PERI_msg_joint_over", PartTitleOf(partName)),
            Periapsis.Data.Localization.OwnText.Get("#PERI_msg_joint_over_text", (result.Ratio * 100.0).ToString("0", ci), (result.Force / 1000.0).ToString("0.#", ci), (result.Torque / 1000.0).ToString("0.#", ci)));
    }
}
