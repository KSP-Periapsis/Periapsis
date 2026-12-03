// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Periapsis.Sim.Frames;
using Periapsis.Sim.Math;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead;

/// <summary>
/// The part-state measurements of the harness scenarios <c>gimbal</c>, <c>wheels</c> and the launch clamp check of <c>pad-idle</c>
/// (plan 264). Each reads the posed nodes back into the model's own Unity-authored axes (F⁻¹·Δ·F, the inverse of the import map) and
/// compares them with numbers that come from the snapshot or the drawn surfaces, not from the posing code's own output.
/// </summary>
public sealed class PartStateCheck
{
    public const double GimbalToleranceDegrees = 0.1;
    public const double SteerToleranceDegrees = 0.1;
    public const double GearGapToleranceMetres = 0.1;
    public const double ClampFootToleranceMetres = 0.1;

    private readonly string _scenario;
    private readonly VesselNodes _vessel;
    private readonly Func<SpaceCentreNodes?> _site;
    private readonly DemoFreePlaySession _session;
    private readonly Func<Vector3> _up;

    // Gimbal.
    private double _gimbalMaxMeasuredDeg, _gimbalMaxAngleErrDeg, _gimbalMaxOrientationErrDeg, _gimbalMaxCommandDeg;
    private int _gimbalSamples, _gimbalNodeCount;

    // Wheels.
    private double _steerMaxErrDeg, _steerMaxSeenDeg, _spinMaxErrDeg;
    private int _wheelSamples, _steerWheelCount, _spinWheelCount;
    private readonly Dictionary<string, double> _spinAdvance = new();
    private readonly Dictionary<string, double> _spinDistance = new();
    private readonly Dictionary<string, double> _spinPrevious = new();
    private Vec3? _positionStart;
    private Vec3? _positionPrevious;
    private double _rollStartSeconds = double.NaN;
    private readonly Dictionary<string, double> _spinNow = new();
    private readonly Dictionary<string, double> _spinRadius = new();
    private Vec3 _positionNow;
    private Dictionary<string, object?>? _gearGap;

    // Wheels: the physical sense of the turn, read from the drawn nodes in the Godot world (plan 278). Clockwise seen from above is a right turn.
    private double _noseClockwiseUnwrapped, _noseHeadingPrevious = double.NaN, _noseHeadingFirst = double.NaN;
    private double _steerNodeClockwiseMaxDeg;
    private readonly Dictionary<int, (int Samples, double MaxErrorDeg, double MinAboutUp, int MirrorAxis)> _steerPerWheel = new();
    private const double SteerWorldToleranceDegrees = 2.0;
    private readonly Dictionary<int, Basis> _spinLocalPrevious = new();
    private double _spinAboutLeftSumRad;
    private int _spinSenseFrames;
    // Plan 1734: how far a spin's world axle drifts from its first position relative to its steering hinge (0 for a rigid axle), and the first value per wheel.
    private double _spinAxleTiltMax;
    private readonly Dictionary<int, double> _axleDotFirst = new();
    /// <summary>Plan 1734: the largest drift of a spin axle from its hinge's plane that passes (radians of dot product, about 3 degrees).</summary>
    public const double AxleTiltTolerance = 0.05;

    public bool Failed { get; private set; }

    /// <summary>
    /// Plan 808: the craft of the <c>wheels</c> scenario: the stock Aeris 4A with a Radial 2x pair of LY-10 landing gear (<c>GearSmall</c>) added behind its main gear, the twin flipped along its own
    /// X (a reflection across the craft's centre plane), both saved with steering enabled so they steer wherever they sit. The drawn steer of the flipped twin is then measured like every other wheel's.
    /// </summary>
    private const string WheelsCraftExtraPrefix = "GearSmall_4290";

    public static string WriteWheelsCraft(string installRoot, string directory)
    {
        Directory.CreateDirectory(directory);
        var source = File.ReadAllText(Path.Combine(installRoot, "Ships", "SPH", "Aeris 4A.craft"));
        string Gear(string id, double x, string mir, string sym) => string.Join("\n",
            "PART", "{", $"\tpart = GearSmall_{id}", "\tpartName = Part", $"\tpos = {x.ToString(System.Globalization.CultureInfo.InvariantCulture)},2.48,-4.3", "\tattPos = 0,0,0", "\tattPos0 = 0,0,0",
            "\trot = 0,0,0,1", "\tattRot = 0,0,0,1", "\tattRot0 = 0,0,0,1", $"\tmir = {mir}", "\tsymMethod = Radial", "\tistg = -1", "\tattm = 1",
            $"\tsym = GearSmall_{sym}", "\tsrfN = srfAttach,MK1Fuselage_4294561332",
            "\tMODULE", "\t{", "\t\tname = ModuleWheelSteering", "\t\tsteeringEnabled = True", "\t\tsteeringInvert = False", "\t}", "}", "");
        var path = Path.Combine(directory, "wheels.craft");
        File.WriteAllText(path, source.TrimEnd() + "\n" + Gear("4290000001", 1.2, "1,1,1", "4290000002") + Gear("4290000002", -1.2, "-1,1,1", "4290000001"));
        return path;
    }

