// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using Periapsis.Data.Robotics;
using Periapsis.Sim.Aero;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Periapsis.Sim.Messages;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Resources;
using Periapsis.Sim.Robotics;
using Periapsis.Sim.World;
using Txt = Periapsis.Data.Localization.OwnText;

namespace Periapsis.Sim.Presentation;

/// <summary>What a rotor's window and the harness read (plan 458, robotics step 6): the spin, what it was asked for, what the blades give, and what the motor takes.</summary>
/// <param name="Rpm">The spin now, rpm (signed).</param>
/// <param name="TargetRpm">The rpm the rotor was asked for (signed by the direction).</param>
/// <param name="Braked">The brake is on (the player's, or a loop locked the rotor).</param>
/// <param name="MotorOn">The motor is engaged.</param>
/// <param name="PowerCut">The charge ran out (auto-shift).</param>
/// <param name="Starved">A rotor engine had no fuel or no intake air for its full output in the last step.</param>
/// <param name="IsEngine">A rotor engine: it burns fuel and intake air.</param>
/// <param name="Output">The motor's output as a share of its full torque, 0 to 1.</param>
/// <param name="EcPerSecond">The charge the motor draws, per second.</param>
/// <param name="Thrust">The blades' force along the rotor's axis in the last physics step, N.</param>
/// <param name="AxisTorque">The blades' torque about the axis, N m (negative: they resist the spin).</param>
/// <param name="Pitch">The blades' pitch now, as a share of their control range.</param>
/// <param name="Blades">How many blade parts the rotor carries.</param>
public readonly record struct RotorInfo(
    double Rpm, double TargetRpm, bool Braked, bool MotorOn, bool PowerCut, bool Starved, bool IsEngine, double Output, double EcPerSecond, double Thrust, double AxisTorque, double Pitch, int Blades);

/// <summary>
/// plan 458, robotics step 6: rotors, rotor engines, propellers and blades in flight. A rotor has a spin (<see cref="ServoState.Omega"/>) that follows the rpm target through a motor with a torque limit, a spool rate, a
/// brake and the blades' drag (<see cref="RotorDynamics"/>); the blades it carries (<see cref="ServoRig.BuildRotors"/>) fly as lifting surfaces in the air their rotor moves them through, as a mean over a revolution
/// (<see cref="RotorBladeAero"/>, set on the aero sample through <see cref="VesselDragOcclusion.Rotors"/>); the motor's reaction and the spinning rotor's gyroscopic momentum act on the base (<see cref="RotorReaction"/>);
/// a motor draws charge, a rotor engine burns fuel and intake air (and its alternator makes charge). On rails a rotor goes to its target (or rest) at the spool rate and no air is sampled.
/// </summary>
public sealed partial class DemoFreePlaySession
{
    /// <summary>plan 458: raise the blades' pitch one step. <c>[H]</c> names, as the servo actions (roadmap section 5).</summary>
    public const string ActionRotorPitchUp = "RotorPitchUp";

    /// <summary>plan 458: lower the blades' pitch one step.</summary>
    public const string ActionRotorPitchDown = "RotorPitchDown";

    /// <summary><c>[H]</c> One pitch action moves the pitch by this share of the blades' range.</summary>
    public const double RotorPitchActionStep = 0.1;

    /// <summary>plan 458 <c>[H]</c>: a turning craft turns its spinning rotors' momentum with it (<see cref="RotorConstants.Gyroscopic"/>: off, the measurement is 0.01 against 0.10; a test or a harness may turn it on).</summary>
    public bool RotorGyroscopic { get; set; } = RotorConstants.Gyroscopic;

    private IReadOnlyList<CraftAssemblyPart>? _rotorRigParts;
    private ServoRig _rotorRig = ServoRig.Empty;
    private readonly Dictionary<string, RotorSnapshot> _rotorSnapshots = new(StringComparer.Ordinal);
    private readonly Dictionary<string, RotorInfo> _rotorInfos = new(StringComparer.Ordinal);
    private readonly Dictionary<string, double> _rotorEngineFractions = new(StringComparer.Ordinal);
    private RotorAeroSet? _rotorAero;

    /// <summary>The rotors of the primary vessel as the last physics step gave them to the aero sample; null with no rotor (or on rails).</summary>
    public RotorAeroSet? RotorAeroForStep => _rotorAero;

