// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Periapsis.Sim.Math;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead;

/// <summary>
/// The <c>surfaces</c> scenario (plan 282): do the drawn control surfaces move the way a real aircraft's do? Run with <c>-site runway</c> and the Aeris 4A
/// (<c>-craft</c>): full throttle down the strip, then roll right, pitch up and yaw right are each held for <see cref="HoldSeconds"/> through the shared
/// input rules, with a neutral gap between them. Every surface is read from the <b>drawn nodes</b>: the vertices of its deflecting transform's meshes, in the
/// vessel root's frame (the craft as drawn), at rest and at the end of each hold.
/// <para>
/// The oracle is not the shared pose rule and not the sim's signs. The rearmost fifth of a surface's drawn vertices is its trailing edge; where that edge
/// moved is read as a vector in the craft's own axes (nose, up, right = nose x up in the right-handed Godot world). A real surface answers the air by pushing
/// the craft the other way from where its trailing edge went (a flap down lifts), so the force change is minus that movement, and its torque about the centre of
/// mass (the root's origin) is <c>r x (-d)</c>. A command passes when the surfaces' summed torque about the commanded axis has the commanded sign (roll right:
/// about the nose, positive; pitch up: about the right axis, positive; yaw right: about minus up, positive) and, for roll, the right-most surface's trailing edge
/// went up and the left-most one's went down. A mirrored pair of surfaces (one side turned the wrong way) fails both. <c>-surfaces-fault right</c> turns the right-hand
/// surfaces the wrong way on purpose, to show the check does fail on it.
/// </para>
/// </summary>
public sealed class SurfaceCheck
{
    public const string Scenario = "surfaces";

    public const double SettleSeconds = 2.0;
    public const double HoldSeconds = 2.5;
    public const double GapSeconds = 1.5;

    /// <summary>
    /// When a hold is read: the surfaces reach full travel at the actuator speed (30 degrees a second against a 20 degree range) well inside this, and the
    /// control law has not yet turned to damping the rate it built (which moves them the other way later in the hold).
    /// </summary>
    public const double ReadAfterSeconds = 0.9;
    private const double FirstPhaseStart = 12.0;
    public const double ScenarioSeconds = FirstPhaseStart + 3 * (HoldSeconds + GapSeconds) + 0.5;

    /// <summary>A trailing edge that moved less than this (metres) did not move.</summary>
    public const double MovedMetres = 0.02;

    private static readonly (string Name, double Start)[] Phases =
    {
        ("roll", FirstPhaseStart),
        ("pitch", FirstPhaseStart + HoldSeconds + GapSeconds),
        ("yaw", FirstPhaseStart + 2 * (HoldSeconds + GapSeconds)),
    };

    public static bool IsScenario(string? scenario) => string.Equals(scenario, Scenario, StringComparison.OrdinalIgnoreCase);

    private readonly DemoFreePlaySession _session;
    private readonly VesselNodes _vessel;
    private readonly Action<string> _saveShot;
    private readonly string _outDir;
    private readonly string? _fault;
    private bool _stageRequested;
    private bool _restTaken;

    private sealed class Rig
    {
        public int Index;
        public string Name = "";
        public string Id = "";
        public List<Vector3> Rest = new();
        public List<int> Trailing = new();
        public Vector3 RestCentre;
        public Vector3 RestOrigin;
    }

    private readonly List<Rig> _rigs = new();
    private readonly Dictionary<string, List<object>> _rows = new();
    private readonly Dictionary<string, (bool Pass, double Torque)> _results = new();
    private readonly List<object> _traces = new();

    /// <summary>True when a measurement failed (the exit code is then 1).</summary>
    public bool Failed { get; private set; }

    private readonly OrbitCamera? _camera;

