// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;
using Periapsis.Data.Physics;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Periapsis.Sim.Robotics;

namespace Periapsis.Sim.Aero;

/// <summary>
/// The motion of a moving link of the vessel relative to the vessel (plan 458, robotics step 6): what the aero flow rule adds to the air a part of that link meets. A point at <c>p</c> (the same frame as the
/// part poses) moves with <c>Velocity + AngularVelocity x (p - Pivot)</c> relative to the vessel, so the air it meets is the vessel's velocity relative to the air plus the vessel's turning speed at the point
/// (plan 355) plus this. A rotor's blades are the first user; a swinging arm's or a sliding piston's parts are the same term (<c>robotics-aero-on-links</c>).
/// </summary>
/// <param name="AngularVelocity">The link's angular velocity relative to the vessel, rad/s, in the vessel frame of the parts.</param>
/// <param name="Pivot">A point on the link's axis, in the vessel frame of the parts.</param>
/// <param name="Velocity">The link's translation relative to the vessel (a piston's slide), m/s.</param>
/// <param name="MachPerSpeed">One over the speed of sound: the local Mach number is this times the local speed. Needed because a hovering vessel has no airspeed to take the ratio from.</param>
/// <param name="FlowPoint">
/// The point (the frame of the part poses) at which the link's velocity is read instead of the part's lift point; null reads it at the lift point. A blade's <c>displaceVelocity</c> and <c>velocityOffset</c> (2.0 to 5.8 m
/// along its own X on the 9 install blades, against a lift point 0.1 to 1.2 m out): the air a blade meets is the one at that displaced point <c>[H]</c> (the file names the keys, not the rule).
/// </param>
/// <param name="Outer">plan 463: further links this one hangs on (a hinge carried by another hinge or a piston): their velocities at the point add to this one's. Null for a part on one link.</param>
public readonly record struct LinkMotion(Vec3 AngularVelocity, Vec3 Pivot, Vec3 Velocity, double MachPerSpeed, Vec3? FlowPoint = null, IReadOnlyList<LinkMotion>? Outer = null)
{
    /// <summary>The velocity of the link at <paramref name="point"/> relative to the vessel.</summary>
    public Vec3 VelocityAt(Vec3 point)
    {
        var v = Velocity + Vec3.Cross(AngularVelocity, point - Pivot);
        if (Outer is { } outer)
            for (var i = 0; i < outer.Count; i++)
                v += outer[i].VelocityAt(point);
        return v;
    }
}

/// <summary>One rotor's blades for the aero sampler (plan 458): the axis and pivot in the body frame of the CoM-relative parts the sampler takes, the spin, the pitch and which parts are the blades.</summary>
/// <param name="RotorId">The rotor part's instance id.</param>
/// <param name="Pivot">A point on the spin axis, CoM-relative, body frame.</param>
/// <param name="Axis">The unit spin axis, body frame; a positive <paramref name="Omega"/> turns right-handed about it.</param>
/// <param name="Omega">The spin, rad/s (signed).</param>
/// <param name="PitchFraction">The blades' pitch as a fraction of each blade's own control range, -1 to 1.</param>
/// <param name="BladeIds">The instance ids of the blade parts the rotor carries.</param>
/// <param name="ThrustAxis">
/// The direction a positive pitch pushes the vessel, body frame, unit: the rotor's top (the part's own +Y through the assembly-to-body map, a polar direction). Null: the spin axis. <paramref name="Axis"/> is the spin
/// axis, an axial vector (the same assembly axis through <c>AssemblyAxialToBody</c>), which the assembly-to-body reflection can point the other way.
/// </param>
/// <param name="BladeControls">plan 470: per blade instance id, what the craft saves on that blade's control surface that is not the part config's own (the ignore flags, the authority limiter); null or absent for a blade that is the part's own.</param>
public sealed record RotorBladeSet(string RotorId, Vec3 Pivot, Vec3 Axis, double Omega, double PitchFraction, IReadOnlyList<string> BladeIds, Vec3? ThrustAxis = null, IReadOnlyDictionary<string, Periapsis.Sim.Robotics.BladeControl>? BladeControls = null)
{
    /// <summary>What the craft saves on the blade (see <paramref name="BladeControls"/>), or null.</summary>
    public Periapsis.Sim.Robotics.BladeControl? ControlOf(string bladeId) => BladeControls is not null && BladeControls.TryGetValue(bladeId, out var c) ? c : null;