    private sealed class RotorSnapshot
    {
        public IReadOnlyList<CraftAssemblyPart>? Parts;
        public double Inertia;
        public Vec3 Pivot;
        public Vec3 Axis;
        public string[] Blades = System.Array.Empty<string>();
        public double PitchActuator = RotorConstants.DefaultPitchActuatorPerSecond;
    }

    /// <summary>The rotor's reading from the last step, or false when it has not run one (or the part is not a rotor).</summary>
    public RotorInfo? GetRotorInfo(int vesselIndex, string partInstanceId)
    {
        if (!TryGetServoState(vesselIndex, partInstanceId, out var state, out var part) || part.Spec.Kind != RoboticKind.Rotor)
            return null;
        var spec = part.Spec;
        var drive = RotorDynamics.DriveOf(spec, state.Settings);
        var target = RotorDynamics.TargetOmega(spec, state.Settings);
        var braked = state.Settings.Locked || (vesselIndex == PrimaryVesselIndex && _rotorRig.TryGet(partInstanceId, out var link) && link.Locked);
        _rotorInfos.TryGetValue(partInstanceId, out var last);
        return new RotorInfo(
            state.Omega / RotorConstants.RpmToRadPerSecond, target / RotorConstants.RpmToRadPerSecond, braked, state.Settings.MotorOn, state.PowerCut, last.Starved,
            RotorDynamics.IsEngine(spec), last.Output, last.EcPerSecond, last.Thrust, last.AxisTorque, state.PitchNow ?? RotorDynamics.CommandedPitch(state.Settings), last.Blades);
    }

    /// <summary>
    /// The primary vessel's parts as the heads draw them: every part a spinning rotor carries (its blades, whatever stands on its moving side) turned about the rotor's axis by its spin angle. The sim keeps them where they
    /// were built (the blades' force is a mean over the revolution), so this is presentation only. Null when no rotor has turned, so the head uses the sim's own list.
    /// </summary>
    private IReadOnlyList<CraftAssemblyPart>? SpunPartsForRender(int vesselIndex)
    {
        if (vesselIndex < 0 || vesselIndex >= World.Vessels.Count)
            return null;
        var entry = World.Vessels[vesselIndex];
        if (entry.ServoStates is not { Count: > 0 } states || entry.AssemblyParts is not { Count: > 0 } parts)
            return null;
        var rig = RotorRigFor(parts);
        if (!rig.HasServos)
            return null;
        CraftAssemblyPart[]? work = null;
        foreach (var link in rig.Links)
        {
            if (!states.TryGetValue(link.ServoId, out var state) || System.Math.Abs(state.Angle) <= 0.0 || !ServoParts.TryGetRotor(parts[link.ServoIndex].PartName, out var rotorPart))
                continue;
            var snap = RotorSnapshotOf(parts, link, rotorPart);
            if (work is null)
            {
                work = new CraftAssemblyPart[parts.Count];
                for (var i = 0; i < parts.Count; i++)
                    work[i] = parts[i];
            }
            foreach (var m in link.Moving)
                work[m] = work[m] with { LocalPose = ServoPose.Carry(work[m].LocalPose, snap.Pivot, snap.Axis, false, state.Angle) };
        }
        if (work is null)
            return null;
        PartListLineage.DerivedByMass(work, parts);
        return work;
    }

    /// <summary>The rotor line of a part window: "Rotor: 312 rpm of 360, 0.41 EC/s, thrust 12.3 kN".</summary>
    public static string RotorLineText(RotorInfo info)
    {
        var ci = CultureInfo.InvariantCulture;
        var state = info.Braked ? Txt.Get("#PERI_rotor_brake_on")
            : !info.MotorOn ? Txt.Get("#PERI_servo_motor_off")
            : info.PowerCut ? Txt.Get("#PERI_servo_no_power")
            : info.Starved ? Txt.Get("#PERI_rotor_starved")
            : System.Math.Abs(info.TargetRpm) < 0.5 ? Txt.Get("#PERI_rotor_idle")
            : Txt.Get("#PERI_rotor_target", info.TargetRpm.ToString("0", ci));
        var line = Txt.Get("#PERI_rotor_line", info.Rpm.ToString("0", ci), state);
        if (info.EcPerSecond > 0)
            line += Txt.Get("#PERI_line_ec", info.EcPerSecond.ToString("0.00", ci));
        if (info.Blades > 0)
            line += Txt.Get("#PERI_rotor_blades", info.Blades.ToString(ci), (info.Pitch * 100.0).ToString("0", ci), (info.Thrust / 1000.0).ToString("0.0", ci));
        return line;
    }

