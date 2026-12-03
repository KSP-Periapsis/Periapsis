// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using Periapsis.Data.Parts;
using Periapsis.Sim.Aero;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Periapsis.Sim.Messages;
using Periapsis.Sim.Physics;
using Txt = Periapsis.Data.Localization.OwnText;

namespace Periapsis.Sim.Presentation;

/// <summary>
/// Plan 1618: aerodynamic, thrust and inertial stress on the joints of the primary craft. The craft stays one rigid body; every physics tick in which it is loaded
/// (dynamic pressure from 0.5 kPa, or thrust), the loads each attachment joint must carry to keep the parts beyond it moving with the craft are computed
/// (<see cref="JointStressSolver"/>), and a joint over its limit for <see cref="JointStressSolver.TicksToBreak"/> ticks in a row breaks: the parts beyond it leave as
/// debris through the decoupling split. The sweep runs on a worker inside the tick (<see cref="TickWorker"/>): started after the tick's forces are final, joined at the end
/// of the tick before the breaks are applied, so the result is that of the inline run (<c>PERIAPSIS_STRESS_THREAD=0</c>). Every tick is checked, under physics warp too
/// (owner, 2026-11-11). The game's <see cref="Career.GameDifficulty.StructuralStrength"/> scales every limit; 0 turns it off.
/// </summary>
public sealed partial class DemoFreePlaySession
{
    /// <summary>
    /// <c>[H]</c> The scale from a joint's base strength (<see cref="PartJointStrength"/>, kN and kN m) to its limit in newtons. Tuned so that stock craft flown loosely keep
    /// their parts with room to spare and only clearly abusive flying breaks them (plan 1618 Outcome, owner 2026-11-12: "this is a game, not a simulator").
    /// </summary>
    public const double StressScale = 24.0;

    /// <summary>Below this dynamic pressure (Pa) and with no thrust the pass is skipped: nothing loads the joints.</summary>
    public const double StressMinDynamicPressurePa = 500.0;

    /// <summary>The fraction of a joint's limit from which the head shows it bending (owner, 2026-11-12: no visible flex in normal flight).</summary>
    public const double BendStartRatio = 0.65;

    /// <summary>The bend at the limit, radians (about 2.5 degrees; it grows from zero at <see cref="BendStartRatio"/>).</summary>
    public const double BendAtLimitRadians = 2.5 * System.Math.PI / 180.0;

    /// <summary>The most a part is drawn turned through a chain of bent joints, radians (4 degrees).</summary>
    public const double BendMaxRadians = 4.0 * System.Math.PI / 180.0;

    private StressTopology? _stressTopology;
    private IReadOnlyList<CraftAssemblyPart>? _stressTopologyKey;
    private readonly StressFrame _stressFrame = new();
    private readonly StressResult _stressResult = new();
    private readonly AeroPartForces _stressAero = new();
    private TickWorker? _stressWorker;
    private IReadOnlyList<ActiveEngines.ThrusterGroup>? _stressLiveGroups;
    private IReadOnlyList<FlightControls.GimbalMount>? _stressGimbalMounts;
    private int[] _stressWheelIndex = System.Array.Empty<int>();
    private double[] _stressWheelWeight = System.Array.Empty<double>();
    private int _stressWheelCount;
    private readonly Periapsis.Sim.World.ExternalAeroPartBuffer _stressAeroBuffer = new();
    private IReadOnlyList<CraftAssemblyPart>? _stressAeroBufferKey;
    private Vec3[] _stressAeroOnlyForce = System.Array.Empty<Vec3>();
    private Vec3[] _stressAeroOnlyTorque = System.Array.Empty<Vec3>();

    /// <summary>Plan 2093 (diagnostics): true makes each pass keep its aerodynamic loads apart, for <see cref="DebugStressBreakdown"/> (the harness's tap trace).</summary>
    public bool StressBreakdownWanted { get; set; }