    public PartStateCheck(string scenario, VesselNodes vessel, Func<SpaceCentreNodes?> site, DemoFreePlaySession session, Func<Vector3> up)
    {
        _scenario = scenario;
        _vessel = vessel;
        _site = site;
        _session = session;
        _up = up;
    }

    /// <summary>One frame after the nodes were posed from <paramref name="frame"/>.</summary>
    /// <param name="simSeconds">Scenario time.</param>
    /// <param name="rollStartSeconds">For the wheels scenario: when the roll starts (the settle time).</param>
    public void Sample(RenderFrameSnapshot frame, double simSeconds, double rollStartSeconds)
    {
        if (frame.Vessels.Count == 0 || frame.Vessels[0].Parts is not { } parts)
            return;
        var vessel = frame.Vessels[0];
        if (_scenario == Harness.GimbalScenario)
            SampleGimbal(parts, vessel);
        else if (_scenario == Harness.WheelsScenario)
            SampleWheels(parts, simSeconds, rollStartSeconds);
    }

    // ---- model-space readback ----------------------------------------------------------------------------------------------

    /// <summary>The rotation a node has gained over its rest, in the model's own axes: F⁻¹·(rest⁻¹·now)·F.</summary>
    private static Quaternion ModelDelta(Transform3D rest, Transform3D now, PartPoseNodes? poses = null, Node3D? node = null)
    {
        var f = GodotFrames.ModelBasis;
        var delta = rest.Basis.Orthonormalized().Inverse() * now.Basis.Orthonormalized();
        // Plan 638: a node under a flipped holder holds the unflipped part's turn conjugated by the flip's reflection; the readback undoes it, to compare with what the sim commanded.
        if (poses is not null && node is not null)
            delta = poses.UndoFlip(node, rest, delta);
        return (f.Inverse() * delta * f).GetRotationQuaternion().Normalized();
    }

    private static double AngleDeg(Quaternion q) => q.GetAngle() * 180.0 / Math.PI;

    private static double Wrap(double radians)
    {
        var a = radians % (2 * Math.PI);
        if (a > Math.PI) a -= 2 * Math.PI;
        if (a <= -Math.PI) a += 2 * Math.PI;
        return a;
    }

    // ---- gimbal ------------------------------------------------------------------------------------------------------------

    private void SampleGimbal(IReadOnlyList<RenderPartSnapshot> parts, RenderVesselSnapshot vessel)
    {
        var burning = 0;
        for (var i = 0; i < parts.Count && i < _vessel.PartPoses.Count; i++)
        {
            if (_vessel.PartPoses[i] is not { } poses || poses.GimbalNodes.Count == 0 || !parts[i].EngineRunning)
                continue;
            burning++;
            var definition = _vessel.PartDefinitionAt(i);
            if (definition is null || !Periapsis.Data.Parts.EnginePartData.TryParseGimbal(definition, out var specs))
                continue;
            foreach (var posed in poses.GimbalNodes)
            {
                var spec = specs.First(s => s.GimbalTransformName == posed.ModelName);
                // Expected: the snapshot's deflection clamped to this nozzle's range, as a turn about model Y after one about model X,
                // built here with Godot quaternions (not through the sim rule).
                var pitchRange = spec.PitchDegrees * Math.PI / 180.0;
                var yawRange = spec.YawDegrees * Math.PI / 180.0;
                var pitch = Math.Clamp(vessel.GimbalPitchRadians, -pitchRange, pitchRange);
                var yaw = Math.Clamp(vessel.GimbalYawRadians, -yawRange, yawRange);
                // Plan 282: about the vessel's pitch and yaw axes as they lie in the node's own frame, by minus the angle (a rotation carried across the craft-file reflection),
                // composed here with Godot quaternions from the snapshot's axes; with no axes or node frame it is the older turn about the node's own X then Y.
                var axes = parts[i].ControlAxes;
                var expected = new Quaternion(Vector3.Up, yaw) * new Quaternion(Vector3.Right, pitch);
                if (axes.Pitch.SqrMagnitude > 0.5 && (posed.PartToNode ?? (poses.GimbalPartToNode.TryGetValue(posed.ModelName, out var firstNode) ? firstNode : (Periapsis.Sim.Math.Quat?)null)) is { } toNode)
                {
                    var pitchAxis = toNode.Rotate(axes.Pitch).Normalized;
                    var yawAxis = toNode.Rotate(axes.Yaw).Normalized;
                    expected = new Quaternion(new Vector3((float)yawAxis.X, (float)yawAxis.Y, (float)yawAxis.Z).Normalized(), -yaw)
                        * new Quaternion(new Vector3((float)pitchAxis.X, (float)pitchAxis.Y, (float)pitchAxis.Z).Normalized(), -pitch);
                }
                var measured = ModelDelta(posed.Rest, posed.Node.Transform, poses, posed.Node);
                var angleErr = Math.Abs(AngleDeg(measured) - AngleDeg(expected));
                var orientationErr = AngleDeg((measured.Inverse() * expected).Normalized());
                _gimbalMaxMeasuredDeg = Math.Max(_gimbalMaxMeasuredDeg, AngleDeg(measured));
                _gimbalMaxCommandDeg = Math.Max(_gimbalMaxCommandDeg, Math.Max(Math.Abs(vessel.GimbalPitchRadians), Math.Abs(vessel.GimbalYawRadians)) * 180.0 / Math.PI);
                _gimbalMaxAngleErrDeg = Math.Max(_gimbalMaxAngleErrDeg, angleErr);
                _gimbalMaxOrientationErrDeg = Math.Max(_gimbalMaxOrientationErrDeg, orientationErr);
                _gimbalSamples++;
            }
        }
        _gimbalNodeCount = Math.Max(_gimbalNodeCount, burning);
    }