    private ServoRig RotorRigFor(IReadOnlyList<CraftAssemblyPart> parts)
    {
        if (_rotorRigParts is not null && ReferenceEquals(PartListLineage.RootOf(_rotorRigParts), PartListLineage.RootOf(parts)))
            return _rotorRig;
        _rotorRig = ServoRig.BuildRotors(parts, ServoParts);
        _rotorRigParts = parts;
        _rotorSnapshots.Clear();
        return _rotorRig;
    }

    private RotorSnapshot RotorSnapshotOf(IReadOnlyList<CraftAssemblyPart> parts, ServoLink link, ServoPart rotorPart)
    {
        if (_rotorSnapshots.TryGetValue(link.ServoId, out var kept) && ReferenceEquals(kept.Parts, parts))
            return kept;
        var (pivot, axis) = ServoPose.JointInFrame(parts[link.ServoIndex].LocalPose, rotorPart.Geometry);
        var snap = kept ?? new RotorSnapshot();
        snap.Parts = parts;
        snap.Pivot = pivot;
        snap.Axis = axis;
        var hubMass = parts[link.ServoIndex].MassKg ?? 0.0;
        snap.Inertia = LinkMass.Of(parts, link.Moving, pivot).AxisInertia(axis) + 0.5 * hubMass * RotorConstants.HubRadiusMetres * RotorConstants.HubRadiusMetres;
        var blades = new List<string>();
        var actuator = 0.0;
        if (_liftingSurfacesByPartName is not null)
        {
            foreach (var m in link.Moving)
            {
                if (_liftingSurfacesByPartName.TryGetValue(parts[m].PartName, out var entry) && entry.DisplaceVelocity)
                {
                    blades.Add(parts[m].PartInstanceId);
                    if (actuator <= 0.0 && entry.ActuatorSpeedDegreesPerSecond is { } speed && speed > 0)
                        actuator = speed;
                }
            }
        }
        snap.Blades = blades.ToArray();
        snap.PitchActuator = actuator > 0.0 ? actuator : RotorConstants.DefaultPitchActuatorPerSecond;
        _rotorSnapshots[link.ServoId] = snap;
        return snap;
    }

    /// <summary>
    /// plan 470 diagnostic: the blades' net force and torque about the centre of mass (body frame, N and N m) and the steering authority the control law is told, for the rotors as they spin now with the steering
    /// command <paramref name="command"/> (control frame: pitch X, yaw Y, roll Z, each -1 to 1). Null with no rotor or no air. For a test or a harness that wants to see what a command does.
    /// </summary>
    public (Vec3 Force, Vec3 Torque, Vec3 Authority)? RotorSteeringProbe(Vec3 command)
    {
        if (!ServoParts.HasRotors || World.Vessels.Count <= PrimaryVesselIndex || World.Vessels[PrimaryVesselIndex] is not { AssemblyParts: { Count: > 0 } parts } entry
            || _flight?.ActivePhysics is not { } phys || _atmospheresByBodyId is null || !_atmospheresByBodyId.TryGetValue(phys.DominantBodyId, out var atmosphere) || _physicsConfig is null)
            return null;
        var rig = RotorRigFor(parts);
        if (!rig.HasServos)
            return null;
        var states = entry.ServoStates ?? (IReadOnlyDictionary<string, ServoState>)new Dictionary<string, ServoState>(StringComparer.Ordinal);
        var (_, com) = VesselInertiaAndCom(parts);
        var body = FindBody(World, phys.DominantBodyId);
        if (!PhysicsIntegrator.TryAirflowBody(phys.Position, phys.Velocity, EffectiveAttitude, atmosphere, body.RotationPeriod, out var velocityBody, out _, out var density, allowStill: true))
            return null;
        var machPerSpeed = PhysicsIntegrator.ComputeMach(atmosphere, atmosphere.Altitude(phys.Position.Magnitude), 1.0);
        var bodyParts = ToBodyFrameAboutCom(parts, com);
        var set = BuildRotorAeroSet(parts, rig, states, com, machPerSpeed);
        var omega = _attitude?.AngularVelocity ?? Vec3.Zero;
        var result = RotorBladeAero.Sample(set.WithSteering(command, ControlFrame), bodyParts, velocityBody, density, _physicsConfig, _liftingSurfacesByPartName, _dragOcclusion, omega);
        var authority = RotorBladeAero.SteeringAuthority(set.WithSteering(Vec3.Zero, ControlFrame), bodyParts, velocityBody, density, _physicsConfig, _liftingSurfacesByPartName, _dragOcclusion, omega);
        return (result.Force, result.Torque, authority);
    }

