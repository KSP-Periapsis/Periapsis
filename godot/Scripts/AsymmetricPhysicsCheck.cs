// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Godot;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead;

/// <summary>
/// The <c>asymmetric-physics</c> scenario (plan 281): a craft with parts on one side flown in orbit (<c>-site orbit</c>), each effect of the one-sidedness read from the
/// sim and from the drawn nodes and held against the other. The craft is written by the scenario (a structural tank with an RCS block and a heavy tank on its right, the file's +X,
/// and a solid booster turned 30 degrees about the file's Z axis, which turns its thrust axis toward the file's -X, the craft's left), so it needs only the install:
/// <list type="bullet">
/// <item><b>part placement (centre of mass)</b>: where the sim puts each part, its body-frame offset from the centre of mass turned by the attitude, against the drawn node. Both come from the same craft file by
/// two routes (the sim's physics and the head's drawing); they agree when the sim holds the craft as it is drawn, and miss by twice the lateral offset when it holds the mirror image. The heavy
/// tank, on the file's +X, is on the craft's right by both.</item>
/// <item><b>thrust</b>: the direction the sim accelerates the craft (<c>ThrustAcceleration</c>) against the drawn booster's own +Y axis (the part's thrust axis, through the nodes' own
/// transforms), and the lateral side of both: the craft's left.</item>
/// <item><b>RCS</b>: with the RCS block drawn on the right pushing the craft forward (translate forward held), the yaw torque the sim computes from its thrusters against the one the drawn
/// lever arm (the block's node) and the pushed direction give. A block on the right pushing forward turns the craft to the left.</item>
/// </list>
/// The sim's own version of the same cases is <c>AsymmetricCraft281Tests</c>.
/// </summary>
public sealed class AsymmetricPhysicsCheck
{
    public const string Scenario = "asymmetric-physics";
    public const double ScenarioSeconds = 7.0;

    public static bool IsScenario(string? scenario) => string.Equals(scenario, Scenario, StringComparison.OrdinalIgnoreCase);