    /// <summary>The engine has to sit at least this far from the centre of mass along the thrust axis for its nozzle's torque to be a sideways force, m; nearer, it is put on the part as a moment.</summary>
    private const double GimbalSideForceMinArm = 0.05;
    private IReadOnlyList<CraftAssemblyPart>? _stressBodyParts;
    private IReadOnlyList<CraftAssemblyPart>? _stressCopiedFrom;
    private readonly Dictionary<string, double> _stressPartRatios = new(StringComparer.Ordinal);
    private readonly Dictionary<string, (Quat Rotation, Vec3 Offset)> _stressBends = new(StringComparer.Ordinal);
    private long _stressRatiosTick = -1;

    /// <summary>Overrides the difficulty's <see cref="Career.GameDifficulty.StructuralStrength"/> (tests, harness); null follows the game.</summary>
    public double? StructuralStrengthOverride { get; set; }

    /// <summary>The strength multiplier in force (0: the check is off).</summary>
    public double StructuralStrength => System.Math.Max(0.0, StructuralStrengthOverride ?? _difficulty.StructuralStrength);

    /// <summary>The worst joint's load over its limit in the last pass (0 when the pass did not run).</summary>
    public double StressWorstRatio { get; private set; }

    /// <summary>The highest <see cref="StressWorstRatio"/> since <see cref="ResetStressPeak"/>.</summary>
    public double StressPeakRatio { get; private set; }

    /// <summary>The part beyond the worst joint of the last pass, or null.</summary>
    public string? StressWorstPartId { get; private set; }

    /// <summary>The part beyond the worst joint at <see cref="StressPeakRatio"/>, or null.</summary>
    public string? StressPeakPartName { get; private set; }

    /// <summary>The dynamic pressure of the last physics tick, kPa.</summary>
    public double DynamicPressureKPa { get; private set; }

    /// <summary>The felt acceleration of the last pass (external force over mass), in g.</summary>
    public double FeltG { get; private set; }

    /// <summary>How many joints have broken under load this session.</summary>
    public int StressBreakCount { get; private set; }

    /// <summary>How many passes ran (the harness and the tests read it).</summary>
    public long StressPassCount { get; private set; }

    /// <summary>How many ticks were skipped because nothing loaded the craft.</summary>
    public long StressSkipCount { get; private set; }

    /// <summary>The joints that broke, as "part name: ratio at kPa" lines (the harness reports them).</summary>
    public List<string> StressBreakLog { get; } = new();

    /// <summary>The title of the part beyond the worst joint of the last pass (the warning line), or null.</summary>
    public string? StressWorstPartTitle =>
        StressWorstPartId is { } id && _stressTopology is { } t && System.Array.IndexOf(t.Ids, id) is var i and >= 0 ? PartTitle(t.Names[i]) : null;

    /// <summary>Starts <see cref="StressPeakRatio"/> over.</summary>
    public void ResetStressPeak()
    {
        StressPeakRatio = 0;
        StressPeakPartName = null;
    }

    /// <summary>True makes the session keep <see cref="StressPartRatios"/> (the overlay; refreshed every 6th tick).</summary>
    public bool StressRatiosWanted { get; set; }

    /// <summary>Each part's joint load over its limit (by part instance id), while <see cref="StressRatiosWanted"/>. Empty otherwise.</summary>
    public IReadOnlyDictionary<string, double> StressPartRatios => _stressPartRatios;

    /// <summary>
    /// The parts the head draws bent: part instance id -> the change of its render pose in the body frame about the centre of mass (<c>x' = Rotation x + Offset</c>, the part's
    /// rotation premultiplied by Rotation). Empty unless a joint is over <see cref="BendStartRatio"/> of its limit (no visible flex in normal flight); a joint at its limit turns
    /// the parts beyond it by <see cref="BendAtLimitRadians"/> (<see cref="BendAngle"/>). Presentation only: the sim stays rigid.
    /// </summary>
    public IReadOnlyDictionary<string, (Quat Rotation, Vec3 Offset)> StressBends => _stressBends;

    /// <summary>The bend drawn at a load ratio: none up to <see cref="BendStartRatio"/>, then growing with the square of the excess up to <see cref="BendAtLimitRadians"/> at 1 (held there).</summary>
    public static double BendAngle(double ratio)
    {
        if (ratio <= BendStartRatio)
            return 0.0;
        var t = System.Math.Min(1.0, (ratio - BendStartRatio) / (1.0 - BendStartRatio));
        return BendAtLimitRadians * t * t;
    }