    // ---- wheels ------------------------------------------------------------------------------------------------------------

    private void SampleWheels(IReadOnlyList<RenderPartSnapshot> parts, double simSeconds, double rollStartSeconds)
    {
        if (double.IsNaN(_rollStartSeconds))
            _rollStartSeconds = rollStartSeconds;
        var rolling = simSeconds >= _rollStartSeconds - 1e-9;
        if (_gearGap is null && simSeconds >= _rollStartSeconds - 2.0 * Harness.FixedStepSeconds)
            _gearGap = MeasureGearGap();

        _steerWheelCount = 0;
        _spinWheelCount = 0;
        _spinNow.Clear();
        for (var i = 0; i < parts.Count && i < _vessel.PartPoses.Count; i++)
        {
            if (_vessel.PartPoses[i] is not { Wheel: not null } poses)
                continue;
            var part = parts[i];
            if (poses.Steering is { } steer)
            {
                var measured = ModelDelta(steer.Rest, steer.Node.Transform, poses, steer.Node);
                // Pure turn about model Y: angle = 2 atan2(y, w), signed.
                var measuredDeg = 2.0 * Math.Atan2(measured.Y, measured.W) * 180.0 / Math.PI;
                var expectedDeg = part.WheelSteeringAngleRadians * 180.0 / Math.PI;
                var err = Math.Abs(Wrap((measuredDeg - expectedDeg) * Math.PI / 180.0)) * 180.0 / Math.PI;
                _steerMaxErrDeg = Math.Max(_steerMaxErrDeg, err);
                _steerMaxSeenDeg = Math.Max(_steerMaxSeenDeg, Math.Abs(expectedDeg));
                _steerWheelCount++;
            }
            // Keyed by the part's instance id, not its list index: a staging reorders and shrinks the part list, so an index points at another part later.
            if (poses.Spin is { } spin && part.PartInstanceId is { } spinId)
            {
                var measured = ModelDelta(spin.Rest, spin.Node.Transform, poses, spin.Node);
                var measuredRad = 2.0 * Math.Atan2(measured.X, measured.W);
                var err = Math.Abs(Wrap(measuredRad - part.WheelSpinAngleRadians)) * 180.0 / Math.PI;
                _spinMaxErrDeg = Math.Max(_spinMaxErrDeg, err);
                _spinNow[spinId] = part.WheelSpinAngleRadians;
                _spinRadius[spinId] = poses.Wheel!.RadiusMetres;
                _spinWheelCount++;
            }
            _wheelSamples++;
        }

        if (rolling)
            SamplePhysicalSense(parts);
        SampleStrutSense(parts);

        if (_session.TryPrimaryPhys(out var phys, out var body))
        {
            var theta = body.RotationAngleAt(_session.UniversalTime);
            _positionNow = BodyFixedFrame.FromInertial(phys.Position, theta);
            if (rolling && _positionStart is null)
                _positionStart = _positionNow;
            // A wheel's spin advances only while it is in contact (the sim's rule), so the distance it is compared with is the distance
            // the vessel moved in the frames where that wheel's spin changed.
            if (rolling && _positionPrevious is { } before)
            {
                var step = (_positionNow - before).Magnitude;
                foreach (var (index, spin) in _spinNow)
                {
                    if (_spinPrevious.TryGetValue(index, out var last) && Math.Abs(spin - last) > 1e-9)
                    {
                        _spinAdvance[index] = _spinAdvance.GetValueOrDefault(index) + Math.Abs(spin - last);
                        _spinDistance[index] = _spinDistance.GetValueOrDefault(index) + step;
                    }
                }
            }
            _positionPrevious = _positionNow;
            foreach (var (index, spin) in _spinNow)
                _spinPrevious[index] = spin;
        }
    }