    /// <summary>The direction a positive pitch pushes: <see cref="ThrustAxis"/>, else <see cref="Axis"/>.</summary>
    public Vec3 Push => ThrustAxis ?? Axis;
}

/// <summary>The rotors of a vessel for one aero sample (plan 458): the sets and what every set needs in common. Built per step (the spin changes every step) by the session; read-only after.</summary>
public sealed class RotorAeroSet
{
    /// <summary><c>[H]</c> The samples of one revolution a rotor's blade force is averaged over. plan 458 measured 4, 8 and 16 within 1 % of each other on a ring of blades; a one-blade rotor is the case that depends on it most.</summary>
    public const int DefaultAzimuthSamples = 8;

    /// <summary>A spin under this (rad/s) is a stopped rotor: its blades are sampled where they stand, not averaged over a revolution.</summary>
    public const double StoppedOmega = 1e-3;

    private readonly Dictionary<string, int> _rotorOfBlade = new(StringComparer.Ordinal);

    public RotorAeroSet(IReadOnlyList<RotorBladeSet> rotors, double machPerSpeed, int azimuthSamples = DefaultAzimuthSamples)
    {
        Guard.ThrowIfNull(rotors);
        Rotors = rotors;
        MachPerSpeed = machPerSpeed;
        AzimuthSamples = System.Math.Max(1, azimuthSamples);
        for (var i = 0; i < rotors.Count; i++)
        {
            foreach (var id in rotors[i].BladeIds)
                _rotorOfBlade.TryAdd(id, i);
        }
    }

    private RotorAeroSet(RotorAeroSet source, Vec3 steerCommand, Quat controlFrame)
    {
        Rotors = source.Rotors;
        MachPerSpeed = source.MachPerSpeed;
        AzimuthSamples = source.AzimuthSamples;
        _rotorOfBlade = source._rotorOfBlade;
        SteerCommand = steerCommand;
        ControlFrame = controlFrame;
    }

    public IReadOnlyList<RotorBladeSet> Rotors { get; }

    /// <summary>
    /// plan 463: what the control law asks of the blades that steer (a blade whose module does not ignore pitch, yaw or roll: the 3 heli blades): per control axis (pitch X, yaw Y, roll Z) in
    /// [-1, 1], in the control frame <see cref="ControlFrame"/>. Zero: no steering (the blades fly at the rotor's pitch).
    /// </summary>
    public Vec3 SteerCommand { get; } = Vec3.Zero;

    /// <summary>plan 463: the body-frame rotation of the vessel's control part (plan 089), the frame <see cref="SteerCommand"/> and the steering authority are in.</summary>
    public Quat ControlFrame { get; } = Quat.Identity;

    /// <summary>A copy of the set that steers its steerable blades with <paramref name="command"/> (control frame <paramref name="controlFrame"/>); the rotors and the spin are shared.</summary>
    public RotorAeroSet WithSteering(Vec3 command, Quat controlFrame) => new(this, command, controlFrame);

    /// <summary>One over the speed of sound at the vessel's altitude (0 without a stock atmosphere: no Mach effect).</summary>
    public double MachPerSpeed { get; }

    public int AzimuthSamples { get; }

    /// <summary>True for a part that is a blade of one of the rotors: the ordinary lifting-surface path skips it (the rotor samples it).</summary>
    public bool IsBlade(string partInstanceId) => _rotorOfBlade.ContainsKey(partInstanceId);

    /// <summary>plan 470: true for a blade of one of the rotors that steers, with what the craft saves on it (<see cref="RotorBladeSet.BladeControls"/>) over the part config's <paramref name="entry"/>.</summary>
    public bool BladeSteers(string partInstanceId, LiftingSurfaceEntry entry) =>
        _rotorOfBlade.TryGetValue(partInstanceId, out var i) && RotorBladeAero.Steers(entry, Rotors[i].ControlOf(partInstanceId));