    private void StressBeforeAdvance()
    {
        _stressAero.ResetSamples();
        AeroPartForces.Ambient = StructuralStrength > 0 ? _stressAero : null;
    }

    private static void StressAfterAdvance() => AeroPartForces.Ambient = null;

    /// <summary>The tick's forces are final: copy them into the snapshot and start the pass (or skip it when nothing loads the craft).</summary>
    private void StartStressPass(IReadOnlyList<CraftAssemblyPart> assemblyParts, PhysicsState phys, Periapsis.Sim.Bodies.BodyRecord body, AtmosphereSource? atmosphere, double deltaTime)
    {
        using var scope = Periapsis.Sim.Diagnostics.FrameProfiler.Begin("stress-snapshot");
        var airLap = Periapsis.Sim.Diagnostics.FrameProfiler.Mark();
        var air = Periapsis.Sim.Resources.JetThrust.AirAt(phys.Position, phys.Velocity, atmosphere, body.RotationPeriod);
        var q = 0.5 * air.Density * air.Airspeed * air.Airspeed;
        DynamicPressureKPa = q / 1000.0;
        var thrust = IsClampHeld ? 0.0 : AppliedThrustNewtons;
        if (StructuralStrength <= 0 || !_attitudeDynamicsActive || _stressBodyParts is not { } bodyParts || bodyParts.Count != assemblyParts.Count
            || IsLanded || IsCrashed || _attitude is not { } attitude || (q < StressMinDynamicPressurePa && thrust <= 0))
        {
            StressWorstRatio = 0;
            StressSkipCount++;
            if (_stressBends.Count > 0)
                _stressBends.Clear();
            return;
        }

        Periapsis.Sim.Diagnostics.FrameProfiler.Lap("stress.air", ref airLap);
        var lap = Periapsis.Sim.Diagnostics.FrameProfiler.Mark();
        var n = assemblyParts.Count;
        var key = PartListLineage.RootOf(assemblyParts);
        if (_stressTopology is null || !ReferenceEquals(_stressTopologyKey, key) || _stressTopology.Count != n)
        {
            _stressTopology = StressTopology.Build(assemblyParts, (i, p, held) => StressLimits(assemblyParts[i], assemblyParts[p], held));
            _stressTopologyKey = key;
            BuildStressWheels(assemblyParts);
            StressTopologyBuilds++;
        }
        Periapsis.Sim.Diagnostics.FrameProfiler.Lap("stress.topology", ref lap);

        var frame = _stressFrame;
        frame.Resize(n);
        // Masses and positions depend only on the part list (the same list has the same masses, poses and centre of mass), so they are copied when it changes: a
        // part is a large struct, and reading all 601 of them every tick was most of the snapshot's cost.
        if (!ReferenceEquals(_stressCopiedFrom, assemblyParts))
        {
            _stressCopiedFrom = assemblyParts;
            for (var i = 0; i < n; i++)
            {
                var part = bodyParts[i];
                frame.Mass[i] = (part.MassKg ?? 0.0) + part.CrewMassKg;
                frame.Position[i] = part.LocalPose.Position;
            }
        }
        if (_stressAero.Samples > 0 && _stressAero.Count == n)
        {
            System.Array.Copy(_stressAero.Force, frame.Force, n);
            System.Array.Copy(_stressAero.Torque, frame.Torque, n);
        }
        else
        {
            System.Array.Clear(frame.Force, 0, n);
            System.Array.Clear(frame.Torque, 0, n);
        }
        // Plan 2093: under a hosted aerodynamics mod our sampler fills nothing; the mod's own load on each part goes in instead.
        AddHostedAeroLoads(frame, n, key, q);
        if (StressBreakdownWanted)
        {
            if (_stressAeroOnlyForce.Length < n)
            {
                _stressAeroOnlyForce = new Vec3[n];
                _stressAeroOnlyTorque = new Vec3[n];
            }
            System.Array.Copy(frame.Force, _stressAeroOnlyForce, n);
            System.Array.Copy(frame.Torque, _stressAeroOnlyTorque, n);
        }

        // Thrust at each live engine, shared by its group's nameplate thrust, the whole scaled to what the step applied.
        if (thrust > 0 && _stressLiveGroups is { Count: > 0 } groups)
        {
            var weight = 0.0;
            for (var g = 0; g < groups.Count; g++)
            {
                if (groups[g].EnginePartIndices.Count > 0)
                    weight += groups[g].Thruster.ThrustForceNewtons;
            }
            if (weight > 0)
            {
                var axis = ThrustAxisBody;
                for (var g = 0; g < groups.Count; g++)
                {
                    var engines = groups[g].EnginePartIndices;
                    if (engines.Count == 0)
                        continue;
                    var each = thrust * groups[g].Thruster.ThrustForceNewtons / weight / engines.Count;
                    var f = axis * each;
                    for (var e = 0; e < engines.Count; e++)
                    {
                        var idx = engines[e];
                        if ((uint)idx >= (uint)n)
                            continue;
                        frame.Force[idx] += f;
                        frame.Torque[idx] += Vec3.Cross(frame.Position[idx], f);
                    }
                }

                // Plan 2093: the nozzles' deflection, as the sideways force at each gimballed engine whose moment is that engine's share of the step's gimbal torque.
                AddGimbalLoads(frame, n, axis);
            }
        }
        // Plan 2093: the other loads that turn the craft go on the parts that make them, so the rotation the joints are charged for has its cause in the frame.
        AddWheelLoads(frame, n);
        AddRcsLoads(frame, _stressTopology!);

        // Plan 2093: the angular acceleration is the one these loads give these masses (JointStressSolver.AlphaOf), not the change of the craft's rate since the
        // last tick. The measured change holds every load the physics applied, also those this frame does not have (a load of a hosted mod's body, the axial
        // loss of a deflected nozzle, the rounding of a rate difference); charging it left a moment on every joint between the root and the engines that nothing
        // in the frame caused. The derived one is exact for the frame (nothing is left at the root) and costs one more pass over the parts on the worker.
        frame.Omega = attitude.AngularVelocity;
        frame.Alpha = Vec3.Zero;
        frame.DeriveAlpha = true;
        frame.Strength = StructuralStrength;

        Periapsis.Sim.Diagnostics.FrameProfiler.Lap("stress.copy", ref lap);
        _stressWorker ??= new TickWorker(RunStressPass, TickWorker.ThreadedByEnvironment());
        _stressWorker.Start();
        Periapsis.Sim.Diagnostics.FrameProfiler.Lap("stress.start", ref lap);
    }