    // Plan 645: the drawn strut's travel against the sim's compression, per wheel. A compressing spring pushes the wheel up into the hull (against the direction the
    // suspension extends along, the ground axis), so the drawn offset of the strut from its part, along minus the ground axis, must grow with the compression: slope +1.
    private readonly Dictionary<int, (double Offset, double Compression)> _strutPrevious = new();
    private readonly Dictionary<int, (double Cross, double Sq, double Dy2)> _strutSums = new();

    private void SampleStrutSense(IReadOnlyList<RenderPartSnapshot> parts)
    {
        var readouts = _session.ContactReadouts;
        for (var i = 0; i < parts.Count && i < _vessel.PartPoses.Count; i++)
        {
            if (_vessel.PartPoses[i] is not { Wheel: not null } poses || poses.Suspension is not { } strut || parts[i].PartInstanceId is not { } id)
                continue;
            ContactReadout? readout = null;
            foreach (var r in readouts)
                if (r.PartId == id && r.Kind != Periapsis.Data.Parts.WheelKind.Leg)
                    readout = r;
            if (readout is not { } ro)
                continue;
            var upAxis = (_vessel.Root.GlobalBasis * GodotFrames.Direction(-ro.AxisVesselFrame)).Normalized();
            var offset = (strut.Node.GlobalPosition - _vessel.PartNodes[i].GlobalPosition).Dot(upAxis);
            var compression = parts[i].WheelCompressionMetres;
            if (!double.IsFinite(offset) || !double.IsFinite(compression))
                continue;
            if (_strutPrevious.TryGetValue(i, out var before))
            {
                var dx = compression - before.Compression;
                var dy = offset - before.Offset;
                var s = _strutSums.GetValueOrDefault(i);
                _strutSums[i] = (s.Cross + dx * dy, s.Sq + dx * dx, s.Dy2 + dy * dy);
            }
            _strutPrevious[i] = (offset, compression);
        }
    }