    /// <summary>The index in <see cref="Rotors"/> of the rotor that carries the blade, or -1.</summary>
    public int RotorOf(string partInstanceId) => _rotorOfBlade.TryGetValue(partInstanceId, out var i) ? i : -1;
}

/// <summary>What one rotor's blades did in a sample (plan 458).</summary>
/// <param name="RotorId">The rotor part's id.</param>
/// <param name="Force">Net aerodynamic force of the blades, N, body frame.</param>
/// <param name="Torque">Net torque of the blades about the vessel's centre of mass, N m, body frame.</param>
/// <param name="AxisTorque">The torque about the rotor's own axis through its pivot, N m (negative while the blades resist the spin): what the rotor's rate equation sees.</param>
/// <param name="Thrust">The force along the rotor's push direction (<see cref="RotorBladeSet.Push"/>), N.</param>
public readonly record struct RotorBladeReading(string RotorId, Vec3 Force, Vec3 Torque, double AxisTorque, double Thrust);

/// <summary>The blades of every rotor in one sample: the sum and the per-rotor readings.</summary>
public readonly record struct RotorBladeResult(Vec3 Force, Vec3 Torque, IReadOnlyList<RotorBladeReading> Readings)
{
    public static RotorBladeResult Zero => new(Vec3.Zero, Vec3.Zero, System.Array.Empty<RotorBladeReading>());
}

/// <summary>
/// plan 458, robotics step 6: the aerodynamic force of a rotor's blades. A blade is a lifting surface (plans 168, 215); at azimuth <c>psi</c> of its revolution it meets the air at the vessel's velocity relative to the air
/// plus the vessel's turning speed at the blade plus the blade's own speed <c>omega x r</c> about the rotor's axis (<see cref="LinkMotion"/>), at the pitch the rotor commands. No blade is posed per step: the force is the mean over
/// <see cref="RotorAeroSet.AzimuthSamples"/> evenly spaced azimuths of one revolution, each sample the blade turned rigidly about the axis through the pivot, applied at the blade's own lift point as the ordinary surface path
/// would. A set of blades that is rotationally symmetric then has no mean side force; a set that is not (one blade, two) averages the same, and the ripple a real rotor has is not simulated. A stopped rotor samples its blades
/// where they stand, which is what the ordinary path does.
/// </summary>
public static class RotorBladeAero
{
    /// <summary>
    /// Samples the blades of <paramref name="set"/> among <paramref name="parts"/> (CoM-relative, body frame: what <see cref="VesselAeroSampler.Sample"/> takes). Works at zero airspeed (a hovering rotor still turns its own blades through the air).
    /// </summary>
    /// <param name="velocity">The vessel's velocity relative to the air, body frame (may be zero).</param>
    /// <param name="density">The air density, kg/m^3; zero gives a zero result.</param>
    /// <param name="angularVelocityBody">The vessel's angular velocity, body frame.</param>
    public static RotorBladeResult Sample(
        RotorAeroSet set,
        IReadOnlyList<CraftAssemblyPart> parts,
        Vec3 velocity,
        double density,
        PhysicsConfig physics,
        IReadOnlyDictionary<string, LiftingSurfaceEntry>? surfaces,
        VesselDragOcclusion? occlusion,
        Vec3 angularVelocityBody)
    {
        Guard.ThrowIfNull(set);
        Guard.ThrowIfNull(parts);
        Guard.ThrowIfNull(physics);
        if (density <= 0 || surfaces is null || set.Rotors.Count == 0)
            return RotorBladeResult.Zero;

        var count = set.Rotors.Count;
        var force = new Vec3[count];
        var torque = new Vec3[count];
        var speed = velocity.Magnitude;
        var mach = speed * set.MachPerSpeed;
        var turns = new Quat[]?[count];
        var ks = AzimuthsPerRotor(set, parts);
        for (var i = 0; i < parts.Count; i++)
        {
            var part = parts[i];
            var r = set.RotorOf(part.PartInstanceId);
            if (r < 0 || !surfaces.TryGetValue(part.PartName, out var entry)
                || occlusion?.DisabledLiftingSurfaces?.Contains(part.PartInstanceId) == true
                || physics.ResolveSurfaceCurveSet(entry) is not { } curveSet)
                continue;
            var rotor = set.Rotors[r];
            Vec3? col = occlusion?.CentreOfLiftOffsets is { } cols && cols.TryGetValue(part.PartInstanceId, out var offset) ? offset : null;
            var control = rotor.ControlOf(part.PartInstanceId);
            var deflection = CollectiveDeflection(rotor, part, entry, control);
            var steer = Steers(entry, control) && set.SteerCommand.SqrMagnitude > 0;
            var (f, t) = SampleBlade(set, rotor, part, entry, curveSet, velocity, speed, mach, density, physics, deflection, col, angularVelocityBody, steer, control,
                CarrierOf(occlusion, part.PartInstanceId, set.MachPerSpeed), ks[r], ref turns[r]);
            force[r] += f;
            torque[r] += t;
        }

        var total = Vec3.Zero;
        var totalTorque = Vec3.Zero;
        var readings = new RotorBladeReading[count];
        for (var r = 0; r < count; r++)
        {
            var rotor = set.Rotors[r];
            var axisTorque = Vec3.Dot(rotor.Axis, torque[r] - Vec3.Cross(rotor.Pivot, force[r]));
            readings[r] = new RotorBladeReading(rotor.RotorId, force[r], torque[r], axisTorque, Vec3.Dot(force[r], rotor.Push));
            total += force[r];
            totalTorque += torque[r];
        }
        return new RotorBladeResult(total, totalTorque, readings);
    }

