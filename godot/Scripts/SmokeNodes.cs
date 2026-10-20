// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using Godot;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead;

/// <summary>
/// Engine smoke trails and the launch cloud (plan 277, the Godot form of the Unity <c>SmokeEffects</c>, plan 242). One pool of puffs simulated on the
/// CPU and drawn as camera-facing quads in one <see cref="MultiMesh"/>: drift, drag, growth and fade, sorted back to front. The amounts, sizes,
/// lifetimes, the air they need, the warp and pause behaviour and the cap on the count are the shared <see cref="SmokeRules"/>.
/// </summary>
/// <remarks>
/// <para><b>Frame.</b> Smoke belongs to the air, which turns with the planet, and the scene is rebased every frame, so the pool lives under the home body's
/// spin node and its puffs are in that node's local metres (the node is not scaled). The multimesh node sits at an anchor (the first emission point) and the
/// puffs are stored relative to it, so the float32 instance data stays within a few hundred metres of its origin however far the planet radius is.</para>
/// <para><b>Time.</b> Puffs age and drift in sim time (<see cref="SmokeRules.StepSeconds"/>): at 4x a trail is a quarter as long in real seconds, and while paused
/// nothing moves and nothing is emitted. The count is the live puff count (<see cref="Count"/>), which the <c>smoke</c> scenario reads.</para>
/// <para><b>Why not <c>GPUParticles3D</c>.</b> The plan named it, but a CPU pool gives the live count the harness has to read, the same emission carry as the shared
/// rule, a replace-oldest cap, and identical physics to the Unity head; one multimesh is one draw.</para>
/// </remarks>
public sealed class SmokeNodes
{
    private struct Puff
    {
        public Vector3 Position;   // relative to the anchor, body-local metres
        public Vector3 Velocity;
        public float StartSize;
        public float Lifetime;
        public float Age;
        public float Rotation;
        public float Buoyancy;
        public float Growth;
        public float FadeHold;
        public Color Colour;
    }

    private const float Drag = 0.9f;
    private const float TwoPi = 6.2831855f;
    private const int FloatsPerInstance = 20; // 12 transform, 4 colour, 4 custom data

    // Plan 411: the pool is sized for High; the live cap is the preset's (SmokeRules.CapForQuality).
    private readonly Puff[] _puffs = new Puff[SmokeRules.MaxParticles];
    private readonly int[] _order = new int[SmokeRules.MaxParticles];
    private readonly double[] _depth = new double[SmokeRules.MaxParticles];
    private readonly float[] _buffer = new float[SmokeRules.MaxParticles * FloatsPerInstance];
    private readonly RandomNumberGenerator _rng = new() { Seed = 7 };
    private readonly Dictionary<PlumeNodes.Plume, double> _carry = new();
    private readonly ShaderMaterial _material;
    private readonly MultiMesh _multi;
    private readonly MultiMeshInstance3D _instance;
    private double _launchCarry;
    private int _cap = SmokeRules.CapForQuality(1);
    private double _budgetScale = 1.0;
    private int _count;
    private Node3D? _parent;
    private Vector3 _anchor;
    private bool _anchored;

    /// <summary>Live puffs.</summary>
    public int Count => _count;

    /// <summary>Plan 411: the live cap of the pool now (from the graphics preset).</summary>
    public int Cap => _cap;

    /// <summary>Plan 411: the share of the wanted engine smoke the budget allowed in the last step (1 = all of it; harness).</summary>
    public double BudgetScaleNow => _budgetScale;

    /// <summary>Plan 411: sets the graphics preset the pool's cap follows (0 Low, 1 Medium, 2 High).</summary>
    public void SetQuality(int level)
    {
        _cap = SmokeRules.CapForQuality(level);
        if (_count > _cap)
            _count = _cap;
    }

    /// <summary>Total puffs emitted since the last <see cref="Clear"/> (harness).</summary>
    public long Emitted { get; private set; }

    /// <summary>Puffs emitted from engine trails since the last <see cref="Clear"/> (harness).</summary>
    public long EngineEmittedTotal { get; private set; }

    /// <summary>Puffs emitted as launch cloud since the last <see cref="Clear"/> (harness).</summary>
    public long CloudEmittedTotal { get; private set; }

    /// <summary>Sim seconds the last <see cref="Step"/> advanced (harness: 0 while paused).</summary>
    public double LastStepSeconds { get; private set; }