    /// <summary>
    /// Plan 2093: each gimballed engine's nozzle deflection in the stress frame. The step's gimbal torque (after the slew) is shared between the mounts as the control
    /// law shares it (by thrust share, arm and cone, per axis), and each mount's share becomes the sideways force at its engine that makes that moment about the
    /// centre of mass: <c>F = (tau x axis) / (arm . axis)</c>. An engine level with the centre of mass along the thrust axis takes its share as a moment.
    /// </summary>
    private void AddGimbalLoads(StressFrame frame, int n, Vec3 axis)
    {
        if (_flight is not { } flight || _stressGimbalMounts is not { Count: > 0 } mounts)
            return;
        var tau = flight.LastGimbalTorqueBodyFrame;
        if (tau.SqrMagnitude <= 0)
            return;
        double capPitch = 0, capYaw = 0;
        for (var m = 0; m < mounts.Count; m++)
        {
            var mount = mounts[m];
            if (mount.ThrustShare <= 0 || (uint)mount.PartIndex >= (uint)n)
                continue;
            var arm = mount.ComRelativePosition;
            capPitch += mount.ThrustShare * System.Math.Sin(mount.PitchCone) * System.Math.Sqrt(arm.Y * arm.Y + arm.Z * arm.Z);
            capYaw += mount.ThrustShare * System.Math.Sin(mount.YawCone) * System.Math.Sqrt(arm.X * arm.X + arm.Z * arm.Z);
        }
        for (var m = 0; m < mounts.Count; m++)
        {
            var mount = mounts[m];
            if (mount.ThrustShare <= 0 || (uint)mount.PartIndex >= (uint)n)
                continue;
            var arm = mount.ComRelativePosition;
            var own = new Vec3(
                capPitch > 0 ? tau.X * (mount.ThrustShare * System.Math.Sin(mount.PitchCone) * System.Math.Sqrt(arm.Y * arm.Y + arm.Z * arm.Z) / capPitch) : 0.0,
                capYaw > 0 ? tau.Y * (mount.ThrustShare * System.Math.Sin(mount.YawCone) * System.Math.Sqrt(arm.X * arm.X + arm.Z * arm.Z) / capYaw) : 0.0,
                0.0);
            var along = Vec3.Dot(arm, axis);
            var idx = mount.PartIndex;
            if (System.Math.Abs(along) > GimbalSideForceMinArm)
            {
                var side = Vec3.Cross(own, axis) * (1.0 / along);
                frame.Force[idx] += side;
                frame.Torque[idx] += Vec3.Cross(arm, side);
            }
            else
            {
                frame.Torque[idx] += own;
            }
        }
    }