    /// <summary>
    /// The deflection the rotor's collective pitch gives a blade, radians, in the blade's own convention. A positive pitch makes the blades push along the rotor's +axis whichever way a blade's own normal points (a mirrored or flipped blade,
    /// plan 380's variants): the sign follows the normal's side of the axis <c>[H]</c>. plan 470: a blade saved with <c>deployInvert</c> pitches the other way (the second rear rotor of the stock helicopter, which cancels the first's lift).
    /// </summary>
    private static double CollectiveDeflection(RotorBladeSet rotor, CraftAssemblyPart part, LiftingSurfaceEntry entry, BladeControl? control)
    {
        var normal = part.LocalPose.Rotation.Rotate(CraftAssembly.AssemblyToBodyPosition(entry.NormalAxis switch { 'X' => Vec3.UnitX, 'Y' => Vec3.UnitY, _ => Vec3.UnitZ } * entry.NormalSign));
        var side = Vec3.Dot(normal, rotor.Push) < 0.0 ? -1.0 : 1.0;
        return (control?.DeployInvert == true ? -side : side) * rotor.PitchFraction * (entry.ControlRangeDegrees ?? 0.0) * System.Math.PI / 180.0;
    }

    /// <summary>One blade's mean force and torque about the centre of mass over a revolution (or where it stands when the rotor is stopped).</summary>
    private static (Vec3 Force, Vec3 Torque) SampleBlade(
        RotorAeroSet set, RotorBladeSet rotor, CraftAssemblyPart part, LiftingSurfaceEntry entry, LiftingSurfaceCurveSet curveSet,
        Vec3 velocity, double speed, double mach, double density, PhysicsConfig physics, double deflection, Vec3? col, Vec3 angularVelocityBody, bool steer, BladeControl? control,
        LinkMotion? carrier, int k, ref Quat[]? turns)
    {
        var stopped = System.Math.Abs(rotor.Omega) < RotorAeroSet.StoppedOmega;
        turns ??= TurnsOf(rotor, set.AzimuthSamples);
        var linkBase = stopped ? carrier : Compose(new LinkMotion(rotor.Axis * rotor.Omega, rotor.Pivot, Vec3.Zero, set.MachPerSpeed), carrier);
        // A blade with a displaced velocity (displaceVelocity and velocityOffset, in its own axes) meets the air at that point, not at its lift point.
        Vec3? displaced = !stopped && entry.DisplaceVelocity && entry.VelocityOffset is { Length: 3 } vo ? CraftAssembly.AssemblyToBodyPosition(new Vec3(vo[0], vo[1], vo[2])) : null;
        var force = Vec3.Zero;
        var torque = Vec3.Zero;
        for (var s = 0; s < k; s++)
        {
            Pose pose;
            LinkMotion? link = linkBase;
            if (stopped)
                pose = part.LocalPose;
            else
            {
                var turn = turns[s * (set.AzimuthSamples / k)];
                var pos = part.LocalPose.Position;
                pose = new Pose(rotor.Pivot + turn.Rotate(pos - rotor.Pivot), (turn * part.LocalPose.Rotation).Normalized);
                if (displaced is { } offset)
                    link = linkBase!.Value with { FlowPoint = pose.Position + pose.Rotation.Rotate(offset) };
            }
            var d = deflection;
            // plan 463: a steering blade follows the control command the way a wing's control surface does; as it turns, the sign of its response on each axis turns with it (a cyclic).
            if (steer)
            {
                // plan 784 [H]: precessionControl reads the signs at the pose a quarter turn ahead along the spin (the phase advance); the deflection still acts at this pose.
                var (signPose, signLink) = control?.PrecessionControl == true && !stopped ? Advance(rotor, pose, link) : (pose, link);
                d += SteerDeflection(set, signPose, entry, curveSet, velocity, speed, mach, density, physics, col, angularVelocityBody, signLink, control, deflection);
            }
            var (f, t) = VesselAeroSampler.SampleLiftingSurface(pose, entry, curveSet, Quat.Identity, velocity, speed, mach, density, physics, d, col, angularVelocityBody, link);
            force += f;
            torque += t;
        }
        return (force / k, torque / k);
    }