    /// <summary>
    /// Plan 278: the sense of the craft's turn, of the steering hinge's turn and of the wheels' spin, measured on the drawn nodes in the Godot world (a right-handed
    /// world seen from above: clockwise is a right turn, and a wheel rolling forward spins about the craft's left, up x forward), not through the posing rules.
    /// </summary>
    private void SamplePhysicalSense(IReadOnlyList<RenderPartSnapshot> parts)
    {
        var up = _up().Normalized();
        var north = (Vector3.Up - up * Vector3.Up.Dot(up)).Normalized();
        var east = north.Cross(up).Normalized();
        // Plan 1734: the craft's ahead direction is the one the steering uses (WheelSteerAxis: the control nose for a plane, the wheelbase's axis for a rover whose
        // control nose stands along its suspension). The control nose alone is vertical on a rover built that way, so its heading and the wheels' sense read nothing.
        var noseBody = _session.WheelSteerAxis(DemoFreePlaySession.PrimaryVesselIndex);
        var noseWorld = (_vessel.Root.GlobalBasis * GodotFrames.Direction(noseBody)).Normalized();
        // Each wheel rolls along its own ForwardVesselFrame (the direction the drive and the spin use), so its spin is judged about its own left.
        var rollingForward = new Dictionary<string, Vec3>();
        foreach (var r in _session.ContactReadouts)
            if (r.Kind != Periapsis.Data.Parts.WheelKind.Leg && r.ForwardVesselFrame.SqrMagnitude > 0.5)
                rollingForward[r.PartId] = r.ForwardVesselFrame;
        var heading = Math.Atan2(noseWorld.Dot(east), noseWorld.Dot(north));
        if (double.IsNaN(_noseHeadingFirst))
            _noseHeadingFirst = heading;
        if (!double.IsNaN(_noseHeadingPrevious))
            _noseClockwiseUnwrapped += Wrap(heading - _noseHeadingPrevious);
        _noseHeadingPrevious = heading;

        var left = up.Cross(noseWorld).Normalized();
        for (var i = 0; i < parts.Count && i < _vessel.PartPoses.Count; i++)
        {
            if (_vessel.PartPoses[i] is not { Wheel: not null } poses)
                continue;
            if (poses.Steering is { } steer && steer.Node.GetParentOrNull<Node3D>() is { } steerParent)
            {
                // The turn the node has gained over its rest, expressed in the world: parent * (now * rest^-1) * parent^-1.
                var delta = steer.Node.Transform.Basis.Orthonormalized() * steer.Rest.Basis.Orthonormalized().Inverse();
                var world = steerParent.GlobalBasis.Orthonormalized() * delta * steerParent.GlobalBasis.Orthonormalized().Inverse();
                var q = world.GetRotationQuaternion().Normalized();
                var counterclockwise = q.GetAngle() * Math.Sign(q.GetAxis().Dot(up));
                _steerNodeClockwiseMaxDeg = Math.Max(_steerNodeClockwiseMaxDeg, -counterclockwise * 180.0 / Math.PI);
                // Plan 807: per wheel, the drawn hinge turn about the world up must be the snapshot's steering angle (clockwise positive: a right turn), so a Radial twin
                // (flipped holder) turns exactly as its primary does, not the other way round and not about a tilted axis.
                // The scenario holds a right turn, so the wheel's resolved sign says which way it must turn in the world: its magnitude is the snapshot's, its sense the sim's physical one.
                var steerDeg = Math.Abs(parts[i].WheelSteeringAngleRadians) * 180.0 / Math.PI
                    * (parts[i].PartInstanceId is { } steerId ? Math.Sign(_session.ResolvedWheelSteerSign(DemoFreePlaySession.PrimaryVesselIndex, steerId)) : 0);
                if (Math.Abs(steerDeg) > 1.0 && q.GetAngle() > 1e-4)
                {
                    var clockwiseDeg = -counterclockwise * 180.0 / Math.PI;
                    var aboutUp = Math.Abs(q.GetAxis().Dot(up));
                    var row = _steerPerWheel.GetValueOrDefault(i);
                    var error = Math.Abs(clockwiseDeg - steerDeg);
                    _steerPerWheel[i] = (row.Samples + 1, Math.Max(row.MaxErrorDeg, error), Math.Min(row.MinAboutUp == 0 ? 1.0 : row.MinAboutUp, aboutUp), parts[i].MirrorAxis);
                }
            }
            if (poses.Spin is { } spin && spin.Node.GetParentOrNull<Node3D>() is { } spinParent)
            {
                var local = spin.Node.Transform.Basis.Orthonormalized();
                if (_spinLocalPrevious.TryGetValue(i, out var before))
                {
                    var delta = local * before.Inverse();
                    var world = spinParent.GlobalBasis.Orthonormalized() * delta * spinParent.GlobalBasis.Orthonormalized().Inverse();
                    var q = world.GetRotationQuaternion().Normalized();
                    var angle = q.GetAngle();
                    if (angle > 1e-6 && angle < 1.0)
                    {
                        var about = q.GetAxis();
                        var wheelLeft = rollingForward.TryGetValue(parts[i].PartInstanceId ?? string.Empty, out var forwardBody)
                            ? up.Cross((_vessel.Root.GlobalBasis * GodotFrames.Direction(forwardBody)).Normalized()).Normalized()
                            : left;
                        _spinAboutLeftSumRad += angle * Math.Sign(about.Dot(wheelLeft)) * Math.Abs(about.Dot(wheelLeft));
                        _spinSenseFrames++;
                        // Plan 1734: the axle stays in its steering hinge's plane: the spin's world axis is perpendicular to the hinge's world up at every frame. A
                        // reflected (Radial twin) wheel whose spin is conjugated in the animated frame tilts out of it as it rolls.
                        // The axle is rigid to its hinge, so |about . hinge| is the same at every frame whatever the steer (its first value is the reference; the sign of the axis is not kept).
                        if (poses.Steering is { } hinge)
                        {
                            var dot = Math.Abs(about.Dot(hinge.Node.GlobalBasis.Column1.Normalized()));
                            if (!_axleDotFirst.TryGetValue(i, out var first))
                                _axleDotFirst[i] = first = dot;
                            _spinAxleTiltMax = Math.Max(_spinAxleTiltMax, Math.Abs(dot - first));
                        }
                    }
                }
                _spinLocalPrevious[i] = local;
            }
        }
    }