    /// <summary>Puffs the last <see cref="Step"/> emitted from engine trails (harness).</summary>
    public int LastEngineEmitted { get; private set; }

    /// <summary>Puffs the last <see cref="Step"/> emitted as launch cloud (harness).</summary>
    public int LastCloudEmitted { get; private set; }

    /// <summary>The launch cloud's inputs and result in the last step with visible plumes: radar altitude, reach, strength, rate (harness).</summary>
    public (double Radar, double Reach, double Strength, double Rate) LastCloud { get; private set; }

    /// <summary>The multimesh node (harness).</summary>
    public MultiMeshInstance3D Node => _instance;

    public SmokeNodes()
    {
        _material = new ShaderMaterial { Shader = new Shader { Code = EffectShaders.Puff } };
        _multi = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            UseCustomData = true,
            Mesh = new QuadMesh { Size = Vector2.One },
            InstanceCount = SmokeRules.MaxParticles,
            VisibleInstanceCount = 0,
            CustomAabb = new Aabb(new Vector3(-2e5f, -2e5f, -2e5f), new Vector3(4e5f, 4e5f, 4e5f)),
        };
        _instance = new MultiMeshInstance3D
        {
            Name = "Smoke",
            Multimesh = _multi,
            MaterialOverride = _material,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
    }

    /// <summary>The light the smoke is lit with (grey at night, from the sun's level).</summary>
    public void SetLight(float level)
    {
        var c = new Color(0.12f, 0.13f, 0.16f).Lerp(new Color(0.95f, 0.93f, 0.9f), Mathf.Clamp(level, 0f, 1f));
        _material.SetShaderParameter("light_color", new Vector3(c.R, c.G, c.B));
    }

    /// <summary>Removes every puff.</summary>
    public void Clear()
    {
        _count = 0;
        _anchored = false;
        _multi.VisibleInstanceCount = 0;
    }

    /// <summary>
    /// One frame of smoke. <paramref name="bodyRoot"/> is the spin node of the body the vessel is over (the pool is re-parented when it changes);
    /// <paramref name="plumes"/> every engine plume of the vessel, <paramref name="radarAltitudeMetres"/> the height over the ground, for the launch cloud.
    /// </summary>
    /// <param name="realDelta">Real frame time, seconds.</param>
    /// <param name="warp">Time warp rate in force.</param>
    /// <param name="paused">True while the sim is paused: nothing moves and nothing is emitted.</param>
    /// <param name="ambientPressureAtm">Static pressure at the vessel, atm.</param>
    public void Step(Node3D bodyRoot, Camera3D? camera, IReadOnlyList<PlumeNodes> plumes, double realDelta, double warp, bool paused,
        double ambientPressureAtm, double radarAltitudeMetres)
    {
        EnsureParent(bodyRoot);
        var dt = SmokeRules.StepSeconds(realDelta, warp, paused);
        LastStepSeconds = dt;
        LastEngineEmitted = 0;
        LastCloudEmitted = 0;
        if (dt <= 0.0)
            return;

        EmitEngineSmoke(bodyRoot, camera, plumes, dt, ambientPressureAtm);
        EmitLaunchCloud(bodyRoot, plumes, dt, radarAltitudeMetres);
        Advance((float)dt);
        if (camera is not null)
            Draw(bodyRoot.ToLocal(camera.GlobalPosition));
    }

    private void EnsureParent(Node3D bodyRoot)
    {
        if (ReferenceEquals(_parent, bodyRoot))
            return;
        if (_instance.GetParent() is { } old)
            old.RemoveChild(_instance);
        bodyRoot.AddChild(_instance);
        _parent = bodyRoot;
        Clear();
    }

    // ---- emission --------------------------------------------------------------------------------------------