    /// <summary>plan 784 <c>[H]</c>: the blade's pose and link a quarter turn further along the rotor's spin (the sense of <see cref="RotorBladeSet.Omega"/>), turned rigidly about the axis through the pivot.</summary>
    public static (Pose Posed, LinkMotion? Link) Advance(RotorBladeSet rotor, Pose pose, LinkMotion? link)
    {
        var turn = Quat.FromAxisAngle(rotor.Axis, System.Math.Sign(rotor.Omega) * 0.5 * System.Math.PI);
        var posed = new Pose(rotor.Pivot + turn.Rotate(pose.Position - rotor.Pivot), (turn * pose.Rotation).Normalized);
        var moved = link is { FlowPoint: { } fp } l ? l with { FlowPoint = rotor.Pivot + turn.Rotate(fp - rotor.Pivot) } : link;
        return (posed, moved);
    }

    /// <summary>plan 682: the motion of the hinge or piston link the blade (and so its rotor) hangs on, null when it hangs on none that moves.</summary>
    private static LinkMotion? CarrierOf(VesselDragOcclusion? occlusion, string partId, double machPerSpeed) =>
        occlusion?.PartLinks is { } links && links.TryGetValue(partId, out var link) ? link with { MachPerSpeed = machPerSpeed } : null;

    /// <summary>plan 682: the blade's spin with the carrier's velocity added at the same point (<see cref="LinkMotion.Outer"/>); the spin alone with no carrier.</summary>
    private static LinkMotion Compose(LinkMotion spin, LinkMotion? carrier) => carrier is { } c ? spin with { Outer = new[] { c } } : spin;

    /// <summary>The rotation of the rotor's blades about its axis at each of the <paramref name="k"/> azimuths of a revolution.</summary>
    private static Quat[] TurnsOf(RotorBladeSet rotor, int k)
    {
        var turns = new Quat[k];
        for (var s = 0; s < k; s++)
            turns[s] = Quat.FromAxisAngle(rotor.Axis, 2.0 * System.Math.PI * s / k);
        return turns;
    }