    /// <summary>Lowest rendered vertex of the vessel against the runway surface under it (positive: above the surface).</summary>
    private Dictionary<string, object?> MeasureGearGap()
    {
        var up = _up();
        var lowest = Vector3.Zero;
        var lowestHeight = double.PositiveInfinity;
        Node? lowestNode = null;
        var rootHeight = _vessel.Root.GlobalPosition.Dot(up);
        var perPart = new Dictionary<string, double>();
        foreach (var mesh in AllMeshes(_vessel.Root))
        {
            var toWorld = mesh.GlobalTransform;
            foreach (var v in mesh.Mesh.GetFaces())
            {
                var w = toWorld * v;
                var h = w.Dot(up);
                var owner = PartNameOf(mesh) ?? "?";
                if (!perPart.TryGetValue(owner, out var low) || h - rootHeight < low)
                    perPart[owner] = h - rootHeight;
                if (h < lowestHeight)
                {
                    lowestHeight = h;
                    lowest = w;
                    lowestNode = mesh;
                }
            }
        }
        var wheelDiag = new List<object>();
        if (_session.CaptureFrame().Vessels[0].Parts is { } snapParts)
        {
            for (var i = 0; i < snapParts.Count && i < _vessel.PartPoses.Count; i++)
            {
                if (_vessel.PartPoses[i] is not { Wheel: not null } poses)
                    continue;
                var low = double.PositiveInfinity;
                var lowName = "";
                foreach (var mesh in AllMeshes(_vessel.PartNodes[i]))
                    foreach (var v in mesh.Mesh.GetFaces())
                    {
                        var hv = (mesh.GlobalTransform * v).Dot(up) - rootHeight;
                        if (hv < low)
                        {
                            low = hv;
                            lowName = mesh.GetPath().ToString();
                        }
                    }
                wheelDiag.Add(new
                {
                    index = i,
                    deployFraction = snapParts[i].DeployFraction,
                    compressionMetres = Math.Round(snapParts[i].WheelCompressionMetres, 4),
                    partOriginBelowRootMetres = Math.Round(_vessel.PartNodes[i].GlobalPosition.Dot(up) - rootHeight, 4),
                    lowestMeshVertexBelowRootMetres = double.IsFinite(low) ? Math.Round(low, 4) : 0.0,
                    lowestMesh = lowName,
                    radiusMetres = poses.Wheel!.RadiusMetres,
                });
            }
        }
        var site = _site();
        Vector3 hit = default;
        MeshInstance3D? hitMesh = null;
        var found = site is not null && lowestNode is not null && site.TryRayCast(lowest + up * 3.0, -up, out hit, out hitMesh, "Runway");
        double? gap = found ? (lowest - hit).Dot(up) : null;
        var within = gap is { } g && Math.Abs(g) < GearGapToleranceMetres;
        Failed |= !within;
        return new Dictionary<string, object?>
        {
            ["gapMetres"] = gap is { } gm ? Math.Round(gm, 4) : null,
            ["toleranceMetres"] = GearGapToleranceMetres,
            ["within"] = within,
            ["lowestVertexPart"] = lowestNode is null ? null : PartNameOf(lowestNode),
            ["surfaceObject"] = hitMesh?.GetParent()?.Name.ToString(),
            ["wheelParts"] = wheelDiag,
            ["lowestPerPartMetresBelowRoot"] = perPart.OrderBy(kv => kv.Value).Take(8).ToDictionary(kv => kv.Key, kv => (object?)Math.Round(kv.Value, 3)),
        };
    }

    private string? PartNameOf(Node node)
    {
        while (node.GetParent() is { } parent && parent != _vessel.Root)
            node = parent;
        var index = node is Node3D holder ? _vessel.PartNodes.ToList().IndexOf(holder) : -1;
        return index >= 0 ? _vessel.PartDefinitionAt(index)?.Name ?? node.Name : node.Name;
    }

    // ---- clamps ------------------------------------------------------------------------------------------------------------

    /// <summary>
    /// Each launch clamp's foot (the lowest vertex of its truss meshes) against the first drawn surface under it.
    /// </summary>
    public object MeasureClamps()
    {
        var up = _up();
        var site = _site();
        var rows = new List<object>();
        for (var i = 0; i < _vessel.Clamps.Count; i++)
        {
            if (_vessel.Clamps[i] is not { } clamp)
                continue;
            var foot = Vector3.Zero;
            var footHeight = double.PositiveInfinity;
            foreach (var mesh in AllMeshes(clamp.Truss))
            {
                foreach (var v in mesh.Mesh.GetFaces())
                {
                    var w = mesh.GlobalTransform * v;
                    var h = w.Dot(up);
                    if (h < footHeight)
                    {
                        footHeight = h;
                        foot = w;
                    }
                }
            }
            Vector3 hit = default;
            MeshInstance3D? surface = null;
            var found = site is not null && !double.IsPositiveInfinity(footHeight) && site.TryRayCast(foot + up * 1.0, -up, out hit, out surface);
            double? gap = found ? (foot - hit).Dot(up) : null;
            var within = clamp.HasUnfolded && gap is { } g && Math.Abs(g) < ClampFootToleranceMetres;
            Failed |= !within;
            rows.Add(new
            {
                part = clamp.Label,
                index = i,
                unfolded = clamp.HasUnfolded,
                trussScale = Math.Round(clamp.TrussScale, 4),
                sectionCount = clamp.SectionCount,
                sectionPitchMetres = Math.Round(clamp.SectionPitch, 4),
                meshLengthMetres = Math.Round(clamp.MeshLength, 4),
                headAboveGroundMetres = Math.Round((clamp.HeadWorld - clamp.GroundWorld).Dot(up), 4),
                footAboveSurfaceMetres = gap is { } gm ? Math.Round(gm, 4) : (double?)null,
                surfaceObject = surface?.GetParent()?.Name.ToString(),
                toleranceMetres = ClampFootToleranceMetres,
                within,
            });
        }
        Failed |= rows.Count == 0;
        return new { clampCount = rows.Count, clamps = rows };
    }

