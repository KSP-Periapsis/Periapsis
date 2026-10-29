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
/// The <c>gimbal-sense</c> scenario (plan 282): does a drawn nozzle swing the way the thrust the sim applies swings? Run on the pad with the Kerbal X
/// (<c>-craft</c>): full throttle, stage at 1 s, then yaw right and pitch nose-up are each held for <see cref="HoldSeconds"/> through the shared input rules.
/// <para>
/// The oracle is read from the drawn nodes, not from the pose rule: the far end of each burning gimbal nozzle (the fifth of its drawn vertices farthest from
/// the pivot, which is the transform's origin) moves with the exhaust when it lies on the stern side of the pivot and against it otherwise, so the thrust on the craft changes by minus the exhaust's
/// movement, and its torque about the centre of mass (the root's origin) is <c>r x (-d)</c> with <c>r</c> the pivot. The sum over the engines is compared, about the commanded axis, with
/// the torque the sim says its gimbal made on the craft (<c>ForceSnapshot.GimbalTorque</c>, body frame: the Godot map is a proper rotation, so an axial vector
/// goes through it as it is): yaw right is a torque about minus the roof axis, nose-up a torque about the craft's right (nose x up). A nozzle swung the wrong way
/// round by the reflection fails the yaw one while the pitch one still passes (pitch is about an axis the reflection lies along).
/// </para>
/// </summary>
public sealed class GimbalSenseCheck
{
    public const string Scenario = "gimbal-sense";
    public const double StageAtSeconds = 1.0;
    public const double HoldSeconds = 2.0;
    public const double ReadAfterSeconds = 1.0;
    public const double GapSeconds = 1.0;
    private const double FirstPhaseStart = 2.0;
    public const double ScenarioSeconds = FirstPhaseStart + 2 * (HoldSeconds + GapSeconds) + 0.5;

    /// <summary>A torque smaller than this (N m) is not a torque: the nozzles did not move or the sim made none.</summary>
    public const double MinTorque = 1.0;

    private static readonly (string Name, double Start)[] Phases =
    {
        ("yaw", FirstPhaseStart), ("pitch", FirstPhaseStart + HoldSeconds + GapSeconds),
    };

    public static bool IsScenario(string? scenario) => string.Equals(scenario, Scenario, StringComparison.OrdinalIgnoreCase);

    private readonly DemoFreePlaySession _session;
    private readonly VesselNodes _vessel;
    private readonly Action<string> _saveShot;
    private readonly string _outDir;
    private bool _stageRequested;
    private bool _restTaken;

    private sealed class Nozzle
    {
        public int Index;
        public string Part = "";
        public string Model = "";
        public PartPoseNodes.Posed Posed;
        public List<Vector3> Rest = new();
        public List<int> Tip = new();
        public Vector3 RestOrigin;
    }

    private readonly List<Nozzle> _nozzles = new();

    /// <summary>Plan 732: a position constraint (<c>FXModuleConstrainPosition</c>) with the places of its two nodes at rest.</summary>
    private sealed class ConstraintRest
    {
        public int Index;
        public string Part = "";
        public PartPoseNodes.Constraint Constraint;
        public Vector3 MoverRest, TargetRest;
    }

    private readonly List<ConstraintRest> _constraints = new();

    /// <summary>A constrained node must sit on its target within this (metres) ...</summary>
    public const double ConstraintToleranceMetres = 0.002;

    /// <summary>... and the target must have been carried at least this far (metres) by the gimbal, or the reading proves nothing.</summary>
    public const double ConstraintMinTargetMoveMetres = 0.01;
    private readonly Dictionary<string, object> _rows = new();
    private readonly Dictionary<string, bool> _pass = new();
    private Vec3 _gimbalTorqueBody;
    private double _gimbalPitch, _gimbalYaw;
    private readonly HashSet<int> _burning = new();

    /// <summary>True when a measurement failed (the exit code is then 1).</summary>
    public bool Failed { get; private set; }

    public GimbalSenseCheck(DemoFreePlaySession session, VesselNodes vessel, Action<string> saveShot, string outDir)
    {
        _session = session;
        _vessel = vessel;
        _saveShot = saveShot;
        _outDir = outDir;
    }

    private (Vector3 Nose, Vector3 Up, Vector3 Right) Axes()
    {
        var frame = _session.ControlFrame;
        var nose = GodotFrames.Direction(frame.Rotate(Vec3.UnitZ)).Normalized();
        var up = GodotFrames.Direction(frame.Rotate(Vec3.UnitY)).Normalized();
        return (nose, up, nose.Cross(up).Normalized());
    }

    public void DriveBeforeStep(double t)
    {
        var stageNow = !_stageRequested && t >= StageAtSeconds;
        if (stageNow)
            _stageRequested = true;
        string? phase = null;
        foreach (var (name, start) in Phases)
            if (t >= start && t < start + HoldSeconds)
                phase = name;
        var keys = FlightInputRules.Evaluate(new FlightInputFrame
        {
            YawPositiveHeld = phase == "yaw",
            PitchNoseUpHeld = phase == "pitch",
            DeltaTime = Harness.FixedStepSeconds,
            PreviousThrottle = 1.0,
            CurrentWarp = 1.0,
        });
        var held = _session.CurrentControls;
        _session.SetControls(new FlightControls(1.0, held.Attitude, keys.PitchRate, keys.YawRate, keys.RollRate, StageRequested: stageNow));
    }