    /// <summary>
    /// plan 472: the azimuths each rotor's blades are averaged over: <see cref="RotorAeroSet.AzimuthSamples"/> (a stopped rotor: 1), except for a ring that already stands at a revolution's azimuths. A rotor with at least that many
    /// blades whose largest gap between neighbours (about the spin axis) is no wider than one azimuth step is sampled where its blades stand (1 azimuth each): the ring is the sweep, and sweeping 24 blades through 8 azimuths
    /// each only meets the same poses 8 times over (192 blades cost 1,536 surface samples, now 192). A blade on the axis (no azimuth of its own) or a ring with a gap keeps the full sweep.
    /// </summary>
    private static int[] AzimuthsPerRotor(RotorAeroSet set, IReadOnlyList<CraftAssemblyPart> parts)
    {
        var count = set.Rotors.Count;
        var ks = new int[count];
        var full = set.AzimuthSamples;
        List<double>?[]? angles = null;
        for (var r = 0; r < count; r++)
        {
            var rotor = set.Rotors[r];
            ks[r] = System.Math.Abs(rotor.Omega) < RotorAeroSet.StoppedOmega ? 1 : full;
            if (ks[r] > 1 && rotor.BladeIds.Count >= full)
                (angles ??= new List<double>?[count])[r] = new List<double>(rotor.BladeIds.Count);
        }
        if (angles is null)
            return ks;
        for (var i = 0; i < parts.Count; i++)
        {
            var r = set.RotorOf(parts[i].PartInstanceId);
            if (r < 0 || angles[r] is not { } list)
                continue;
            var rotor = set.Rotors[r];
            var offset = parts[i].LocalPose.Position - rotor.Pivot;
            var radial = offset - rotor.Axis * Vec3.Dot(offset, rotor.Axis);
            if (radial.SqrMagnitude < 1e-6)
            {
                angles[r] = null;
                continue;
            }
            // The azimuth about the axis, from a fixed direction in the plane normal to it.
            var e1 = System.Math.Abs(rotor.Axis.X) < 0.9 ? Vec3.UnitX : Vec3.UnitY;
            e1 = (e1 - rotor.Axis * Vec3.Dot(e1, rotor.Axis)).Normalized;
            var e2 = Vec3.Cross(rotor.Axis, e1);
            list.Add(System.Math.Atan2(Vec3.Dot(radial, e2), Vec3.Dot(radial, e1)));
        }
        var step = 2.0 * System.Math.PI / full;
        for (var r = 0; r < count; r++)
        {
            if (angles![r] is not { Count: > 0 } list || list.Count < full)
                continue;
            list.Sort();
            var widest = list[0] + 2.0 * System.Math.PI - list[^1];
            for (var j = 1; j < list.Count; j++)
                widest = System.Math.Max(widest, list[j] - list[j - 1]);
            if (widest <= step * 1.0001)
                ks[r] = 1;
        }
        return ks;
    }

    /// <summary>
    /// plan 463: true for a blade that steers: its module has a control range and does not ignore all of pitch, yaw and roll, and it is no airbrake. The 3 install heli blades
    /// (<c>ignorePitch</c>, <c>ignoreYaw</c>, <c>ignoreRoll</c> absent, so false) are the ones; the 6 propeller and fan blades ignore all three.
    /// </summary>
    public static bool Steers(LiftingSurfaceEntry entry, BladeControl? control = null) =>
        !entry.IsAirbrake && entry.ControlRangeDegrees is { } range && range > 0
        && !((control?.IgnorePitch ?? entry.IgnorePitch) && (control?.IgnoreYaw ?? entry.IgnoreYaw) && (control?.IgnoreRoll ?? entry.IgnoreRoll));

    /// <summary>
    /// plan 470 <c>[H]</c>: the deflection a steering blade may use for control, radians: its control range times its <c>authorityLimiter</c> (percent; the craft's saved value, else the part config's, else all of the range). The collective
    /// pitch of the rotor is not limited by it. The install's blades all come to about 3 degrees (a fan blade 60 degrees at 5 percent, a heli blade 15 at 20, the stock helicopter's saved 3 percent of 60 is 1.8).
    /// </summary>
    public static double SteerRangeRadians(LiftingSurfaceEntry entry, BladeControl? control)
    {
        var share = (control?.AuthorityLimiterPercent ?? entry.AuthorityLimiter) is { } percent ? System.Math.Clamp(percent / 100.0, 0.0, 1.5) : 1.0;
        return (entry.ControlRangeDegrees ?? 0.0) * System.Math.PI / 180.0 * share;
    }