    // ---- report ------------------------------------------------------------------------------------------------------------

    /// <summary>The scenario's JSON object.</summary>
    public object? Report()
    {
        switch (_scenario)
        {
            case Harness.GimbalScenario:
            {
                var within = _gimbalSamples > 0 && _gimbalMaxMeasuredDeg > 0.5
                    && _gimbalMaxAngleErrDeg < GimbalToleranceDegrees && _gimbalMaxOrientationErrDeg < GimbalToleranceDegrees;
                Failed |= !within;
                return new
                {
                    samples = _gimbalSamples,
                    burningEngines = _gimbalNodeCount,
                    maxCommandDegrees = Math.Round(_gimbalMaxCommandDeg, 4),
                    maxNodeAngleFromRestDegrees = Math.Round(_gimbalMaxMeasuredDeg, 4),
                    maxAngleErrorDegrees = Math.Round(_gimbalMaxAngleErrDeg, 5),
                    maxOrientationErrorDegrees = Math.Round(_gimbalMaxOrientationErrDeg, 5),
                    toleranceDegrees = GimbalToleranceDegrees,
                    within,
                };
            }
            case Harness.WheelsScenario:
            {
                var distance = _positionStart is { } start ? (_positionNow - start).Magnitude : double.NaN;
                var spinRows = new List<object>();
                var spinOk = _spinAdvance.Count > 0;
                var ratios = new List<double>();
                foreach (var (index, advance) in _spinAdvance)
                {
                    var radius = _spinRadius.GetValueOrDefault(index, double.NaN);
                    var expected = _spinDistance[index] / radius;
                    var ratio = advance / expected;
                    // The run holds the steering over, so the craft drives a tight circle: the outer wheels roll further than the craft's centre and the inner ones
                    // less (ratios near 1.2 and 0.7 on the Bug-E). Each wheel must be finite and spinning; the mean over all wheels must match the centre's distance.
                    spinOk &= double.IsFinite(ratio) && ratio > 0.0;
                    // Plan 808: the added rear pair steers with the held turn, which tightens the circle: it is listed, but the mean of the original wheels is the check.
                    if (double.IsFinite(ratio) && !index.StartsWith(WheelsCraftExtraPrefix, StringComparison.Ordinal))
                        ratios.Add(ratio);
                    spinRows.Add(new
                    {
                        partInstanceId = index,
                        // (the key is the part's instance id)
                        radiusMetres = radius,
                        spinAdvanceRadiansAbs = Math.Round(advance, 3),
                        inContactDistanceOverRadiusRadians = double.IsFinite(expected) ? Math.Round(expected, 3) : -1.0,
                        ratio = double.IsFinite(ratio) ? Math.Round(ratio, 4) : -1.0,
                    });
                }
                // Plan 808: with the rear pair steering against the nose wheel the circle is much tighter, so the original wheels' mean sits further from 1 (1.12 measured against 0.95 without the pair).
                var spinMeanTolerance = _spinAdvance.Keys.Any(k => k.StartsWith(WheelsCraftExtraPrefix, StringComparison.Ordinal)) ? 0.3 : 0.1;
                spinOk &= ratios.Count > 0 && Math.Abs(ratios.Average() - 1.0) < spinMeanTolerance;
                var steerOk = _steerWheelCount > 0 && _steerMaxErrDeg < SteerToleranceDegrees && _steerMaxSeenDeg > 1.0;
                // Plan 278: the craft turns right (clockwise seen from above, from the drawn nose), the steering hinge turns the same way (a right turn, not the mirror
                // image of it), and the wheels spin about the craft's left (rolling forward). All three from the drawn nodes in the Godot world.
                var noseClockwiseDeg = _noseClockwiseUnwrapped * 180.0 / Math.PI;
                var turnSenseOk = noseClockwiseDeg > 5.0 && _steerNodeClockwiseMaxDeg > 1.0 && _spinSenseFrames > 0 && _spinAboutLeftSumRad > 0;
                // Plan 645: a strut whose spring compressed more than a millimetre over the run must have been drawn moving into the hull with it (slope above zero).
                // (a strut that never moved would have nothing to compare and is skipped; plan 840 made the LY-10's slide along its own axis, so it is compared now)
                var strutOk = _strutSums.Values.All(s => s.Sq < 1e-8 || s.Dy2 < 1e-12 || s.Cross / s.Sq > 0.0);
                // The hinge's axis is the model's own, canted a little and rolled with the craft in a turn: it only has to stay within about 60 degrees of up.
                var steerWorldOk = _steerPerWheel.Values.All(r => r.MaxErrorDeg < SteerWorldToleranceDegrees && r.MinAboutUp > 0.5);
                // Plan 1734: the spin axle stays rigid to its steering hinge (a reflected twin's spin is conjugated in the rest frame, not the animated one).
                var axleTiltOk = _spinAxleTiltMax < AxleTiltTolerance;
                Failed |= !steerOk || !spinOk || _spinMaxErrDeg > SteerToleranceDegrees || !turnSenseOk || !strutOk || !steerWorldOk || !axleTiltOk;
                return new
                {
                    samples = _wheelSamples,
                    steeringWheels = _steerWheelCount,
                    spinWheels = _spinWheelCount,
                    maxSteerSeenDegrees = Math.Round(_steerMaxSeenDeg, 4),
                    maxSteerErrorDegrees = Math.Round(_steerMaxErrDeg, 5),
                    steerWithin = steerOk,
                    maxSpinNodeVsSnapshotErrorDegrees = Math.Round(_spinMaxErrDeg, 5),
                    rollDistanceMetres = double.IsFinite(distance) ? Math.Round(distance, 3) : -1.0,
                    spin = spinRows,
                    spinWithin = spinOk,
                    spinAxleTiltMax = Math.Round(_spinAxleTiltMax, 5),
                    axleTiltWithin = axleTiltOk,
                    turnSense = new
                    {
                        noseClockwiseDegrees = Math.Round(noseClockwiseDeg, 3),
                        steeringHingeClockwiseMaxDegrees = Math.Round(_steerNodeClockwiseMaxDeg, 3),
                        spinAboutLeftRadians = Math.Round(_spinAboutLeftSumRad, 3),
                        spinFrames = _spinSenseFrames,
                        within = turnSenseOk,
                    },
                    steerWorldWithin = steerWorldOk,
                    steerWorld = _steerPerWheel.Select(kv => new { partIndex = kv.Key, mirrorAxis = kv.Value.MirrorAxis, samples = kv.Value.Samples, maxErrorDegrees = Math.Round(kv.Value.MaxErrorDeg, 3), minAxisAboutUp = Math.Round(kv.Value.MinAboutUp, 3) }).ToList(),
                    gearGap = _gearGap,
                    strutWithin = strutOk,
                    strutSlope =_strutSums.Select(kv => new { partIndex = kv.Key, slope = Math.Round(kv.Value.Sq > 1e-12 ? kv.Value.Cross / kv.Value.Sq : -999.0, 3), compressionStepSq = kv.Value.Sq, strutStepSq = kv.Value.Dy2 }).ToList(),
                };
            }
            default:
                return MeasureClamps();
        }
    }