    /// <summary>plan 470: what the craft saved on each of these blades' control surfaces over the part config's own (the record a blade keeps in the servo states, <see cref="BladeControl"/>), or null when no blade has any.</summary>
    private static IReadOnlyDictionary<string, BladeControl>? BladeControlsOf(string[] blades, IReadOnlyDictionary<string, ServoState> states)
    {
        Dictionary<string, BladeControl>? map = null;
        foreach (var id in blades)
        {
            if (states.TryGetValue(id, out var held) && BladeControl.Parse(held.Settings.Extra) is { } control)
                (map ??= new Dictionary<string, BladeControl>(StringComparer.Ordinal))[id] = control;
        }
        return map;
    }

    /// <summary>The rotors of the rig as the aero sample takes them: axis and pivot in the body frame about the centre of mass, the spin and pitch of <paramref name="states"/>.</summary>
    private RotorAeroSet BuildRotorAeroSet(IReadOnlyList<CraftAssemblyPart> parts, ServoRig rig, IReadOnlyDictionary<string, ServoState> states, Vec3 com, double machPerSpeed)
    {
        var sets = new List<RotorBladeSet>(rig.Links.Count);
        foreach (var link in rig.Links)
        {
            if (!ServoParts.TryGetRotor(parts[link.ServoIndex].PartName, out var rotorPart))
                continue;
            var snap = RotorSnapshotOf(parts, link, rotorPart);
            if (snap.Blades.Length == 0)
                continue;
            states.TryGetValue(link.ServoId, out var state);
            var settings = states.ContainsKey(link.ServoId) ? state.Settings : new RoboticSettings();
            var pitch = state.PitchNow ?? RotorDynamics.CommandedPitch(settings);
            sets.Add(new RotorBladeSet(
                link.ServoId,
                CraftAssembly.AssemblyToBodyPosition(snap.Pivot - com),
                CraftAssembly.AssemblyAxialToBody(snap.Axis).Normalized,
                state.Omega,
                pitch,
                snap.Blades,
                CraftAssembly.AssemblyToBodyPosition(snap.Axis).Normalized,
                BladeControlsOf(snap.Blades, states)));
        }
        return new RotorAeroSet(sets, machPerSpeed);
    }

    /// <summary>
    /// plan 463: the motion of every hinge and piston link that has a rate (the articulated joint dynamics of plan 447 set <see cref="ServoState.Rate"/>), per part it carries, for the aero sample: the flow rule adds the link's velocity at the part's point.
    /// Null when no joint moves, so a craft with no moving link samples exactly what it did.
    /// </summary>
    private IReadOnlyDictionary<string, LinkMotion>? BuildPartLinks(WorldVessel entry, IReadOnlyList<CraftAssemblyPart> parts)
    {
        if (entry.ServoStates is not { Count: > 0 } states || !ServoParts.HasServos)
            return null;
        var rig = RigFor(entry, parts);
        if (!rig.HasServos)
            return null;
        var lookup = LookupFor(parts);
        LinkMotion?[]? motions = null;
        var com = Vec3.Zero;
        var haveCom = false;
        for (var li = 0; li < rig.Links.Count; li++)
        {
            var link = rig.Links[li];
            if (link.Locked || !states.TryGetValue(link.ServoId, out var state) || System.Math.Abs(state.Rate) < 1e-12
                || !lookup.TryGetValue(link.ServoId, out var servo) || !servo.Spec.IsPositionServo)
                continue;
            if (!haveCom)
            {
                com = VesselInertiaAndCom(parts).Com;
                haveCom = true;
            }
            var (pivot, axis) = ServoPose.JointInFrame(parts[link.ServoIndex].LocalPose, servo.Geometry);
            LinkMotion motion;
            if (servo.Spec.IsLinear)
                motion = new LinkMotion(Vec3.Zero, Vec3.Zero, CraftAssembly.AssemblyToBodyPosition(axis) * state.Rate, 0.0);
            else
                motion = new LinkMotion(CraftAssembly.AssemblyAxialToBody(axis) * (state.Rate * System.Math.PI / 180.0), CraftAssembly.AssemblyToBodyPosition(pivot - com), Vec3.Zero, 0.0);
            motions ??= new LinkMotion?[rig.Links.Count];
            motions[li] = motion;
        }
        if (motions is null)
            return null;
        // Plan 499: which parts hang on which link is fixed for the rig; only the links' motions are made per step.
        if (!ReferenceEquals(_linkCarriedRig, rig) || _linkCarried is null)
        {
            var ids = new List<IReadOnlyList<string>>(rig.Links.Count);
            foreach (var link in rig.Links)
            {
                var list = new List<string>(link.Moving.Count);
                foreach (var m in link.Moving)
                    list.Add(parts[m].PartInstanceId);
                ids.Add(list);
            }
            _linkCarried = Aero.LinkMotionMap.CarriedBy(ids);
            _linkCarriedRig = rig;
        }
        return new Aero.LinkMotionMap(_linkCarried, motions);
    }