    public SurfaceCheck(DemoFreePlaySession session, VesselNodes vessel, OrbitCamera? camera, Action<string> saveShot, string outDir, string? fault)
    {
        _camera = camera;
        _session = session;
        _vessel = vessel;
        _saveShot = saveShot;
        _outDir = outDir;
        _fault = fault;
        if (fault is not null)
            PartPoseNodes.SurfaceFault = node => FaultApplies(node);
    }

    /// <summary>The fault flips a surface when it lies on the named side of the craft (right or left), judged from the drawn node.</summary>
    private bool FaultApplies(Node3D node)
    {
        var (_, _, right) = Axes();
        var side = (_vessel.Root.GlobalTransform.AffineInverse() * node.GlobalPosition).Dot(right);
        return string.Equals(_fault, "right", StringComparison.OrdinalIgnoreCase) ? side > 0.05 : side < -0.05;
    }

    /// <summary>The craft's axes in the vessel root's frame: the control frame's nose and roof, right = nose x up.</summary>
    private (Vector3 Nose, Vector3 Up, Vector3 Right) Axes()
    {
        var frame = _session.ControlFrame;
        var nose = GodotFrames.Direction(frame.Rotate(Vec3.UnitZ)).Normalized();
        var up = GodotFrames.Direction(frame.Rotate(Vec3.UnitY)).Normalized();
        return (nose, up, nose.Cross(up).Normalized());
    }

    public void DriveBeforeStep(double t)
    {
        if (t < SettleSeconds - 1e-9)
            return;
        var stageNow = !_stageRequested;
        _stageRequested = true;
        string? phase = null;
        foreach (var (name, start) in Phases)
            if (t >= start && t < start + HoldSeconds)
                phase = name;
        var keys = FlightInputRules.Evaluate(new FlightInputFrame
        {
            RollPositiveHeld = phase == "roll",
            PitchNoseUpHeld = phase == "pitch",
            YawPositiveHeld = phase == "yaw",
            DeltaTime = Harness.FixedStepSeconds,
            PreviousThrottle = 1.0,
            CurrentWarp = 1.0,
        });
        var held = _session.CurrentControls;
        _session.SetControls(new FlightControls(1.0, held.Attitude, keys.PitchRate, keys.YawRate, keys.RollRate, StageRequested: stageNow));
    }

    /// <summary>The vertices of the meshes under a node, in the vessel root's frame.</summary>
    private List<Vector3> DrawnVertices(Node3D hinge)
    {
        var toRoot = _vessel.Root.GlobalTransform.AffineInverse();
        var result = new List<Vector3>();
        void Visit(Node n)
        {
            if (n is MeshInstance3D { Mesh: { } mesh } instance && instance.Visible)
            {
                var toWorld = instance.GlobalTransform;
                foreach (var v in mesh.GetFaces())
                    result.Add(toRoot * (toWorld * v));
            }
            foreach (var child in n.GetChildren())
                Visit(child);
        }
        Visit(hinge);
        return result;
    }

    /// <summary>The hinge transform's origin in the vessel root's frame: the craft's centre of mass shifts as the fuel burns, and the whole part set shifts with it, so a movement is read relative to it.</summary>
    private Vector3 HingeOrigin(Node3D hinge) => _vessel.Root.GlobalTransform.AffineInverse() * hinge.GlobalPosition;

    private double[] HingeAxisNoseUpRight(Node3D node, Vector3 nose, Vector3 up, Vector3 right)
    {
        var axis = (_vessel.Root.GlobalBasis.Inverse() * node.GlobalBasis * Vector3.Right).Normalized();
        return new[] { Math.Round(axis.Dot(nose), 2), Math.Round(axis.Dot(up), 2), Math.Round(axis.Dot(right), 2) };
    }

