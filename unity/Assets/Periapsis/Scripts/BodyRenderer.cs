// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Periapsis.Data.Geometry;
using Periapsis.Data.Scene;
using Periapsis.Sim.Frames;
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

        /// <summary>The co-rotation angle the bodies were displayed with this frame (NaN: inertial display).</summary>
        private double _displayThetaRadians = double.NaN;
        private readonly Dictionary<int, BodyDisplay> _bodies = new();
        private bool _catalogInitialized;
        private bool _surfaceMode;

        [Header("Sun shadows (plan 113)")]
        [Tooltip("Sun shadow darkness, 0 (none) to 1 (black).")]
        [Range(0f, 1f)]
        public float sunShadowStrength = 0.8f;

        [Tooltip("Sun shadow depth bias.")]
        public float sunShadowBias = 0.05f;

        [Tooltip("Sun shadow normal bias.")]
        public float sunShadowNormalBias = 0.4f;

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

        [Tooltip("Exaggeration on real vertex displacement of the generated quadsphere — the " +
                 "geometric counterpart of heightGradientExaggeration above. 1 = plan 006 §4's " +
                 "elevation formula unmodified. Read once when the body's mesh is built, so " +
                 "changing it at runtime does nothing until that body is recreated. A tuning " +
                 "choice of this project's own, not a decoded value.")]
        public float heightDisplacementExaggeration = 1f;

        [Tooltip("Plan 058: deepest quadtree level. 13 ≈ 3.6 m triangles on the home body; lower while " +
                 "chunk generation is still synchronous on the main thread. Read when the renderer is created.")]
        public int quadtreeMaxLevel = 11;

        [Tooltip("Plan 059: longitude divisions for the far-globe lat-long sphere mesh. Read once at body creation.")]
        public int farGlobeSegments = 64;

        [Tooltip("Plan 059: latitude divisions for the far-globe lat-long sphere mesh. Read once at body creation.")]
        public int farGlobeRings = 32;

        [Tooltip("Camera distance, as a multiplier of the body's TRUE display radius, below which " +
                 "the focused body leaves the textured primitive for the quadtree terrain (plan 058). " +
                 "1.17 ≈ 100 km altitude on the home body.")]
        public float heightmapDistanceMultiplier = 1.17f;

        [Tooltip("Hide non-attractor bodies whose display offset exceeds this (plan 013). " +
                 "The focused body's attractor is never culled.")]
        public float spanCullDisplayUnits = 400000f;

        [Tooltip("The star is pulled to at most this many times the camera's near clip (plan 098). " +
                 "Measured: far/near of about 1.3e6 loses the star, 5e5 keeps it; 1e5 leaves a margin.")]
        public float starNearClipRatio = 1e5f;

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

        /// <summary>Plan 098: the transform of the body drawn as the star, if one exists.</summary>
        public bool TryGetStarTransform(out Transform starTransform)
        {
            starTransform = null;
            foreach (var kv in _bodies)
            {
                var display = kv.Value;
                if (display == null || display.GameObject == null) continue;
                if (kv.Key != 1 && !IsRootBody(kv.Key)) continue;
                starTransform = display.GameObject.transform;
                return true;
            }
            return false;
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

        /// <summary>Inverse of <see cref="BodyFixedToMeshLocal"/>: mesh-local (Unity Y-up, radius 0.5) → sim Z-up metres.</summary>
        public static Vec3 MeshLocalToBodyFixed(Vector3 meshLocal, double equatorialRadiusMetres)
        {
            if (equatorialRadiusMetres <= 0 || meshLocal.sqrMagnitude < 1e-20f)
                return Vec3.Zero;
            var metres = meshLocal.magnitude / 0.5f * equatorialRadiusMetres;
            var u = meshLocal.normalized * (float)metres;
            return new Vec3(u.x, u.z, u.y);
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
            {
                Debug.LogWarning($"[Periapsis] TryPlaceOnBody FAILED: target={(target != null ? "present" : "NULL")}, bodyId={bodyId}, bodyTransformFound={TryGetBodyTransform(bodyId, out _)}");
                return false;
            }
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
        /// <param name="restingCraft">
        /// True to place at <see cref="DemoFreePlaySession.PadRestBodyFixedPosition"/> — where a craft
        /// whose tracked point is its centre of mass actually sits — instead of the bare pad point.
        /// Vessel roots must pass true; the pad deck itself wants the bare point, since the deck
        /// surface IS the pad point.
        /// </param>
        public bool TryPlaceOnSessionPad(
            DemoFreePlaySession session, Transform target, bool orientToSurface, bool restingCraft = false)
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
            var padPoint = restingCraft ? session.PadRestBodyFixedPosition : session.PadBodyFixedPosition;
            return TryPlaceOnBody(session.PadBodyId, padPoint, radius, target, orientToSurface);
        }

        private float _previousDistance = -1f;
        private int _previousFocusBodyId = -2;

        #region Body colour palette

        /// <summary>
        /// Interim flat albedo shown while a body's quadsphere is active (plan 006 Milestone 2),
        /// in place of the diffuse texture. A placeholder
        /// pending a biome-colouring shader, not a per-body colour choice, so it's one constant
        /// rather than an entry in <see cref="BodyColors"/>.
        /// </summary>
        private static readonly Color QuadsphereInterimColor = new Color(0.8f, 0.8f, 0.8f);

        /// <summary>Distinct flat colours for every known body, keyed by body ID.</summary>
        internal static readonly Dictionary<int, Color> BodyColors = new()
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
            // Plan 242: smoke lives beside the bodies, in the primary body's frame.
            if (GetComponent<SmokeEffects>() == null) gameObject.AddComponent<SmokeEffects>();
            // Plan 247: a person's open chute is drawn.
            if (GetComponent<EvaChuteCanopy>() == null) gameObject.AddComponent<EvaChuteCanopy>();
            _sunLight = FindFirstObjectByType<Light>();
            if (_sunLight != null)
            {
                _sunLight.type = LightType.Directional;
                _sunLight.intensity = 1.0f;
                // Planet spheres neither cast nor receive (DisablePlanetShadows), because planet-scale
                // meshes self-shadow as crawling cascade acne on 7 km facets. Craft, facilities,
                // terrain chunks and the pad ground do (plan 113). Lighting stays Lambert in BodyLOD.
                var graphics = GraphicsSettingsApplier.LoadOrDefaults();
                // Registered first so ApplyShadows sets the light's type for the chosen level, now and on
                // every later change of the setting.
                GraphicsSettingsApplier.SunLight = _sunLight;
                // The start menu applies this on launch, but a scene entered directly (Editor play)
                // never passes through it; QualitySettings would keep the level's own 150 m distance.
                GraphicsSettingsApplier.ApplyShadows(graphics);
                // Set whatever the level, so a later switch from Off to a shadowing level has them.
                _sunLight.shadowStrength = sunShadowStrength;
                _sunLight.shadowBias = sunShadowBias;
                _sunLight.shadowNormalBias = sunShadowNormalBias;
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

            // Surface/rover mode gates body-fixed projection (plan 041).
            _surfaceMode = _host.Session.EffectiveViewMode is FlightViewMode.Surface or FlightViewMode.Rover;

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

                // In surface/rover mode project through the focused body's inverse
                // rotation so display space co-rotates with the planet (plan 041).
                double thetaRadians = double.NaN;
                if (_surfaceMode && focusBodyId >= 0)
                {
                    foreach (var b in world.Bodies)
                        if (b.Id == focusBodyId)
                        {
                            thetaRadians = b.RotationAngleAt(frame.UniversalTime);
                            break;
                        }
                }

                // CORRECTION (plan 077 review): this tested `thetaRadians != double.NaN`, which is always
                // true (NaN equals nothing); the overload's own IsNaN guard hid it.
                _displayThetaRadians = thetaRadians;
                var displayPos = !double.IsNaN(thetaRadians)
                    ? DisplayScale.GetBodyDisplayPosition(body.Id, world, origin, displayPositions, thetaRadians)
                    : DisplayScale.GetBodyDisplayPosition(body.Id, world, origin, displayPositions);

                UpdateBody(display, body, displayPos, tier, isMoonOfFocused, cameraDistance, bodyStats);
            }

            // Feed debug overlay per-body LOD stats.
            if (debugOverlay != null && bodyStats.Count > 0)
                debugOverlay.UpdateBodyLodStats(bodyStats);

            UpdateSunLightDirection(displayPositions, focusBodyId);

            // After the body and the light are placed, so the sun direction is this frame's (plan 240 block 3).
            UpdateAtmospheres(frame.Bodies, world, focusBodyId);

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
                {
                    display.QuadtreeRenderer?.Dispose(); // stop its build workers
                    display.Atmosphere?.Dispose();
                    Destroy(display.GameObject);
                }
                _bodies.Remove(id);
            }
        }

        /// <summary>
        /// Plan 240 blocks 3 and 4. Creates each atmosphere body's shell once, refreshes it from this frame's camera and
        /// sun, and sets the haze on the body material. Hidden bodies get the haze off, and their shell goes with them
        /// (it is a child of the body's spin transform). Then dims the star by the focused body's zenith brightness.
        /// </summary>
        private void UpdateAtmospheres(IReadOnlyList<RenderBodySnapshot> bodies, Sim.World.World world, int focusBodyId)
        {
            var cam = _camera != null ? _camera.UnityCamera : null;
            RefreshAtmospheres(cam, bodies, world, focusBodyId, updateStarfield: true);
        }

        /// <summary>
        /// Refreshes every atmosphere shell and body haze from <paramref name="cam"/> (plan 240, harness). The shell
        /// and the haze read their camera from script, so a capture that renders with its own camera must call this
        /// first, or the sky is drawn from the flight camera's position. Uses the last rendered frame's bodies.
        /// </summary>
        /// <param name="cam">The camera about to render.</param>
        public void RefreshAtmospheresFor(Camera cam)
        {
            var frame = _host != null ? _host.LastFrame : null;
            if (cam == null || frame == null || _host.Session == null) return;
            RefreshAtmospheres(cam, frame.Bodies, _host.Session.World,
                _camera != null ? _camera.LodFocusBodyId : -1, updateStarfield: false);
        }

        private void RefreshAtmospheres(Camera cam, IReadOnlyList<RenderBodySnapshot> bodies, Sim.World.World world,
            int focusBodyId, bool updateStarfield)
        {
            // The directional light points from the sun towards the focus, so the direction back to the sun is its reverse.
            var towardsSun = _sunLight != null ? -_sunLight.transform.forward : Vector3.up;
            var focusZenith = 0f;
            var sunTint = Color.white;

            foreach (var body in bodies)
            {
                if (!_bodies.TryGetValue(body.Id, out var display) || display == null) continue;

                if (display.Atmosphere == null && body.RadiusMetres > 0f)
                {
                    var visual = FindAtmosphereVisual(world, body.Id);
                    if (visual != null)
                        display.Atmosphere = AtmosphereShell.TryCreate(display.Spin, visual, body.RadiusMetres);
                }

                var shell = display.Atmosphere;
                if (shell == null || cam == null || !display.GameObject.activeSelf)
                {
                    if (display.Material != null) AtmosphereShell.ClearHaze(display.Material);
                    continue;
                }

                shell.Refresh(cam, towardsSun);
                shell.ApplyHaze(display.Material, cam, towardsSun);
                if (body.Id == focusBodyId)
                {
                    focusZenith = shell.LastZenithBrightness;
                    sunTint = shell.LastSunlight;
                }
            }

            ApplySunTint(sunTint);
            if (!updateStarfield) return;
            _starfield ??= FindFirstObjectByType<StarfieldSkybox>();
            if (_starfield != null) _starfield.SetSkyBrightness(focusZenith);
        }

        private Texture2D _sunTintTexture;
        private Color _sunTintApplied = new Color(-1f, -1f, -1f);

        /// <summary>
        /// Plan 240 owner review: tints the star's disc by the sunlight reaching the camera (white above the atmosphere,
        /// orange near the horizon). The star's shader (<c>Unlit/Texture</c>) has no colour input, so the disc's texture
        /// becomes one pixel that is rewritten only when the colour changes.
        /// </summary>
        private void ApplySunTint(Color tint)
        {
            BodyDisplay star = null;
            foreach (var kv in _bodies)
            {
                if (kv.Key == 1 || IsRootBody(kv.Key)) { star = kv.Value; break; }
            }
            if (star == null || star.Material == null) return;
            if (_sunTintTexture == null)
            {
                _sunTintTexture = new Texture2D(1, 1, TextureFormat.RGBA32, false);
                star.Material.mainTexture = _sunTintTexture;
            }
            if (Mathf.Abs(tint.r - _sunTintApplied.r) < 1e-3f && Mathf.Abs(tint.g - _sunTintApplied.g) < 1e-3f
                && Mathf.Abs(tint.b - _sunTintApplied.b) < 1e-3f) return;
            _sunTintTexture.SetPixel(0, 0, tint);
            _sunTintTexture.Apply();
            _sunTintApplied = tint;
        }

        private static Periapsis.Sim.Bodies.BodyAtmosphereVisual? FindAtmosphereVisual(Sim.World.World world, int bodyId)
        {
            foreach (var b in world.Bodies)
            {
                if (b.Id == bodyId) return b.AtmosphereVisual;
            }
            return null;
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
            {
                renderer.material = mat;
                DisablePlanetShadows(renderer);
            }

            var meshFilter = go.GetComponent<MeshFilter>();

            // Plan 059 Block A: replace Unity's primitive sphere mesh with a lat-long sphere
            // whose UVs follow the project's own EquirectUv convention. The primitive sphere's
            // UV layout does not match, which caused the far globe to appear mirrored and rotated
            // relative to the close terrain.
            var latLongMesh = QuadsphereMeshBuilder.Build(
                LatLongSphere.Generate(farGlobeSegments, farGlobeRings));
            if (meshFilter != null && latLongMesh != null)
                meshFilter.sharedMesh = latLongMesh;

            var primitiveMesh = latLongMesh ?? (meshFilter != null ? meshFilter.sharedMesh : null);

            // Whether this body is even eligible for a quadsphere swap (plan 006 Milestone 2) —
            // checked once here rather than every frame in UpdateBody. The Sun is never eligible
            // (no `_Height` binding, and it uses the unlit shader above, not BodyLOD).
            var hasElevationBinding = !isRoot &&
                Periapsis.Data.Scene.BodyElevationSampler.BodyMapNames.ContainsKey(body.Id);

            return new BodyDisplay(anchor, go.transform, mat, meshFilter, primitiveMesh, hasElevationBinding);
        }

        // radiusMetres: the body radius; the water chunk meshes live in body mesh space (radius 0.5),
        // so one mesh unit is 2 x radius metres (plan 226).
        private static Material CreateWaterMaterial(double radiusMetres)
        {
            var waterMat = new Material(Shader.Find("Periapsis/Water"));
            waterMat.SetColor("_ShallowColor", new Color(0.06f, 0.28f, 0.45f, 1f));
            waterMat.SetColor("_FresnelColor", new Color(0.45f, 0.68f, 0.82f, 1f));
            waterMat.SetFloat("_WaterAlpha", 0.65f);
            waterMat.SetFloat("_FresnelPower", 3.0f);
            waterMat.SetFloat("_RippleAmplitude", 0.06f);
            waterMat.SetFloat("_MetresPerUnit", (float)(2.0 * radiusMetres));
            // Radians per metre: ~25 m wavelength (plan 226).
            waterMat.SetFloat("_RippleFrequency", 0.25f);
            waterMat.SetFloat("_RippleSpeed", 0.6f);
            return waterMat;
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

            // Kepler anchor stays unrotated so the sphere centre cannot walk off
            // the orbit line. Sidereal spin lives on the child (display.Spin).
            go.transform.localRotation = Quaternion.identity;

            // Visibility: hide distant moons in system view. While a craft is focused,
            // always show moons of its attractor (camera.distance is to the craft, so
            // the 120-unit test would hide Mun as soon as you zoom out a little).
            var isAnyMoon = IsMoon(body.Id);
            var isStar = body.Id == 1 || IsRootBody(body.Id);
            var craftFocus = _camera != null && _camera.HasCraftFocus;
            var attractorId = _camera != null ? _camera.LodFocusBodyId : -1;
            var moonOfCraftAttractor = craftFocus && attractorId >= 0 && IsMoonOf(body.Id, attractorId, _host.Session.World);
            var isAttractor = attractorId >= 0 && body.Id == attractorId;
            var farClip = _camera != null && _camera.UnityCamera != null
                ? _camera.UnityCamera.farClipPlane
                : spanCullDisplayUnits;
            var spanBudget = Mathf.Max(spanCullDisplayUnits, farClip);
            // Factor 1/6000 puts the star ~2e6 display units from the home body —
            // past spanCull (4e5) and the default far clip (5e5). Never span-cull it.
            var beyondSpan = !isAttractor && !isStar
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

            // Star is past the far clip from the home body at 1/6000 (and at Factor 1
            // it is billions of units away). Pull it onto the far plane and shrink it
            // so angular size is unchanged — a one-camera stand-in for scaled space.
            float skyPull = 1f;
            if (isStar)
            {
                var dist = displayPosition.magnitude;
                var limit = farClip * 0.85f;
                // Plan 098: depth precision at the far end is set by far/near. Zoomed in (near 0.75, far 1.32e6)
                // the star was lost; near 2 kept it. So also keep it within starNearClipRatio x near.
                var nearClip = _camera != null && _camera.UnityCamera != null
                    ? _camera.UnityCamera.nearClipPlane
                    : 0f;
                if (nearClip > 0f && starNearClipRatio > 0f)
                    limit = Mathf.Min(limit, nearClip * starNearClipRatio);
                if (float.IsFinite(dist) && dist > limit && limit > 1f)
                {
                    skyPull = limit / dist;
                    displayPosition *= skyPull;
                }
            }
            go.transform.localPosition = displayPosition;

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

                if (skyPull < 1f)
                    exaggeratedRadius *= skyPull;

                var visual = display.Spin != null ? display.Spin : go.transform;
                visual.localScale = Vector3.one * exaggeratedRadius * 2f;
                // In surface/rover mode the display frame carries the planet's spin.
                // Zero Spin's yaw so it doesn't fight the body-fixed projection (plan 041).
                // Plan 059: in non-surface mode, spin is −θ so the visual rotation matches
                // the new prograde ToInertial (R_z(+θ)) after the Y↔Z display swap.
                float spinY = _surfaceMode ? 0f : -(float)(body.RotationAngle * Mathf.Rad2Deg);
                visual.localRotation = Quaternion.Euler(0, spinY, 0);

                // Set _LodBlend: 0 = fully textured, 1 = fully flat.
                // Blend starts at trueRadius and completes at 2 × trueRadius.
                var lodBlend = trueDisplayRadius > 0f
                    ? Mathf.InverseLerp(trueDisplayRadius, trueDisplayRadius * 2f, exaggeratedRadius)
                    : 0f;
                display.Material.SetFloat("_LodBlend", lodBlend);

                // Collect per-body stats for DebugOverlay.
                if (stats != null)
                    stats[body.Id] = (body.Name ?? $"#{body.Id}", trueDisplayRadius, exaggeratedRadius, lodBlend);

                // Plan 058: two surfaces only — the textured primitive from far out, the quadtree
                // terrain below heightmapDistanceMultiplier on the focused body.
                if (!TryUpdateQuadtreeTerrain(display, body, trueDisplayRadius, cameraDistance, displayPosition)
                    && display.HasElevationBinding)
                    ApplyGlobeAlbedo(display, body, showQuadsphere: false, wantRamp: false);
            }
        }

        private void ApplyGlobeAlbedo(BodyDisplay display, RenderBodySnapshot body, bool showQuadsphere, bool wantRamp)
        {
            if (!showQuadsphere)
            {
                display.Material.DisableKeyword("TERRAIN_COLOR");
                display.Material.DisableKeyword("UNITY_PASS_BODYLOD_FLAT");
                display.Material.SetFloat("_ShowFlat", 0f);
                display.Material.SetColor("_FlatColor", GetBodyColor(body.Id));
                return;
            }

            if (wantRamp)
            {
                display.Material.DisableKeyword("UNITY_PASS_BODYLOD_FLAT");
                display.Material.EnableKeyword("TERRAIN_COLOR");
                // Lowland matched by eye-dropper to the space-centre building grass under the same
                // sun (building (24,28,7) vs terrain (78,116,61) before, plan 058): the ramp is lit at
                // about 1.05× in full sun, so albedo = target / 1.05. Shore and highland darkened to
                // keep the band transitions from jumping.
                display.Material.SetColor("_ShoreColor", new Color(0.36f, 0.33f, 0.26f, 1f));
                display.Material.SetColor("_LowlandColor", new Color(0.088f, 0.104f, 0.026f, 1f));
                display.Material.SetColor("_HighlandColor", new Color(0.22f, 0.20f, 0.17f, 1f));
                display.Material.SetColor("_SnowColor", new Color(0.94f, 0.95f, 0.96f, 1f));
                // 50 m made a kilometres-wide beach on the gently sloped coast (plan 058).
                display.Material.SetFloat("_LowlandHeight", 10f);
                display.Material.SetFloat("_HighlandHeight", 800f);
                display.Material.SetFloat("_SnowHeight", 2000f);
                return;
            }

            if (TerrainColorBodies.Contains(body.Id))
            {
                display.Material.DisableKeyword("TERRAIN_COLOR");
                display.Material.DisableKeyword("UNITY_PASS_BODYLOD_FLAT");
                display.Material.SetFloat("_ShowFlat", 0f);
                return;
            }

            display.Material.DisableKeyword("TERRAIN_COLOR");
            display.Material.EnableKeyword("UNITY_PASS_BODYLOD_FLAT");
            display.Material.SetFloat("_ShowFlat", 1f);
            display.Material.SetColor("_FlatColor", QuadsphereInterimColor);
        }

        /// <summary>
        /// Plan 058: update the quadtree terrain renderer. Returns true when the quadtree is
        /// showing (focused body, below heightmapDistanceMultiplier); false leaves the textured
        /// primitive globe.
        /// </summary>
        private bool TryUpdateQuadtreeTerrain(BodyDisplay display, RenderBodySnapshot body,
            float trueDisplayRadius, float cameraDistance, Vector3 displayPosition)
        {
            if (!display.HasElevationBinding || trueDisplayRadius <= 0f)
            {
                SetQuadtreeActive(display, false);
                return false;
            }

            var isFocused = _camera != null &&
                (_camera.focusBodyId == body.Id ||
                 (_camera.HasCraftFocus && _camera.LodFocusBodyId == body.Id));
            bool wantQuadtree = isFocused && cameraDistance < heightmapDistanceMultiplier * trueDisplayRadius;

            if (!wantQuadtree)
            {
                SetQuadtreeActive(display, false);
                return false;
            }

            // Create the quadtree renderer lazily.
            var sampler = BodyHeightMapLoader.GetElevationSampler();
            if (sampler == null)
            {
                SetQuadtreeActive(display, false);
                return false;
            }

            var spinTransform = display.Spin != null ? display.Spin : display.GameObject.transform;

            if (display.QuadtreeRenderer == null)
            {
                int bodyId = body.Id;
                System.Func<double, double, double> elevation = (lat, lon) =>
                    sampler.TryGetRenderElevationMetres(bodyId, lat, lon, out var elev) ? elev : 0.0;
                var diskCache = CreateTerrainCache(sampler, bodyId);
                display.QuadtreeRenderer = new TerrainQuadtreeRenderer(
                    body.RadiusMetres,
                    displayRadius: 0.5,
                    parent: spinTransform,
                    terrainMaterial: display.Material,
                    elevationSampler: elevation,
                    displacementScale: heightDisplacementExaggeration,
                    maxLevel: quadtreeMaxLevel,
                    waterMaterial: OceanBodies.Contains(body.Id) ? CreateWaterMaterial(body.RadiusMetres) : null,
                    diskCache: diskCache,
                    workerCount: terrainWorkerThreads);
                StartTerrainPrebake(display);
            }

            // Camera position in the body's mesh space (where radius = 0.5).
            // InverseTransformPoint converts from world space to the spin transform's local space,
            // accounting for the body's rotation and scale.
            // Same camera the rest of BodyRenderer uses; Camera.main may be another camera.
            var cam = _camera != null ? _camera.UnityCamera : null;
            if (cam != null)
            {
                var cameraMeshSpace = spinTransform.InverseTransformPoint(cam.transform.position);
                display.QuadtreeRenderer.Update(cameraMeshSpace);
            }

            // The chunks share display.Material with the far-away primitive; switch it to the
            // terrain ramp and off the scaled-space blend while they draw.
            ApplyGlobeAlbedo(display, body, true, TerrainColorBodies.Contains(body.Id));
            display.Material.SetFloat("_LodBlend", 0f);

            SetQuadtreeActive(display, true);

            var qt = display.QuadtreeRenderer;
            ReportPrebake(display);
            SetTerrainDebugLine(string.Format(
                "terrain chunks {0} pending {1} upload {2:F2} ms  workers {3} bake {4}  disk hit {5} miss {6}",
                qt.ActiveChunkCount, qt.PendingChunkCount, qt.LastUploadMs, qt.WorkerCount,
                qt.BackgroundJobCount, qt.DiskHits, qt.DiskMisses));
            if (qt.Queue.LastError != null)
            {
                Debug.LogWarning($"[BodyRenderer] terrain build failed: {qt.Queue.LastError}");
                qt.Queue.ClearLastError();
            }
            return true;
        }

        [Tooltip("Plan 058: size cap for the terrain chunk cache (the shared Periapsis cache's terrain/ folder).")]
        public int terrainCacheCapMegabytes = 500;

        [Tooltip("Plan 058: levels baked into the terrain cache in the background on first run.")]
        public int terrainPrebakeMaxLevel = 5;

        [Tooltip("Plan 058: terrain view-build threads. 0 = logical cores − 2; with the one lowest-priority " +
                 "pre-bake thread that leaves a core for the main thread. Read when the terrain is created.")]
        public int terrainWorkerThreads = 0;

        /// <summary>
        /// Per-user disk cache for one body's chunk elevations, keyed by everything the sampler
        /// reads (plan 058 Block 3b). Lives in the shared Periapsis cache (<see cref="Periapsis.Data.Cache.CacheLayout.TerrainSubdir"/>),
        /// never the repo or the install. Null when there is no cache manager or the directory cannot
        /// be created: the renderer then just samples.
        /// </summary>
        private TerrainChunkCache CreateTerrainCache(BodyElevationSampler sampler, int bodyId)
        {
            try
            {
                var hash = TerrainChunkCache.InputsHash(sampler.RenderInputsFingerprint(bodyId), bodyId);
                var cacheManager = ContentRootService.Instance != null ? ContentRootService.Instance.CacheManager : null;
                if (cacheManager == null)
                    return null;
                var dir = cacheManager.GetTerrainChunkDirectory(hash);
                return new TerrainChunkCache(dir, (long)terrainCacheCapMegabytes * 1024 * 1024);
            }
            catch (System.Exception ex) when (ex is System.IO.IOException || ex is System.UnauthorizedAccessException)
            {
                Debug.LogWarning($"[BodyRenderer] terrain cache disabled: {ex.Message}");
                return null;
            }
        }

        /// <summary>
        /// Queue the coarse-level pre-bake on the terrain queue's single lowest-priority background
        /// thread, which stands aside while view chunks are queued. The sampler is read-only once sites are registered (session start), so this is safe.
        /// </summary>
        private void StartTerrainPrebake(BodyDisplay display)
        {
            var queue = display.QuadtreeRenderer.Queue;
            if (terrainPrebakeMaxLevel < 0)
                return;
            display.PrebakeGenerated = 0;
            display.PrebakeQueued = queue.EnqueuePrebake(terrainPrebakeMaxLevel,
                n => System.Threading.Interlocked.Add(ref display.PrebakeGenerated, n));
            display.PrebakeStopwatch = display.PrebakeQueued > 0 ? System.Diagnostics.Stopwatch.StartNew() : null;
        }

        /// <summary>Log once when a queued pre-bake has drained (main thread).</summary>
        private void ReportPrebake(BodyDisplay display)
        {
            if (display.PrebakeStopwatch == null || display.QuadtreeRenderer.BackgroundJobCount > 0)
                return;
            Debug.Log($"[BodyRenderer] terrain prebake: {display.PrebakeGenerated} chunks to level " +
                      $"{terrainPrebakeMaxLevel} in {display.PrebakeStopwatch.Elapsed.TotalSeconds:F1} s " +
                      $"(background thread; {display.QuadtreeRenderer.WorkerCount} view workers)");
            display.PrebakeStopwatch = null;
        }

        private void OnDestroy()
        {
            if (_sunTintTexture != null) Destroy(_sunTintTexture);
            foreach (var display in _bodies.Values)
            {
                display.QuadtreeRenderer?.Dispose();
                display.QuadtreeRenderer = null;
            }
        }

        /// <summary>
        /// Swap between the textured primitive globe and the quadtree chunks. Only on a change:
        /// nothing else toggles either any more (the mid globe, rings and water sphere are gone).
        /// </summary>
        private void SetQuadtreeActive(BodyDisplay display, bool active)
        {
            if (display.QuadtreeActive == active)
                return;

            display.QuadtreeActive = active;

            if (display.QuadtreeRenderer != null)
                display.QuadtreeRenderer.SetVisible(active);
            if (!active)
                SetTerrainDebugLine("");

            if (display.MeshFilter != null)
            {
                var mr = display.MeshFilter.GetComponent<MeshRenderer>();
                if (mr != null)
                    mr.enabled = !active;
            }
        }

        private void SetTerrainDebugLine(string line)
        {
            var overlay = GetComponent<DebugOverlay>();
            if (overlay != null)
                overlay.TerrainPatchLine = line;
        }

        private static void DisablePlanetShadows(Renderer rend)
        {
            if (rend == null)
                return;
            rend.shadowCastingMode = ShadowCastingMode.Off;
            rend.receiveShadows = false;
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
        private StarfieldSkybox _starfield;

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
            _sunLight.intensity = SunLightIntensity * SunVisibilityAtCameraFocus();
        }

        /// <summary>Directional light intensity with the sun in view. [H] our choice.</summary>
        public const float SunLightIntensity = 1.0f;

        /// <summary>
        /// Width of the fade as the sun crosses the horizon, degrees of sun elevation (centred on the
        /// horizon). [H] our choice: a little over the sun's disc, so sunrise does not snap on.
        /// </summary>
        public const float HorizonFadeDegrees = 2f;

        /// <summary>
        /// 0..1: how much of the sun the camera's focus (the craft) can see past the nearest body. The
        /// directional light casts no shadows, so without this a craft on the night side was still lit
        /// from the sun's direction, straight through the planet (owner, 2026-10-08). Map view keeps
        /// full light: the planets there need it for their day and night sides.
        /// </summary>
        private float SunVisibilityAtCameraFocus()
        {
            var world = _host?.Session?.World;
            if (world == null || _camera == null || _camera.IsMapView || !_camera.HasCraftFocus)
                return 1f;
            if (!world.BodyPositions.TryGetValue(1, out var sun))
                return 1f;

            var target = _camera.CameraOriginInertial;
            // The body whose surface is nearest the focus is the one that can hide the sun.
            Vec3 bodyCentre = default;
            double radius = 0, nearest = double.MaxValue;
            foreach (var b in world.Bodies)
            {
                if (b.Id == 1 || b.EquatorialRadius is not double r || r <= 0) continue;
                if (!world.BodyPositions.TryGetValue(b.Id, out var pos)) continue;
                var surfaceDistance = (target - pos).Magnitude - r;
                if (surfaceDistance < nearest)
                {
                    nearest = surfaceDistance;
                    bodyCentre = pos;
                    radius = r;
                }
            }
            if (radius <= 0)
                return 1f;

            var fromCentre = target - bodyCentre;
            var distance = fromCentre.Magnitude;
            var toSun = sun - target;
            if (distance < 1e-6 || toSun.Magnitude < 1e-6)
                return 1f;

            // Sun elevation above the local horizontal, and how far below horizontal the true horizon
            // lies at this height (the horizon dips as the craft climbs).
            var up = fromCentre / distance;
            var elevation = System.Math.Asin(System.Math.Clamp(Vec3.Dot(up, toSun / toSun.Magnitude), -1.0, 1.0));
            var dip = System.Math.Acos(System.Math.Clamp(radius / System.Math.Max(distance, radius), -1.0, 1.0));
            var aboveHorizonDeg = (float)((elevation + dip) * 180.0 / System.Math.PI);
            return Mathf.Clamp01(aboveHorizonDeg / HorizonFadeDegrees + 0.5f);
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

            // In surface/rover view the display co-rotates with the focused body (R_z(-θ), plan 041),
            // in map view too. The light must turn with it, or it stays fixed in inertial space while the
            // drawn sun circles: the planet was lit from one constant side, up to 90°+ off the drawn sun
            // (owner, 2026-10-08).
            if (!double.IsNaN(_displayThetaRadians))
                d = DisplayScale.RotateBodyFixed(d, _displayThetaRadians);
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
                    // Near-white with a slight warm cast: the sun is white from orbit and through a clear sky, and the
                    // atmosphere glare around it already supplies the colour. The earlier (1, 0.75, 0.2) read as an orange
                    // ball inside a white glare once plan 240 drew the sky (owner report, 2026-10-14).
                    var noise = (float)(rng.NextDouble() * 0.03);
                    var base_r = 1.0f;
                    var base_g = 0.97f + noise;
                    var base_b = 0.90f + noise;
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

            /// <summary>The GameObject's MeshFilter, cached at creation so SetQuadtreeActive
            /// doesn't re-fetch it every frame.</summary>
            public MeshFilter MeshFilter { get; }

            /// <summary>Unity's default primitive-sphere mesh, captured at creation so the body
            /// can swap back to it (plan 006 Milestone 2's distance gate).</summary>
            public Mesh PrimitiveMesh { get; }

            /// <summary>Whether this body has a `_Height` binding at all — checked once here
            /// rather than every frame in UpdateBody.</summary>
            public bool HasElevationBinding { get; }

            /// <summary>Quadtree terrain renderer (plan 058). Null until first created.
            /// When active, replaces the mid-globe and rings with LOD chunks.</summary>
            public TerrainQuadtreeRenderer QuadtreeRenderer { get; set; }

            /// <summary>Whether the quadtree renderer is currently showing chunks.</summary>
            public bool QuadtreeActive { get; set; }

            /// <summary>Sky shell (plan 240 block 3). Null for a body without an atmosphere visual.</summary>
            public AtmosphereShell Atmosphere { get; set; }

            // Pre-bake bookkeeping (plan 058): a field, not a property, so workers can Interlocked it.
            public int PrebakeGenerated;
            public int PrebakeQueued { get; set; }
            public System.Diagnostics.Stopwatch PrebakeStopwatch { get; set; }
        }
    }
}