    private ServoRig? _linkCarriedRig;
    private Dictionary<string, int[]>? _linkCarried;

    /// <summary>The rotor angular momentum <c>sum I w a</c> of the rotors, body frame, kg m^2/s.</summary>
    private Vec3 RotorMomentumBody(IReadOnlyList<CraftAssemblyPart> parts, ServoRig rig, IReadOnlyDictionary<string, ServoState> states)
    {
        var sum = Vec3.Zero;
        foreach (var link in rig.Links)
        {
            if (!states.TryGetValue(link.ServoId, out var state) || System.Math.Abs(state.Omega) < RotorConstants.RestOmega
                || !ServoParts.TryGetRotor(parts[link.ServoIndex].PartName, out var rotorPart))
                continue;
            var snap = RotorSnapshotOf(parts, link, rotorPart);
            sum += snap.Axis * (snap.Inertia * state.Omega);
        }
        return sum.SqrMagnitude <= 0.0 ? sum : CraftAssembly.AssemblyAxialToBody(sum);
    }

    /// <summary>
    /// The rotors of the controlled vessel advance by <paramref name="seconds"/> (the step times the warp rate). A physics step runs each rotor's rate equation against the blades' torque at the current spin (sampled in the
    /// air the vessel flies in), takes the rotor engine's fuel and intake air, exchanges the spin's change with the base and turns the spin's momentum with it, notes the charge drawn, and builds the rotor set the aero
    /// sample of this step uses. A step on rails runs no air: the rotor goes to its target or to rest at the spool rate.
    /// </summary>
    private void StepRotors(double seconds, bool physicsStep)
    {
        _rotorAero = null;
        _rotorSpinningInStep = false;
        if (_rotorEngineFractions.Count > 0)
            _rotorEngineFractions.Clear();
        if (seconds <= 0 || !ServoParts.HasRotors || World.Vessels.Count <= PrimaryVesselIndex)
            return;
        var entry = World.Vessels[PrimaryVesselIndex];
        if (entry.AssemblyParts is not { Count: > 0 } parts)
            return;
        var rig = RotorRigFor(parts);
        if (!rig.HasServos)
            return;
        var states = entry.ServoStates ?? (IReadOnlyDictionary<string, ServoState>)new Dictionary<string, ServoState>(StringComparer.Ordinal);
        var pool = ServoPoolFraction(entry);
        var inventory = entry.Inventory as ResourceInventory;
        var inventoryChanged = false;

        // The vessel's frame: the centre of mass of the parts, the scalar inertia, and the air the vessel flies in.
        var (vesselInertia, com) = VesselInertiaAndCom(parts);
        var haveAir = false;
        var velocityBody = Vec3.Zero;
        var density = 0.0;
        var machPerSpeed = 0.0;
        if (physicsStep && _flight?.ActivePhysics is { } phys && _atmospheresByBodyId is not null && _atmospheresByBodyId.TryGetValue(phys.DominantBodyId, out var atmosphere) && _physicsConfig is not null)
        {
            var body = FindBody(World, phys.DominantBodyId);
            haveAir = PhysicsIntegrator.TryAirflowBody(phys.Position, phys.Velocity, EffectiveAttitude, atmosphere, body.RotationPeriod, out velocityBody, out _, out density, allowStill: true);
            if (haveAir)
                machPerSpeed = PhysicsIntegrator.ComputeMach(atmosphere, atmosphere.Altitude(phys.Position.Magnitude), 1.0);
        }

        // What the blades do at the spin the rotors have now: the torque about each axis the rate equation needs.
        IReadOnlyList<RotorBladeReading>? readings = null;
        IReadOnlyList<CraftAssemblyPart>? bodyParts = null;
        if (haveAir)
        {
            bodyParts = ToBodyFrameAboutCom(parts, com);
            readings = RotorBladeAero.Sample(
                BuildRotorAeroSet(parts, rig, states, com, machPerSpeed).WithSteering(_controlSurfaces.RotorCommand, ControlFrame), bodyParts, velocityBody, density, _physicsConfig!, _liftingSurfacesByPartName, _dragOcclusion,
                _attitude?.AngularVelocity ?? Vec3.Zero).Readings;
        }

        var baseFree = physicsStep && !ServoBaseHeld() && AttitudeDynamicsAvailable() && _attitude is not null && vesselInertia > 0;
        var momentumBefore = baseFree ? RotorMomentumBody(parts, rig, states) : Vec3.Zero;
        Dictionary<string, ServoState>? changed = null;
        var draw = 0.0;
        var anySpin = false;
        for (var li = 0; li < rig.Links.Count; li++)
        {
            var link = rig.Links[li];
            if (!ServoParts.TryGetRotor(parts[link.ServoIndex].PartName, out var rotorPart))
                continue;
            var spec = rotorPart.Spec;
            var hasState = states.TryGetValue(link.ServoId, out var state);
            if (!hasState)
                state = ServoMotion.Initial(spec, null);
            var snap = RotorSnapshotOf(parts, link, rotorPart);
            var settings = state.Settings;
            var drive = RotorDynamics.DriveOf(spec, settings);
            var target = RotorDynamics.TargetOmega(spec, settings);
            var cut = ServoMotion.NextPowerCut(rotorPart.Definition.Robotics?.AutoShift, state.PowerCut, pool);
            var brake = settings.Locked || link.Locked;
            var engine = RotorDynamics.IsEngine(spec);
            var active = settings.MotorOn && !cut && !brake;
            var commandedPitch = RotorDynamics.CommandedPitch(settings);
            var pitch = RotorDynamics.StepPitch(state.PitchNow ?? commandedPitch, commandedPitch, snap.PitchActuator, seconds);

            RotorStepResult result;
            var supply = 1.0;
            var starved = false;
            if (!physicsStep)
            {
                // Rails: a charge-driven rotor goes to its target. A running rotor engine keeps the spin it had and burns what it was burning at its last physics step (no air is sampled here to say how much
                // the blades would ask for: the last output stands, plan 463 [H]); when the tank or the intake air runs out part way through, the spin holds for that part and falls to rest for the remainder.
                if (engine && active && System.Math.Abs(state.Omega) >= RotorConstants.RestOmega)
                {
                    _rotorInfos.TryGetValue(link.ServoId, out var previous);
                    var output = System.Math.Clamp(previous.Output, 0.0, 1.0);
                    var heldShare = 1.0;
                    if (!UnlimitedPropellant && output > 0.0)
                    {
                        var fuelNeed = RotorDynamics.EngineRate(spec, "LiquidFuel") * output * seconds;
                        var airNeed = RotorDynamics.EngineRate(spec, "IntakeAir") * output * seconds;
                        var gotFuel = inventory is not null && fuelNeed > 0.0 ? inventory.Drain("LiquidFuel", fuelNeed).DrainedUnits : 0.0;
                        var gotAir = inventory is not null && airNeed > 0.0 ? inventory.Drain("IntakeAir", airNeed).DrainedUnits : 0.0;
                        heldShare = inventory is null ? 0.0 : System.Math.Min(fuelNeed > 0.0 ? gotFuel / fuelNeed : 1.0, airNeed > 0.0 ? gotAir / airNeed : 1.0);
                        if (inventory is not null && heldShare > 0.0)
                        {
                            var drained = inventory.Drain("LiquidFuel", fuelNeed * heldShare).Inventory.Drain("IntakeAir", airNeed * heldShare).Inventory;
                            if (!ReferenceEquals(drained, inventory))
                            {
                                inventory = drained;
                                inventoryChanged = true;
                            }
                        }
                    }
                    var (omegaHeld, angleHeld) = RotorDynamics.HoldOnRails(state.Omega, state.Angle, seconds * heldShare);
                    if (heldShare < 1.0 - 1e-12)
                    {
                        starved = true;
                        (omegaHeld, angleHeld) = RotorDynamics.StepOnRails(omegaHeld, angleHeld, drive, target, false, brake, seconds * (1.0 - heldShare));
                    }
                    // The output the engine asked for stays on record (not what it got), so the next rails step still wants its fuel and falls to rest again if there is none.
                    result = new RotorStepResult(omegaHeld, angleHeld, 0.0, 0.0, 0.0, output);
                    supply = heldShare;
                }
                else
                {
                    var (omegaRails, angleRails) = RotorDynamics.StepOnRails(state.Omega, state.Angle, drive, target, active && !engine, brake, seconds);
                    result = new RotorStepResult(omegaRails, angleRails, 0.0, 0.0, 0.0, 0.0);
                }
            }
            else
            {
                var aeroTorque = 0.0;
                if (readings is not null)
                {
                    for (var r = 0; r < readings.Count; r++)
                    {
                        if (string.Equals(readings[r].RotorId, link.ServoId, StringComparison.Ordinal))
                        {
                            aeroTorque = readings[r].AxisTorque;
                            break;
                        }
                    }
                }
                result = RotorDynamics.Step(state.Omega, state.Angle, snap.Inertia, drive, target, active, brake, aeroTorque, supply, seconds);
                if (engine && active && result.OutputFraction > 0.0 && !UnlimitedPropellant && inventory is not null)
                {
                    // The rotor engine takes fuel and intake air at its output; short of either, its output falls to what the scarcer allows.
                    var fuelNeed = RotorDynamics.EngineRate(spec, "LiquidFuel") * result.OutputFraction * seconds;
                    var airNeed = RotorDynamics.EngineRate(spec, "IntakeAir") * result.OutputFraction * seconds;
                    var gotFuel = fuelNeed > 0.0 ? inventory.Drain("LiquidFuel", fuelNeed).DrainedUnits : 0.0;
                    var gotAir = airNeed > 0.0 ? inventory.Drain("IntakeAir", airNeed).DrainedUnits : 0.0;
                    supply = System.Math.Min(fuelNeed > 0.0 ? gotFuel / fuelNeed : 1.0, airNeed > 0.0 ? gotAir / airNeed : 1.0);
                    if (supply < 1.0 - 1e-12)
                    {
                        starved = true;
                        result = RotorDynamics.Step(state.Omega, state.Angle, snap.Inertia, drive, target, active, brake, aeroTorque, supply, seconds);
                    }
                    var fuelUsed = RotorDynamics.EngineRate(spec, "LiquidFuel") * result.OutputFraction * seconds;
                    var airUsed = RotorDynamics.EngineRate(spec, "IntakeAir") * result.OutputFraction * seconds;
                    var drained = inventory.Drain("LiquidFuel", fuelUsed).Inventory.Drain("IntakeAir", airUsed).Inventory;
                    if (!ReferenceEquals(drained, inventory))
                    {
                        inventory = drained;
                        inventoryChanged = true;
                    }
                }
                else if (engine && active && result.OutputFraction > 0.0 && !UnlimitedPropellant)
                {
                    starved = true;
                }
            }

            var ec = RotorDynamics.ElectricChargeRate(spec, result.Omega, result.OutputFraction, active && supply > 0.0);
            draw += ec;
            if (engine && active && supply > 0.0 && RotorDynamics.AlternatorRuns(drive, result.Omega))
                _rotorEngineFractions[link.ServoId] = 1.0;
            if (System.Math.Abs(state.Omega) >= RotorConstants.RestOmega || System.Math.Abs(result.Omega) >= RotorConstants.RestOmega)
                anySpin = true;

            var thrust = 0.0;
            if (readings is not null)
            {
                for (var r = 0; r < readings.Count; r++)
                {
                    if (string.Equals(readings[r].RotorId, link.ServoId, StringComparison.Ordinal))
                        thrust = readings[r].Thrust;
                }
            }
            _rotorInfos[link.ServoId] = new RotorInfo(
                result.Omega / RotorConstants.RpmToRadPerSecond, target / RotorConstants.RpmToRadPerSecond, brake, settings.MotorOn, cut, starved, engine, result.OutputFraction, ec, thrust, result.AeroTorque, pitch, snap.Blades.Length);

            var next = state with { Omega = result.Omega, Angle = result.Angle, PitchNow = pitch, PowerCut = cut };
            if (!hasState || next != state)
                (changed ??= new Dictionary<string, ServoState>(states, StringComparer.Ordinal))[link.ServoId] = next;
        }

        _servoDrawRate += draw;
        _rotorSpinningInStep = anySpin;
        var statesAfter = changed ?? states;
        if (changed is not null)
            World.SetServoStates(PrimaryVesselIndex, changed);
        if (inventoryChanged && inventory is not null)
            World.ReplaceInventory(PrimaryVesselIndex, inventory);

        if (!physicsStep)
            return;
        // The base answers the rotors' change of momentum and turns it with itself (the gyroscopic effect).
        if (baseFree && anySpin && _attitude is { } attitude)
        {
            var momentumAfter = RotorMomentumBody(parts, rig, statesAfter);
            var omega = RotorReaction.Apply(attitude.AngularVelocity, momentumBefore, momentumAfter, vesselInertia, seconds, RotorGyroscopic);
            _attitude = attitude with { AngularVelocity = omega };
            _flight = _flight?.WithAttitude(_attitude);
        }
        // The aero sample of this step takes the spin the rotors now have.
        _rotorAero = BuildRotorAeroSet(parts, rig, statesAfter, com, machPerSpeed).WithSteering(_controlSurfaces.RotorCommand, ControlFrame);
    }

