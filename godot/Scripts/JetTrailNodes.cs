// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using Godot;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead;

/// <summary>
/// The exhaust of a jet engine at any throttle (plan 361): a heat shimmer behind the nozzle and a thin continuous vapour trail, in place of the sparse
/// smoke puffs. One trail per nozzle. The shimmer is the plume's tube mesh with <see cref="EffectShaders.JetShimmer"/> (it is faint wavering streaks over the picture
/// behind it); the trail is one camera-facing ribbon through the points the nozzle has passed, drawn with <see cref="EffectShaders.JetTrail"/>. What either
/// looks like at a throttle, airspeed, pressure and altitude is the shared <see cref="JetTrailRules"/>.
/// </summary>
/// <remarks>
/// <para><b>Frame and time</b> are the smoke's (<see cref="SmokeNodes"/>): the trail belongs to the air, which turns with the planet, so its points are in the
/// body's spin node's local metres, relative to an anchor the ribbon node sits at (float32 vertex data stays small however large the planet is), and it ages in
/// sim time (<see cref="SmokeRules.StepSeconds"/>), standing still while paused and running faster under warp.</para>
/// <para><b>Continuous.</b> The ribbon's first vertex is always the live nozzle position, so there is no gap between the nozzle and the newest stored
/// point however far apart the stored points are at speed. A point also drifts back along the exhaust (<see cref="JetTrailRules.ExhaustDriftSpeed"/>), so a
/// jet standing still lays a short plume. When the engine stops, the stored points age out; when it restarts a new ribbon begins (the points are not joined across the gap).</para>
/// </remarks>
public sealed class JetTrailNodes
{
    private struct Point
    {
        public Vector3 Position;   // relative to the trail's anchor, body-local metres
        public Vector3 Velocity;
        public float Age;
        public float Lifetime;
        public float Alpha;
        public float StartWidth;   // metres
        public float EndWidth;
        public float Contrail;
        public bool Gap;           // the ribbon does not join this point to the one before it (older)
    }

    private sealed class Trail
    {
        public readonly List<Point> Points = new(JetTrailRules.MaxPoints + 2); // oldest first
        public readonly ImmediateMesh Mesh = new();
        public MeshInstance3D Ribbon = null!;
        public MeshInstance3D Shimmer = null!;
        public ShaderMaterial ShimmerMaterial = null!;
        public Vector3 Anchor;
        public bool Anchored;
        public bool WasActive;
        public double Carry;
        public long Seen;
        public bool HeadValid;
        public Vector3 Head;       // the live nozzle point, relative to the anchor
        public JetTrailParameters HeadParameters;
        public float HeadWidth;
    }

    /// <summary>False when <c>PERIAPSIS_JET_TRAIL=0</c> is set: the jet exhaust is then as before plan 361 (the harness's "before" pictures).</summary>
    public static bool Enabled { get; set; } = System.Environment.GetEnvironmentVariable("PERIAPSIS_JET_TRAIL") != "0";

    /// <summary>Harness: hides every ribbon and shimmer while the rest of the step still runs (the cost of drawing, measured alternating).</summary>
    public bool Suppress { get; set; }

    private const float RecentreMetres = 6000f;

    private readonly Dictionary<PlumeNodes.Plume, Trail> _trails = new();
    private readonly List<PlumeNodes.Plume> _gone = new();
    private readonly ShaderMaterial _ribbonMaterial;
    private readonly Shader _shimmerShader = new() { Code = EffectShaders.JetShimmer };
    private Vector3 _shimmerLight;
    private Node3D? _parent;
    private long _step;

    /// <summary>Trails alive (harness).</summary>
    public int TrailCount => _trails.Count;

    /// <summary>Stored points over all trails (harness).</summary>
    public int PointCount { get; private set; }

    /// <summary>Ribbon vertices drawn in the last <see cref="Step"/> (harness).</summary>
    public int VertexCount { get; private set; }

    /// <summary>Shimmer cones drawn in the last <see cref="Step"/> (harness).</summary>
    public int ShimmerCount { get; private set; }

    /// <summary>Wall time of the last <see cref="Step"/>, milliseconds (harness).</summary>
    public double LastMilliseconds { get; private set; }