    /// <summary>The blade of <paramref name="part"/> at azimuth step <paramref name="s"/> of its revolution (turned rigidly about the axis through the pivot) and the link motion it meets the air with (null for a stopped rotor).</summary>
    private static (Pose Posed, LinkMotion? Link) BladeAt(RotorAeroSet set, RotorBladeSet rotor, CraftAssemblyPart part, LiftingSurfaceEntry entry, int s, bool stopped, Quat[] turns, LinkMotion? carrier)
    {
        if (stopped)
            return (part.LocalPose, carrier);
        var linkBase = Compose(new LinkMotion(rotor.Axis * rotor.Omega, rotor.Pivot, Vec3.Zero, set.MachPerSpeed), carrier);
        // A blade with a displaced velocity (displaceVelocity and velocityOffset, in its own axes) meets the air at that point, not at its lift point.
        Vec3? displaced = entry.DisplaceVelocity && entry.VelocityOffset is { Length: 3 } vo ? CraftAssembly.AssemblyToBodyPosition(new Vec3(vo[0], vo[1], vo[2])) : null;
        var turn = turns[s];
        var posed = new Pose(rotor.Pivot + turn.Rotate(part.LocalPose.Position - rotor.Pivot), (turn * part.LocalPose.Rotation).Normalized);
        var link = displaced is { } offset ? linkBase with { FlowPoint = posed.Position + posed.Rotation.Rotate(offset) } : linkBase;
        return (posed, link);
    }

    /// <summary>
    /// The torque change of a full positive steering deflection of a blade at this pose, in the control frame (half of the torque at +range minus the torque at -range, as <see cref="ControlSurfaces"/> measures a wing's), about the
    /// blade's collective pitch <paramref name="collective"/>: plan 470, a blade at a large collective is past the peak of its lift curve and answers a steering deflection far less than a flat one (measured at zero it told the control
    /// law five times what the stock helicopter's blades gave).
    /// </summary>
    private static Vec3 Response(
        RotorAeroSet set, Pose posed, LiftingSurfaceEntry entry, LiftingSurfaceCurveSet curveSet, Vec3 velocity, double speed, double mach, double density,
        PhysicsConfig physics, Vec3? col, Vec3 angularVelocityBody, LinkMotion? link, BladeControl? control, double collective)
    {
        var range = SteerRangeRadians(entry, control);
        var plus = VesselAeroSampler.SampleLiftingSurface(posed, entry, curveSet, Quat.Identity, velocity, speed, mach, density, physics, collective + range, col, angularVelocityBody, link);
        var minus = VesselAeroSampler.SampleLiftingSurface(posed, entry, curveSet, Quat.Identity, velocity, speed, mach, density, physics, collective - range, col, angularVelocityBody, link);
        return set.ControlFrame.Inverse.Rotate(0.5 * (plus.Torque - minus.Torque));
    }

    /// <summary>Per control axis the sign (+1, -1, or 0 for an axis the blade ignores or takes too small a share of its response in) of a response, as <see cref="ControlSurfaces.Measure"/> decides it.</summary>
    private static Vec3 AxisSigns(LiftingSurfaceEntry entry, Vec3 response, BladeControl? control)
    {
        var ignorePitch = control?.IgnorePitch ?? entry.IgnorePitch;
        var ignoreYaw = control?.IgnoreYaw ?? entry.IgnoreYaw;
        var ignoreRoll = control?.IgnoreRoll ?? entry.IgnoreRoll;
        var ax = System.Math.Abs(response.X);
        var ay = System.Math.Abs(response.Y);
        var az = System.Math.Abs(response.Z);
        var total = ax + ay + az;
        if (total <= 1e-9)
            return Vec3.Zero;
        var sx = !ignorePitch && ax / total >= ControlSurfaces.ParticipationShare ? System.Math.Sign(response.X) : 0;
        var sy = !ignoreYaw && ay / total >= ControlSurfaces.ParticipationShare ? System.Math.Sign(response.Y) : 0;
        var sz = !ignoreRoll && az / total >= ControlSurfaces.ParticipationShare ? System.Math.Sign(response.Z) : 0;
        return new Vec3(sx, sy, sz);
    }

