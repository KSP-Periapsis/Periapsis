// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using Periapsis.Sim.Frames;
using Periapsis.Sim.Math;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead;

/// <summary>
/// Harness (plan 646): puts the craft in the air at a given height and speed and holds it there, for pictures of the air effects with the real session behind them
/// (<c>-harness pad-idle -site orbit</c> with <c>PERIAPSIS_AEROFX_SCENE="altitudeMetres:speedMetresPerSecond:descentDegrees:noseIntoFlow"</c>, <c>noseIntoFlow</c> 1 for a
/// rocket flying nose first, 0 for a capsule coming in heat shield first). Each step it puts the speed through the air back and aims the craft along the flow; the
/// session's drag and heating still run, so the readouts (heat, ablator) are the real ones for that state.
/// </summary>
public sealed class AeroFxScene
{
    private readonly DemoFreePlaySession _session;
    private readonly double _altitude;
    private readonly double _speed;
    private readonly double _descent;
    private readonly bool _noseIntoFlow;
    private readonly double _aoa;
    private bool _placed;

    /// <summary>The scene the environment asks for, or null.</summary>
    public static AeroFxScene? FromEnvironment(DemoFreePlaySession session)
    {
        if (System.Environment.GetEnvironmentVariable("PERIAPSIS_AEROFX_SCENE") is not { Length: > 0 } text)
            return null;
        var f = text.Split(':');
        var ci = System.Globalization.CultureInfo.InvariantCulture;
        if (f.Length < 4 || !double.TryParse(f[0], System.Globalization.NumberStyles.Float, ci, out var alt) || !double.TryParse(f[1], System.Globalization.NumberStyles.Float, ci, out var speed)
            || !double.TryParse(f[2], System.Globalization.NumberStyles.Float, ci, out var descent))
            return null;
        // Plan 757: an optional fifth field, the angle of attack in degrees (the nose turned off the flow, in the plane of the flow and the vertical).
        var aoa = f.Length > 4 && double.TryParse(f[4], System.Globalization.NumberStyles.Float, ci, out var a) ? a : 0.0;
        return new AeroFxScene(session, alt, speed, descent, f[3] == "1", aoa);
    }

    private AeroFxScene(DemoFreePlaySession session, double altitude, double speed, double descentDegrees, bool noseIntoFlow, double aoaDegrees)
    {
        _aoa = aoaDegrees * System.Math.PI / 180.0;
        _session = session;
        _altitude = altitude;
        _speed = speed;
        _descent = descentDegrees * System.Math.PI / 180.0;
        _noseIntoFlow = noseIntoFlow;
    }

    /// <summary>Before each step.</summary>
    public void DriveBeforeStep(double seconds)
    {
        if (seconds < 0.2)
            return;
        if (!_placed)
        {
            _placed = true;
            // From the pad site the craft is lifted straight up (the sun then stands where the harness's -sun-elevation put it over the pad); from the orbit site it is put in orbit at the height.
            if (_session.TryPrimaryPhys(out var start, out var startBody) && start.Position.Magnitude < (startBody.EquatorialRadius ?? 600000.0) + 100.0)
                _session.SetPrimaryPhysics(start with { Position = start.Position.Normalized * ((startBody.EquatorialRadius ?? 600000.0) + _altitude) });
            else if (!_session.DebugSetCircularOrbit(_session.PadBodyId, _altitude, out var message, allowUnsafe: true))
                Godot.GD.PushWarning("[Periapsis.Godot] aerofx scene: " + message);
        }
        if (!_session.TryPrimaryPhys(out var phys, out var body))
            return;
        var up = phys.Position.Normalized;
        var east = Vec3.Cross(Vec3.UnitZ, up).Normalized;
        var direction = east * System.Math.Cos(_descent) - up * System.Math.Sin(_descent);
        var surface = BodyFixedFrame.SurfaceVelocity(phys.Position, body.RotationPeriod);
        _session.SetPrimaryPhysics(phys with { Velocity = surface + direction * _speed });
        var noseNow = _session.ControlAttitude.Rotate(Vec3.UnitZ);
        var want = _noseIntoFlow ? direction : -direction;
        if (_aoa != 0.0)
        {
            var turnAxis = Vec3.Cross(want, up).Normalized;
            want = Quat.FromAxisAngle(turnAxis, _aoa).Rotate(want);
        }
        _session.SetPrimaryAttitude((FromTo(noseNow, want) * _session.EffectiveAttitude).Normalized);
    }

    private static Quat FromTo(Vec3 a, Vec3 b)
    {
        a = a.Normalized;
        b = b.Normalized;
        var axis = Vec3.Cross(a, b);
        if (axis.SqrMagnitude < 1e-18)
            return Quat.Identity;
        return Quat.FromAxisAngle(axis.Normalized, System.Math.Acos(System.Math.Clamp(Vec3.Dot(a, b), -1.0, 1.0)));
    }
}