    /// <summary>Plan 2093: the reaction wheel parts of the list the topology was built for, and each one's share of the wheels' torque (by its torque on the three axes).</summary>
    private void BuildStressWheels(IReadOnlyList<CraftAssemblyPart> parts)
    {
        _stressWheelCount = 0;
        if (_reactionWheelsByPartName is not { Count: > 0 } wheels)
            return;
        var total = 0.0;
        for (var i = 0; i < parts.Count; i++)
        {
            if (parts[i].PartName is not { } name || !wheels.TryGetValue(name, out var torque) || torque.Pitch + torque.Yaw + torque.Roll <= 0)
                continue;
            if (_stressWheelIndex.Length <= _stressWheelCount)
            {
                System.Array.Resize(ref _stressWheelIndex, System.Math.Max(8, _stressWheelCount * 2));
                System.Array.Resize(ref _stressWheelWeight, _stressWheelIndex.Length);
            }
            _stressWheelIndex[_stressWheelCount] = i;
            _stressWheelWeight[_stressWheelCount] = torque.Pitch + torque.Yaw + torque.Roll;
            total += _stressWheelWeight[_stressWheelCount];
            _stressWheelCount++;
        }
        for (var k = 0; k < _stressWheelCount; k++)
            _stressWheelWeight[k] /= total;
    }

    /// <summary>Plan 2093: the reaction wheels' torque of the step, as a moment on each wheel part (a wheel pushes on its own housing, not on the craft as a whole).</summary>
    private void AddWheelLoads(StressFrame frame, int n)
    {
        if (_stressWheelCount == 0 || _flight is not { } flight)
            return;
        var tau = flight.LastReactionWheelTorqueBodyFrame;
        if (tau.SqrMagnitude <= 0)
            return;
        for (var k = 0; k < _stressWheelCount; k++)
        {
            var idx = _stressWheelIndex[k];
            if ((uint)idx < (uint)n)
                frame.Torque[idx] += tau * _stressWheelWeight[k];
        }
    }

    /// <summary>
    /// Plan 2093: the RCS nozzles that fired in the step (for torque and for translation), each as its thrust at its own place on its part. When some thruster has no
    /// direction (the old whole-part model, which makes torque only), the step's RCS torque goes on the thruster parts as a moment instead of the torque firing.
    /// </summary>
    private void AddRcsLoads(StressFrame frame, StressTopology topology)
    {
        if (_flight is not { } flight || _lastRcsThrusters is not { Count: > 0 } thrusters)
            return;
        var torqueDuty = flight.LastRcsTorqueFiringThrusters;
        var moveDuty = flight.LastRcsTranslationFiringThrusters;
        var tau = flight.LastRcsTorqueBodyFrame;
        if (torqueDuty is null && moveDuty is null && tau.SqrMagnitude <= 0)
            return;
        var directional = true;
        for (var i = 0; i < thrusters.Count && directional; i++)
            directional = thrusters[i].Direction.SqrMagnitude > 0;
        if (directional)
            AddRcsFiring(frame, topology, thrusters, torqueDuty);
        else if (tau.SqrMagnitude > 0)
        {
            var share = 1.0 / thrusters.Count;
            for (var i = 0; i < thrusters.Count; i++)
            {
                var idx = topology.IndexOf(thrusters[i].PartInstanceId);
                if ((uint)idx < (uint)frame.Count)
                    frame.Torque[idx] += tau * share;
            }
        }
        AddRcsFiring(frame, topology, thrusters, moveDuty);
    }