    /// <summary>Parameters of the first active trail of the last step (harness).</summary>
    public JetTrailParameters LastParameters { get; private set; }

    public JetTrailNodes()
    {
        _ribbonMaterial = new ShaderMaterial { Shader = new Shader { Code = EffectShaders.JetTrail } };
        _shimmerLight = new Vector3(0.95f, 0.93f, 0.9f);
    }

    /// <summary>The light the trails are lit with (as the smoke).</summary>
    public void SetLight(float level)
    {
        var c = new Color(0.12f, 0.13f, 0.16f).Lerp(new Color(0.95f, 0.93f, 0.9f), Mathf.Clamp(level, 0f, 1f));
        _shimmerLight = new Vector3(c.R, c.G, c.B);
        _ribbonMaterial.SetShaderParameter("light_color", _shimmerLight);
    }

    /// <summary>Removes every trail and shimmer.</summary>
    public void Clear()
    {
        foreach (var trail in _trails.Values)
            Free(trail);
        _trails.Clear();
        PointCount = 0;
    }

    private static void Free(Trail trail)
    {
        trail.Ribbon.QueueFree();
        trail.Shimmer.QueueFree();
    }

    /// <summary>
    /// One frame. <paramref name="bodyRoot"/> is the spin node of the body the vessel is over (trails are re-created when it changes), <paramref name="plumes"/> every
    /// engine of the vessel (a jet is one whose <see cref="PlumeNodes.IsJet"/> is true), <paramref name="altitudeAboveSeaLevelMetres"/> the height over sea level.
    /// </summary>
    public void Step(Node3D bodyRoot, Camera3D? camera, IReadOnlyList<PlumeNodes> plumes, double realDelta, double warp, bool paused,
        double ambientPressureAtm, double altitudeAboveSeaLevelMetres, double airspeedMetresPerSecond)
    {
        var start = Time.GetTicksUsec();
        if (!ReferenceEquals(_parent, bodyRoot))
        {
            Clear();
            _parent = bodyRoot;
        }
        _step++;
        var dt = SmokeRules.StepSeconds(realDelta, warp, paused);
        ShimmerCount = 0;
        LastParameters = default;
        if (Enabled)
        {
            foreach (var part in plumes)
            {
                if (!part.IsJet)
                    continue;
                foreach (var plume in part.Nozzles)
                    Update(bodyRoot, plume, dt, ambientPressureAtm, altitudeAboveSeaLevelMetres, airspeedMetresPerSecond);
            }
        }

        _gone.Clear();
        var cameraLocal = camera is null ? (Vector3?)null : bodyRoot.ToLocal(camera.GlobalPosition);
        var points = 0;
        var vertices = 0;
        foreach (var (plume, trail) in _trails)
        {
            var seen = trail.Seen == _step;
            if (!seen)
            {
                trail.HeadValid = false;
                trail.WasActive = false;
                trail.Shimmer.Visible = false;
            }
            Advance(trail, (float)dt);
            points += trail.Points.Count;
            if (trail.Points.Count == 0 && !trail.HeadValid && !seen)
            {
                _gone.Add(plume);
                continue;
            }
            vertices += Draw(trail, cameraLocal);
            trail.Ribbon.Visible = !Suppress;
            if (Suppress)
                trail.Shimmer.Visible = false;
        }
        foreach (var plume in _gone)
        {
            Free(_trails[plume]);
            _trails.Remove(plume);
        }
        PointCount = points;
        VertexCount = vertices;
        LastMilliseconds = (Time.GetTicksUsec() - start) / 1000.0;
    }