    /// <summary>The craft this scenario flies, written to <paramref name="directory"/> (parts of the stock install; each carries its own propellant).</summary>
    public static string WriteCraft(string directory)
    {
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "asymmetric-physics.craft");
        // Turned 30 degrees about the file's Z axis: sin 15 = 0.258819, cos 15 = 0.965926.
        File.WriteAllText(path, string.Join("\n",
            "ship = Asymmetric Physics",
            "version = periapsis-harness",
            "type = VAB",
            "PART", "{", "\tpart = fuelTankSmall_1", "\tpos = 0,0,0", "\trot = 0,0,0,1", "\tistg = -1", "\tlink = solidBooster.v2_2", "\tlink = fuelTank_3", "\tlink = RCSBlock_4", "}",
            "PART", "{", "\tpart = solidBooster.v2_2", "\tpos = 0,-1.6,0", "\trot = 0,0,0.258819045,0.965925826", "\tistg = 0", "\tlink = fuelTankSmall_1", "}",
            "PART", "{", "\tpart = fuelTank_3", "\tpos = 1.5,0,0", "\trot = 0,0,0,1", "\tistg = -1", "\tlink = fuelTankSmall_1", "}",
            "PART", "{", "\tpart = RCSBlock_4", "\tpos = 2.6,0.5,0", "\trot = 0,0,0,1", "\tistg = -1", "\tlink = fuelTankSmall_1", "}",
            ""));
        return path;
    }

    private readonly DemoFreePlaySession _session;
    private readonly VesselNodes _vessel;
    private readonly FlightInput _input;
    private readonly Action<string> _saveShot;
    private readonly string _outDir;

    private object? _massRow;
    private double _massOffsetRight, _massOffsetMetres;
    private bool _massDone;
    private Vector3 _thrustAxisWorld, _thrustDirWorld;
    private double _thrustCos, _thrustLateral, _thrustAxisLateral;
    private bool _thrustDone;
    private double _rcsTorqueSim, _rcsTorqueDrawn, _rcsForceNose;
    private int _rcsSamples;

    /// <summary>True when a measurement failed (the exit code is then 1).</summary>
    public bool Failed { get; private set; }

    public AsymmetricPhysicsCheck(DemoFreePlaySession session, VesselNodes vessel, FlightInput input, Action<string> saveShot, string outDir)
    {
        _session = session;
        _vessel = vessel;
        _input = input;
        _saveShot = saveShot;
        _outDir = outDir;
    }

    /// <summary>The keys of this frame: the booster burns from 1 to 3 s, RCS translate forward from 4 to 6 s.</summary>
    public void DriveBeforeStep(double t)
    {
        var keys = new FlightKeyState();
        if (t >= 0.95 && t < 1.0)
        {
            keys.Stage = true;
            keys.ThrottleMax = true;
        }
        if (t >= 3.0 && t < 3.05)
            keys.ThrottleCut = true;
        if (t >= 3.5 && t < 3.55)
            keys.ToggleRcs = true;
        if (t >= 4.0 && t < 6.0)
            keys.TranslateForwardPositive = true;
        _input.Apply(keys, Harness.FixedStepSeconds);
    }

    /// <summary>The craft's drawn axes (nose, up, right = nose x up in this right-handed world).</summary>
    private (Vector3 Nose, Vector3 Up, Vector3 Right) DrawnAxes()
    {
        var frame = _session.ControlFrame;
        var nose = (_vessel.Root.GlobalBasis * GodotFrames.Direction(frame.Rotate(Vec3.UnitZ))).Normalized();
        var up = (_vessel.Root.GlobalBasis * GodotFrames.Direction(frame.Rotate(Vec3.UnitY))).Normalized();
        return (nose, up, nose.Cross(up).Normalized());
    }

    private int IndexOf(string namePrefix)
    {
        if (_session.World.Vessels[DemoFreePlaySession.PrimaryVesselIndex].AssemblyParts is not { } parts)
            return -1;
        for (var i = 0; i < parts.Count; i++)
            if (parts[i].PartName.StartsWith(namePrefix, StringComparison.Ordinal))
                return i;
        return -1;
    }

    public void Sample(double t, RenderFrameSnapshot frame)
    {
        if (!_massDone && t >= 0.5)
            MeasureMass(frame);
        if (t >= 2.0 && t < 2.04)
            MeasureThrust(frame);
        if (t >= 4.5 && t < 6.0)
            SampleRcs();
        if (t >= 6.0 && _rcsSamples > 0 && !_rcsShot)
        {
            _rcsShot = true;
            _saveShot(Path.Combine(_outDir, "asymmetric-physics.png"));
        }
    }

    private bool _rcsShot;

    private void MeasureMass(RenderFrameSnapshot frame)
    {
        _massDone = true;
        if (frame.Vessels.Count == 0 || frame.Vessels[0].Parts is not { Count: > 0 } snapshotParts)
            return;
        var parts = _session.World.Vessels[DemoFreePlaySession.PrimaryVesselIndex].AssemblyParts;
        if (parts is null)
            return;
        var attitude = _session.EffectiveAttitude;
        var (_, _, right) = DrawnAxes();
        var sum = Vector3.Zero;
        double mass = 0;
        for (var i = 0; i < parts.Count && i < snapshotParts.Count && i < _vessel.PartNodes.Count; i++)
        {
            var drawn = _vessel.PartNodes[i].GlobalPosition - _vessel.Root.GlobalPosition;
            // Where the sim puts the part: its body-frame offset from the centre of mass, turned by the attitude, in this head's axes.
            var simulated = GodotFrames.Direction(attitude.Rotate(snapshotParts[i].VesselBodyLocalPosition));
            var error = (drawn - simulated).Length();
            if (error > _massOffsetMetres)
            {
                _massOffsetMetres = error;
                _massWorst = parts[i].PartName;
            }
            if (parts[i].PartName.StartsWith("fuelTank_", StringComparison.Ordinal) || parts[i].PartName == "fuelTank")
            {
                _tankDrawnRight = drawn.Dot(right);
                _tankSimRight = simulated.Dot(right);
            }
            if (parts[i].MassKg is double m && m > 0)
            {
                sum += drawn * (float)m;
                mass += m;
            }
        }
        _massOffsetRight = mass > 0 ? (sum / (float)mass).Dot(right) : 0.0;
    }

    private string _massWorst = "";
    private double _tankDrawnRight, _tankSimRight;

    private void MeasureThrust(RenderFrameSnapshot frame)
    {
        if (_thrustDone || frame.Vessels.Count == 0 || frame.Vessels[0].ForceSnapshot is not { } forces || forces.ThrustAcceleration.SqrMagnitude < 1e-12)
            return;
        var index = IndexOf("solidBooster");
        if (index < 0 || _vessel.CloneAt(index) is not { } clone)
            return;
        _thrustDone = true;
        var holder = _vessel.PartNodes[index];
        // The part's thrust axis is its model +Y; through the clone, the holder and the root it is a world direction.
        var axisLocal = clone.Transform.Basis * GodotFrames.ModelPoint(Vector3.Up);
        _thrustAxisWorld = (_vessel.Root.GlobalBasis * (holder.Transform.Basis * axisLocal)).Normalized();
        _thrustDirWorld = GodotFrames.Direction(forces.ThrustAcceleration.Normalized).Normalized();
        _thrustCos = _thrustAxisWorld.Dot(_thrustDirWorld);
        var (_, _, right) = DrawnAxes();
        _thrustLateral = _thrustDirWorld.Dot(right);
        _thrustAxisLateral = _thrustAxisWorld.Dot(right);
    }

    private void SampleRcs()
    {
        if (_session.LastRcsThrusters is not { Count: > 0 } thrusters)
            return;
        var duty = RcsPuffRules.CombineDuty(_session.LastRcsTranslationFiringThrusters, _session.LastRcsTorqueFiringThrusters, thrusters.Count);
        var index = IndexOf("RCSBlock");
        if (index < 0)
            return;
        var attitude = _session.EffectiveAttitude;
        var rootBasis = _vessel.Root.GlobalBasis;
        var blockOffset = _vessel.PartNodes[index].GlobalPosition - _vessel.Root.GlobalPosition;
        var (nose, up, _) = DrawnAxes();
        var torqueSimBody = Vec3.Zero;
        var torqueDrawn = Vector3.Zero;
        var noseForce = 0.0;
        for (var i = 0; i < thrusters.Count; i++)
        {
            if (!RcsPuffRules.IsFiring(duty[i]))
                continue;
            var t = thrusters[i];
            var force = t.Direction * (t.ThrustNewtons * duty[i]);
            torqueSimBody += Vec3.Cross(t.ComRelativePosition, force);
            var forceWorld = rootBasis * GodotFrames.Direction(force);
            torqueDrawn += blockOffset.Cross(forceWorld);
            noseForce += forceWorld.Dot(nose);
        }
        // The sim torque (about the body's +Y: counterclockwise seen from above, a left turn) and the drawn one, both along the craft's up in the drawn world.
        var simWorld = rootBasis * GodotFrames.Direction(torqueSimBody);
        _rcsTorqueSim += simWorld.Dot(up);
        _rcsTorqueDrawn += torqueDrawn.Dot(up);
        _rcsForceNose += noseForce;
        _rcsSamples++;
    }

    /// <summary>The scenario's JSON object.</summary>
    public object Report()
    {
        var massPass = _massDone && _massOffsetMetres < 0.01 && _tankDrawnRight > 0 && _tankSimRight > 0;
        var thrustPass = _thrustDone && _thrustCos > 0.98 && Math.Sign(_thrustLateral) == Math.Sign(_thrustAxisLateral) && _thrustAxisLateral < 0;
        // A block on the right pushing forward turns the craft left: counterclockwise about up, positive. The sim and the drawn lever arm must both say so.
        var rcsPass = _rcsSamples > 0 && _rcsForceNose > 0 && _rcsTorqueSim > 0 && _rcsTorqueDrawn > 0;
        Failed = !(massPass && thrustPass && rcsPass);
        return new
        {
            partPlacement = new
            {
                what = "where the sim puts each part (its body-frame offset from the centre of mass turned by the attitude) against where the head draws it, metres; the heavy tank's side of the craft by both (positive = right)",
                worstErrorMetres = Math.Round(_massOffsetMetres, 4),
                worstPart = _massWorst,
                heavyTankDrawnTowardRight = Math.Round(_tankDrawnRight, 4),
                heavyTankSimTowardRight = Math.Round(_tankSimRight, 4),
                drawnCentroidAlongRightMetres = Math.Round(_massOffsetRight, 4),
                pass = massPass,
            },
            thrust = new
            {
                what = "the sim's thrust direction against the drawn booster's +Y axis; lateral components against the craft's right (the booster is turned toward the craft's left)",
                cosine = Math.Round(_thrustCos, 4),
                simLateralTowardRight = Math.Round(_thrustLateral, 4),
                drawnAxisLateralTowardRight = Math.Round(_thrustAxisLateral, 4),
                pass = thrustPass,
            },
            rcs = new
            {
                what = "RCS block on the right, translate forward held: net force along the nose, yaw torque about up from the sim's thrusters and from the drawn lever arm (positive = turn left)",
                samples = _rcsSamples,
                netForceAlongNoseNewtonSamples = Math.Round(_rcsForceNose, 2),
                simYawTorqueAboutUp = Math.Round(_rcsTorqueSim, 2),
                drawnYawTorqueAboutUp = Math.Round(_rcsTorqueDrawn, 2),
                pass = rcsPass,
            },
            pass = !Failed,
        };
    }
}