    private static void AddRcsFiring(StressFrame frame, StressTopology topology, IReadOnlyList<FlightControls.RcsThruster> thrusters, double[]? duty)
    {
        if (duty is null || duty.Length != thrusters.Count)
            return;
        for (var i = 0; i < duty.Length; i++)
        {
            if (duty[i] <= 0)
                continue;
            var thruster = thrusters[i];
            if (thruster.Direction.SqrMagnitude <= 0)
                continue;
            var idx = topology.IndexOf(thruster.PartInstanceId);
            if ((uint)idx >= (uint)frame.Count)
                continue;
            var f = thruster.Direction.Normalized * (thruster.ThrustNewtons * duty[i]);
            frame.Force[idx] += f;
            frame.Torque[idx] += Vec3.Cross(thruster.ComRelativePosition, f);
        }
    }

    /// <summary>
    /// Plan 2093: names the controlled vessel's parts to the hosted aerodynamics provider for the step it is about to run (<see cref="Periapsis.Sim.World.ExternalModules.AeroPartBuffer"/>),
    /// so it writes each part's load into our arrays. The id array is made when the part list changes, not per step. Null when the stress pass would not read them.
    /// </summary>
    private Periapsis.Sim.World.ExternalAeroPartBuffer? StressAeroBufferForStep()
    {
        if (!Periapsis.Sim.World.ExternalModules.ReplaceAerodynamics || StructuralStrength <= 0 || World.Vessels.Count <= PrimaryVesselIndex
            || World.Vessels[PrimaryVesselIndex].AssemblyParts is not { Count: > 0 } parts)
            return null;
        var key = PartListLineage.RootOf(parts);
        var buffer = _stressAeroBuffer;
        var vesselKey = ExternalVesselKey(PrimaryVesselIndex);
        if (!ReferenceEquals(_stressAeroBufferKey, key) || buffer.PartIds.Length != parts.Count || !string.Equals(buffer.VesselKey, vesselKey, StringComparison.Ordinal))
        {
            var ids = new string[parts.Count];
            for (var i = 0; i < ids.Length; i++)
                ids[i] = parts[i].PartInstanceId;
            buffer.SetParts(vesselKey, ids);
            _stressAeroBufferKey = key;
        }
        buffer.Filled = false;
        return buffer;
    }

    /// <summary>
    /// Plan 2093: the hosted aerodynamics mod's load on each part (the buffer of the last provider step), in the frame's terms: through the assembly-to-body map,
    /// the moment moved from the assembly origin to the centre of mass and negated after the map as the vessel's total is (<see cref="ExternalAeroLoadAbout"/>),
    /// scaled to this tick's dynamic pressure. Nothing when the step flew on our own aerodynamics or the buffer is of another part list.
    /// </summary>
    private void AddHostedAeroLoads(StressFrame frame, int n, IReadOnlyList<CraftAssemblyPart> key, double dynamicPressurePa)
    {
        var buffer = _stressAeroBuffer;
        if (LastExternalAero is null || !buffer.Filled || buffer.PartIds.Length != n || !ReferenceEquals(_stressAeroBufferKey, key)
            || buffer.DynamicPressurePa <= 0 || _externalCentreOfMassAssembly is not { } comAssembly)
            return;
        var scale = dynamicPressurePa / buffer.DynamicPressurePa;
        var com = CraftAssembly.AssemblyToBodyPosition(comAssembly);
        var bf = buffer.Force;
        var bt = buffer.TorqueAboutOrigin;
        for (var i = 0; i < n; i++)
        {
            var at = i * 3;
            if (bf[at] * bf[at] + bf[at + 1] * bf[at + 1] + bf[at + 2] * bf[at + 2] + bt[at] * bt[at] + bt[at + 1] * bt[at + 1] + bt[at + 2] * bt[at + 2] < 1e-24)
                continue;
            var force = CraftAssembly.AssemblyToBodyPosition(new Vec3(bf[at], bf[at + 1], bf[at + 2])) * scale;
            var torqueOrigin = CraftAssembly.AssemblyToBodyPosition(new Vec3(bt[at], bt[at + 1], bt[at + 2])) * -scale;
            frame.Force[i] += force;
            frame.Torque[i] += torqueOrigin - Vec3.Cross(com, force);
        }
    }