    private void Update(Node3D bodyRoot, PlumeNodes.Plume plume, double dt, double pressure, double altitude, double airspeed)
    {
        var p = JetTrailRules.Evaluate(plume.Throttle, airspeed, pressure, altitude);
        if (!_trails.TryGetValue(plume, out var trail))
        {
            if (!p.Active)
                return;
            trail = Create(bodyRoot);
            _trails[plume] = trail;
        }
        trail.Seen = _step;
        // A small nozzle (the Juno's is 0.1 m) still leaves a trail the size of the airframe: sizes follow the nozzle radius, floored and capped.
        var radius = Math.Clamp(plume.NozzleRadiusMetres, 0.4, 1.2);

        // The shimmer cone.
        if (p.Active && p.ShimmerStrength > 0.02 && plume.ExhaustWorld.LengthSquared() > 0.5f)
        {
            var ey = -plume.ExhaustWorld;
            var reference = Math.Abs(ey.Dot(Vector3.Up)) > 0.99 ? Vector3.Right : Vector3.Up;
            var ex = reference.Cross(ey).Normalized();
            var ez = ex.Cross(ey);
            var r = (float)(radius * 0.9);
            var length = (float)(p.ShimmerLengthRadii * radius);
            trail.Shimmer.GlobalTransform = new Transform3D(new Basis(ex * r, ey * length, ez * r), plume.ExitWorld);
            trail.ShimmerMaterial.SetShaderParameter("strength", (float)p.ShimmerStrength);
            trail.ShimmerMaterial.SetShaderParameter("light_color", _shimmerLight);
            trail.Shimmer.Visible = true;
            ShimmerCount++;
        }
        else
            trail.Shimmer.Visible = false;

        if (!p.Active)
        {
            trail.HeadValid = false;
            trail.WasActive = false;
            trail.Carry = 0.0;
            return;
        }
        if (LastParameters.Active == false)
            LastParameters = p;

        var exhaustLocal = (bodyRoot.GlobalBasis.Inverse() * plume.ExhaustWorld).Normalized();
        var exitLocal = bodyRoot.ToLocal(plume.ExitWorld);
        if (!trail.Anchored)
        {
            trail.Anchor = exitLocal;
            trail.Anchored = true;
            trail.Ribbon.Position = trail.Anchor;
        }
        else if ((exitLocal - trail.Anchor).Length() > RecentreMetres)
        {
            // Move the anchor to the nozzle so the float32 vertex data stays small however far the jet has flown.
            var shift = exitLocal - trail.Anchor;
            trail.Anchor = exitLocal;
            trail.Ribbon.Position = trail.Anchor;
            for (var i = 0; i < trail.Points.Count; i++)
            {
                var pt = trail.Points[i];
                pt.Position -= shift;
                trail.Points[i] = pt;
            }
        }
        trail.Head = exitLocal - trail.Anchor;
        trail.HeadValid = true;
        trail.HeadParameters = p;
        trail.HeadWidth = (float)(radius * p.TrailStartRadii);

        if (dt <= 0.0)
            return;
        trail.Carry += dt;
        // At least once per frame the interval allows; a big warp step adds one point, not a burst.
        if (trail.Carry < JetTrailRules.SampleIntervalSeconds && trail.WasActive)
            return;
        trail.Carry = trail.WasActive ? trail.Carry - JetTrailRules.SampleIntervalSeconds : 0.0;
        if (trail.Carry > JetTrailRules.SampleIntervalSeconds)
            trail.Carry = 0.0;
        var drift = JetTrailRules.ExhaustDriftSpeed(plume.Throttle, airspeed);
        if (trail.Points.Count >= JetTrailRules.MaxPoints)
            trail.Points.RemoveAt(0);
        trail.Points.Add(new Point
        {
            Position = trail.Head,
            Velocity = exhaustLocal * (float)drift,
            Age = 0f,
            Lifetime = (float)p.TrailLifetimeSeconds,
            Alpha = (float)p.TrailAlpha,
            StartWidth = (float)(radius * p.TrailStartRadii),
            EndWidth = (float)(radius * p.TrailEndRadii),
            Contrail = (float)p.Contrail,
            Gap = !trail.WasActive,
        });
        trail.WasActive = true;
    }

    private Trail Create(Node3D bodyRoot)
    {
        var trail = new Trail();
        trail.Ribbon = new MeshInstance3D
        {
            Name = "JetTrail",
            Mesh = trail.Mesh,
            MaterialOverride = _ribbonMaterial,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            ExtraCullMargin = 10000f,
        };
        bodyRoot.AddChild(trail.Ribbon);
        trail.ShimmerMaterial = new ShaderMaterial { Shader = _shimmerShader };
        trail.Shimmer = new MeshInstance3D
        {
            Name = "JetShimmer",
            Mesh = PlumeNodes.SharedTube,
            MaterialOverride = trail.ShimmerMaterial,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Visible = false,
            ExtraCullMargin = 4096f,
        };
        bodyRoot.AddChild(trail.Shimmer);
        return trail;
    }