    /// <summary>The surface's lift normal as the sim holds it (the module's axis and sign through the part's body-frame pose), in the drawn craft's axes.</summary>
    private double[] NormalNoseUpRight(int index, Vector3 nose, Vector3 up, Vector3 right)
    {
        if (_vessel.PartDefinitionAt(index) is not { } def || !Periapsis.Data.Parts.LiftingSurfaceData.TryReadEntry(def, out var entry)
            || !_snapshotRotation.TryGetValue(index, out var q))
            return Array.Empty<double>();
        var axis = (entry.NormalAxis switch { 'X' => Vec3.UnitX, 'Y' => Vec3.UnitY, _ => Vec3.UnitZ }) * entry.NormalSign;
        var nBody = q.Rotate(Periapsis.Sim.Craft.CraftAssembly.AssemblyToBodyPosition(axis));
        var n = GodotFrames.Direction(nBody).Normalized();
        return new[] { Math.Round(n.Dot(nose), 2), Math.Round(n.Dot(up), 2), Math.Round(n.Dot(right), 2) };
    }

    private object? AuthorityOf(string id)
    {
        if (_session.ControlSurfaceMeasurement is not { } m)
            return null;
        for (var i = 0; i < m.Surfaces.Count; i++)
            if (m.Surfaces[i].PartInstanceId == id)
                return new { signsPitchYawRoll = new[] { m.Signs[i].X, m.Signs[i].Y, m.Signs[i].Z }, fullPositiveTorquePitchYawRoll = new[] { Math.Round(m.Responses[i].X), Math.Round(m.Responses[i].Y), Math.Round(m.Responses[i].Z) } };
        return null;
    }

    private static double Finite(double v) => double.IsFinite(v) ? Math.Round(v, 3) : -1.0;

    private static Vector3 Mean(IEnumerable<Vector3> points)
    {
        var sum = Vector3.Zero;
        var n = 0;
        foreach (var p in points) { sum += p; n++; }
        return n == 0 ? Vector3.Zero : sum / n;
    }

    private double _airspeed;
    private readonly Dictionary<int, double> _snapshotDeflection = new();
    private readonly Dictionary<int, Quat> _snapshotRotation = new();

    public void Sample(double t, RenderFrameSnapshot frame)
    {
        if (frame.Vessels.Count > 0)
        {
            _airspeed = frame.Vessels[0].AirspeedMetresPerSecond;
            if (frame.Vessels[0].Parts is { } parts)
                for (var i = 0; i < parts.Count; i++)
                {
                    _snapshotDeflection[i] = parts[i].ControlSurfaceDeflectionRadians;
                    _snapshotRotation[i] = parts[i].VesselBodyLocalRotation;
                }
        }
        if (!_restTaken && t >= SettleSeconds - 0.5)
        {
            _restTaken = true;
            TakeRest();
            if (_camera is not null)
            {
                // Close behind and above, to see the trailing edges move in the shots.
                _camera.Distance = 13.0;
                _camera.PitchDegrees = 22.0;
            }
        }
        foreach (var (name, start) in Phases)
            if (_restTaken && t >= start - 1e-9 && t < start + Harness.FixedStepSeconds && !_starts.ContainsKey(name))
                BeginResponse(name);
        foreach (var (name, start) in Phases)
            if (t >= start + ReadAfterSeconds - 1e-9 && t < start + ReadAfterSeconds + Harness.FixedStepSeconds * 0.5 && !_rows.ContainsKey(name))
                Measure(name);
    }

    private readonly Dictionary<string, (Vector3 Nose, Vector3 Up, Vector3 Right, Vector3 WingOffset, int Wing)> _starts = new();

    private (Vector3 Nose, Vector3 Up, Vector3 Right) WorldAxes()
    {
        var (nose, up, right) = Axes();
        var basis = _vessel.Root.GlobalBasis;
        return ((basis * nose).Normalized(), (basis * up).Normalized(), (basis * right).Normalized());
    }

    private void BeginResponse(string phase)
    {
        var (nose, up, right) = WorldAxes();
        var best = double.NegativeInfinity;
        var wing = 0;
        var offset = Vector3.Zero;
        for (var i = 0; i < _vessel.PartNodes.Count; i++)
        {
            var o = _vessel.PartNodes[i].GlobalPosition - _vessel.Root.GlobalPosition;
            if (o.Dot(right) > best) { best = o.Dot(right); wing = i; offset = o; }
        }
        _starts[phase] = (nose, up, right, offset, wing);
    }