    /// <summary>How many times the joint structure was built (once per part-list lineage: a staging, a decoupling, a break).</summary>
    public int StressTopologyBuilds { get; private set; }

    private void RunStressPass() => JointStressSolver.Solve(_stressTopology!, _stressFrame, _stressResult);

    /// <summary>The worker's work runs inline from now on (tests compare it with the threaded run).</summary>
    public bool StressThreaded
    {
        get => _stressWorker?.Threaded ?? TickWorker.ThreadedByEnvironment();
        set
        {
            _stressWorker?.Join();
            _stressWorker = new TickWorker(RunStressPass, value);
        }
    }

    /// <summary>The ratio of every joint of the last pass, by part index of the list it ran on (tests).</summary>
    public IReadOnlyList<double> LastStressRatios => _stressResult.Ratio;

    private (double Force, double Moment) StressLimits(CraftAssemblyPart child, CraftAssemblyPart parent, double heldKg)
    {
        PartDefinition? childDef = null, parentDef = null;
        _partCatalogueByName?.TryGetValue(child.PartName, out childDef);
        _partCatalogueByName?.TryGetValue(parent.PartName, out parentDef);
        var (forceKn, momentKnm) = PartJointStrength.Base(childDef, parentDef, heldKg / 1000.0, (child.MassKg ?? 0.0) / 1000.0);
        return (forceKn * 1000.0 * StressScale, momentKnm * 1000.0 * StressScale);
    }

    /// <summary>The end of the tick: join the pass and apply what it found (on the main thread, in joint order).</summary>
    private void JoinStressPass()
    {
        if (_stressWorker is not { Running: true } worker)
            return;
        using (Periapsis.Sim.Diagnostics.FrameProfiler.Begin("stress-wait"))
            worker.Join();
        using var scope = Periapsis.Sim.Diagnostics.FrameProfiler.Begin("stress-apply");
        var result = _stressResult;
        var topology = result.Topology!;
        StressPassCount++;
        StressWorstRatio = result.WorstRatio;
        StressWorstPartId = result.WorstIndex >= 0 ? topology.Ids[result.WorstIndex] : null;
        FeltG = result.FeltAcceleration / 9.80665;
        if (result.WorstRatio > StressPeakRatio)
        {
            StressPeakRatio = result.WorstRatio;
            StressPeakPartName = result.WorstIndex >= 0 ? topology.Names[result.WorstIndex] : null;
        }
        if (StressRatiosWanted && PhysicsTicksTotal != _stressRatiosTick && PhysicsTicksTotal % 6 == 0)
            RefreshStressRatios(topology, result);
        if (result.WorstRatio > BendStartRatio)
            RefreshStressBends(topology, result);
        else if (_stressBends.Count > 0)
            _stressBends.Clear();
        if (result.BreakCount > 0)
            ApplyStressBreaks(topology, result);
    }

    private void RefreshStressRatios(StressTopology topology, StressResult result)
    {
        _stressRatiosTick = PhysicsTicksTotal;
        _stressPartRatios.Clear();
        var n = System.Math.Min(topology.Count, _stressFrame.Count);
        for (var i = 0; i < n; i++)
            _stressPartRatios[topology.Ids[i]] = result.Ratio[i];
    }

