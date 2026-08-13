using System.Collections.Generic;
using UnityEngine;
using Periapsis.Sim.Presentation;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// LOD tier for celestial body rendering, driven by camera distance to the focused body.
    /// Computed by <see cref="BodyRenderer.ComputeTier"/>.
    /// </summary>
    public enum BodyLodTier
    {
        /// <summary>Full system view — all bodies visible, moons at exaggerated orbits.</summary>
        System,
        /// <summary>Sphere-of-influence view — focused body + its moons, other orbits dimmed.</summary>
        Soi,
        /// <summary>Close-up — focused body enlarged, moons hidden, no orbit lines.</summary>
        Close,
    }

    /// <summary>
    /// Renders celestial bodies as textured spheres with proper materials,
    /// rotation, and distance-adaptive scale. Replaces body rendering from
    /// <see cref="PlaceholderRenderer"/>.
    /// Uses real textures from the reference install when available (via BodyTextureLoader),
    /// falling back to procedural textures for bodies without a real match.
    /// </summary>
    [RequireComponent(typeof(DemoFreePlayHost))]
    public class BodyRenderer : MonoBehaviour
    {
        private DemoFreePlayHost _host;
        private Light _sunLight;
        private readonly Dictionary<int, BodyDisplay> _bodies = new();
        private bool _catalogInitialized;

        [Header("LOD")]
        [Tooltip("Camera distance multiplier for the close/SOI boundary (× body display radius).")]
        public float closeLodMultiplier = 4.5f;

        [Tooltip("Camera distance multiplier for the SOI/system boundary (× body display radius).")]
        public float soiLodMultiplier = 9f;

        /// <summary>Current LOD tier (debug/inspection — renderers compute independently).</summary>
        public BodyLodTier CurrentLodTier { get; private set; } = BodyLodTier.System;

        private float _previousDistance = -1f;
        private int _previousFocusBodyId = -2;

        /// <summary>
        /// Pure tier computation — no side effects. Both BodyRenderer and OrbitLineRenderer
        /// call this independently with the same inputs to avoid execution-order coupling.
        /// Returns <see cref="BodyLodTier.System"/> when <paramref name="bodyDisplayRadius"/> ≤ 0
        /// (no focused body).
        /// </summary>
        public static BodyLodTier ComputeTier(float cameraDistance, float bodyDisplayRadius,
            float closeMultiplier, float soiMultiplier)
        {
            if (bodyDisplayRadius <= 0f)
                return BodyLodTier.System;

            var closeThreshold = closeMultiplier * bodyDisplayRadius;
            var soiThreshold = soiMultiplier * bodyDisplayRadius;

            if (cameraDistance <= closeThreshold)
                return BodyLodTier.Close;
            if (cameraDistance <= soiThreshold)
                return BodyLodTier.Soi;
            return BodyLodTier.System;
        }

        /// <summary>
        /// Tier computation with hysteresis. Uses 90%/110% dead zones on the boundary
        /// thresholds to prevent flicker. Resets to direct computation when the focused
        /// body changes.
        /// </summary>
        public static BodyLodTier ComputeTierWithHysteresis(float cameraDistance, float bodyDisplayRadius,
            float closeMultiplier, float soiMultiplier, BodyLodTier currentTier,
            float previousDistance, int currentFocusBodyId, int previousFocusBodyId)
        {
            if (bodyDisplayRadius <= 0f)
                return BodyLodTier.System;

            // Focus changed — reset hysteresis, compute directly.
            if (currentFocusBodyId != previousFocusBodyId)
                return ComputeTier(cameraDistance, bodyDisplayRadius, closeMultiplier, soiMultiplier);

            var closeThreshold = closeMultiplier * bodyDisplayRadius;
            var soiThreshold = soiMultiplier * bodyDisplayRadius;

            // Determine zoom direction.
            var zoomingIn = cameraDistance < previousDistance;

            switch (currentTier)
            {
                case BodyLodTier.Close:
                    // Zooming out: switch to SOI at 110% of close threshold.
                    if (cameraDistance > closeThreshold * 1.1f)
                        return BodyLodTier.Soi;
                    return BodyLodTier.Close;

                case BodyLodTier.Soi:
                    if (zoomingIn && cameraDistance <= closeThreshold * 0.9f)
                        return BodyLodTier.Close;
                    if (!zoomingIn && cameraDistance > soiThreshold * 1.1f)
                        return BodyLodTier.System;
                    return BodyLodTier.Soi;

                case BodyLodTier.System:
                    // Zooming in: switch to SOI at 90% of SOI threshold.
                    if (cameraDistance <= soiThreshold * 0.9f)
                        return BodyLodTier.Soi;
                    return BodyLodTier.System;

                default:
                    return BodyLodTier.System;
            }
        }

        void Awake()
        {
            _host = GetComponent<DemoFreePlayHost>();
            _sunLight = FindFirstObjectByType<Light>();
        }

        /// <summary>
        /// Map body IDs to candidate texture names in the reference install.
        /// Keys are integer IDs from <see cref="StockBodyConfigGenerator.BodyIdByName"/>.
        /// Values are data-literal texture names from the install (docs/06 §3 exception).
        /// The first match found is used; if none match, procedural textures are used.
        /// </summary>
        private static readonly Dictionary<int, string[]> BodyTextureNames = new()
        {
            // The star (id=1) — no surface texture, keep procedural
            // Inner planets
            { 2, new[] { "MohoScaledSpace" } },           // the inner scorched world
            { 3, new[] { "EveScaledSpace" } },            // the veiled world
            { 4, new[] { "GillyScaledSpace" } },          // the veiled world's captured moon
            // Home body system
            { 5, new[] { "KerbinScaledSpace300", "KerbinScaledSpace301" } },  // the home body
            { 6, new[] { "MunFloor [Diffuse] High", "MunFloor [Diffuse] Medium" } },  // the home body's major moon
            { 7, new[] { "Minmus [Diffuse]" } },          // the home body's minor moon
            // Outer planets
            { 8, new[] { "DunaScaledSpace" } },           // the rust world
            { 9, new[] { "ikeGround_diffuse" } },         // the rust world's moon
            { 10, new[] { "DresScaledSpace" } },          // the lone belt world
            { 11, new[] { "JoolScaledSpace" } },          // the outer gas giant
            // Gas giant's moons
            { 12, new[] { "laytheSand_diffuse" } },       // the ocean moon
            { 13, new[] { "VallScaledSpace" } },          // the ice moon
            { 14, new[] { "TyloScaledSpace" } },          // the great moon
            { 15, new[] { "BopScaledSpace" } },           // the tumbling moon
            { 16, new[] { "PolScaledSpace" } },           // the polar moon
            { 17, new[] { "EelooScaledSpace" } },         // the far world
        };

        void LateUpdate()
        {
            if (_host?.Session?.World == null) return;

            // Lazy-init the body texture catalog from the install path.
            if (!_catalogInitialized)
            {
                _catalogInitialized = true;
                var contentService = FindFirstObjectByType<ContentRootService>();
                if (contentService?.Roots?.InstallRoot != null)
                {
                    BodyTextureLoader.EnsureCatalog(contentService.Roots.InstallRoot);
                }
            }

            var frame = _host.LastFrame;
            if (frame == null) return;

            var world = _host.Session.World;
            var origin = frame.CameraOriginInertial;
            var displayPositions = new Dictionary<int, Vector3>();

            // LOD tier computation.
            var camera = GetComponent<SolarSystemCamera>();
            var focusBodyId = camera != null ? camera.focusBodyId : -1;
            var cameraDistance = camera != null ? camera.distance : float.MaxValue;
            var bodyDisplayRadius = camera != null ? camera.FocusedBodyDisplayRadius : 0f;

            CurrentLodTier = BodyRenderer.ComputeTierWithHysteresis(
                cameraDistance, bodyDisplayRadius,
                closeLodMultiplier, soiLodMultiplier,
                CurrentLodTier, _previousDistance, focusBodyId, _previousFocusBodyId);

            _previousDistance = cameraDistance;
            _previousFocusBodyId = focusBodyId;

            // Feed debug overlay.
            var debugOverlay = GetComponent<DebugOverlay>();
            if (debugOverlay != null)
            {
                debugOverlay.UpdateLodDebug(cameraDistance, bodyDisplayRadius,
                    closeLodMultiplier * bodyDisplayRadius,
                    soiLodMultiplier * bodyDisplayRadius);
            }

            var tier = CurrentLodTier;

            var seen = new HashSet<int>();
            foreach (var body in frame.Bodies)
            {
                seen.Add(body.Id);
                if (!_bodies.TryGetValue(body.Id, out var display))
                {
                    display = CreateBody(body);
                    _bodies[body.Id] = display;
                }

                // Classify this body's role relative to the focused body.
                var isMoonOfFocused = focusBodyId >= 0 && body.Id != focusBodyId && IsMoonOf(body.Id, focusBodyId, world);

                var displayPos = DisplayScale.GetBodyDisplayPosition(
                    body.Id, world, origin, displayPositions);

                UpdateBody(display, body, displayPos, tier, isMoonOfFocused, cameraDistance);
            }

            UpdateSunLightDirection(displayPositions);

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

        private static bool IsMoonOf(int bodyId, int parentId, Sim.World.World world)
        {
            foreach (var b in world.Bodies)
                if (b.Id == bodyId) return b.ParentId == parentId;
            return false;
        }

        private BodyDisplay CreateBody(RenderBodySnapshot body)
        {
            var isRoot = IsRootBody(body.Id);
            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = !string.IsNullOrEmpty(body.Name) ? body.Name : $"Body_{body.Id}" + (isRoot ? "_Sun" : "");
            go.transform.SetParent(transform, worldPositionStays: true);

            // Marks this sphere double-click-focusable (SolarSystemCamera finds it by
            // screen-space position, not a collider — see FocusTarget).
            FocusTarget.EnsureOn(go, body.Id);

            // Material: unlit emissive for root (sun), lit standard for planets.
            Material mat;
            if (isRoot)
            {
                mat = new Material(Shader.Find("Unlit/Color"));
                mat.color = new Color(1f, 0.85f, 0.3f);
                ApplyTexture(mat, body.Id, isSun: true);
            }
            else
            {
                mat = new Material(Shader.Find("Standard"));
                ApplyTexture(mat, body.Id, isSun: false);
            }

            var renderer = go.GetComponent<Renderer>();
            if (renderer != null)
                renderer.material = mat;

            return new BodyDisplay(go, mat);
        }

        /// <summary>
        /// Try to apply a real texture from the reference install; fall back to procedural.
        /// </summary>
        private void ApplyTexture(Material mat, int bodyId, bool isSun)
        {
            // Try real texture from catalog first (not for sun — it has no surface texture).
            if (!isSun && BodyTextureNames.TryGetValue(bodyId, out var candidates))
            {
                var realTex = BodyTextureLoader.TryLoadFirst(candidates);
                if (realTex != null)
                {
                    mat.SetTexture("_MainTex", realTex);
                    return;
                }
            }

            // Fall back to procedural.
            ApplyProceduralTexture(mat, bodyId, isSun);
        }

        private void UpdateBody(BodyDisplay display, RenderBodySnapshot body, Vector3 displayPosition,
            BodyLodTier tier, bool isMoonOfFocused, float cameraDistance)
        {
            var go = display.GameObject;
            if (go == null) return;

            go.transform.localPosition = displayPosition;

            // Visibility: moons visible at close/SOI, hidden only at system view.
            var visible = !isMoonOfFocused || tier != BodyLodTier.System;
            go.SetActive(visible);
            if (!visible) return;

            // Scale: pure linear — DisplayScale.ComputeDisplayRadius returns radius × Factor, no clamping.
            var r = body.RadiusMetres;
            if (float.IsFinite(r) && r > 0)
            {
                var displayRadius = DisplayScale.ComputeDisplayRadius(r);
                go.transform.localScale = Vector3.one * displayRadius * 2f;
            }

            // Rotation: spin around Y axis from sim rotation angle (sim time = real time).
            go.transform.localRotation = Quaternion.Euler(0, body.RotationAngle * Mathf.Rad2Deg, 0);
        }

        /// <summary>
        /// Points the scene's directional light so it shines from the Sun's rendered position
        /// toward Earth's. The light previously had a fixed rotation baked into the scene at
        /// creation time, unrelated to where the Sun actually is — Earth and the Moon were
        /// never really lit "by the sun." Anchored to Sun→Earth specifically rather than
        /// Sun→camera-origin, so it stays well-defined even when the camera is focused on the
        /// Sun itself (where the Sun's own display position is exactly the origin, and
        /// "direction to origin" would be a zero vector).
        /// </summary>
        private void UpdateSunLightDirection(Dictionary<int, Vector3> displayPositions)
        {
            if (_sunLight == null) return;
            if (!displayPositions.TryGetValue(1, out var sunPos) || !displayPositions.TryGetValue(2, out var earthPos))
                return;

            var toEarth = earthPos - sunPos;
            if (toEarth.sqrMagnitude < 1e-6f) return;

            _sunLight.transform.rotation = Quaternion.LookRotation(toEarth.normalized);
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
