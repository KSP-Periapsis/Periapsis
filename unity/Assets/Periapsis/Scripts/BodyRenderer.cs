using System.Collections.Generic;
using UnityEngine;
using Periapsis.Sim.Math;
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
    /// At close range bodies render at true linear scale (× Factor). At greater distances
    /// sizes are exaggerated so planets remain visible discs rather than sub-pixel dots.
    /// Exaggerated representations switch from textured to distinct flat colours via
    /// <see cref="BodyLOD"/> shader to avoid stretched-texture artefacts.
    /// </summary>
    [RequireComponent(typeof(DemoFreePlayHost))]
    [DefaultExecutionOrder(-10)]
    public class BodyRenderer : MonoBehaviour
    {
        private DemoFreePlayHost _host;
        private Light _sunLight;
        private readonly Dictionary<int, BodyDisplay> _bodies = new();
        private bool _catalogInitialized;

        [Header("LOD")]
        [Tooltip("Camera distance multiplier for the close/SOI boundary (× body display radius).")]
        public float closeLodMultiplier = 15f;

        [Tooltip("Camera distance multiplier for the SOI/system boundary (× body display radius). Moons hidden at System tier.")]
        public float soiLodMultiplier = 100f;

        [Header("Size Exaggeration")]
        [Tooltip("Minimum screen fraction for bodies at System tier. Higher → larger minimum size.")]
        public float systemFraction = 0.09f;

        [Tooltip("Maximum exaggeration multiplier at System tier (capped, preserves small-body ratios).")]
        public float systemMaxMultiplier = 450f;

        [Tooltip("Camera orbit metres beyond which body world-size stops growing. " +
                 "2e11 m is a bit past the outer system so full-system view sits on the plateau.")]
        public double exaggerationStopOrbitMetres = 2e11;

        [Tooltip("At the cap, screen fraction is this times the near fraction. " +
                 "1 = constant size on screen until the stop; 0.4 = slowly shrinks while zooming out.")]
        [Range(0.15f, 1f)]
        public float exaggerationFarScreenScale = 0.4f;

        /// <summary>Display-unit cap at the current Factor.</summary>
        public float ExaggerationCapDisplay =>
            (float)(exaggerationStopOrbitMetres * WorldScale.Factor);

        [Tooltip("Minimum screen fraction for bodies at SOI tier.")]
        public float soiFraction = 0.04f;

        [Tooltip("Maximum exaggeration multiplier at SOI tier.")]
        public float soiMaxMultiplier = 140f;

        // Boundary blending zone (fraction of threshold range).
        [Tooltip("Blending margin near tier boundaries (as fraction of the boundary distance).")]
        public float tierBlendMargin = 0.2f;

        [Header("Elevation Maps")]
        [Tooltip("Exaggeration on the height-derived normal perturbation. 1 = the slope the derived " +
                 "scale gives with no artistic multiplier. Read when a body's material is created; " +
                 "tune _HeightGradientScale on the material directly to iterate at runtime.")]
        public float heightGradientExaggeration = 1f;

        [Tooltip("Quads per cube-face edge on the generated quadsphere, for bodies that have an " +
                 "elevation map. Quadsphere shares no vertices, so the count is 6 × N² × 2 × 3 — " +
                 "36,864 at the default, 147,456 at 64. Higher looks better up close and costs " +
                 "more both to generate (once, per body) and to render (every frame). A tuning " +
                 "choice of this project's own, not a decoded value.")]
        public int quadsphereSubdivisions = 32;

        [Tooltip("Exaggeration on real vertex displacement of the generated quadsphere — the " +
                 "geometric counterpart of heightGradientExaggeration above. 1 = plan 006 §4's " +
                 "elevation formula unmodified. Read once when the body's mesh is built, so " +
                 "changing it at runtime does nothing until that body is recreated. A tuning " +
                 "choice of this project's own, not a decoded value.")]
        public float heightDisplacementExaggeration = 1f;

        [Tooltip("Camera distance, as a multiplier of the body's TRUE (non-exaggerated) display " +
                 "radius — same convention as closeLodMultiplier above — below which the focused " +
                 "body swaps from Unity's primitive sphere to the generated, vertex-displaced " +
                 "quadsphere (plan 006 Milestone 2). Only ever applies to the currently-focused " +
                 "body: cameraDistance is only meaningful relative to whatever the camera orbits, " +
                 "so a non-focused body — however close it happens to be — stays a primitive " +
                 "sphere. The quadsphere mesh is generated lazily on first approach, not at body " +
                 "creation, specifically so ten elevation-bearing bodies don't all pay the " +
                 "generation cost simultaneously at scene start.")]
        public float heightmapDistanceMultiplier = 5f;

        [Tooltip("Hide non-attractor bodies whose display offset exceeds this (plan 013). " +
                 "The focused body's attractor is never culled.")]
        public float spanCullDisplayUnits = 400000f;

        /// <summary>Current LOD tier (debug/inspection — renderers compute independently).</summary>
        public BodyLodTier CurrentLodTier { get; private set; } = BodyLodTier.System;

        /// <summary>Live body GameObject, if this renderer has created one for <paramref name="bodyId"/>.</summary>
        public bool TryGetBodyTransform(int bodyId, out Transform bodyTransform)
        {
            bodyTransform = null;
            if (!_bodies.TryGetValue(bodyId, out var display) || display == null || display.GameObject == null)
                return false;
            // Landed objects ride the spinning mesh, not the Kepler anchor.
            bodyTransform = display.Spin != null ? display.Spin : display.GameObject.transform;
            return true;
        }

        /// <summary>
        /// Body-fixed sim metres → local point on the body's mesh (unit sphere of radius 0.5,
        /// then scaled by the body's display scale). A child at this local point rides the
        /// mesh rotation, so landed objects stay on the same texel.
        /// </summary>
        public static Vector3 BodyFixedToMeshLocal(Vec3 bodyFixed, double equatorialRadiusMetres)
        {
            var unity = new Vector3((float)bodyFixed.X, (float)bodyFixed.Z, (float)bodyFixed.Y);
            if (equatorialRadiusMetres <= 0 || unity.sqrMagnitude < 1e-20f)
                return Vector3.zero;
            return unity.normalized * 0.5f * (float)(bodyFixed.Magnitude / equatorialRadiusMetres);
        }

        /// <summary>
        /// Place <paramref name="target"/> on the body's mesh at a body-fixed point.
        /// Position and "up" come from the body transform so landed objects co-rotate
        /// with the terrain. Returns false if that body is not being rendered yet.
        /// </summary>
        public bool TryPlaceOnBody(int bodyId, Vec3 bodyFixed, double equatorialRadiusMetres,
            Transform target, bool orientToSurface)
        {
            if (target == null || !TryGetBodyTransform(bodyId, out var bodyT))
                return false;
            var local = BodyFixedToMeshLocal(bodyFixed, equatorialRadiusMetres);
            var world = bodyT.TransformPoint(local);
            if (target.parent != null)
                target.localPosition = target.parent.InverseTransformPoint(world);
            else
                target.position = world;

            if (!orientToSurface)
                return true;

            var radial = local.sqrMagnitude > 1e-12f
                ? bodyT.TransformDirection(local.normalized)
                : bodyT.up;
            var tangent = Vector3.Cross(radial, bodyT.right);
            if (tangent.sqrMagnitude < 1e-8f)
                tangent = Vector3.Cross(radial, bodyT.forward);
            target.rotation = Quaternion.LookRotation(tangent.normalized, radial);
            return true;
        }

        /// <summary>Attach a transform to this session's launch pad on the rendered body.</summary>
        public bool TryPlaceOnSessionPad(DemoFreePlaySession session, Transform target, bool orientToSurface)
        {
            if (session == null || session.World == null)
                return false;
            double radius = 0;
            foreach (var b in session.World.Bodies)
            {
                if (b.Id != session.PadBodyId) continue;
                radius = b.EquatorialRadius ?? 0;
                break;
            }
            if (radius <= 0)
                return false;
            return TryPlaceOnBody(
                session.PadBodyId, session.PadBodyFixedPosition, radius, target, orientToSurface);
        }

        private float _previousDistance = -1f;
        private int _previousFocusBodyId = -2;

        #region Body colour palette

        /// <summary>
        /// Interim flat albedo shown while a body's quadsphere is active (plan 006 Milestone 2),
        /// in place of the diffuse texture — see UpdateQuadsphereMesh's remarks. A placeholder
        /// pending a biome-colouring shader, not a per-body colour choice, so it's one constant
        /// rather than an entry in <see cref="BodyColors"/>.
        /// </summary>
        private static readonly Color QuadsphereInterimColor = new Color(0.8f, 0.8f, 0.8f);

        /// <summary>Distinct flat colours for every known body, keyed by body ID.</summary>
        private static readonly Dictionary<int, Color> BodyColors = new()
        {
            { 1, new Color(1f, 0.85f, 0.4f) },     // Sun — warm yellow
            { 2, new Color(0.55f, 0.47f, 0.35f) }, // Moho — dark tan
            { 3, new Color(0.67f, 0.36f, 0.82f) }, // Eve — purple
            { 4, new Color(0.63f, 0.50f, 0.44f) }, // Gilly — grey-brown
            { 5, new Color(0.27f, 0.53f, 0.80f) }, // Kerbin — blue-green
            { 6, new Color(0.69f, 0.69f, 0.69f) }, // Mun — light grey
            { 7, new Color(0.88f, 0.91f, 0.94f) }, // Minmus — ice white
            { 8, new Color(0.80f, 0.40f, 0.27f) }, // Duna — rust red
            { 9, new Color(0.56f, 0.44f, 0.38f) }, // Ike — dark brown
            {10, new Color(0.63f, 0.63f, 0.56f) }, // Dres — olive grey
            {11, new Color(0.53f, 0.67f, 0.27f) }, // Jool — olive green
            {12, new Color(0.33f, 0.53f, 0.73f) }, // Laythe — ocean blue
            {13, new Color(0.78f, 0.85f, 0.91f) }, // Vall — ice blue
            {14, new Color(0.75f, 0.66f, 0.53f) }, // Tylo — tan
            {15, new Color(0.44f, 0.38f, 0.31f) }, // Bop — dark grey
            {16, new Color(0.82f, 0.78f, 0.63f) }, // Pol — pale yellow
            {17, new Color(0.85f, 0.82f, 0.75f) }, // Eeloo — pale cream
        };

        /// <summary>
        /// Bodies eligible for elevation-driven terrain ramp colouring (plan 009 Solution A).
        /// The ramp reads per-vertex elevation from the quadsphere mesh's second UV channel and
        /// blends between shore/lowland/highland/snow tints based on metre-valued thresholds,
        /// replacing the interim flat grey that other elevation-bearing bodies keep. Kerbin only
        /// for this first pass — extending to Eve and Laythe (also ocean-bearing per plan 006
        /// Future Enhancement 5) is a future enhancement, scoped separately to avoid tuning multiple
        /// bodies' ramps simultaneously. The set-based structure matches BodyColors/BodyMapNames/
        /// BodyTextureNames and makes adding new bodies trivial (one-line change, no rewrite).
        /// </summary>
        private static readonly HashSet<int> TerrainColorBodies = new() { 5 }; // Kerbin only

        /// <summary>
        /// Bodies that show a child water sphere at sea level (plan 009 Solution B). Created
        /// lazily on first approach, parented under the body's transform, scaled to 0.998f to avoid
        /// z-fighting against terrain vertices exactly on the sea-level radius, and shown/hidden
        /// in lockstep with the quadsphere itself (only at Close tier, where real terrain exists).
        /// The water sphere uses the "Periapsis/Water" shader — an original, procedurally-rippled,
        /// fresnel-tinted surface with no texture sampling (no real ocean texture exists to sample,
        /// and none would be redistributed if it did). Kerbin only for this first pass, following
        /// the same scope decision as TerrainColorBodies.
        /// </summary>
        private static readonly HashSet<int> OceanBodies = new() { 5 }; // Kerbin only

        #endregion

        #region Pure functions

        /// <summary>
        /// Compute exaggerated display radius using power-law interpolation between
        /// trueDisplayRadius and targetMinRadius. Smaller bodies get relatively more
        /// exaggeration while larger bodies stay closer to true scale. This preserves
        /// planet-vs-moon ratios that a simple linear clamp would destroy.
        /// At <paramref name="maxDistance"/> or beyond, body world-sizes are capped.
        /// Screen fraction eases from <paramref name="fraction"/> down to
        /// <paramref name="fraction"/> × <paramref name="farScreenScale"/> so discs
        /// get a little smaller while zooming out, instead of holding then dropping.
        /// </summary>
        public static float ComputeExaggeratedRadius(
            float trueDisplayRadius,
            float cameraDistance,
            float fraction,
            float maxPower,
            float maxDistance,
            float extraSizeMultiplier = 1f,
            float farScreenScale = 0.4f)
        {
            var cap = maxDistance > 0f ? maxDistance : float.MaxValue;
            var effectiveDistance = Mathf.Min(cameraDistance, cap);

            var adjustedTrueR = trueDisplayRadius * extraSizeMultiplier;
            var frac = TaperedScreenFraction(
                fraction, farScreenScale, effectiveDistance, cap, adjustedTrueR);
            var targetMinRadius = effectiveDistance * frac;

            if (targetMinRadius <= adjustedTrueR)
                return adjustedTrueR;

            // Interpolate using sqrt: sqrt(trueR/maxR) maps [0,max] → [0,1],
            // then invert via pow(power, ...) to map back to radius space.
            // Larger bodies get less relative exaggeration, preserving ordering.
            var sqrtBase = Mathf.Sqrt(maxPower);  // √(maxPower)
            var norm = Mathf.Sqrt(Mathf.Max(0f, adjustedTrueR / maxPower));
            var invNorm = Mathf.Pow(sqrtBase, 1.0f - norm);
            var result = Mathf.Min(targetMinRadius, maxPower * invNorm);

            return Mathf.Max(result, adjustedTrueR);
        }

        /// <summary>
        /// Log-lerp screen fraction from <paramref name="nearFraction"/> at the
        /// true-scale crossover down to <paramref name="nearFraction"/> × farScale
        /// at the world-size cap.
        /// </summary>
        static float TaperedScreenFraction(
            float nearFraction,
            float farScale,
            float distance,
            float cap,
            float trueRadius)
        {
            if (nearFraction <= 0f || distance <= 0f)
                return nearFraction;

            var end = Mathf.Clamp(farScale, 0.15f, 1f);
            if (end >= 0.999f || cap >= float.MaxValue * 0.5f)
                return nearFraction;

            var d0 = trueRadius / nearFraction;
            if (d0 < 1e-8f)
                d0 = 1e-8f;
            if (cap <= d0 * 1.01f)
                return nearFraction;

            var t = Mathf.Log(Mathf.Max(distance, d0) / d0) / Mathf.Log(cap / d0);
            t = Mathf.Clamp01(t);
            return Mathf.Lerp(nearFraction, nearFraction * end, t);
        }

        /// <summary>
        /// Get the distinct flat colour for a body by ID. Falls back to white for unknown IDs.
        /// </summary>
        public static Color GetBodyColor(int bodyId)
        {
            if (BodyColors.TryGetValue(bodyId, out var color))
                return color;
            return Color.white;
        }

        #endregion

        /// <summary>Returns true if this body orbits a planet (not the Sun).</summary>
        private bool IsMoon(int bodyId)
        {
            if (_host?.Session?.World == null) return false;
            foreach (var b in _host.Session.World.Bodies)
            {
                if (b.Id == bodyId && b.ParentId.HasValue)
                {
                    // A body is a moon only if its parent is NOT the Sun (body 1).
                    // Planets orbit the Sun; moons orbit planets.
                    return b.ParentId.Value != 1;
                }
            }
            return false;
        }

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
            if (_sunLight != null)
            {
                _sunLight.type = LightType.Directional;
                _sunLight.intensity = 1.0f;
            }
            _camera = GetComponent<SolarSystemCamera>();
        }

        /// <summary>
        /// Map body IDs to candidate texture names (diffuse + normal map) in the reference install.
        /// Keys are integer IDs from <see cref="StockBodyConfigGenerator.BodyIdByName"/>.
        /// Normal map names from docs/14 §7.12 — the second scaled-space texture per body.
        /// Bodies without a normal map (Sun, Ike) have an empty normal array.
        /// </summary>
        internal static readonly Dictionary<int, (string[] diffuse, string[] normal)> BodyTextureNames = new()
        {
            // The star (id=1) — no surface texture, keep procedural
            // Inner planets
            { 2, (new[] { "moho01" },          new[] { "moho02" }) },
            { 3, (new[] { "Eve2_00" },         new[] { "Eve2_01" }) },
            { 4, (new[] { "evemoon100" },      new[] { "evemoon101" }) },
            // Home body system
            { 5, (new[] { "KerbinScaledSpace300" }, new[] { "KerbinScaledSpace301" }) },
            { 6, (new[] { "NewMunSurfaceMapDiffuse" }, System.Array.Empty<string>()) },
            { 7, (new[] { "NewMunSurfaceMap00" }, new[] { "NormalMap" }) },
            // Outer planets
            { 8, (new[] { "Duna [Albedo]" },   new[] { "Duna5_01" }) },
            { 9, (new[] { "desertplanetmoon00" }, System.Array.Empty<string>()) },
            { 10, (new[] { "dwarfplanet100" }, new[] { "dwarfplanet101" }) },
            { 11, (new[] { "CloudPattern_low" }, new[] { "CloudPattern_NRM" }) },
            // Gas giant's moons
            { 12, (new[] { "newoceanmoon00" }, new[] { "newoceanmoon01" }) },
            { 13, (new[] { "gp1icemoon00" },   new[] { "gp1icemoon01" }) },
            { 14, (new[] { "rockyMoon00" },    new[] { "rockyMoon01" }) },
            { 15, (new[] { "gp1minormoon100" }, new[] { "gp1minormoon101" }) },
            { 16, (new[] { "gp1minormoon200" }, new[] { "gp1minormoon201" }) },
            { 17, (new[] { "snowydwarfplanet00" }, new[] { "snowydwarfplanet01" }) },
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
                    BodyHeightMapLoader.EnsureCatalog(contentService.Roots.InstallRoot);
                }
            }

            var frame = _host.LastFrame;
            if (frame == null) return;

            var world = _host.Session.World;
            var origin = frame.CameraOriginInertial;
            var displayPositions = new Dictionary<int, Vector3>();

            // LOD tier computation.
            var camera = GetComponent<SolarSystemCamera>();
            var focusBodyId = camera != null ? camera.LodFocusBodyId : -1;
            var cameraDistance = camera != null ? camera.distance : float.MaxValue;
            var bodyDisplayRadius = camera != null ? camera.FocusedBodyDisplayRadius : 0f;

            // Craft focus no longer pins SOI: system zoom must be able to hide
            // moons (and planet-orbiting crafts). Attractor still uses true
            // scale in UpdateBody so a low orbit is not swallowed.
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
            var bodyStats = new Dictionary<int, (string name, float trueR, float extR, float lodBlend)>();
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

                UpdateBody(display, body, displayPos, tier, isMoonOfFocused, cameraDistance, bodyStats);
            }

            // Feed debug overlay per-body LOD stats.
            if (debugOverlay != null && bodyStats.Count > 0)
                debugOverlay.UpdateBodyLodStats(bodyStats);

            UpdateSunLightDirection(displayPositions, focusBodyId);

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

            // Every body starts as Unity's primitive sphere — including bodies that have an
            // elevation binding. The generated, vertex-displaced quadsphere (plan 006 Milestone 2)
            // is swapped in later, lazily, only once the camera actually approaches the focused
            // body within heightmapDistanceMultiplier (see UpdateBody) — not built here at
            // creation time. That's deliberate: building all ten elevation-bearing bodies' meshes
            // simultaneously at scene start was a known cost of the eager approach this replaces.
            var bodyName = !string.IsNullOrEmpty(body.Name) ? body.Name : $"Body_{body.Id}" + (isRoot ? "_Sun" : "");
            var anchor = new GameObject(bodyName);
            anchor.transform.SetParent(transform, false);

            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = "Spin";
            go.transform.SetParent(anchor.transform, false);
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;

            // Marks this sphere double-click-focusable (SolarSystemCamera finds it by
            // screen-space position, not a collider — see FocusTarget).
            FocusTarget.EnsureOn(anchor, body.Id);

            // Material: Sun uses unlit shader to stay fully bright; planets use BodyLOD shader.
            Material mat;
            if (isRoot)
            {
                // Sun: unlit so it's always fully bright regardless of light direction
                var unlitShader = Shader.Find("Unlit/Texture");
                mat = new Material(unlitShader ?? Shader.Find("Standard"));
                ApplyTextures(mat, body.Id, isSun: true);
                mat.color = GetBodyColor(body.Id);
            }
            else
            {
                // Planets/moons: BodyLOD shader handles textured ↔ flat-color blend
                Shader bodyLodShader = Shader.Find("Periapsis/BodyLOD");
                mat = new Material(bodyLodShader ?? Shader.Find("Standard"));
                ApplyTextures(mat, body.Id, isSun: false);
                // Elevation map is planets/moons only — the Sun has no `_Height` binding and uses
                // the unlit shader above, which has no _HeightMap property to set.
                ApplyHeightMap(mat, body.Id, body.RadiusMetres);
                mat.SetColor("_FlatColor", GetBodyColor(body.Id));
                mat.SetFloat("_LodBlend", 0f); // Start fully textured
            }

            var renderer = go.GetComponent<Renderer>();
            if (renderer != null)
                renderer.material = mat;

            var meshFilter = go.GetComponent<MeshFilter>();
            var primitiveMesh = meshFilter != null ? meshFilter.sharedMesh : null;

            // Whether this body is even eligible for a quadsphere swap (plan 006 Milestone 2) —
            // checked once here rather than every frame in UpdateBody. The Sun is never eligible
            // (no `_Height` binding, and it uses the unlit shader above, not BodyLOD).
            var hasElevationBinding = !isRoot &&
                Periapsis.Data.Scene.BodyElevationSampler.BodyMapNames.ContainsKey(body.Id);

            return new BodyDisplay(anchor, go.transform, mat, meshFilter, primitiveMesh, hasElevationBinding);
        }

        /// <summary>
        /// Generate an elevation-displaced quadsphere mesh for one body (plan 006 Milestone 2).
        /// Returns null when the mesh cannot be built (catalogue not loaded yet, no binding
        /// resolved, or an invalid subdivision count) — every caller must keep using the body's
        /// existing primitive-sphere mesh in that case, so a body never ends up without *some*
        /// renderable geometry.
        ///
        /// Built at radius 0.5 to match the primitive sphere's own convention, since
        /// <see cref="UpdateBody"/> sets <c>localScale = exaggeratedRadius × 2</c> regardless of
        /// which mesh is currently assigned. That uniform scale carries the baked-in displacement
        /// with it, so relief grows and shrinks with the body's *displayed* size rather than
        /// staying pinned to its true physical size.
        ///
        /// Called lazily from <see cref="UpdateBody"/> on first approach, not from
        /// <see cref="CreateBody"/> — generating all ten elevation-bearing bodies' meshes
        /// simultaneously at scene start, before any of them might even be visited, was the
        /// reason this moved. It is still synchronous on the main thread, so the first approach to
        /// each body will show up as a (now isolated, one-body) frame hitch; moving generation off
        /// the main thread entirely is named in plan 006's own Milestone 3 description ("per-patch
        /// mesh generation off the main thread") and belongs there, alongside the camera-driven LOD
        /// that makes it necessary rather than merely tidy.
        /// </summary>
        private Mesh TryGenerateQuadsphereMesh(RenderBodySnapshot body)
        {
            // Quadsphere.Generate throws below 1. This is an inspector-editable field, so guard
            // rather than let a stray 0 turn into an exception.
            if (quadsphereSubdivisions < 1)
                return null;

            var sampler = BodyHeightMapLoader.GetElevationSampler();
            if (sampler == null)
                return null;

            var meshData = Periapsis.Data.Geometry.Quadsphere.Generate(
                quadsphereSubdivisions,
                baseRadius: 0.5,
                elevationMetresSampler: (lat, lon) =>
                    sampler.TryGetElevationMetres(body.Id, lat, lon, out var elevation) ? elevation : 0.0,
                trueBodyRadiusMetres: body.RadiusMetres,
                displacementScale: heightDisplacementExaggeration);

            return QuadsphereMeshBuilder.Build(meshData);
        }

        /// <summary>
        /// Try to apply real textures (diffuse + normal map) from the reference install;
        /// fall back to procedural for the diffuse if no real match is found.
        /// </summary>
        private void ApplyTextures(Material mat, int bodyId, bool isSun)
        {
            if (!isSun && BodyTextureNames.TryGetValue(bodyId, out var entry))
            {
                var diffuse = BodyTextureLoader.TryLoadFirst(entry.diffuse);
                if (diffuse != null)
                    mat.SetTexture("_MainTex", diffuse);

                if (entry.normal.Length > 0)
                {
                    var normal = BodyTextureLoader.TryLoadFirst(entry.normal);
                    if (normal != null)
                    {
                        mat.SetTexture("_BumpMap", normal);
                        mat.SetFloat("_NormalStrength", 1f);
                    }
                }

                if (diffuse != null)
                    return;
            }

            // Fall back to procedural diffuse (no procedural normal map).
            ApplyProceduralTexture(mat, bodyId, isSun);
        }

        /// <summary>
        /// Bind the body's elevation map (docs/14 §7.14.5, plan 006 M1) to the BodyLOD material and
        /// set the derived gradient scale. Bodies with no `_Height` binding — Gilly, Minmus, Ike,
        /// Bop, Pol, Jool, the Sun — set nothing at all, leaving `_HeightMap` at its "black" default
        /// and `_HeightGradientScale` at 0, so they render exactly as they did before this shading
        /// path existed. Shading only; no geometry change (that is plan 006 Milestone 2).
        /// </summary>
        private void ApplyHeightMap(Material mat, int bodyId, float bodyRadiusMetres)
        {
            // Reuses the sim-facing sampler's table rather than declaring a second copy that could
            // drift out of sync — it is keyed by the map's *inner* name, which is the one that
            // matters (Duna's m_Name and inner name disagree; docs/14 §7.13.2).
            if (!Periapsis.Data.Scene.BodyElevationSampler.BodyMapNames.TryGetValue(bodyId, out var mapNames))
                return;
            if (mapNames == null || mapNames.Length == 0)
                return;

            // Deliberate M1 simplification, not an oversight: only the first map is bound. Vall
            // (body 13) carries two `_Height` instances at two resolutions and plan 006 §4 treats
            // elevation as a sum over instances, but summing several textures in-shader is deferred
            // along with the rest of multi-instance compositing. Vall therefore renders with
            // `icemoon_mountains` alone and without the `genericoffset` term.
            var loaded = BodyHeightMapLoader.TryLoad(mapNames[0]);
            if (loaded == null || loaded.Texture == null)
                return;

            mat.SetTexture("_HeightMap", loaded.Texture);
            mat.SetFloat("_HeightGradientScale",
                ComputeHeightGradientScale(loaded.A, loaded.Texture.width, bodyRadiusMetres,
                    heightGradientExaggeration));
        }

        /// <summary>
        /// Derive BodyLOD's `_HeightGradientScale` — the factor that turns the shader's central
        /// difference of two normalized texels into a surface slope.
        ///
        /// The shader samples one texel either side, so its difference spans 2 texels. Under plan
        /// 006 §4's independently-designed formula (elevation = texel/255 × A + B) that difference
        /// is <c>Δtexel × A</c> metres of elevation; note B is a constant offset and cancels out of
        /// any difference, which is why it plays no part here. The horizontal distance those 2
        /// texels cover on an equirectangular map at the equator is <c>2 × 2πR / width</c> metres,
        /// so slope = <c>Δtexel × A × width / (4πR)</c> — hence the expression below.
        ///
        /// Two things worth stating plainly rather than leaving implicit:
        ///
        /// 1. The result is dimensionless (metres over metres) and therefore does **not** involve
        ///    the body's display radius, even though the sphere is drawn at
        ///    DisplayScale.ComputeDisplayRadius(r) and exaggerated beyond that. Uniformly scaling a
        ///    mesh does not change its normals, so folding a display-space factor in here would make
        ///    relief depend on WorldScale.Factor and on the LOD exaggeration, which would be wrong.
        ///    Display scale re-enters only for real vertex displacement (Milestone 2).
        /// 2. All eleven elevation maps are 2:1 (width == 2 × height), so one scalar serves both
        ///    axes: 2πR/width == πR/height. A non-2:1 map would need separate U and V factors.
        ///
        /// This is an engineering choice built on plan 006 §4's own independently-designed formula,
        /// not a decoded constant, and it inherits that formula's known undershoot. The
        /// <see cref="heightGradientExaggeration"/> multiplier exists because of it; the derived
        /// value is what you get at 1.0. Longitudinal texel spacing also shrinks by cos(latitude),
        /// which this ignores — gradients read progressively steeper toward the poles.
        /// </summary>
        public static float ComputeHeightGradientScale(double a, int mapWidth, float bodyRadiusMetres,
            float exaggeration = 1f)
        {
            if (mapWidth <= 0 || !float.IsFinite(bodyRadiusMetres) || bodyRadiusMetres <= 0f)
                return 0f;

            var slopePerUnitTexel = a * mapWidth / (4.0 * Mathf.PI * bodyRadiusMetres);
            return (float)(slopePerUnitTexel * exaggeration);
        }

        private void UpdateBody(BodyDisplay display, RenderBodySnapshot body, Vector3 displayPosition,
            BodyLodTier tier, bool isMoonOfFocused, float cameraDistance,
            Dictionary<int, (string name, float trueR, float extR, float lodBlend)> stats)
        {
            var go = display.GameObject;
            if (go == null) return;

            go.transform.localPosition = displayPosition;
            // Kepler anchor stays unrotated so the sphere centre cannot walk off
            // the orbit line. Sidereal spin lives on the child (display.Spin).
            go.transform.localRotation = Quaternion.identity;

            // Visibility: hide distant moons in system view. While a craft is focused,
            // always show moons of its attractor (camera.distance is to the craft, so
            // the 120-unit test would hide Mun as soon as you zoom out a little).
            var isAnyMoon = IsMoon(body.Id);
            var craftFocus = _camera != null && _camera.HasCraftFocus;
            var attractorId = _camera != null ? _camera.LodFocusBodyId : -1;
            var moonOfCraftAttractor = craftFocus && attractorId >= 0 && IsMoonOf(body.Id, attractorId, _host.Session.World);
            var isAttractor = attractorId >= 0 && body.Id == attractorId;
            var farClip = _camera != null && _camera.UnityCamera != null
                ? _camera.UnityCamera.farClipPlane
                : spanCullDisplayUnits;
            var spanBudget = Mathf.Max(spanCullDisplayUnits, farClip);
            var beyondSpan = !isAttractor
                && spanBudget > 0f
                && displayPosition.magnitude > spanBudget;
            var moonHideDistance = DisplayScale.ScaleLegacyDisplay(120f);
            bool visible;
            if (beyondSpan)
                visible = false;
            else if (isAnyMoon && (tier == BodyLodTier.System
                    || (cameraDistance > moonHideDistance && !moonOfCraftAttractor)))
                visible = false;
            else
                visible = true;

            go.SetActive(visible);
            if (!visible) return;

            // Scale: compute exaggerated radius based on tier parameters.
            var r = body.RadiusMetres;
            if (float.IsFinite(r) && r > 0)
            {
                var trueDisplayRadius = DisplayScale.ComputeDisplayRadius(r);
                // True scale only while the camera is inside ~2 radii — otherwise a
                // 200 km orbit sits inside the mesh. Once zoomed out, exaggerate
                // the attractor like any other body so map/system view stays readable.
                var sizeTier = (_camera != null && _camera.HasCraftFocus &&
                                body.Id == _camera.LodFocusBodyId &&
                                cameraDistance < trueDisplayRadius * 2f)
                    ? BodyLodTier.Close
                    : tier;
                var effectiveFrac = GetEffectiveFraction(sizeTier, isMoonOfFocused);
                var effectiveMult = GetEffectiveMaxMultiplier(sizeTier);
                var moonSizeFactor = IsMoon(body.Id) ? 0.5f : 1f;
                var exaggeratedRadius = ComputeExaggeratedRadius(
                    trueDisplayRadius, cameraDistance,
                    effectiveFrac, effectiveMult, ExaggerationCapDisplay, moonSizeFactor,
                    exaggerationFarScreenScale);

                // Apply moon reduction AFTER power-law to guarantee moons stay half size.
                if (moonSizeFactor < 1f)
                    exaggeratedRadius *= moonSizeFactor;

                var visual = display.Spin != null ? display.Spin : go.transform;
                visual.localScale = Vector3.one * exaggeratedRadius * 2f;
                visual.localRotation = Quaternion.Euler(0, body.RotationAngle * Mathf.Rad2Deg, 0);

                // Set _LodBlend: 0 = fully textured, 1 = fully flat.
                // Blend starts at trueRadius and completes at 2 × trueRadius.
                var lodBlend = trueDisplayRadius > 0f
                    ? Mathf.InverseLerp(trueDisplayRadius, trueDisplayRadius * 2f, exaggeratedRadius)
                    : 0f;
                display.Material.SetFloat("_LodBlend", lodBlend);

                // Collect per-body stats for DebugOverlay.
                if (stats != null)
                    stats[body.Id] = (body.Name ?? $"#{body.Id}", trueDisplayRadius, exaggeratedRadius, lodBlend);

                UpdateQuadsphereMesh(display, body, trueDisplayRadius, cameraDistance);
            }
        }

        /// <summary>
        /// Swap between the body's primitive-sphere mesh and its generated quadsphere (plan 006
        /// Milestone 2), based on distance from the camera to the *focused* body specifically —
        /// <paramref name="cameraDistance"/> (camera.distance) is only meaningful relative to
        /// whatever the camera currently orbits, so a non-focused body never shows terrain no
        /// matter how close it happens to sit, and this is a no-op entirely for bodies with no
        /// elevation binding. The mesh is generated on the first frame it's actually wanted, not
        /// before — see <see cref="TryGenerateQuadsphereMesh"/>'s remarks on why generation moved
        /// here from body creation.
        /// </summary>
        private void UpdateQuadsphereMesh(BodyDisplay display, RenderBodySnapshot body,
            float trueDisplayRadius, float cameraDistance)
        {
            if (!display.HasElevationBinding || display.MeshFilter == null || trueDisplayRadius <= 0f)
                return;

            // Body Tab-focus, or the attractor of a focused craft (200 km LEO is
            // Close-range — scaled-space textures look unlit next to a correctly
            // shaded Mun). LodFocusBodyId is that attractor while HasCraftFocus.
            var isFocused = _camera != null &&
                (_camera.focusBodyId == body.Id ||
                 (_camera.HasCraftFocus && _camera.LodFocusBodyId == body.Id));
            var wantQuadsphere = isFocused && cameraDistance < heightmapDistanceMultiplier * trueDisplayRadius;

            // Regenerate if quadsphereSubdivisions/heightDisplacementExaggeration changed since
            // the last (successful) generation — these are exactly the values worth live-tuning
            // while zoomed in on a body (e.g. cranking exaggeration to see whether real
            // displacement is visible at all, given plan 006 §4's known undershoot), and without
            // this they'd only take effect on the body's next re-creation (a Play-mode restart).
            var parametersChanged = display.QuadsphereMesh != null &&
                (display.QuadsphereGeneratedSubdivisions != quadsphereSubdivisions ||
                 display.QuadsphereGeneratedExaggeration != heightDisplacementExaggeration);

            // Single-attempt otherwise: a failed generation (or one attempted before the
            // elevation catalog had loaded) does not retry every frame the camera stays in range
            // with the SAME parameters — the same try-once-and-accept-the-result approach this
            // file already takes for the catalogue load itself (see LateUpdate's
            // _catalogInitialized guard). A parameter change is what re-opens that gate.
            if (wantQuadsphere && (parametersChanged ||
                (display.QuadsphereMesh == null && !display.QuadsphereGenerationAttempted)))
            {
                display.QuadsphereMesh = TryGenerateQuadsphereMesh(body);
                display.QuadsphereGenerationAttempted = true;
                display.QuadsphereGeneratedSubdivisions = quadsphereSubdivisions;
                display.QuadsphereGeneratedExaggeration = heightDisplacementExaggeration;
            }

            var showQuadsphere = wantQuadsphere && display.QuadsphereMesh != null;

            // Lazily create (and, on a live subdivision-count change, regenerate) the water sphere
            // for bodies in OceanBodies (plan 009 Solution B — corrected).
            //
            // Originally built from Unity's primitive sphere mesh (GameObject.CreatePrimitive),
            // which is a DIFFERENT, independently-triangulated approximation of a sphere than the
            // terrain's own cube-projected quadsphere (Quadsphere.Generate). At the default
            // subdivision count the two low-poly approximations don't share a common surface even
            // at nominally the "same" radius — their facets bow in/out of the true sphere
            // differently — so instead of a clean coastline the water showed through in an
            // unpredictable patchwork of unrelated facet-overlap regions, and had to be scaled up
            // to a full 1.0 (undershooting sea level everywhere) just to be visible at all.
            //
            // Fix: build the water surface from the EXACT SAME Quadsphere.Generate call the terrain
            // mesh uses — same subdivisions, same baseRadius, same face/vertex/triangle layout —
            // just with no elevation sampler, so every water vertex sits at exactly baseRadius and
            // lines up 1:1 with the terrain mesh's own vertex at the same (face, i, j). "Water shows
            // through" and "land occludes water" now follow the real elevation contour, because both
            // meshes share identical triangulation instead of being two unrelated approximations.
            if (OceanBodies.Contains(body.Id) && showQuadsphere)
            {
                var waterNeedsMesh = display.WaterSphere == null ||
                    display.WaterMeshGeneratedSubdivisions != quadsphereSubdivisions;

                if (waterNeedsMesh)
                {
                    var waterMeshData = Periapsis.Data.Geometry.Quadsphere.Generate(
                        quadsphereSubdivisions, baseRadius: 0.5);
                    var waterMesh = QuadsphereMeshBuilder.Build(waterMeshData);

                    if (waterMesh != null)
                    {
                        if (display.WaterSphere == null)
                        {
                            var waterSphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                            waterSphere.name = $"{body.Name ?? $"Body_{body.Id}"}_Water";
                            var waterParent = display.Spin != null ? display.Spin : display.GameObject.transform;
                            waterSphere.transform.SetParent(waterParent, worldPositionStays: false);
                            waterSphere.transform.localPosition = Vector3.zero;
                            // A tiny uniform inward bias — NOT a sea-depth value, just enough to
                            // keep the now topology-matched water mesh from exactly coinciding with
                            // terrain vertices at elevation == 0 and z-fighting there. Much smaller
                            // than the old 0.998 (which, against real elevation variation of only a
                            // few tenths of a percent of body radius, was large enough to sink the
                            // whole ocean below nearly all terrain) — now that topology matches,
                            // the only real z-fighting risk is the razor's-edge elevation==0 case,
                            // which needs only a small bias, not one comparable to actual sea depth.
                            waterSphere.transform.localScale = Vector3.one * 0.9999f;

                            // Remove the collider CreatePrimitive adds — water shouldn't be a
                            // physical obstacle.
                            var collider = waterSphere.GetComponent<Collider>();
                            if (collider != null)
                                Destroy(collider);

                            // Assign the water material with all shader properties at their
                            // starting values (plan 009 Solution B). Reasonable first-pass values;
                            // the shader's own defaults (Water.shader Properties block) are the
                            // fallback.
                            var waterMat = new Material(Shader.Find("Periapsis/Water"));
                            waterMat.SetColor("_ShallowColor", new Color(0.06f, 0.28f, 0.45f, 1f));
                            waterMat.SetColor("_FresnelColor", new Color(0.45f, 0.68f, 0.82f, 1f));
                            waterMat.SetFloat("_WaterAlpha", 0.65f);
                            waterMat.SetFloat("_FresnelPower", 3.0f);
                            waterMat.SetFloat("_RippleAmplitude", 0.06f);
                            waterMat.SetFloat("_RippleFrequency", 12.0f);
                            waterMat.SetFloat("_RippleSpeed", 0.6f);

                            var renderer = waterSphere.GetComponent<Renderer>();
                            if (renderer != null)
                                renderer.material = waterMat;

                            display.WaterSphere = waterSphere;
                        }

                        var waterMeshFilter = display.WaterSphere.GetComponent<MeshFilter>();
                        if (waterMeshFilter != null)
                            waterMeshFilter.sharedMesh = waterMesh;

                        display.WaterMeshGeneratedSubdivisions = quadsphereSubdivisions;
                    }
                }
            }

            // A regeneration (parametersChanged) needs the MeshFilter to point at the NEW mesh
            // object even when showQuadsphere's own true/false value hasn't changed — e.g. the
            // body was already showing its quadsphere, you tweak heightDisplacementExaggeration,
            // and it's still "showing the quadsphere" throughout, just a different mesh instance.
            // Checking only the show/hide *value* here would silently keep displaying the stale
            // mesh forever after a live parameter change.
            if (showQuadsphere == display.IsShowingQuadsphere && !parametersChanged)
                return;

            display.MeshFilter.sharedMesh = showQuadsphere ? display.QuadsphereMesh : display.PrimitiveMesh;

            // Material-mode (flat-grey vs textured) only needs redoing on an actual show/hide
            // transition, not on every regeneration — skip it when only parametersChanged fired.
            if (showQuadsphere == display.IsShowingQuadsphere)
                return;

            display.IsShowingQuadsphere = showQuadsphere;

            // Elevation-coloured terrain or interim flat-grey albedo while the quadsphere shows,
            // depending on whether this body is in TerrainColorBodies (plan 009 Solution A).
            // Bodies in that set show a per-vertex elevation ramp (shore/lowland/highland/snow);
            // bodies not in it keep the existing interim flat light-grey behaviour indefinitely.
            // The ramp reads per-vertex elevation from the mesh's second UV channel (populated by
            // QuadsphereMeshBuilder from the raw metres sampled during mesh generation) and blends
            // between ramp colours at metre-valued thresholds independent of heightDisplacementExaggeration,
            // so tuning exaggeration and ramp thresholds are decoupled.
            var isTerrainColorBody = TerrainColorBodies.Contains(body.Id);
            if (showQuadsphere)
            {
                if (isTerrainColorBody)
                {
                    // Elevation ramp path (plan 009 Solution A). Enable the TERRAIN_COLOR keyword
                    // instead of the interim flat-grey keyword, and set the ramp's four band tints
                    // and three band thresholds to reasonable starting values (tuned against the
                    // elevation range plan 006 §4 established for the home body: roughly -1,500 m
                    // to +3,500 m). These values are tunable from C# code at runtime without a
                    // shader edit, and they inherit the shader's own defaults as fallback.
                    display.Material.DisableKeyword("UNITY_PASS_BODYLOD_FLAT");
                    display.Material.EnableKeyword("TERRAIN_COLOR");
                    display.Material.SetColor("_ShoreColor", new Color(0.72f, 0.66f, 0.52f, 1f));
                    display.Material.SetColor("_LowlandColor", new Color(0.28f, 0.44f, 0.22f, 1f));
                    display.Material.SetColor("_HighlandColor", new Color(0.44f, 0.40f, 0.34f, 1f));
                    display.Material.SetColor("_SnowColor", new Color(0.94f, 0.95f, 0.96f, 1f));
                    display.Material.SetFloat("_LowlandHeight", 50f);
                    display.Material.SetFloat("_HighlandHeight", 800f);
                    display.Material.SetFloat("_SnowHeight", 2000f);
                }
                else
                {
                    // Interim flat-grey path for non-ramp bodies. Reuses the existing
                    // UNITY_PASS_BODYLOD_FLAT keyword/_ShowFlat toggle — deliberately, since that
                    // keyword only overrides the final albedo-output branch and leaves _LodBlend
                    // (hence normalInfluence, hence the height-gradient shading this is meant to
                    // show off) completely untouched. Forcing _LodBlend itself to 1 instead would
                    // have silently killed that shading along with the texture. This is explicitly
                    // a placeholder (matching the original comment that follows).
                    display.Material.DisableKeyword("TERRAIN_COLOR");
                    display.Material.EnableKeyword("UNITY_PASS_BODYLOD_FLAT");
                    display.Material.SetFloat("_ShowFlat", 1f);
                    display.Material.SetColor("_FlatColor", QuadsphereInterimColor);
                }
            }
            else
            {
                // Hide: always disable both the terrain-colour and interim-flat keywords, then
                // restore the flat body colour for the regular textured/flat-blended path. Unconditionally
                // disabling TERRAIN_COLOR here is safe even for bodies that never had it enabled
                // (harmless no-op).
                display.Material.DisableKeyword("TERRAIN_COLOR");
                display.Material.DisableKeyword("UNITY_PASS_BODYLOD_FLAT");
                display.Material.SetFloat("_ShowFlat", 0f);
                display.Material.SetColor("_FlatColor", GetBodyColor(body.Id));
            }

            // Water sphere visibility (plan 009 Solution B). Shown/hidden in lockstep with the
            // quadsphere itself (only at Close tier, where real terrain exists). Never destroyed/
            // recreated on toggle — only SetActive state changes. Bodies not in OceanBodies
            // never created a water sphere, so this is a harmless no-op for them.
            if (display.WaterSphere != null)
                display.WaterSphere.SetActive(showQuadsphere);
        }

        /// <summary>Get effective fraction parameter for the current tier with smooth interpolation.</summary>
        private float GetEffectiveFraction(BodyLodTier tier, bool isMoonOfFocused)
        {
            var val = tier switch
            {
                BodyLodTier.Close => 0f,
                BodyLodTier.Soi => soiFraction,
                BodyLodTier.System => systemFraction,
                _ => systemFraction
            };

            // Moons at SOI tier get slightly more exaggeration to stand out.
            if (isMoonOfFocused && tier == BodyLodTier.Soi)
                val *= 1.5f;

            // Blend between adjacent tiers when crossing boundaries.
            return BlendValue(val, GetPrevTierValue(tier, CurrentLodTier, isMoonOfFocused), tier);
        }

        /// <summary>Get effective max multiplier parameter for the current tier with smooth interpolation.</summary>
        private float GetEffectiveMaxMultiplier(BodyLodTier tier)
        {
            var val = tier switch
            {
                BodyLodTier.Close => 1f,
                BodyLodTier.Soi => soiMaxMultiplier,
                BodyLodTier.System => systemMaxMultiplier,
                _ => systemMaxMultiplier
            };

            return BlendValue(val, GetPrevTierValue(tier, CurrentLodTier, false), tier);
        }

        /// <summary>Pick the value to blend FROM based on the other tier.</summary>
        private float GetPrevTierValue(BodyLodTier primary, BodyLodTier prev, bool isMoon)
        {
            var p = primary != prev ? prev : FindAdjacentTier(primary);
            switch (p)
            {
                case BodyLodTier.Close: return 0f;
                case BodyLodTier.Soi: return (isMoon ? 1.5f : 1f) * soiFraction;
                default: return systemFraction;
            }
        }

        private static BodyLodTier FindAdjacentTier(BodyLodTier self)
        {
            return self switch { BodyLodTier.Close => BodyLodTier.Soi, BodyLodTier.System => BodyLodTier.Soi, _ => BodyLodTier.Close };
        }

        /// <summary>Interpolate tween-tier values near tier boundaries using a blending margin.</summary>
        private float BlendValue(float currentVal, float prevVal, BodyLodTier tier)
        {
            if (_previousDistance < 0f || CurrentLodTier == tier)
                return currentVal;

            var bodyRadius = _camera?.FocusedBodyDisplayRadius ?? 0f;
            if (bodyRadius <= 0f) return currentVal;

            var currDist = _camera?.distance ?? _previousDistance;
            float start, end;

            switch (tier)
            {
                case BodyLodTier.Close:
                    end = closeLodMultiplier * bodyRadius;
                    start = Mathf.Max(end * 0.8f, end * (1f - tierBlendMargin));
                    break;
                case BodyLodTier.Soi:
                    start = closeLodMultiplier * bodyRadius * (1f + tierBlendMargin);
                    end = soiLodMultiplier * bodyRadius * (1f - tierBlendMargin);
                    break;
                default: // System
                    start = soiLodMultiplier * bodyRadius * (1f + tierBlendMargin);
                    end = Mathf.Max(start * 1.05f, start + bodyRadius);
                    break;
            }

            if (end <= start) return currentVal;

            var t = Mathf.InverseLerp(start, end, currDist);
            return Mathf.Lerp(prevVal, currentVal, t);
        }

        // Cached camera reference to avoid repeated GetComponent calls.
        private SolarSystemCamera _camera;

        /// <summary>
        /// Points the scene's directional light so it shines from the Sun's rendered position
        /// toward Earth's. The light previously had a fixed rotation baked into the scene at
        /// creation time, unrelated to where the Sun actually is — Earth and the Moon were
        /// never really lit "by the sun." Anchored to Sun→Earth specifically rather than
        /// Sun→camera-origin, so it stays well-defined even when the camera is focused on the
        /// Sun itself (where the Sun's own display position is exactly the origin, and
        /// "direction to origin" would be a zero vector).
        /// </summary>
        private void UpdateSunLightDirection(Dictionary<int, Vector3> displayPositions, int focusBodyId)
        {
            if (_sunLight == null) return;

            // Get the sun's display position (body 1).
            if (!displayPositions.TryGetValue(1, out var sunPos))
                return;

            // Always aim from inertial Sun → target (Y↔Z). Display-space sun can sit
            // at 1e5 units or coincide with the focus and produced a dummy +Z light
            // that looked fine on a distant Mun and wrong on close Kerbin.
            if (!TryInertialSunDirection(out var sunToFocus))
            {
                var focusPos = Vector3.zero;
                if (_camera == null || !_camera.HasCraftFocus)
                {
                    if (focusBodyId >= 0 && displayPositions.TryGetValue(focusBodyId, out var bodyPos))
                        focusPos = bodyPos;
                }
                sunToFocus = focusPos - sunPos;
                if (sunToFocus.sqrMagnitude < 1e-6f)
                {
                    _sunLight.transform.rotation = Quaternion.LookRotation(Vector3.forward);
                    return;
                }
            }

            _sunLight.transform.rotation = Quaternion.LookRotation(sunToFocus.normalized);
        }

        /// <summary>
        /// Sun → craft/body in Unity axes from inertial positions (Y↔Z). Used when
        /// display-space Sun and target coincide or the Sun mesh is missing.
        /// </summary>
        bool TryInertialSunDirection(out Vector3 sunToTargetUnity)
        {
            sunToTargetUnity = Vector3.zero;
            var world = _host?.Session?.World;
            if (world == null || !world.BodyPositions.TryGetValue(1, out var sun))
                return false;

            var target = _camera != null ? _camera.CameraOriginInertial : default;
            if (_camera != null && !_camera.HasCraftFocus && _camera.LodFocusBodyId >= 0)
                world.BodyPositions.TryGetValue(_camera.LodFocusBodyId, out target);

            var d = target - sun;
            if (d.SqrMagnitude < 1e-20)
                return false;

            sunToTargetUnity = new Vector3((float)d.X, (float)d.Z, (float)d.Y);
            return sunToTargetUnity.sqrMagnitude > 1e-12f;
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
                // Eve-like: deep purple/magenta.
                baseColor = new Color(0.6f, 0.6f, 0.6f);
                patchColor = new Color(0.35f, 0.35f, 0.38f);
            }
            else if (bodyId == 7)
            {
                // Minmus: mint-green surface.
                baseColor = new Color(0.55f, 0.78f, 0.65f);
                patchColor = new Color(0.4f, 0.65f, 0.5f);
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
            public BodyDisplay(GameObject gameObject, Transform spin, Material material, MeshFilter meshFilter,
                Mesh primitiveMesh, bool hasElevationBinding)
            {
                GameObject = gameObject;
                Spin = spin;
                Material = material;
                MeshFilter = meshFilter;
                PrimitiveMesh = primitiveMesh;
                HasElevationBinding = hasElevationBinding;
            }

            public GameObject GameObject { get; }

            /// <summary>Sidereal-spin child. The Kepler anchor (<see cref="GameObject"/>) stays unrotated.</summary>
            public Transform Spin { get; }

            public Material Material { get; }

            /// <summary>The GameObject's MeshFilter, cached at creation so UpdateQuadsphereMesh
            /// doesn't re-fetch it every frame.</summary>
            public MeshFilter MeshFilter { get; }

            /// <summary>Unity's default primitive-sphere mesh, captured at creation so the body
            /// can swap back to it (plan 006 Milestone 2's distance gate).</summary>
            public Mesh PrimitiveMesh { get; }

            /// <summary>Whether this body has a `_Height` binding at all — checked once here
            /// rather than every frame in UpdateBody.</summary>
            public bool HasElevationBinding { get; }

            /// <summary>Generated lazily on first approach; null until then, or forever if
            /// generation was attempted and failed.</summary>
            public Mesh QuadsphereMesh { get; set; }

            /// <summary>Set the first time generation is attempted (success or failure), so a
            /// failure isn't retried every frame the camera stays in range with unchanged
            /// parameters.</summary>
            public bool QuadsphereGenerationAttempted { get; set; }

            /// <summary>quadsphereSubdivisions baked into the current QuadsphereMesh, so a live
            /// inspector change can be detected and trigger a regeneration.</summary>
            public int? QuadsphereGeneratedSubdivisions { get; set; }

            /// <summary>heightDisplacementExaggeration baked into the current QuadsphereMesh,
            /// same purpose as QuadsphereGeneratedSubdivisions above.</summary>
            public float? QuadsphereGeneratedExaggeration { get; set; }

            /// <summary>Which mesh is currently assigned, so UpdateQuadsphereMesh only touches
            /// MeshFilter.sharedMesh on an actual change, not every frame.</summary>
            public bool IsShowingQuadsphere { get; set; }

            /// <summary>Child water-sphere GameObject for bodies in OceanBodies (plan 009 Solution B),
            /// created lazily on first approach to the quadsphere. Null for bodies not in OceanBodies,
            /// and null until the quadsphere is first approached. Shown/hidden in lockstep with the
            /// quadsphere mesh itself, never destroyed/recreated on toggle — only SetActive state
            /// changes, matching the lifecycle pattern UpdateQuadsphereMesh already establishes for
            /// the mesh itself.</summary>
            public GameObject WaterSphere { get; set; }

            /// <summary>quadsphereSubdivisions baked into WaterSphere's current mesh (plan 009
            /// Solution B correction) — the water surface is generated from the same
            /// Quadsphere.Generate call the terrain mesh uses (undisplaced, same subdivision count),
            /// so its triangulation matches the terrain's own vertex layout exactly rather than being
            /// an unrelated sphere approximation. Null until first generated; tracked the same way
            /// QuadsphereGeneratedSubdivisions is, so a live subdivision change regenerates both.</summary>
            public int? WaterMeshGeneratedSubdivisions { get; set; }
        }
    }
}
