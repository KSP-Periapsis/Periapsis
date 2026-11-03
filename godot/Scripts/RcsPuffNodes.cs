// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;
using Godot;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead;

/// <summary>
/// RCS puffs (plan 277, the Godot form of the Unity <c>RcsThrusterVisualizer</c>, plans 029 and 150): a soft translucent cone at each thruster (plan 370, replacing the cyan streak) that is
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
        public double Opacity;
        public Vector3 Start, Exhaust;
        public double Length;
        public int ThrusterIndex = -1;
        public double Age;
        public double Duty;
        public double PeakOpacity;
        public bool FiredThisFrame;
    }

    private static readonly bool ForceAll = System.Environment.GetEnvironmentVariable("PERIAPSIS_RCS_FORCE") == "1";

    private readonly Node3D _container = new() { Name = "RcsPuffs" };
    private readonly List<Puff> _active = new();
    private readonly Stack<Puff> _pool = new();
    // A unit-height cone along local +Y: a narrow point at the nozzle (y = -0.5) widening to the tip's full radius, open at both ends.
    private readonly CylinderMesh _mesh = new()
    {
        TopRadius = 1f,
        BottomRadius = 0.06f,
        Height = 1f,
        RadialSegments = 12,
        Rings = 1,
        CapTop = false,
        CapBottom = false,
    };
    private readonly ShaderMaterial _material = new() { Shader = new Shader { Code = EffectShaders.RcsJet } };

    /// <summary>The light the jets are lit with (grey at night, from the sun's level), as the smoke.</summary>
    public void SetLight(float level)
    {
        var c = new Color(0.12f, 0.13f, 0.16f).Lerp(new Color(0.95f, 0.93f, 0.9f), Mathf.Clamp(level, 0f, 1f));
        _material.SetShaderParameter("light_color", new Vector3(c.R, c.G, c.B));
    }

    /// <summary>Thruster indexes with a live puff, in the order they started (harness).</summary>
    public IReadOnlyList<int> ActiveThrusters
    {
        get
        {
            var list = new List<int>();
            foreach (var puff in _active)
                list.Add(puff.ThrusterIndex);
            AddModelEmitting(list);
            return list;
        }
    }

    // Plan 1447: a block whose effects name a model of its own draws that model's particles in place of the cone (plan 1444), so it never has a puff; it counts as puffed while an emitter is live.
    private void AddModelEmitting(List<int> list)
    {
        for (var i = 0; i < _models.Length; i++)
        {
            if (_models[i] is not { } model)
                continue;
            foreach (var emitter in model.Emitters)
            {
                if (emitter.Ratio > 0.0)
                {
                    list.Add(i);
                    break;
                }
            }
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
            AddModelEmitting(list);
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
            var origin = _container.GlobalTransform;
            var start = origin * puff.Start;
            var end = origin * (puff.Start + puff.Exhaust * (float)puff.Length);
            return (start, end, puff.Opacity);
        }
        return null;
    }

    /// <summary>Plan 1444: the emitter entries of a part's RCS effects by part name (<see cref="ModelEmitterEffects.ForRcs"/> of the catalogue's definition); null draws only the cones.</summary>
    public Func<string, IReadOnlyList<ModelEmitterEntry>>? ModelEntriesOf { get; set; }

    /// <summary>Plan 1444: the install's GameData folder, where an effect model's <c>.mu</c> is.</summary>
    public string? GameDataDirectory { get; set; }

    private IReadOnlyList<FlightControls.RcsThruster>? _modelThrusters;
    private ModelEmitterNodes?[] _models = System.Array.Empty<ModelEmitterNodes?>();
    private readonly List<Node3D> _modelHolders = new();

    /// <summary>
    /// Plan 1444: the model emitters of each thruster of <paramref name="thrusters"/> (null for a thruster whose part names no effect model of its own, which keeps the cone).
    /// Rebuilt when the session hands a different thruster list (a rebuilt craft), not per frame.
    /// </summary>
    private ModelEmitterNodes?[] ModelsFor(IReadOnlyList<FlightControls.RcsThruster> thrusters)
    {
        if (ReferenceEquals(thrusters, _modelThrusters))
            return _models;
        FreeModels();
        _modelThrusters = thrusters;
        _models = new ModelEmitterNodes?[thrusters.Count];
        if (ModelEntriesOf is null || GameDataDirectory is null)
            return _models;
        for (var i = 0; i < thrusters.Count; i++)
        {
            if (thrusters[i].PartName is not { } partName)
                continue;
            var entries = ModelEntriesOf(partName);
            if (entries.Count == 0)
                continue;
            var exhaust = GodotFrames.Direction(RcsPuffRules.ExhaustDirection(thrusters[i].Direction));
            var holder = new Node3D { Name = "RcsModelEmitters", Position = GodotFrames.Position(thrusters[i].ComRelativePosition) + exhaust * 0.03f };
            _container.AddChild(holder);
            _modelHolders.Add(holder);
            _models[i] = ModelEmitterNodes.ForRcsThruster(entries, GameDataDirectory, holder, exhaust);
        }
        return _models;
    }

    private void FreeModels()
    {
        foreach (var holder in _modelHolders)
            holder.QueueFree();
        _modelHolders.Clear();
        _models = System.Array.Empty<ModelEmitterNodes?>();
        _modelThrusters = null;
    }

    /// <summary>Removes every live puff (a new flight began, or the hub covers the flight).</summary>
    public void Clear()
    {
        FreeModels();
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
            foreach (var model in _models)
                model?.Apply(0.0, false, false);
            Age(realDelta);
            return;
        }

        var duty = RcsPuffRules.CombineDuty(translationDuty, torqueDuty, thrusters.Count);
        if (ForceAll)
            System.Array.Fill(duty, 1.0); // harness look hook: every nozzle at full duty, to see every direction at once
        var models = ModelsFor(thrusters);
        for (var i = 0; i < thrusters.Count; i++)
        {
            // Plan 1444: a block whose effects name a model of its own draws that model's particles in place of the cone.
            if (i < models.Length && models[i] is { } emitters)
            {
                emitters.Apply(duty[i], RcsPuffRules.IsFiring(duty[i]), false);
                continue;
            }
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
            // The thruster's numbers are the sim's body frame, the craft as built (plan 281), which is how the parts are drawn.
            puff.Exhaust = GodotFrames.Direction(RcsPuffRules.ExhaustDirection(thrusters[i].Direction));
            puff.Start = GodotFrames.Position(thrusters[i].ComRelativePosition) + puff.Exhaust * 0.03f;
            puff.Length = RcsPuffRules.JetLengthMetres(duty[i], thrusters[i].ThrustNewtons);
            puff.PeakOpacity = RcsPuffRules.JetOpacity(duty[i]);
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
            puff.Opacity = puff.PeakOpacity * RcsPuffRules.Opacity(puff.Age);
            // The tip widens as the jet thins out; the cone runs along the exhaust from the nozzle.
            var length = (float)puff.Length;
            var width = length * 0.16f;
            var basis = ConeBasis(puff.Exhaust, width, length);
            puff.Node.Transform = new Transform3D(basis, puff.Start + puff.Exhaust * (length * 0.5f));
            puff.Node.SetInstanceShaderParameter("opacity", (float)puff.Opacity);
        }
    }

    /// <summary>
    /// The cone's basis: local Y along <paramref name="axis"/> (the thrust axis), X and Z a safe perpendicular pair, scaled only along those local axes
    /// (width across, length along). <c>Basis.Scaled</c> scales the global axes, which stretched every jet that was not vertical.
    /// </summary>
    internal static Basis ConeBasis(Vector3 axis, float width, float length)
    {
        var y = axis.LengthSquared() > 1e-12f ? axis.Normalized() : Vector3.Up;
        var helper = Mathf.Abs(y.Y) < 0.9f ? Vector3.Up : Vector3.Right;
        var x = helper.Cross(y).Normalized();
        var z = y.Cross(x);
        return new Basis(x * width, y * length, z * width);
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
        var node = new MeshInstance3D
        {
            Name = "RcsPuff",
            Mesh = _mesh,
            MaterialOverride = _material,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Visible = false,
        };
        _container.AddChild(node);
        return new Puff { Node = node };
    }
}
