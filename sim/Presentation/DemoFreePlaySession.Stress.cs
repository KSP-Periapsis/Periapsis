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
    private Vec3 _stressPrevOmega;
    private bool _stressHavePrev;
    private IReadOnlyList<ActiveEngines.ThrusterGroup>? _stressLiveGroups;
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
            _stressHavePrev = false;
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
            _stressHavePrev = false;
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
            }
        }

        var omega = attitude.AngularVelocity;
        frame.Omega = omega;
        frame.Alpha = _stressHavePrev && deltaTime > 0 ? (omega - _stressPrevOmega) / deltaTime : Vec3.Zero;
        _stressPrevOmega = omega;
        _stressHavePrev = true;
        frame.Strength = StructuralStrength;

        Periapsis.Sim.Diagnostics.FrameProfiler.Lap("stress.copy", ref lap);
        _stressWorker ??= new TickWorker(RunStressPass, TickWorker.ThreadedByEnvironment());
        _stressWorker.Start();
        Periapsis.Sim.Diagnostics.FrameProfiler.Lap("stress.start", ref lap);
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
        _stressHavePrev = false;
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
