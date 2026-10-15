// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using UnityEngine;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Smoke (plan 242): engine smoke trails, the launch cloud where a plume reaches the ground, and crash smoke. One
    /// particle pool (<see cref="SmokePool"/>, one draw), project-authored (<c>Periapsis/SmokeParticle</c>, a puff texture generated here); nothing from the
    /// install.
    /// </summary>
    /// <remarks>
    /// <b>Frame.</b> Smoke belongs to the air, which turns with the planet, and the scene is rebased every frame
    /// (docs/19). So the pool sits on its own object under the primary vessel's body display root (its
    /// spinning transform) and simulates in local space; that object's scale is reset every frame so one local unit is
    /// one metre (<see cref="WorldScale.Factor"/> over the body root's world scale). Particles therefore stay put over the
    /// ground through origin shifts, zoom and planet rotation. Positions near the surface are about one radius from the
    /// body centre, so their float precision is a few centimetres: fine for smoke.
    /// <b>Time warp</b> is not followed: the particles run on Unity time. All amounts and sizes are project choices.
    /// </remarks>
    public class SmokeEffects : MonoBehaviour
    {
        private const int MaxParticles = 4000;

        private DemoFreePlayHost _host;
        private BodyRenderer _bodies;
        private Light _sun;
        private GameObject _space;
        private SmokePool _system;
        private MeshFilter _meshFilter;
        private MeshRenderer _meshRenderer;
        private Material _material;
        private Texture2D _puff;
        private int _bodyId = -1;
        private double _lastImpactTime = double.NegativeInfinity;
        private Vector3 _crashLocal;
        private float _crashSmokeUntil;
        private readonly System.Collections.Generic.Dictionary<EngineExhaustEffect, float> _carry =
            new System.Collections.Generic.Dictionary<EngineExhaustEffect, float>();
        private float _groundCarry;

        private void Awake()
        {
            _host = GetComponent<DemoFreePlayHost>();
            _bodies = GetComponent<BodyRenderer>();
        }

        private void OnDestroy()
        {
            if (_space != null) Destroy(_space);
            if (_material != null) Destroy(_material);
            if (_puff != null) Destroy(_puff);
        }

        private void LateUpdate()
        {
            var session = _host != null ? _host.Session : null;
            if (session == null || _bodies == null) return;
            var index = Periapsis.Sim.Presentation.DemoFreePlaySession.PrimaryVesselIndex;
            if (index < 0 || index >= session.World.Vessels.Count) return;
            var bodyId = session.World.Vessels[index].Vessel.DominantBodyId;
            if (!_bodies.TryGetBodyTransform(bodyId, out var bodyRoot)) return;

            EnsureSystem(bodyRoot, bodyId);
            KeepMetreScale(bodyRoot);
            UpdateLight();

            // Plan 253: smoke lives in sim time, so it ages and drifts at the warp rate (at 4x a trail is a quarter as long
            // in real seconds). Paused: nothing moves.
            var warp = SettingsUI.IsPaused ? 0f : Mathf.Max(0f, _host.timeScale);
            // Capped at 1 s of smoke per frame: a big warp step must not emit or age thousands of puffs at once.
            var dt = Mathf.Min(Time.deltaTime * warp, 1f);
            if (dt <= 0f) return;
            var pressure = (float)session.PrimaryAmbientPressureAtm;
            EmitEngineSmoke(dt, pressure);
            EmitLaunchCloud(dt, session, bodyRoot);
            EmitCrashSmoke(dt, session);

            var cam = Camera.main;
            if (cam != null) _system.Step(dt, _space.transform, cam);
        }

        // -- setup ---------------------------------------------------------------------------------------------

        private void EnsureSystem(Transform bodyRoot, int bodyId)
        {
            if (_space != null && _bodyId == bodyId && _space.transform.parent == bodyRoot) return;
            if (_space != null) Destroy(_space);
            _bodyId = bodyId;
            _space = new GameObject("SmokeSpace");
            _space.transform.SetParent(bodyRoot, false);
            _meshFilter = _space.AddComponent<MeshFilter>();
            _meshRenderer = _space.AddComponent<MeshRenderer>();
            _meshRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _meshRenderer.receiveShadows = false;
            if (_material == null)
            {
                var shader = Shader.Find("Periapsis/SmokeParticle");
                _material = new Material(shader != null ? shader : Shader.Find("Sprites/Default"));
                _puff = MakePuff(64);
                _material.mainTexture = _puff;
            }
            _meshRenderer.sharedMaterial = _material;
            if (_system == null) _system = new SmokePool(MaxParticles);
            _system.Clear();
            _meshFilter.sharedMesh = _system.Mesh;
        }

        private void KeepMetreScale(Transform bodyRoot)
        {
            var parentScale = bodyRoot.lossyScale.x;
            if (Mathf.Abs(parentScale) < 1e-20f) return;
            _space.transform.localScale = Vector3.one * (WorldScale.Factor / parentScale);
        }

        private void UpdateLight()
        {
            if (_sun == null) _sun = FindFirstObjectByType<Light>();
            var level = _sun != null ? Mathf.Clamp01(_sun.intensity) : 1f;
            var c = Color.Lerp(new Color(0.12f, 0.13f, 0.16f), new Color(0.95f, 0.93f, 0.9f), level);
            _material.SetColor(LightColorId, c);
        }

        private static readonly int LightColorId = Shader.PropertyToID("_LightColor");

        /// <summary>A soft round puff with some lumpiness, generated once.</summary>
        private static Texture2D MakePuff(int n)
        {
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp };
            var rng = new System.Random(7);
            var bumps = new Vector3[9];
            for (var i = 0; i < bumps.Length; i++)
                bumps[i] = new Vector3((float)rng.NextDouble() * 0.6f + 0.2f, (float)rng.NextDouble() * 0.6f + 0.2f, 0.15f + (float)rng.NextDouble() * 0.15f);
            var pixels = new Color[n * n];
            for (var y = 0; y < n; y++)
            for (var x = 0; x < n; x++)
            {
                var u = (x + 0.5f) / n;
                var v = (y + 0.5f) / n;
                var d = Vector2.Distance(new Vector2(u, v), new Vector2(0.5f, 0.5f)) * 2f;
                var a = Mathf.Clamp01(1f - d);
                a = a * a * (3f - 2f * a);
                var lump = 0f;
                foreach (var b in bumps)
                    lump += Mathf.Exp(-((u - b.x) * (u - b.x) + (v - b.y) * (v - b.y)) / (b.z * b.z));
                a *= Mathf.Clamp01(0.55f + 0.25f * lump);
                pixels[y * n + x] = new Color(1f, 1f, 1f, a);
            }
            tex.SetPixels(pixels);
            tex.Apply(true);
            return tex;
        }

        // -- emitters ------------------------------------------------------------------------------------------

        /// <summary>Puffs per second at full throttle in sea-level air, per style. Project choices.</summary>
        private static float SmokeRate(EngineExhaustEffect.PlumeStyle style)
        {
            switch (style)
            {
                case EngineExhaustEffect.PlumeStyle.Solid: return 40f;
                case EngineExhaustEffect.PlumeStyle.LiquidFuelOxidizer: return 25f;
                case EngineExhaustEffect.PlumeStyle.LiquidFuelOnly: return 12f;
                case EngineExhaustEffect.PlumeStyle.AirBreathing: return 2f;
                default: return 0f;
            }
        }

        private void EmitEngineSmoke(float dt, float pressureAtm)
        {
            // Smoke needs air to show: none in vacuum, full from about 0.3 atm.
            var air = Mathf.Clamp01(pressureAtm / 0.3f);
            foreach (var plume in EngineExhaustEffect.Active)
            {
                var rate = SmokeRate(plume.Style) * plume.LastThrottle * air;
                _carry.TryGetValue(plume, out var carry);
                carry += rate * dt;
                var count = (int)carry;
                carry -= count;
                _carry[plume] = carry;
                if (count <= 0) continue;
                var r = Mathf.Max(0.3f, plume.NozzleRadiusMetres);
                var exhaust = plume.ExhaustWorldDirection;
                var dirLocal = _space.transform.InverseTransformDirection(exhaust).normalized;
                // Start where the bright plume fades out (smoke space is in metres).
                var startLocal = _space.transform.InverseTransformPoint(plume.ExitWorldPosition) + dirLocal * (plume.LastLengthMetres * 0.3f);
                var solid = plume.Style == EngineExhaustEffect.PlumeStyle.Solid;
                for (var i = 0; i < count; i++)
                {
                    var p = new SmokePool.Particle
                    {
                        position = startLocal + Random.insideUnitSphere * r,
                        velocity = dirLocal * Random.Range(15f, 30f) + Random.insideUnitSphere * 3f,
                        startSize = r * (solid ? 16f : 12f) * Random.Range(0.8f, 1.3f),
                        startLifetime = solid ? Random.Range(10f, 16f) : Random.Range(6f, 10f),
                        startColor = solid ? new Color(0.92f, 0.91f, 0.9f, 0.85f) : new Color(0.85f, 0.85f, 0.88f, 0.6f),
                        rotation = Random.Range(0f, 360f),
                    };
                    _system.Emit(p);
                }
            }
            // Forget plumes that went away.
            if (_carry.Count > EngineExhaustEffect.Active.Count * 2 + 8) _carry.Clear();
        }

        private void EmitLaunchCloud(float dt, Periapsis.Sim.Presentation.DemoFreePlaySession session, Transform bodyRoot)
        {
            if (EngineExhaustEffect.Active.Count == 0) return;
            if (!session.TryGetPrimaryAltitudes(out var radar, out _)) return;
            var reach = 0f;
            var strength = 0f;
            var anchor = Vector3.zero;
            foreach (var plume in EngineExhaustEffect.Active)
            {
                reach = Mathf.Max(reach, plume.LastLengthMetres * 1.5f);
                strength += plume.LastThrottle * Mathf.Max(0.5f, SmokeRate(plume.Style) / 10f) * plume.NozzleRadiusMetres;
                anchor += plume.ExitWorldPosition;
            }
            anchor /= EngineExhaustEffect.Active.Count;
            if (radar > reach || strength <= 0f) return;
            // Closer to the ground, more cloud.
            var nearness = 1f - Mathf.Clamp01((float)radar / Mathf.Max(reach, 1f));
            _groundCarry += 30f * strength * nearness * dt;
            var count = (int)_groundCarry;
            _groundCarry -= count;
            if (count <= 0) return;

            // Ground point under the vessel, in smoke-space metres; "up" is away from the body centre.
            var anchorLocal = _space.transform.InverseTransformPoint(anchor);
            var up = anchorLocal.normalized;
            var ground = anchorLocal - up * (float)radar;
            var tangent = Vector3.Cross(up, Mathf.Abs(up.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
            for (var i = 0; i < count; i++)
            {
                var a = Random.Range(0f, Mathf.PI * 2f);
                var outward = Quaternion.AngleAxis(a * Mathf.Rad2Deg, up) * tangent;
                var p = new SmokePool.Particle
                {
                    position = ground + outward * Random.Range(1f, 4f) + up * Random.Range(0.5f, 2f),
                    velocity = outward * Random.Range(12f, 30f) + up * Random.Range(1f, 5f),
                    startSize = Random.Range(10f, 20f),
                    startLifetime = Random.Range(8f, 14f),
                    startColor = new Color(0.9f, 0.89f, 0.87f, 0.8f),
                    rotation = Random.Range(0f, 360f),
                    buoyancy = 1.5f,
                };
                _system.Emit(p);
            }
        }

        private void EmitCrashSmoke(float dt, Periapsis.Sim.Presentation.DemoFreePlaySession session)
        {
            if (session.LastImpact is { } impact && impact.Time > _lastImpactTime && impact.Destroyed.Count > 0)
            {
                _lastImpactTime = impact.Time;
                var vessel = GameObject.Find("Vessel_" + Periapsis.Sim.Presentation.DemoFreePlaySession.PrimaryVesselIndex);
                if (vessel != null)
                {
                    _crashLocal = _space.transform.InverseTransformPoint(vessel.transform.position);
                    _crashSmokeUntil = Time.time + 25f;
                    // The burst: dark, fast, big.
                    for (var i = 0; i < 60; i++)
                        _system.Emit(new SmokePool.Particle
                        {
                            position = _crashLocal + Random.insideUnitSphere * 2f,
                            velocity = Random.onUnitSphere * Random.Range(5f, 25f),
                            startSize = Random.Range(4f, 9f),
                            startLifetime = Random.Range(6f, 12f),
                            startColor = new Color(0.18f, 0.17f, 0.16f, 0.9f),
                            rotation = Random.Range(0f, 360f),
                            buoyancy = 4f,
                        });
                }
            }
            if (Time.time >= _crashSmokeUntil) return;
            // A rising column for a while after.
            var up = _crashLocal.normalized;
            var left = (_crashSmokeUntil - Time.time) / 25f;
            var n = Random.value < 12f * left * dt * 10f ? 1 : 0;
            for (var i = 0; i < n; i++)
                _system.Emit(new SmokePool.Particle
                {
                    position = _crashLocal + Random.insideUnitSphere * 1.5f,
                    velocity = up * Random.Range(3f, 7f) + Random.insideUnitSphere,
                    startSize = Random.Range(3f, 6f),
                    startLifetime = Random.Range(10f, 16f),
                    startColor = new Color(0.22f, 0.21f, 0.2f, 0.75f * left),
                    rotation = Random.Range(0f, 360f),
                    buoyancy = 6f,
                });
        }

        /// <summary>Live particle count, for the harness (plan 242).</summary>
        public int ParticleCount => _system != null ? _system.Count : 0;

        /// <summary>Clears every particle (harness).</summary>
        public void Clear()
        {
            _system?.Clear();
        }
    }

    /// <summary>
    /// A small CPU particle pool drawn as camera-facing quads in one mesh (plan 242). The project builds without Unity's
    /// particle-system module, and smoke needs only drift, drag, growth and fade. Positions, velocities and sizes are in
    /// the owning transform's local units (metres in the smoke space of <see cref="SmokeEffects"/>).
    /// </summary>
    internal sealed class SmokePool
    {
        /// <summary>One puff.</summary>
        public struct Particle
        {
            public Vector3 position;
            public Vector3 velocity;
            public float startSize;
            public float startLifetime;
            public Color startColor;
            public float rotation;
            /// <summary>Upward acceleration, m/s^2, away from the body centre (the smoke space's origin): hot smoke rises.</summary>
            public float buoyancy;
            public float age;
        }

        /// <summary>Air drag on puff velocity, per second (exponential). Project choice.</summary>
        private const float Drag = 0.9f;

        private readonly Particle[] _particles;
        private readonly int[] _order;
        private readonly float[] _depth;
        private readonly Vector3[] _verts;
        private readonly Vector2[] _uvs;
        private readonly Color[] _colours;
        private readonly int[] _tris;
        private int _count;

        public Mesh Mesh { get; }
        public int Count => _count;

        public SmokePool(int capacity)
        {
            _particles = new Particle[capacity];
            _order = new int[capacity];
            _depth = new float[capacity];
            _verts = new Vector3[capacity * 4];
            _uvs = new Vector2[capacity * 4];
            _colours = new Color[capacity * 4];
            _tris = new int[capacity * 6];
            Mesh = new Mesh { name = "SmokePuffs" };
            Mesh.MarkDynamic();
            Mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
        }

        public void Clear()
        {
            _count = 0;
            Mesh.Clear();
        }

        /// <summary>Adds a puff; when full, the most-aged puff is replaced.</summary>
        public void Emit(Particle p)
        {
            p.age = 0f;
            if (_count < _particles.Length) { _particles[_count++] = p; return; }
            var oldest = 0;
            for (var i = 1; i < _count; i++)
                if (_particles[i].age / _particles[i].startLifetime > _particles[oldest].age / _particles[oldest].startLifetime) oldest = i;
            _particles[oldest] = p;
        }

        /// <summary>Advances every puff by <paramref name="dt"/> and rebuilds the mesh facing <paramref name="cam"/>.</summary>
        public void Step(float dt, Transform space, Camera cam)
        {
            var damp = Mathf.Exp(-Drag * dt);
            for (var i = 0; i < _count;)
            {
                if (_particles[i].age + dt >= _particles[i].startLifetime) { _particles[i] = _particles[--_count]; continue; }
                var p = _particles[i];
                p.age += dt;
                p.velocity *= damp;
                if (p.buoyancy > 0f) p.velocity += p.position.normalized * (p.buoyancy * dt);
                p.position += p.velocity * dt;
                _particles[i] = p;
                i++;
            }

            // Camera position and axes in local units.
            var camLocal = space.InverseTransformPoint(cam.transform.position);
            var right = space.InverseTransformDirection(cam.transform.right).normalized;
            var up = space.InverseTransformDirection(cam.transform.up).normalized;
            var forward = Vector3.Cross(right, up);
            for (var i = 0; i < _count; i++)
            {
                _order[i] = i;
                _depth[i] = -(_particles[i].position - camLocal).sqrMagnitude; // far first
            }
            System.Array.Sort(_depth, _order, 0, _count);

            for (var k = 0; k < _count; k++)
            {
                var p = _particles[_order[k]];
                var t = p.age / p.startLifetime;
                // Grow 0.3 -> 1 -> 2.5 of the start size; fade in fast, out slow.
                var grow = t < 0.3f ? Mathf.Lerp(0.3f, 1f, t / 0.3f) : Mathf.Lerp(1f, 2.5f, (t - 0.3f) / 0.7f);
                var alpha = t < 0.08f ? t / 0.08f : (t < 0.5f ? Mathf.Lerp(1f, 0.6f, (t - 0.08f) / 0.42f) : Mathf.Lerp(0.6f, 0f, (t - 0.5f) / 0.5f));
                var half = 0.5f * p.startSize * grow;
                var rot = Quaternion.AngleAxis(p.rotation + t * 40f, forward);
                var r = rot * right * half;
                var u = rot * up * half;
                var v = k * 4;
                _verts[v] = p.position - r - u;
                _verts[v + 1] = p.position + r - u;
                _verts[v + 2] = p.position + r + u;
                _verts[v + 3] = p.position - r + u;
                _uvs[v] = new Vector2(0, 0); _uvs[v + 1] = new Vector2(1, 0); _uvs[v + 2] = new Vector2(1, 1); _uvs[v + 3] = new Vector2(0, 1);
                var c = p.startColor; c.a *= alpha;
                _colours[v] = c; _colours[v + 1] = c; _colours[v + 2] = c; _colours[v + 3] = c;
                var ti = k * 6;
                _tris[ti] = v; _tris[ti + 1] = v + 2; _tris[ti + 2] = v + 1;
                _tris[ti + 3] = v; _tris[ti + 4] = v + 3; _tris[ti + 5] = v + 2;
            }

            Mesh.Clear();
            if (_count == 0) return;
            Mesh.SetVertices(_verts, 0, _count * 4);
            Mesh.SetUVs(0, _uvs, 0, _count * 4);
            Mesh.SetColors(_colours, 0, _count * 4);
            Mesh.SetTriangles(_tris, 0, _count * 6, 0, false);
            Mesh.bounds = new Bounds(camLocal, Vector3.one * 1e7f);
        }
    }
}