    /// <summary>The rotor actions the part window offers: engage, brake, motor, rpm steps, direction and the blades' pitch.</summary>
    private void AddRotorActions(List<PartAction> actions, int vesselIndex, string partInstanceId, bool isControlled)
    {
        if (!TryGetServoState(vesselIndex, partInstanceId, out var state, out var part) || part.Spec.Kind != RoboticKind.Rotor)
            return;
        var s = state.Settings;
        string? reason = isControlled ? null : ActionText.NotControlled;
        actions.Add(new PartAction(ActionServoMoveToTarget, Txt.Get("#PERI_act_rotor_spin_up"), isControlled, reason));
        actions.Add(new PartAction(ActionServoToggleLock, s.Locked ? Txt.Get("#PERI_act_rotor_brake_off") : Txt.Get("#PERI_act_rotor_brake_on"), isControlled, reason));
        actions.Add(new PartAction(ActionServoToggleMotor, s.MotorOn ? Txt.Get("#PERI_act_motor_off") : Txt.Get("#PERI_act_motor_on"), isControlled, reason));
        actions.Add(new PartAction(ActionServoIncrement, Txt.Get("#PERI_act_rotor_rpm_up"), isControlled, reason));
        actions.Add(new PartAction(ActionServoDecrement, Txt.Get("#PERI_act_rotor_rpm_down"), isControlled, reason));
        actions.Add(new PartAction(ActionServoReverse, s.Inverted ? Txt.Get("#PERI_act_dir_reversed") : Txt.Get("#PERI_act_dir_normal"), isControlled, reason));
        actions.Add(new PartAction(ActionRotorPitchUp, Txt.Get("#PERI_act_rotor_pitch_up"), isControlled, reason));
        actions.Add(new PartAction(ActionRotorPitchDown, Txt.Get("#PERI_act_rotor_pitch_down"), isControlled, reason));
    }