    private Quat[] _bendRot = System.Array.Empty<Quat>();
    private Vec3[] _bendOffset = System.Array.Empty<Vec3>();
    private bool[] _bendHas = System.Array.Empty<bool>();

    /// <summary>
    /// The drawn bend (owner, 2026-11-12): each joint over <see cref="BendStartRatio"/> turns the parts beyond it about the joint point, by <see cref="BendAngle"/>, the way the moment on
    /// them turns them; a part beyond several bent joints takes them all (parents first). Only when some joint is over the start, so a craft in normal flight is drawn exactly straight.
    /// </summary>
    private void RefreshStressBends(StressTopology topology, StressResult result)
    {
        _stressBends.Clear();
        var n = System.Math.Min(topology.Count, _stressFrame.Count);
        if (_bendRot.Length < n)
        {
            _bendRot = new Quat[n];
            _bendOffset = new Vec3[n];
            _bendHas = new bool[n];
        }
        var pos = _stressFrame.Position;
        var post = topology.PostOrder;
        for (var k = post.Length - 1; k >= 0; k--)
        {
            var i = post[k];
            if (i >= n)
                continue;
            var p = topology.Parent[i];
            var hasParent = p >= 0 && p < n && _bendHas[p];
            var rot = hasParent ? _bendRot[p] : Quat.Identity;
            var offset = hasParent ? _bendOffset[p] : Vec3.Zero;
            var has = hasParent;
            var angle = p >= 0 && p < n ? BendAngle(result.Ratio[i]) : 0.0;
            if (angle > 0)
            {
                var pivot = (pos[i] + pos[p]) * 0.5;
                var moment = result.SubMoment[i] - Vec3.Cross(pivot, result.SubForce[i]);
                if (moment.SqrMagnitude > 1e-18)
                {
                    // x -> R (x - P) + P, then the parent's composite after it.
                    var r = Quat.FromAxisAngle(moment.Normalized, angle);
                    var combined = (rot * r).Normalized;
                    // A part beyond a chain of bent joints turns by no more than BendMaxRadians in all.
                    if (2.0 * System.Math.Acos(System.Math.Min(1.0, System.Math.Abs(combined.W))) <= BendMaxRadians)
                    {
                        var t = pivot - r.Rotate(pivot);
                        offset = rot.Rotate(t) + offset;
                        rot = combined;
                        has = true;
                    }
                }
            }
            _bendHas[i] = has;
            _bendRot[i] = rot;
            _bendOffset[i] = offset;
            if (has)
                _stressBends[topology.Ids[i]] = (rot, offset);
        }
    }

    private void ApplyStressBreaks(StressTopology topology, StressResult result)
    {
        if (World.Vessels.Count <= PrimaryVesselIndex)
            return;
        var ci = CultureInfo.InvariantCulture;
        var cuts = new List<string>(result.BreakCount);
        var entry = World.Vessels[PrimaryVesselIndex];
        for (var k = 0; k < result.BreakCount; k++)
        {
            var i = result.Breaks[k];
            var id = topology.Ids[i];
            if (HasPart(entry, id))
                cuts.Add(id);
        }
        if (cuts.Count == 0 || SplitAtParts(PrimaryVesselIndex, cuts, withEjection: false) is not null)
            return;
        for (var k = 0; k < result.BreakCount; k++)
        {
            var i = result.Breaks[k];
            var title = PartTitle(topology.Names[i]);
            StressBreakCount++;
            StressBreakLog.Add(string.Format(ci, "{0}: {1:F0} % at {2:F1} kPa, {3:F1} g", topology.Names[i], result.Ratio[i] * 100.0, DynamicPressureKPa, FeltG));
            PostMessage(MessageCategory.Vessel, MessageSeverity.Warning, Txt.Get("#PERI_msg_joint_broke", title),
                Txt.Get("#PERI_msg_stress_text", (result.Ratio[i] * 100.0).ToString("0", ci), DynamicPressureKPa.ToString("0.#", ci), FeltG.ToString("0.#", ci)));
        }
    }
}