    // ---- screenshot camera ---------------------------------------------------------------------------------------------------

    /// <summary>Places the shot camera for the scenario (call before the camera's last pose).</summary>
    public void PlaceShotCamera(OrbitCamera camera)
    {
        var up = _up().Normalized();
        // Surface north is the projection of the pole (Godot +Y) onto the tangent plane; east = north x up (as Boot's camera heading).
        var north = (Vector3.Up - up * Vector3.Up.Dot(up)).Normalized();
        var side = north;
        var back = north.Cross(up).Normalized() * -1.0;
        switch (_scenario)
        {
            case Harness.GimbalScenario:
            {
                var engines = EngineNodes();
                if (engines.Count == 0) return;
                var target = engines.Aggregate(Vector3.Zero, (a, n) => a + n.GlobalPosition) / engines.Count;
                camera.SetFreeView(target + side * 9.0 + back * 4.0 - up * 1.0, target + up * 1.5, up);
                break;
            }
            case Harness.WheelsScenario:
            {
                var wheels = _vessel.PartPoses.Select((p, i) => (p, i)).Where(t => t.p?.Wheel is not null).Select(t => _vessel.PartNodes[t.i]).ToList();
                if (wheels.Count == 0) return;
                var target = wheels.Aggregate(Vector3.Zero, (a, n) => a + n.GlobalPosition) / wheels.Count;
                camera.SetFreeView(target + side * 12.0 + up * 2.5 + back * 3.0, target, up);
                break;
            }
            default:
            {
                var clamp = _vessel.Clamps.FirstOrDefault(c => c is not null);
                if (clamp is null) return;
                var target = clamp.Truss.GlobalPosition - up * 1.2;
                camera.SetFreeView(target + side * 9.0 + back * 3.0 + up * 3.0, target, up);
                break;
            }
        }
    }

    private List<Node3D> EngineNodes()
    {
        var list = new List<Node3D>();
        for (var i = 0; i < _vessel.PartPoses.Count; i++)
        {
            if (_vessel.PartPoses[i] is { GimbalNodes.Count: > 0 } poses)
                list.AddRange(poses.GimbalNodes.Select(p => p.Node));
        }
        return list;
    }

    private static IEnumerable<MeshInstance3D> AllMeshes(Node node)
    {
        foreach (var child in node.GetChildren())
        {
            if (child is MeshInstance3D mi && mi.Mesh is not null)
                yield return mi;
            foreach (var deeper in AllMeshes(child))
                yield return deeper;
        }
    }
}