    private List<Vector3> DrawnVertices(Node3D node)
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
        Visit(node);
        return result;
    }

    private Vector3 Origin(Node3D node) => _vessel.Root.GlobalTransform.AffineInverse() * node.GlobalPosition;

    private static Vector3 Mean(IEnumerable<Vector3> points)
    {
        var sum = Vector3.Zero;
        var n = 0;
        foreach (var p in points) { sum += p; n++; }
        return n == 0 ? Vector3.Zero : sum / n;
    }

    public void Sample(double t, RenderFrameSnapshot frame)
    {
        if (frame.Vessels.Count > 0)
        {
            var vessel = frame.Vessels[0];
            _gimbalPitch = vessel.GimbalPitchRadians;
            _gimbalYaw = vessel.GimbalYawRadians;
            if (vessel.ForceSnapshot is { } forces)
                _gimbalTorqueBody = forces.GimbalTorque;
            _burning.Clear();
            if (vessel.Parts is { } parts)
                for (var i = 0; i < parts.Count; i++)
                    if (parts[i].EngineRunning)
                        _burning.Add(i);
        }
        if (!_restTaken && t >= 0.5)
        {
            _restTaken = true;
            TakeRest();
        }
        if (_restTaken && !_forcedDone && t >= 0.7)
        {
            _forcedDone = true;
            MeasureForcedConstraints();
        }
        // The vessel is rebuilt when the layout changes (staging): the nodes captured before it are gone, so capture again from the new ones.
        if (_restTaken && _nozzles.Any(n => !GodotObject.IsInstanceValid(n.Posed.Node)))
        {
            _nozzles.Clear();
            _constraints.Clear();
            TakeRest();
        }
        foreach (var (name, start) in Phases)
            if (t >= start + ReadAfterSeconds - 1e-9 && t < start + ReadAfterSeconds + Harness.FixedStepSeconds * 0.5 && !_rows.ContainsKey(name))
                Measure(name);
    }

    private void TakeRest()
    {
        for (var i = 0; i < _vessel.PartPoses.Count; i++)
        {
            if (_vessel.PartPoses[i] is not { } poses)
                continue;
            // Plan 732: a constrained node's place (root space) before the gimbal moves its target.
            foreach (var c in poses.Constraints)
                if (c.MatchPosition)
                    _constraints.Add(new ConstraintRest { Index = i, Part = _vessel.PartNodes[i].Name.ToString(), Constraint = c, MoverRest = Origin(c.Mover), TargetRest = Origin(c.Target) });
            foreach (var posed in poses.GimbalNodes)
            {
                var nozzle = new Nozzle { Index = i, Part = _vessel.PartNodes[i].Name.ToString(), Model = posed.ModelName, Posed = posed };
                var current = posed.Node.Transform;
                posed.Node.Transform = posed.Rest;
                nozzle.Rest = DrawnVertices(posed.Node);
                nozzle.RestOrigin = Origin(posed.Node);
                posed.Node.Transform = current;
                if (nozzle.Rest.Count == 0)
                    continue;
                // The exhaust exit: the fifth of the drawn vertices farthest from the pivot.
                var far = Enumerable.Range(0, nozzle.Rest.Count).OrderByDescending(k => (nozzle.Rest[k] - nozzle.RestOrigin).LengthSquared()).ToList();
                nozzle.Tip = far.Take(Math.Max(3, far.Count / 5)).ToList();
                _nozzles.Add(nozzle);
            }
        }
    }

    private void Measure(string phase)
    {
        var (nose, up, right) = Axes();
        var rows = new List<object>();
        var torque = Vector3.Zero;
        var engines = 0;
        foreach (var nozzle in _nozzles)
        {
            if (!_burning.Contains(nozzle.Index))
                continue;
            var now = DrawnVertices(nozzle.Posed.Node);
            if (now.Count != nozzle.Rest.Count)
                continue;
            var tip = (Mean(nozzle.Tip.Select(k => now[k])) - Origin(nozzle.Posed.Node)) - (Mean(nozzle.Tip.Select(k => nozzle.Rest[k])) - nozzle.RestOrigin);
            // Which end of the drawn bell the tip is on: the exhaust goes out of the stern (minus nose) for these engines. A tip on the exhaust side moves as the exhaust
            // does, one on the chamber side (the pivot sits at the exit plane in some models) the other way round.
            var end = Mean(nozzle.Tip.Select(k => nozzle.Rest[k])) - nozzle.RestOrigin;
            var exhaustSide = end.Dot(-nose) >= 0 ? 1.0 : -1.0;
            var force = -tip * exhaustSide;
            var arm = nozzle.RestOrigin;
            var tq = arm.Cross(force);
            torque += tq;
            engines++;
            rows.Add(new
            {
                part = nozzle.Part,
                node = nozzle.Model,
                pivotNoseUpRight = new[] { Math.Round(arm.Dot(nose), 2), Math.Round(arm.Dot(up), 2), Math.Round(arm.Dot(right), 2) },
                tipFromPivotNoseUpRight = new[] { Math.Round(end.Dot(nose), 2), Math.Round(end.Dot(up), 2), Math.Round(end.Dot(right), 2) },
                tipMovedNoseUpRight = new[] { Math.Round(tip.Dot(nose), 4), Math.Round(tip.Dot(up), 4), Math.Round(tip.Dot(right), 4) },
            });
        }

        // The sim's own gimbal torque, as the drawn craft sees it.
        var sim = GodotFrames.Direction(_gimbalTorqueBody);
        var drawnYaw = -torque.Dot(up);
        var drawnPitch = torque.Dot(right);
        var simYaw = -sim.Dot(up);
        var simPitch = sim.Dot(right);
        var (drawn, simAxis) = phase == "yaw" ? (drawnYaw, simYaw) : (drawnPitch, simPitch);
        var agree = engines > 0 && drawn * simAxis > 0 && Math.Abs(simAxis) > MinTorque;
        // The sim's torque must also be the commanded one: yaw right is about minus up, nose-up about the right axis.
        var commanded = simAxis > 0;
        var pass = agree && commanded;
        Failed |= !pass;
        _pass[phase] = pass;
        _rows[phase] = new
        {
            phase,
            pass,
            what = phase == "yaw"
                ? "the drawn nozzles' torque about minus up has the sign of the sim's gimbal torque, and both turn the craft to the right"
                : "the drawn nozzles' torque about the right axis has the sign of the sim's gimbal torque, and both pitch the nose up",
            enginesRead = engines,
            gimbalCommandPitchYawDegrees = new[] { Math.Round(_gimbalPitch * 180 / Math.PI, 3), Math.Round(_gimbalYaw * 180 / Math.PI, 3) },
            drawnTorqueUnitsYawPitch = new[] { Math.Round(drawnYaw, 5), Math.Round(drawnPitch, 5) },
            simGimbalTorqueNewtonMetresYawPitch = new[] { Math.Round(simYaw, 1), Math.Round(simPitch, 1) },
            nozzles = rows,
        };
        _saveShot(System.IO.Path.Combine(_outDir, $"gimbal-sense-{phase}.png"));
    }

    /// <summary>The scenario's JSON object.</summary>
    public object Report()
    {
        var phases = new List<object>();
        foreach (var (name, _) in Phases)
        {
            if (!_rows.TryGetValue(name, out var row))
            {
                Failed = true;
                phases.Add(new { phase = name, error = "the phase did not finish or no nozzle was drawn" });
                continue;
            }
            phases.Add(row);
        }
        return new { nozzleCount = _nozzles.Count, phases, forcedConstraints = _forcedRows, failed = Failed };
    }

    private readonly List<object> _forcedRows = new();
    private bool _forcedDone;

    /// <summary>Plan 732: the forced deflection (pitch and yaw) the constraint reading poses the gimbal to, radians.</summary>
    public const double ForcedPitchRadians = 0.1396, ForcedYawRadians = 0.0873;

    /// <summary>
    /// Plan 732: a part with a position constraint (<c>FXModuleConstrainPosition</c>: a turbofan's nozzle follows its gimballed nozzle point) is posed by hand to a fixed deflection
    /// and the constrained node must have moved with its target, within <see cref="ConstraintToleranceMetres"/>, the target having moved at least <see cref="ConstraintMinTargetMoveMetres"/>.
    /// Independent of the engine burning, so it also reads a craft too weak to fly. The next frame's own pose puts the part back.
    /// </summary>
    private void MeasureForcedConstraints()
    {
        foreach (var c in _constraints)
        {
            if (!GodotObject.IsInstanceValid(c.Constraint.Mover) || !GodotObject.IsInstanceValid(c.Constraint.Target) || _vessel.PartPoses[c.Index] is not { } poses)
                continue;
            poses.ApplyGimbal(ForcedPitchRadians, ForcedYawRadians, default);
            poses.ApplyConstraints();
            var moverMoved = Origin(c.Constraint.Mover) - c.MoverRest;
            var targetMoved = Origin(c.Constraint.Target) - c.TargetRest;
            var error = (moverMoved - targetMoved).Length();
            var ok = error <= ConstraintToleranceMetres && targetMoved.Length() >= ConstraintMinTargetMoveMetres;
            Failed |= !ok;
            _forcedRows.Add(new
            {
                part = c.Part, mover = c.Constraint.MoverName, target = c.Constraint.TargetName, ok,
                moverMovedMetres = Math.Round(moverMoved.Length(), 4), targetMovedMetres = Math.Round(targetMoved.Length(), 4), followErrorMetres = Math.Round(error, 5),
            });
        }
        _saveShot(System.IO.Path.Combine(_outDir, "gimbal-sense-constraint.png"));
    }
}