    private void EmitEngineSmoke(Node3D bodyRoot, Camera3D? camera, IReadOnlyList<PlumeNodes> plumes, double dt, double pressure)
    {
        var inverse = bodyRoot.GlobalBasis.Inverse();
        // Plan 411: what the wanted rates would settle at in the pool (rate x distance factor x mean life, summed) sets one budget share for every plume.
        var cameraWorld = camera is not null ? camera.GlobalPosition : Vector3.Zero;
        var demand = _launchDemand;
        foreach (var part in plumes)
        {
            if (part.IsJet && JetTrailNodes.Enabled)
                continue;
            var life = SmokeRules.MeanLifetime(part.Style);
            foreach (var plume in part.Nozzles)
            {
                if (!plume.Visible)
                    continue;
                demand += SmokeRules.EmissionRate(part.Style, plume.Throttle, pressure) * life
                    * (camera is null ? 1.0 : SmokeRules.DistanceFactor(plume.ExitWorld.DistanceTo(cameraWorld)));
            }
        }
        _budgetScale = SmokeRules.BudgetScale(demand, _cap);
        var sizeScale = (float)SmokeRules.SizeScale(_budgetScale);
        foreach (var part in plumes)
        {
            // Plan 361: a jet's trail is the continuous ribbon of JetTrailNodes, not puffs.
            if (part.IsJet && JetTrailNodes.Enabled)
                continue;
            foreach (var plume in part.Nozzles)
            {
                if (!plume.Visible)
                    continue;
                var rate = SmokeRules.EmissionRate(part.Style, plume.Throttle, pressure) * _budgetScale
                    * (camera is null ? 1.0 : SmokeRules.DistanceFactor(plume.ExitWorld.DistanceTo(cameraWorld)));
                _carry.TryGetValue(plume, out var carry);
                var count = SmokeRules.TakeWhole(ref carry, rate, dt);
                _carry[plume] = carry;
                if (count <= 0)
                    continue;
                var spec = SmokeRules.EngineSpec(part.Style, plume.NozzleRadiusMetres);
                var dir = (inverse * plume.ExhaustWorld).Normalized();
                var start = bodyRoot.ToLocal(plume.ExitWorld) + dir * (float)(plume.LengthMetres * spec.StartOffsetFraction);
                for (var i = 0; i < count; i++)
                {
                    Emit(start + RandomInUnitSphere() * (float)spec.SpawnRadiusMetres,
                        dir * (float)spec.Speed.At(_rng.Randf()) + RandomInUnitSphere() * (float)spec.Scatter,
                        spec, (float)spec.Buoyancy, sizeScale);
                    LastEngineEmitted++;
                    EngineEmittedTotal++;
                }
            }
        }
        if (_carry.Count > 64)
            _carry.Clear();
    }

    private void EmitLaunchCloud(Node3D bodyRoot, IReadOnlyList<PlumeNodes> plumes, double dt, double radar)
    {
        _launchDemand = 0.0;
        if (!double.IsFinite(radar))
            return;
        var reach = 0.0;
        var strength = 0.0;
        var anchor = Vector3.Zero;
        var n = 0;
        foreach (var part in plumes)
        {
            foreach (var plume in part.Nozzles)
            {
                if (!plume.Visible)
                    continue;
                reach = Math.Max(reach, SmokeRules.LaunchCloudReach(plume.LengthMetres));
                strength += SmokeRules.LaunchCloudStrength(part.Style, plume.Throttle, plume.NozzleRadiusMetres);
                anchor += plume.ExitWorld;
                n++;
            }
        }
        if (n == 0)
            return;
        anchor /= n;
        var rate = SmokeRules.LaunchCloudRate(radar, reach, strength);
        LastCloud = (radar, reach, strength, rate);
        _launchDemand = rate * 11.0; // the cloud's puffs live 8 to 14 s: what it adds to the pool for the next frame's budget
        var count = SmokeRules.TakeWhole(ref _launchCarry, rate, dt);
        if (count <= 0)
            return;

        // The ground point under the vessel, in body-local metres; up is away from the body centre.
        var anchorLocal = bodyRoot.ToLocal(anchor);
        var up = anchorLocal.Normalized();
        var ground = anchorLocal - up * (float)radar;
        var tangent = up.Cross(Math.Abs(up.Y) < 0.9f ? Vector3.Up : Vector3.Right).Normalized();
        var spec = SmokeRules.LaunchCloudSpec;
        for (var i = 0; i < count; i++)
        {
            var outward = tangent.Rotated(up, _rng.RandfRange(0f, TwoPi));
            Emit(ground + outward * _rng.RandfRange(1f, 4f) + up * _rng.RandfRange(0.5f, 2f),
                outward * (float)spec.Speed.At(_rng.Randf()) + up * _rng.RandfRange(1f, 5f), spec, 1.5f);
            LastCloudEmitted++;
            CloudEmittedTotal++;
        }
    }

    private double _launchDemand;