    private string? ExecuteRotorAction(int vesselIndex, string partInstanceId, string actionId, ServoPart part)
    {
        var spec = part.Spec;
        switch (actionId)
        {
            case ActionServoMoveToTarget:
                return ChangeServoSettings(vesselIndex, partInstanceId, s => s with { MotorOn = true, Locked = false });
            case ActionServoToggleLock:
                return ChangeServoSettings(vesselIndex, partInstanceId, s => s with { Locked = !s.Locked });
            case ActionServoToggleMotor:
                return ChangeServoSettings(vesselIndex, partInstanceId, s => s with { MotorOn = !s.MotorOn });
            case ActionServoIncrement:
                return ChangeServoSettings(vesselIndex, partInstanceId, s => RotorDynamics.Nudge(spec, s, +1));
            case ActionServoDecrement:
                return ChangeServoSettings(vesselIndex, partInstanceId, s => RotorDynamics.Nudge(spec, s, -1));
            case ActionServoReverse:
                return ChangeServoSettings(vesselIndex, partInstanceId, s => s with { Inverted = !s.Inverted });
            case ActionRotorPitchUp:
                return ChangeServoSettings(vesselIndex, partInstanceId, s => RotorDynamics.NudgePitch(s, RotorPitchActionStep));
            case ActionRotorPitchDown:
                return ChangeServoSettings(vesselIndex, partInstanceId, s => RotorDynamics.NudgePitch(s, -RotorPitchActionStep));
        }
        return "unknown rotor action " + actionId;
    }
}