    /// <summary>How the craft itself answered, from the drawn nodes (the same reading as the turns scenario): nose up, nose right, right wing down.</summary>
    private object Response(string phase)
    {
        if (!_starts.TryGetValue(phase, out var s))
            return new { };
        var (nose, _, _) = WorldAxes();
        var wing = _vessel.PartNodes[s.Wing].GlobalPosition - _vessel.Root.GlobalPosition;
        return new
        {
            noseMovedUp = Math.Round((nose - s.Nose).Dot(s.Up), 4),
            noseMovedRight = Math.Round((nose - s.Nose).Dot(s.Right), 4),
            rightWingDipped = Math.Round(-(wing - s.WingOffset).Dot(s.Up), 4),
        };
    }

    private void TakeRest()
    {
        var (nose, _, _) = Axes();
        for (var i = 0; i < _vessel.PartPoses.Count; i++)
        {
            if (_vessel.PartPoses[i] is not { Surface: { } surface })
                continue;
            var rig = new Rig { Index = i, Name = _vessel.PartNodes[i].Name.ToString(), Id = i < _vessel.PartIds.Count ? _vessel.PartIds[i] : "" };
            // The neutral pose is the hinge transform's own rest transform: the surfaces already move at the start (the stability hold), so a sampled pose is not it.
            var posed = surface.Node.Transform;
            surface.Node.Transform = surface.Rest;
            rig.Rest = DrawnVertices(surface.Node);
            if (rig.Rest.Count == 0)
            {
                surface.Node.Transform = posed;
                continue;
            }
            rig.RestCentre = Mean(rig.Rest);
            rig.RestOrigin = HingeOrigin(surface.Node);
            surface.Node.Transform = posed;
            // The trailing edge: the rearmost fifth of the drawn vertices (smallest projection on the nose).
            var depth = rig.Rest.Select(v => v.Dot(nose)).ToArray();
            var order = Enumerable.Range(0, depth.Length).OrderBy(k => depth[k]).ToList();
            rig.Trailing = order.Take(Math.Max(3, depth.Length / 5)).ToList();
            _rigs.Add(rig);
        }
    }