    private void Emit(Vector3 bodyLocalPosition, Vector3 velocity, SmokePuffSpec spec, float buoyancy, float sizeScale = 1f)
    {
        if (!_anchored)
        {
            _anchor = bodyLocalPosition;
            _anchored = true;
            _instance.Position = _anchor;
        }
        var puff = new Puff
        {
            Position = bodyLocalPosition - _anchor,
            Velocity = velocity,
            StartSize = (float)spec.StartSize.At(_rng.Randf()) * sizeScale,
            FadeHold = (float)spec.FadeHold,
            Lifetime = (float)spec.Lifetime.At(_rng.Randf()),
            Rotation = (float)_rng.RandfRange(0f, TwoPi),
            Buoyancy = buoyancy,
            Growth = (float)spec.Growth,
            Colour = new Color((float)spec.Red, (float)spec.Green, (float)spec.Blue, (float)spec.Alpha),
        };
        Emitted++;
        if (_count < _cap)
        {
            _puffs[_count++] = puff;
            return;
        }
        // Full: the most-aged puff is replaced (the cap is the shared MaxParticles).
        var oldest = 0;
        for (var i = 1; i < _count; i++)
        {
            if (_puffs[i].Age / _puffs[i].Lifetime > _puffs[oldest].Age / _puffs[oldest].Lifetime)
                oldest = i;
        }
        _puffs[oldest] = puff;
    }

    private Vector3 RandomInUnitSphere()
    {
        while (true)
        {
            var v = new Vector3(_rng.RandfRange(-1f, 1f), _rng.RandfRange(-1f, 1f), _rng.RandfRange(-1f, 1f));
            if (v.LengthSquared() <= 1f)
                return v;
        }
    }

    // ---- simulation and drawing ------------------------------------------------------------------------------

    private void Advance(float dt)
    {
        var damp = Mathf.Exp(-Drag * dt);
        for (var i = 0; i < _count;)
        {
            if (_puffs[i].Age + dt >= _puffs[i].Lifetime)
            {
                _puffs[i] = _puffs[--_count];
                continue;
            }
            ref var p = ref _puffs[i];
            p.Age += dt;
            p.Velocity *= damp;
            if (p.Buoyancy > 0f)
                p.Velocity += (p.Position + _anchor).Normalized() * (p.Buoyancy * dt);
            p.Position += p.Velocity * dt;
            i++;
        }
    }

    private void Draw(Vector3 cameraLocalBody)
    {
        var camera = cameraLocalBody - _anchor;
        for (var i = 0; i < _count; i++)
        {
            _order[i] = i;
            _depth[i] = -(_puffs[i].Position - camera).LengthSquared(); // far first
        }
        Array.Sort(_depth, _order, 0, _count);

        for (var k = 0; k < _count; k++)
        {
            ref readonly var p = ref _puffs[_order[k]];
            var t = p.Age / p.Lifetime;
            // Grow 0.3 -> 1 -> 2.5 of the start size; fade in fast, out slow.
            var grow = t < 0.3f ? Mathf.Lerp(0.3f, 1f, t / 0.3f) : Mathf.Lerp(1f, p.Growth, (t - 0.3f) / 0.7f);
            var alpha = (float)SmokeRules.Opacity(t, p.FadeHold);
            var size = p.StartSize * grow;
            var o = k * FloatsPerInstance;
            // Transform3D rows (basis row-major with the origin as the 4th column): the shader keeps only the scale and the origin.
            _buffer[o + 0] = size; _buffer[o + 1] = 0f; _buffer[o + 2] = 0f; _buffer[o + 3] = (float)p.Position.X;
            _buffer[o + 4] = 0f; _buffer[o + 5] = size; _buffer[o + 6] = 0f; _buffer[o + 7] = (float)p.Position.Y;
            _buffer[o + 8] = 0f; _buffer[o + 9] = 0f; _buffer[o + 10] = size; _buffer[o + 11] = (float)p.Position.Z;
            _buffer[o + 12] = p.Colour.R; _buffer[o + 13] = p.Colour.G; _buffer[o + 14] = p.Colour.B; _buffer[o + 15] = p.Colour.A * alpha;
            _buffer[o + 16] = p.Rotation + t * 0.7f; _buffer[o + 17] = 0f; _buffer[o + 18] = 0f; _buffer[o + 19] = 0f;
        }
        _multi.VisibleInstanceCount = _count;
        if (_count > 0)
            _multi.Buffer = _buffer;
    }
}