    // ---- ageing and drawing ----------------------------------------------------------------------------------

    private static void Advance(Trail trail, float dt)
    {
        if (dt <= 0f)
            return;
        var damp = Mathf.Exp(-0.9f * dt);
        var points = trail.Points;
        var write = 0;
        for (var i = 0; i < points.Count; i++)
        {
            var p = points[i];
            p.Age += dt;
            if (p.Age >= p.Lifetime)
                continue;
            p.Velocity *= damp;
            p.Position += p.Velocity * dt;
            points[write++] = p;
        }
        if (write < points.Count)
        {
            points.RemoveRange(write, points.Count - write);
            // The oldest point left must not claim to be joined to one that is gone.
            if (points.Count > 0)
            {
                var first = points[0];
                first.Gap = true;
                points[0] = first;
            }
        }
    }

    /// <summary>Rebuilds the ribbon mesh for this frame; returns its vertex count.</summary>
    private static int Draw(Trail trail, Vector3? cameraLocal)
    {
        var mesh = trail.Mesh;
        mesh.ClearSurfaces();
        var points = trail.Points;
        var total = points.Count + (trail.HeadValid ? 1 : 0);
        if (total < 2)
            return 0;
        var camera = (cameraLocal ?? Vector3.Zero) - trail.Anchor;
        var vertices = 0;
        var runStart = 0;
        var arc = 0f;
        // Newest at the end of the list; the live head is one past it. A run is a stretch of points joined to each other.
        for (var i = 0; i <= total; i++)
        {
            var endOfRun = i == total || (i > 0 && i < points.Count && points[i].Gap);
            if (!endOfRun)
                continue;
            if (i - runStart >= 2)
                vertices += DrawRun(trail, mesh, runStart, i, camera, ref arc);
            runStart = i;
        }
        return vertices;
    }

    private static int DrawRun(Trail trail, ImmediateMesh mesh, int from, int to, Vector3 camera, ref float arc)
    {
        var points = trail.Points;
        Vector3 PositionAt(int i) => i < points.Count ? points[i].Position : trail.Head;
        mesh.SurfaceBegin(Mesh.PrimitiveType.TriangleStrip);
        var side = Vector3.Zero;
        var distance = arc;
        for (var i = from; i < to; i++)
        {
            var position = PositionAt(i);
            var before = PositionAt(Math.Max(from, i - 1));
            var after = PositionAt(Math.Min(to - 1, i + 1));
            var tangent = after - before;
            if (i > from)
                distance += (float)((position - before).Length() / 4.0);
            Point point;
            float age;
            if (i < points.Count)
            {
                point = points[i];
                age = point.Age / point.Lifetime;
            }
            else
            {
                // The live nozzle point: age 0, the current parameters.
                point = new Point
                {
                    Alpha = (float)trail.HeadParameters.TrailAlpha,
                    StartWidth = trail.HeadWidth,
                    EndWidth = trail.HeadWidth,
                    Contrail = (float)trail.HeadParameters.Contrail,
                };
                age = 0f;
            }
            var toCamera = camera - position;
            var candidate = tangent.Cross(toCamera);
            if (candidate.LengthSquared() > 1e-8f)
                side = candidate.Normalized();
            else if (side == Vector3.Zero)
                side = Vector3.Up;
            var width = (float)JetTrailRules.AgeWidth(point.StartWidth, point.EndWidth, age);
            var alpha = point.Alpha * (float)JetTrailRules.AgeFade(age);
            if (i >= points.Count)
                alpha = point.Alpha * 0.0f; // the nozzle end is clear: the trail fades in over its first points
            var colour = JetTrailRules.TrailColour(point.Contrail);
            var c = new Color((float)colour.R, (float)colour.G, (float)colour.B, alpha);
            mesh.SurfaceSetColor(c);
            mesh.SurfaceSetUV(new Vector2(0f, distance));
            mesh.SurfaceAddVertex(position - side * (width * 0.5f));
            mesh.SurfaceSetColor(c);
            mesh.SurfaceSetUV(new Vector2(1f, distance));
            mesh.SurfaceAddVertex(position + side * (width * 0.5f));
        }
        mesh.SurfaceEnd();
        arc = distance;
        return (to - from) * 2;
    }
}