    private void Measure(string phase)
    {
        var (nose, up, right) = Axes();
        var rows = new List<object>();
        double roll = 0, pitch = 0, yaw = 0;
        double rightUp = double.NaN, leftUp = double.NaN, rightSide = double.NegativeInfinity, leftSide = double.PositiveInfinity;
        var moved = 0;
        foreach (var rig in _rigs)
        {
            if (_vessel.PartPoses[rig.Index] is not { Surface: { } surface })
                continue;
            var now = DrawnVertices(surface.Node);
            if (now.Count != rig.Rest.Count)
                continue;
            var rest = rig.Trailing.Select(k => rig.Rest[k]);
            var after = rig.Trailing.Select(k => now[k]);
            var d = (Mean(after) - HingeOrigin(surface.Node)) - (Mean(rest) - rig.RestOrigin);
            var r = Mean(rest);
            var dUp = d.Dot(up);
            var dRight = d.Dot(right);
            var dNose = d.Dot(nose);
            // Force change: against the trailing edge's movement. Torque about the centre of mass (the root's origin).
            var force = -d;
            var torque = r.Cross(force);
            var tRoll = torque.Dot(nose);
            var tPitch = torque.Dot(right);
            var tYaw = -torque.Dot(up);
            var didMove = d.Length() > MovedMetres;
            if (didMove)
            {
                moved++;
                roll += tRoll;
                pitch += tPitch;
                yaw += tYaw;
            }
            var side = rig.RestCentre.Dot(right);
            if (didMove && side > rightSide) { rightSide = side; rightUp = dUp; }
            if (didMove && side < leftSide) { leftSide = side; leftUp = dUp; }
            var deflection = _session.ControlSurfaceDeflectionsRadians.TryGetValue(rig.Id, out var sim) ? sim * 180.0 / Math.PI : 0.0;
            rows.Add(new
            {
                part = rig.Name,
                id = rig.Id,
                simDeflectionDeg = Math.Round(deflection, 2),
                nodeTurnedDeg = Finite((surface.Rest.Basis.Orthonormalized().GetRotationQuaternion().Inverse() * surface.Node.Transform.Basis.Orthonormalized().GetRotationQuaternion()).GetAngle() * 180.0 / Math.PI),
                snapshotDeflectionDeg = Math.Round(_snapshotDeflection.GetValueOrDefault(rig.Index) * 180.0 / Math.PI, 2),
                atNoseUpRight = new[] { Math.Round(r.Dot(nose), 2), Math.Round(r.Dot(up), 2), Math.Round(r.Dot(right), 2) },
                trailingEdgeMovedNoseUpRight = new[] { Math.Round(dNose, 3), Math.Round(dUp, 3), Math.Round(dRight, 3) },
                trailingFromHingeNoseUpRight = new[] { Math.Round((Mean(rest) - rig.RestOrigin).Dot(nose), 2), Math.Round((Mean(rest) - rig.RestOrigin).Dot(up), 2), Math.Round((Mean(rest) - rig.RestOrigin).Dot(right), 2) },
                hingeXNoseUpRight = HingeAxisNoseUpRight(surface.Node, nose, up, right),
                simAuthority = AuthorityOf(rig.Id),
                simNormalNoseUpRight = NormalNoseUpRight(rig.Index, nose, up, right),
                trailingEdgeUp = Math.Round(dUp, 3),
                trailingEdgeRight = Math.Round(dRight, 3),
                torqueRollPitchYaw = new[] { Math.Round(tRoll, 3), Math.Round(tPitch, 3), Math.Round(tYaw, 3) },
                moved = didMove,
            });
        }

        var total = phase switch { "roll" => roll, "pitch" => pitch, _ => yaw };
        var pass = moved > 0 && total > MovedMetres * 0.5;
        string what = phase switch
        {
            "roll" => "summed torque about the nose is positive (right wing down); the right-most surface's trailing edge up, the left-most down",
            "pitch" => "summed torque about the right axis is positive (nose up)",
            _ => "summed torque about minus up is positive (nose to the right)",
        };
        if (phase == "roll")
            pass &= !double.IsNaN(rightUp) && !double.IsNaN(leftUp) && rightSide > leftSide + 0.5 && rightUp > MovedMetres * 0.5 && leftUp < -MovedMetres * 0.5;
        Failed |= !pass;
        _rows[phase] = rows;
        _results[phase] = (pass, total);
        var readout = _session.ControlSurfaceReadout;
        _traces.Add(new
        {
            phase,
            craftResponse = Response(phase),
            commandPitchYawRoll = new[] { Math.Round(readout.Command.X, 3), Math.Round(readout.Command.Y, 3), Math.Round(readout.Command.Z, 3) },
            airspeed = Math.Round(_airspeed, 1),
        });
        _saveShot(System.IO.Path.Combine(_outDir, $"surfaces-{phase}.png"));
    }

    /// <summary>The scenario's JSON object.</summary>
    public object Report()
    {
        var phases = new List<object>();
        foreach (var (name, _) in Phases)
        {
            if (!_results.TryGetValue(name, out var result))
            {
                Failed = true;
                phases.Add(new { phase = name, error = "the phase did not finish or no surface was drawn" });
                continue;
            }
            phases.Add(new { phase = name, pass = result.Pass, summedTorqueMetres = Math.Round(result.Torque, 4), surfaces = _rows[name] });
        }
        return new { surfaceCount = _rigs.Count, fault = _fault, trace = _traces, phases, failed = Failed };
    }
}