    /// <summary>The deflection the control command asks of a blade at this pose: the range times the command summed over the axes the blade takes part in, with the signs of its response, limited to the range.</summary>
    private static double SteerDeflection(
        RotorAeroSet set, Pose posed, LiftingSurfaceEntry entry, LiftingSurfaceCurveSet curveSet, Vec3 velocity, double speed, double mach, double density,
        PhysicsConfig physics, Vec3? col, Vec3 angularVelocityBody, LinkMotion? link, BladeControl? control, double collective)
    {
        var signs = AxisSigns(entry, Response(set, posed, entry, curveSet, velocity, speed, mach, density, physics, col, angularVelocityBody, link, control, collective), control);
        var raw = set.SteerCommand.X * signs.X + set.SteerCommand.Y * signs.Y + set.SteerCommand.Z * signs.Z;
        return SteerRangeRadians(entry, control) * System.Math.Clamp(raw, -1.0, 1.0);
    }

    /// <summary>
    /// plan 463: the full-command torque the steering blades of <paramref name="set"/> offer on each control axis (pitch X, yaw Y, roll Z, N m, non-negative): the mean over a revolution of every
    /// steering blade's |response| on the axes it takes part in. What the control law is told so it asks the blades for a deflection (the wings' authority is told the same way, plan 112). Zero with no
    /// steering blade or no air; works at no airspeed, a hovering rotor's blades still turn through the air.
    /// </summary>
    public static Vec3 SteeringAuthority(
        RotorAeroSet set, IReadOnlyList<CraftAssemblyPart> parts, Vec3 velocity, double density, PhysicsConfig physics,
        IReadOnlyDictionary<string, LiftingSurfaceEntry>? surfaces, VesselDragOcclusion? occlusion, Vec3 angularVelocityBody)
    {
        Guard.ThrowIfNull(set);
        Guard.ThrowIfNull(parts);
        Guard.ThrowIfNull(physics);
        if (density <= 0 || surfaces is null || set.Rotors.Count == 0)
            return Vec3.Zero;
        var speed = velocity.Magnitude;
        var mach = speed * set.MachPerSpeed;
        var turns = new Quat[set.Rotors.Count][];
        var ks = AzimuthsPerRotor(set, parts);
        var sum = Vec3.Zero;
        for (var i = 0; i < parts.Count; i++)
        {
            var part = parts[i];
            var r = set.RotorOf(part.PartInstanceId);
            if (r < 0 || !surfaces.TryGetValue(part.PartName, out var entry) || !Steers(entry, set.Rotors[r].ControlOf(part.PartInstanceId))
                || occlusion?.DisabledLiftingSurfaces?.Contains(part.PartInstanceId) == true
                || physics.ResolveSurfaceCurveSet(entry) is not { } curveSet)
                continue;
            var rotor = set.Rotors[r];
            var control = rotor.ControlOf(part.PartInstanceId);
            var collective = CollectiveDeflection(rotor, part, entry, control);
            Vec3? col = occlusion?.CentreOfLiftOffsets is { } cols && cols.TryGetValue(part.PartInstanceId, out var offset) ? offset : null;
            var stopped = System.Math.Abs(rotor.Omega) < RotorAeroSet.StoppedOmega;
            var carrier = CarrierOf(occlusion, part.PartInstanceId, set.MachPerSpeed);
            var k = ks[r];
            turns[r] ??= TurnsOf(rotor, set.AzimuthSamples);
            for (var s = 0; s < k; s++)
            {
                var (posed, link) = BladeAt(set, rotor, part, entry, s * (set.AzimuthSamples / k), stopped, turns[r], carrier);
                var response = Response(set, posed, entry, curveSet, velocity, speed, mach, density, physics, col, angularVelocityBody, link, control, collective);
                var signs = AxisSigns(entry, response, control);
                sum += new Vec3(signs.X != 0 ? System.Math.Abs(response.X) : 0.0, signs.Y != 0 ? System.Math.Abs(response.Y) : 0.0, signs.Z != 0 ? System.Math.Abs(response.Z) : 0.0) / k;
            }
        }
        return sum;
    }
}
