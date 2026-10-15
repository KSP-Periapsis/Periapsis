// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using Godot;
using Periapsis.Sim.Math;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead;

/// <summary>
/// A flat ground plane tangent to the home body at the place the vessel stood at boot, so the craft visibly rests on it.
/// </summary>
/// <remarks>
/// The sim pins a landed craft in the body-fixed frame, so the pad rotates with the body. This node does the same: at
/// calibration it records the radial direction <c>dir0</c> from the body centre to the root, and the ground radius
/// <c>|root − centre| + lowest</c> (<c>lowest</c> is negative, the contact below the centre of mass). Each frame it turns
/// <c>dir0</c> by the body's spin since calibration (about sim +Z), and centres the plane at <c>centre + dir · radius</c>, with its
/// normal along <c>dir</c>. The vessel stays at the origin of the scene (camera origin), so the pad moves with the body only.
/// The surface is flat over the plane's size. The body sphere shows through beyond that, which is acceptable for this head.
/// </remarks>
public sealed class PadGround
{
    private const double PlaneSizeMetres = 800.0;

    private readonly MeshInstance3D _node;
    private Vec3? _dir0;
    private double _radiusMetres;
    private double _theta0;

    public PadGround(Node3D parent)
    {
        _node = new MeshInstance3D
        {
            Name = "PadGround",
            Mesh = new PlaneMesh { Size = new Vector2(PlaneSizeMetres, PlaneSizeMetres) },
            MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.42f, 0.44f, 0.42f), Roughness = 1.0f },
        };
        parent.AddChild(_node);
    }

    /// <summary>
    /// Hides the plane (plan 262: the real pad is built). The calibration and <see cref="UpNormal"/> keep working, because the
    /// camera and the harness still use the pad's up direction. It stays the fallback for an install with no facility data.
    /// </summary>
    public void Hide() => _node.Visible = false;

    /// <summary>Forgets the calibration: the next vessel frame calibrates again (a craft launched from the hub, plan 273, may stand at another site).</summary>
    public void Reset() => _dir0 = null;

    /// <summary>True once the plane has been calibrated against the vessel.</summary>
    public bool IsCalibrated => _dir0 is not null;

    /// <summary>The plane's normal in Godot world space (the local up at the pad). Godot up before calibration.</summary>
    public Vector3 UpNormal { get; private set; } = Vector3.Up;

    /// <summary>
    /// Calibrates the plane on the first frame of a landed craft. <paramref name="lowestPointMetres"/> is the vessel's lowest
    /// point below its root (negative), from <see cref="VesselNodes.LowestPointMetres"/>.
    /// </summary>
    public void Calibrate(RenderBodySnapshot body, RenderVesselSnapshot vessel, double lowestPointMetres, double spinAngle)
    {
        if (double.IsNaN(lowestPointMetres))
            return;
        var centre = ToVec3(body.CameraLocalPosition);
        var root = ToVec3(vessel.CameraLocalPosition);
        var fromCentre = root - centre;
        var distance = fromCentre.Magnitude;
        if (distance <= 0)
            return;
        _dir0 = fromCentre.Normalized;
        _radiusMetres = distance + lowestPointMetres;
        _theta0 = spinAngle;
    }

    /// <summary>Places the plane for this frame's body spin and camera origin.</summary>
    public void Update(RenderBodySnapshot body)
    {
        if (_dir0 is not { } dir0)
            return;
        var dir = Quat.FromAxisAngle(Vec3.UnitZ, body.RotationAngle - _theta0).Rotate(dir0);
        var centre = ToVec3(body.CameraLocalPosition) + dir * _radiusMetres;
        _node.Position = GodotFrames.Position(centre);
        UpNormal = GodotFrames.Direction(dir);
        _node.Basis = new Basis(new Quaternion(Vector3.Up, UpNormal));
    }

    private static Vec3 ToVec3(Float3 f) => new(f.X, f.Y, f.Z);
}
