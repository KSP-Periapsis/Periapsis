using System.Collections.Generic;
using UnityEngine;
using Periapsis.Sim.Presentation;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Renders celestial bodies as textured spheres with proper materials,
    /// rotation, and distance-adaptive scale. Replaces body rendering from
    /// <see cref="PlaceholderRenderer"/>.
    /// </summary>
    [RequireComponent(typeof(DemoFreePlayHost))]
    public class BodyRenderer : MonoBehaviour
    {
        private DemoFreePlayHost _host;
        private readonly Dictionary<int, BodyDisplay> _bodies = new();

        [Header("Scale")]
        [Tooltip("Log-scale factor for body radii (raw metres are huge).")]
        public float bodyRadiusDisplayScale = 0.001f;

        [Tooltip("Minimum displayed body radius (prevents invisible spheres).")]
        public float minBodyDisplayRadius = 0.5f;

        void Awake()
        {
            _host = GetComponent<DemoFreePlayHost>();
        }

        void LateUpdate()
        {
            if (_host == null) return;
            var frame = _host.LastFrame;
            if (frame == null) return;

            var seen = new HashSet<int>();
            foreach (var body in frame.Bodies)
            {
                seen.Add(body.Id);
                if (!_bodies.TryGetValue(body.Id, out var display))
                {
                    display = CreateBody(body);
                    _bodies[body.Id] = display;
                }
                UpdateBody(display, body, frame);
            }

            // Remove stale bodies.
            var stale = new List<int>();
            foreach (var kv in _bodies)
            {
                if (!seen.Contains(kv.Key))
                    stale.Add(kv.Key);
            }
            foreach (var id in stale)
            {
                if (_bodies.TryGetValue(id, out var display) && display != null)
                    Destroy(display.GameObject);
                _bodies.Remove(id);
            }
        }

        private BodyDisplay CreateBody(RenderBodySnapshot body)
        {
            var isRoot = IsRootBody(body.Id);
            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = $"Body_{body.Id}" + (isRoot ? "_Sun" : "");
            go.transform.SetParent(transform, worldPositionStays: true);

            // Remove collider (not needed for visualisation).
            var col = go.GetComponent<Collider>();
            if (col != null) Destroy(col);

            // Material: unlit emissive for root (sun), lit standard for planets.
            Material mat;
            if (isRoot)
            {
                mat = new Material(Shader.Find("Unlit/Color"));
                mat.color = new Color(1f, 0.85f, 0.3f);
                ApplyProceduralTexture(mat, body.Id, isSun: true);
            }
            else
            {
                mat = new Material(Shader.Find("Standard"));
                ApplyProceduralTexture(mat, body.Id, isSun: false);
            }

            var renderer = go.GetComponent<Renderer>();
            if (renderer != null)
                renderer.material = mat;

            return new BodyDisplay(go, mat);
        }

        private void UpdateBody(BodyDisplay display, RenderBodySnapshot body, RenderFrameSnapshot frame)
        {
            var go = display.GameObject;
            if (go == null) return;

            // Position: sim camera-local → Unity transform.
            go.transform.localPosition = SimToUnity(body.CameraLocalPosition);

            // Scale: distance-adaptive log clamp.
            var r = body.RadiusMetres;
            if (float.IsFinite(r) && r > 0)
            {
                var displayRadius = ComputeDisplayRadius(r);
                go.transform.localScale = Vector3.one * displayRadius * 2f;
            }

            // Rotation: spin around Y axis from sim rotation angle (sim time = real time).
            go.transform.localRotation = Quaternion.Euler(0, body.RotationAngle * Mathf.Rad2Deg, 0);
        }

        private float ComputeDisplayRadius(float radiusMetres)
        {
            var scaled = Mathf.Log10(1f + radiusMetres * bodyRadiusDisplayScale) * 10f;
            return Mathf.Max(minBodyDisplayRadius, scaled);
        }

        private void ApplyProceduralTexture(Material mat, int bodyId, bool isSun)
        {
            const int size = 256;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var pixels = new Color[size * size];

            if (isSun)
                GenerateSunTexture(pixels, size);
            else
                GeneratePlanetTexture(pixels, size, bodyId);

            tex.SetPixels(pixels);
            tex.Apply();
            tex.wrapMode = TextureWrapMode.Repeat;

            if (isSun)
            {
                mat.mainTexture = tex;
                mat.color = Color.white;
            }
            else
            {
                mat.SetTexture("_MainTex", tex);
            }
        }

        private static void GenerateSunTexture(Color[] pixels, int size)
        {
            var rng = new System.Random(42);
            for (var y = 0; y < size; y++)
            {
                for (var x = 0; x < size; x++)
                {
                    var noise = (float)(rng.NextDouble() * 0.15);
                    var base_r = 1.0f;
                    var base_g = 0.75f + noise;
                    var base_b = 0.2f + noise * 0.5f;
                    pixels[y * size + x] = new Color(base_r, base_g, base_b);
                }
            }
        }

        private static void GeneratePlanetTexture(Color[] pixels, int size, int bodyId)
        {
            var rng = new System.Random(bodyId * 1000 + 7);

            // Base colour by body id: even = rocky/grey, odd = blue-green.
            Color baseColor, patchColor;
            if (bodyId == 2)
            {
                // Earth-like: blue oceans, green/brown land.
                baseColor = new Color(0.15f, 0.35f, 0.65f);
                patchColor = new Color(0.25f, 0.55f, 0.2f);
            }
            else if (bodyId == 3)
            {
                // Moon-like: grey with darker patches.
                baseColor = new Color(0.6f, 0.6f, 0.6f);
                patchColor = new Color(0.35f, 0.35f, 0.38f);
            }
            else
            {
                baseColor = new Color(0.5f, 0.45f, 0.4f);
                patchColor = new Color(0.35f, 0.3f, 0.25f);
            }

            // Generate simple noise-based patches.
            for (var y = 0; y < size; y++)
            {
                for (var x = 0; x < size; x++)
                {
                    var noise = (float)(rng.NextDouble());
                    var color = Color.Lerp(baseColor, patchColor, noise > 0.6f ? (noise - 0.6f) * 2.5f : 0f);
                    pixels[y * size + x] = color;
                }
            }
        }

        private bool IsRootBody(int bodyId)
        {
            if (_host?.Session?.World == null) return bodyId == 1;
            foreach (var b in _host.Session.World.Bodies)
            {
                if (b.Id == bodyId)
                    return b.ParentId is null;
            }
            return false;
        }

        private static Vector3 SimToUnity(Periapsis.Sim.Math.Float3 f) =>
            new Vector3(f.X, f.Y, f.Z);

        private sealed class BodyDisplay
        {
            public BodyDisplay(GameObject gameObject, Material material)
            {
                GameObject = gameObject;
                Material = material;
            }
            public GameObject GameObject { get; }
            public Material Material { get; }
        }
    }
}
