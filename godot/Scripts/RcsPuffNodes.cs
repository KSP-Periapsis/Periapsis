// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;
using Godot;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead;

/// <summary>
/// RCS puffs (plan 277, the Godot form of the Unity <c>RcsThrusterVisualizer</c>, plans 029 and 150): a short bright streak at each thruster that is
/// firing, along the exhaust, fading over <see cref="RcsPuffRules.PuffSeconds"/> once the thruster stops. Which thrusters fire (the larger of the
/// translation and torque duty), the exhaust direction (opposite the push), the length, the fade and the colour are the shared <see cref="RcsPuffRules"/>.
/// </summary>
/// <remarks>
/// A thruster's position and direction are in the vessel's body frame with the centre of mass at the origin, which is the vessel root's local frame, so
/// the streaks are placed through <see cref="GodotFrames.Position(Periapsis.Sim.Math.Vec3)"/> and <see cref="GodotFrames.Direction(Periapsis.Sim.Math.Vec3)"/>
/// like the parts. They are drawn through the vessel's own geometry (no depth test), as the thrusters are often buried in the structure. The streaks
/// follow the vessel root's transform each frame from a node of their own: the vessel rebuilds its children when the layout changes.
/// </remarks>
public sealed class RcsPuffNodes
{
    private sealed class Puff
    {
        public MeshInstance3D Node = null!;
        public StandardMaterial3D Material = null!;
        public int ThrusterIndex = -1;
        public double Age;
        public double Duty;
        public bool FiredThisFrame;
    }

    private readonly Node3D _container = new() { Name = "RcsPuffs" };
    private readonly List<Puff> _active = new();
    private readonly Stack<Puff> _pool = new();
    private readonly CylinderMesh _mesh = new()
    {
        TopRadius = 0.075f,
        BottomRadius = 0.075f,
        Height = (float)RcsPuffRules.PuffLengthMetres,
        RadialSegments = 6,
        Rings = 1,
    };

    /// <summary>Thruster indexes with a live puff, in the order they started (harness).</summary>
    public IReadOnlyList<int> ActiveThrusters
    {
        get
        {
            var list = new List<int>();
            foreach (var puff in _active)
                list.Add(puff.ThrusterIndex);
            return list;
        }
    }

    /// <summary>Thruster indexes whose puff is at full strength this frame (firing now; harness).</summary>
    public IReadOnlyList<int> FiringThrusters
    {
        get
        {
            var list = new List<int>();
            foreach (var puff in _active)
            {
                if (puff.Age <= 1e-9)
                    list.Add(puff.ThrusterIndex);
            }
            return list;
        }
    }

    /// <summary>The streak of a thruster: its start (at the nozzle) and end (the exhaust tip) in the world, or null when it has none (harness).</summary>
    public (Vector3 Start, Vector3 End, double Opacity)? StreakOf(int thrusterIndex)
    {
        foreach (var puff in _active)
        {
            if (puff.ThrusterIndex != thrusterIndex)
                continue;
            var half = puff.Node.GlobalBasis.Y.Normalized() * (float)(RcsPuffRules.PuffLengthMetres * 0.5);
            return (puff.Node.GlobalPosition - half, puff.Node.GlobalPosition + half, puff.Material.AlbedoColor.A);
        }
        return null;
    }

    /// <summary>Removes every live puff (a new flight began, or the hub covers the flight).</summary>
    public void Clear()
    {
        foreach (var puff in _active)
        {
            puff.Node.Visible = false;
            _pool.Push(puff);
        }
        _active.Clear();
    }

    /// <summary>Adds the container to the scene (once).</summary>
    public void AttachTo(Node parent) => parent.AddChild(_container);

    /// <summary>
    /// One frame. <paramref name="vesselRoot"/> is the vessel root (the body frame); <paramref name="thrusters"/> the session's RCS thrusters (null on rails);
    /// the two arrays the per-thruster duty of the last translation and torque computation; <paramref name="realDelta"/> the real frame time.
    /// </summary>
    public void Update(Node3D vesselRoot, IReadOnlyList<FlightControls.RcsThruster>? thrusters, double[]? translationDuty, double[]? torqueDuty, double realDelta)
    {
        _container.GlobalTransform = vesselRoot.GlobalTransform;
        if (thrusters is null || thrusters.Count == 0)
        {
            Age(realDelta);
            return;
        }

        var duty = RcsPuffRules.CombineDuty(translationDuty, torqueDuty, thrusters.Count);
        for (var i = 0; i < thrusters.Count; i++)
        {
            if (!RcsPuffRules.IsFiring(duty[i]))
                continue;
            var puff = FindPuff(i);
            if (puff is null)
            {
                puff = Acquire();
                puff.ThrusterIndex = i;
                puff.Node.Visible = true;
                _active.Add(puff);
            }
            puff.Age = 0.0;
            puff.FiredThisFrame = true;
            puff.Duty = duty[i];
            // The thruster's numbers are the sim's body frame; the parts are drawn with that frame mirrored in X (plan 278), so the puffs are too.
            var exhaust = GodotFrames.BodyDirection(RcsPuffRules.ExhaustDirection(thrusters[i].Direction));
            var start = GodotFrames.BodyPosition(thrusters[i].ComRelativePosition);
            // The cylinder runs along its local Y; centre it half a puff along the exhaust from the nozzle.
            var rotation = new Quaternion(Vector3.Up, exhaust);
            puff.Node.Transform = new Transform3D(new Basis(rotation), start + exhaust * (float)(RcsPuffRules.PuffLengthMetres * 0.5));
        }
        Age(realDelta);
    }

    private void Age(double realDelta)
    {
        for (var i = _active.Count - 1; i >= 0; i--)
        {
            var puff = _active[i];
            // A thruster that fired this frame stays at full strength; it fades from the frame after it stops.
            if (!puff.FiredThisFrame)
                puff.Age += realDelta;
            puff.FiredThisFrame = false;
            if (puff.Age >= RcsPuffRules.PuffSeconds)
            {
                puff.Node.Visible = false;
                _pool.Push(puff);
                _active.RemoveAt(i);
                continue;
            }
            var (r, g, b) = RcsPuffRules.Colour;
            puff.Material.AlbedoColor = new Color((float)r, (float)g, (float)b, (float)RcsPuffRules.Opacity(puff.Age));
        }
    }

    private Puff? FindPuff(int thrusterIndex)
    {
        foreach (var puff in _active)
        {
            if (puff.ThrusterIndex == thrusterIndex)
                return puff;
        }
        return null;
    }

    private Puff Acquire()
    {
        if (_pool.Count > 0)
            return _pool.Pop();
        var material = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            NoDepthTest = true,
            AlbedoColor = new Color(0.5f, 1f, 1f),
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
        };
        var node = new MeshInstance3D
        {
            Name = "RcsPuff",
            Mesh = _mesh,
            MaterialOverride = material,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Visible = false,
        };
        _container.AddChild(node);
        return new Puff { Node = node, Material = material };
    }
}
