using System.Collections.Generic;
using UnityEngine;
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Math;
using Periapsis.Sim.Orbit;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Vessel;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Draws orbital path lines for bodies and vessels using Unity LineRenderers.
    /// Kepler samples are cached in parent-relative space and re-projected through
    /// <see cref="DisplayScale"/> each frame. Line width is pixel-constant, not a
    /// world ribbon that grows with camera distance.
    /// </summary>
    [RequireComponent(typeof(DemoFreePlayHost))]
    public class OrbitLineRenderer : MonoBehaviour
    {
        private DemoFreePlayHost _host;
        private SolarSystemCamera _camera;
        private BodyRenderer _bodyRenderer;
        private Camera _unityCamera;

        [Header("Orbit")]
        [Tooltip("Number of sample points per orbit path. Body ellipses need " +
                 "thousands: 128 chords on a home-body year sit ~3 body-diameters inside the real path.")]
        public int samplesPerOrbit = 2048;

        /// <summary>
        /// Floor for celestial-body ellipses. A 128-gon on the home-body year has
        /// sagitta ≈ 4100 km (the planet rides outside the polyline and "bounces"
        /// off each vertex once per sample). Inspector values below this are raised.
        /// </summary>
        public const int MinBodyOrbitSamples = 2048;

        [Tooltip("Body orbit line width in screen pixels (converted to a world width from FOV and distance).")]
        public float bodyOrbitWidth = 2f;

        [Tooltip("Vessel orbit line width in screen pixels (converted to a world width from FOV and distance).")]
        public float vesselOrbitWidth = 1.5f;

        [Tooltip("Hard cap on LineRenderer world width (display units). Stops extreme zoom-out from fattening the stroke past a thin line.")]
        public float maxOrbitWorldWidth = 6f;

        [Tooltip("Color for body orbit lines.")]
        public Color bodyOrbitColor = new Color(0.4f, 0.6f, 1f, 0.6f);

        [Tooltip("Color for vessel orbit lines.")]
        public Color vesselOrbitColor = new Color(1f, 1f, 0.3f, 0.8f);

        [Tooltip("Color after the first predicted SOI change (enter a moon, or leave for the parent).")]
        public Color vesselSoiColor = new Color(1f, 0.4f, 0.15f, 0.9f);

        [Tooltip("Alpha multiplier for dimmed orbit lines (SOI tier, non-focused bodies).")]
        public float dimmedOrbitAlpha = 0.2f;

        private readonly Dictionary<int, LineRenderer> _bodyLines = new();
        private readonly Dictionary<int, LineRenderer> _vesselLines = new();
        private readonly Dictionary<int, LineRenderer> _vesselPatchLines = new();
        private readonly Dictionary<int, CachedOrbit> _bodyCache = new();
        private readonly Dictionary<int, CachedVesselPath> _vesselPathCache = new();

        /// <summary>
        /// Reused SetPositions buffer. Grown as needed; never allocated on a cache-hit
        /// Kepler path (the whole point of the cache).
        /// </summary>
        private Vector3[] _projectBuffer = System.Array.Empty<Vector3>();

        /// <summary>
        /// Cached Kepler polyline in parent-relative sim metres (Z-up, not yet
        /// Y↔Z swapped). Each visible frame does
        /// <see cref="DisplayScale.SimToDisplay"/>(parent + rel − origin).
        ///
        /// Invalidated when the shape-defining elements change (a, e, i, Ω, ω),
        /// the attractor id changes, or the sample count changes. Mean anomaly and
        /// UT are ignored — a coasting closed ellipse is the same loop.
        /// </summary>
        private sealed class CachedOrbit
        {
            public Vec3[] ParentRelative;
            public int Count;
            public bool Loop;
            public double SemiMajorAxis;
            public double Eccentricity;
            public double Inclination;
            public double Lan;
            public double Aop;
            public int AttractorId;
            public int Samples;

            public bool Matches(in OrbitalElements el, int attractorId, int samples) =>
                Samples == samples
                && AttractorId == attractorId
                && SemiMajorAxis == el.SemiMajorAxis
                && Eccentricity == el.Eccentricity
                && Inclination == el.Inclination
                && Lan == el.LongitudeOfAscendingNode
                && Aop == el.ArgumentOfPeriapsis;

            public void RememberShape(in OrbitalElements el, int attractorId, int samples)
            {
                SemiMajorAxis = el.SemiMajorAxis;
                Eccentricity = el.Eccentricity;
                Inclination = el.Inclination;
                Lan = el.LongitudeOfAscendingNode;
                Aop = el.ArgumentOfPeriapsis;
                AttractorId = attractorId;
                Samples = samples;
            }
        }

        /// <summary>
        /// Cached forward craft path. Invalidated on burn (elements moving) or
        /// attractor change. Coasting only slides the start UT along the polyline.
        /// </summary>
        private sealed class CachedVesselPath
        {
            public ForwardOrbitPath.Result Path;
            public double SemiMajorAxis;
            public double Eccentricity;
            public double Inclination;
            public double Lan;
            public double Aop;
            public double Epoch;
            public double MeanAnomaly;
            public int AttractorId;
            public int Samples;

            public bool Matches(in OrbitalElements el, int attractorId, int samples) =>
                Path != null
                && Samples == samples
                && AttractorId == attractorId
                && SemiMajorAxis == el.SemiMajorAxis
                && Eccentricity == el.Eccentricity
                && Inclination == el.Inclination
                && Lan == el.LongitudeOfAscendingNode
                && Aop == el.ArgumentOfPeriapsis
                && Epoch == el.Epoch
                && MeanAnomaly == el.MeanAnomaly;
        }

        void Awake()
        {
            _host = GetComponent<DemoFreePlayHost>();
            _camera = GetComponent<SolarSystemCamera>();
            _bodyRenderer = GetComponent<BodyRenderer>();
            _unityCamera = Camera.main;
        }

        void LateUpdate()
        {
            if (_host?.Session?.World == null) return;
            var frame = _host.LastFrame;
            if (frame == null) return;

            var world = _host.Session.World;
            var origin = frame.CameraOriginInertial;
            var displayCache = new Dictionary<int, Vector3>();

            // Compute LOD tier independently (same pure function as BodyRenderer).
            var focusBodyId = _camera != null ? _camera.LodFocusBodyId : -1;
            var cameraDistance = _camera != null ? _camera.distance : float.MaxValue;
            var bodyDisplayRadius = _camera != null ? _camera.FocusedBodyDisplayRadius : 0f;
            var closeMultiplier = _bodyRenderer != null ? _bodyRenderer.closeLodMultiplier : 8f;
            var soiMultiplier = _bodyRenderer != null ? _bodyRenderer.soiLodMultiplier : 15f;

            var tier = (_camera != null && _camera.HasCraftFocus)
                ? BodyLodTier.Soi
                : BodyRenderer.ComputeTier(cameraDistance, bodyDisplayRadius, closeMultiplier, soiMultiplier);

            UpdateBodyOrbits(world, origin, displayCache, tier, focusBodyId, cameraDistance);

            // Craft close-up: the predicted path is a huge arc through the camera
            // and hides the vessel. Show it again once zoomed out past the body disc.
            var hideVesselOrbit = _camera != null && _camera.HasCraftFocus
                && bodyDisplayRadius > 0f
                && cameraDistance < bodyDisplayRadius * 1.25f;
            UpdateVesselOrbits(world, origin, displayCache, cameraDistance, hideVesselOrbit);
        }

        private void UpdateBodyOrbits(Sim.World.World world, Vec3 origin,
            Dictionary<int, Vector3> displayCache, BodyLodTier tier, int focusBodyId, float cameraDistance)
        {
            var seen = new HashSet<int>();
            var samples = Mathf.Max(MinBodyOrbitSamples, samplesPerOrbit);
            var lineWidth = PixelConstantWorldWidth(bodyOrbitWidth, cameraDistance);

            foreach (var body in world.Bodies)
            {
                if (body.Ephemeris is not BodyEphemeris eph || body.ParentId is not int parentId)
                    continue;

                seen.Add(body.Id);
                var parentBody = FindBody(world.Bodies, parentId);

                // Classify this orbit.
                var isFocusedBody = body.Id == focusBodyId;
                var isMoonOfFocused = body.ParentId == focusBodyId && focusBodyId >= 0;

                // Check if this is a moon orbit (parent is NOT the Sun/body 1).
                bool isMoonOrbit = parentId != 1;

                // Visibility rules:
                //   Moon orbits:     hidden beyond 120 units
                //   Planet orbits:   hidden when very close, always visible otherwise
                bool visible;
                float alphaMultiplier = 1f;  // default for Close tier

                if (_camera != null && _camera.HasCraftFocus)
                {
                    // Craft next to its planet: show that planet's moon orbits (Mun).
                    // Close would hide every body line; the 120-unit test uses
                    // distance-to-craft and would hide Mun as soon as you zoom out.
                    visible = !isMoonOrbit || parentId == focusBodyId;
                    alphaMultiplier = 1f;
                }
                else if (isMoonOrbit && cameraDistance > 120f)
                {
                    visible = false;
                    alphaMultiplier = 1f;
                }
                else
                {
                    switch (tier)
                    {
                        case BodyLodTier.System:
                            visible = true;
                            alphaMultiplier = 1f;
                            break;
                        case BodyLodTier.Soi:
                            visible = !isMoonOfFocused || isFocusedBody;
                            alphaMultiplier = isFocusedBody ? dimmedOrbitAlpha : 1f;
                            break;
                        case BodyLodTier.Close:
                        default:
                            visible = false;
                            alphaMultiplier = 1f;
                            break;
                    }
                }

                var line = GetOrCreateLine(_bodyLines, body.Id, bodyOrbitWidth, bodyOrbitColor);
                line.gameObject.SetActive(visible);
                if (!visible) continue;

                line.startWidth = lineWidth;
                line.endWidth = lineWidth;

                // Apply alpha tint via OrbitLine shader.
                var colour = bodyOrbitColor;
                colour.a *= alphaMultiplier;
                line.material.SetColor("_Color", colour);

                var cache = GetOrRebuild(_bodyCache, body.Id, parentBody.Mu, eph.Elements, parentId, samples);
                if (cache == null)
                {
                    line.gameObject.SetActive(false);
                    continue;
                }

                ProjectRelative(line, cache.ParentRelative, cache.Count, parentId, world, origin, cache.Loop);
            }

            RemoveStale(_bodyLines, _bodyCache, seen);
        }

        private void UpdateVesselOrbits(Sim.World.World world, Vec3 origin, Dictionary<int, Vector3> displayCache, float cameraDistance, bool hideForCloseCraft)
        {
            var seen = new HashSet<int>();
            var samples = Mathf.Max(3, samplesPerOrbit);
            var lineWidth = PixelConstantWorldWidth(vesselOrbitWidth, cameraDistance);
            var burning = _host.Session.FlightMode == FlightMode.Physics
                || _host.Session.CurrentControls.Throttle > 0;

            for (var i = 0; i < world.Vessels.Count; i++)
            {
                var vessel = world.Vessels[i].Vessel;

                // A vessel resting on its pad has fake circular-bookkeeping elements (the only
                // way to give a zero-velocity state valid Kepler elements at all) — drawing a
                // predicted path from them would show a full orbit around the body for
                // something that is not moving. Plan 011.
                if (hideForCloseCraft
                    || (i == DemoFreePlaySession.PrimaryVesselIndex
                        && (_host.Session.IsLanded || _host.Session.IsCrashed)))
                {
                    seen.Add(i);
                    if (_vesselLines.TryGetValue(i, out var restingLine))
                        restingLine.gameObject.SetActive(false);
                    if (_vesselPatchLines.TryGetValue(i, out var restingPatch))
                        restingPatch.gameObject.SetActive(false);
                    continue;
                }

                var isSunOrbit = vessel.DominantBodyId == 1;
                var visible = isSunOrbit || cameraDistance <= 120f;

                seen.Add(i);
                var line = GetOrCreateLine(_vesselLines, i, vesselOrbitWidth, vesselOrbitColor);
                var patch = GetOrCreateLine(_vesselPatchLines, i, vesselOrbitWidth, vesselSoiColor);
                line.gameObject.SetActive(visible);
                if (!visible)
                {
                    patch.gameObject.SetActive(false);
                    continue;
                }

                line.startWidth = lineWidth;
                line.endWidth = lineWidth;
                line.material.SetColor("_Color", vesselOrbitColor);
                patch.startWidth = lineWidth;
                patch.endWidth = lineWidth;
                patch.material.SetColor("_Color", vesselSoiColor);

                var path = GetOrRebuildVesselPath(world, i, vessel, samples, burning);
                if (path == null || path.Current.Count < 2)
                {
                    line.gameObject.SetActive(false);
                    patch.gameObject.SetActive(false);
                    continue;
                }

                var ut = world.UniversalTime;
                DrawForwardSegment(line, path.Current, vessel.DominantBodyId, world, origin, ut, path.Loop);
                if (path.Next.Count >= 2 && path.NextBodyId is int nextId)
                {
                    patch.gameObject.SetActive(true);
                    DrawForwardSegment(patch, path.Next, nextId, world, origin, ut, loop: false);
                }
                else
                {
                    patch.gameObject.SetActive(false);
                }
            }

            RemoveStale(_vesselLines, seen);
            RemoveStale(_vesselPatchLines, seen);
            var stalePaths = new List<int>();
            foreach (var kv in _vesselPathCache)
            {
                if (!seen.Contains(kv.Key))
                    stalePaths.Add(kv.Key);
            }
            foreach (var id in stalePaths)
                _vesselPathCache.Remove(id);
        }

        /// <summary>
        /// World-space LineRenderer width that subtends <paramref name="pixelWidth"/>
        /// screen pixels at <paramref name="cameraDistance"/>:
        /// <c>pixelWidth * distance * 2 * tan(fov/2) / screenHeight</c>.
        /// Capped at <see cref="maxOrbitWorldWidth"/> so a 1e6 zoom-out cannot
        /// produce a ribbon. Closest point on a focused-body orbit is ~cameraDistance
        /// from the camera, so this is the size that matters on screen.
        /// </summary>
        private float PixelConstantWorldWidth(float pixelWidth, float cameraDistance)
        {
            if (pixelWidth <= 0f)
                return 0f;

            if (_unityCamera == null)
                _unityCamera = Camera.main;

            var cam = _unityCamera;
            var pixelHeight = cam != null && cam.pixelHeight > 0
                ? cam.pixelHeight
                : Mathf.Max(Screen.height, 1);
            pixelHeight = Mathf.Max(pixelHeight, 1);

            float worldPerPixel;
            if (cam != null && cam.orthographic)
            {
                worldPerPixel = (2f * cam.orthographicSize) / pixelHeight;
            }
            else
            {
                var fovDeg = cam != null ? cam.fieldOfView : 60f;
                var dist = Mathf.Max(cameraDistance, 0.001f);
                worldPerPixel = 2f * dist * Mathf.Tan(0.5f * fovDeg * Mathf.Deg2Rad) / pixelHeight;
            }

            return Mathf.Min(pixelWidth * worldPerPixel, Mathf.Max(maxOrbitWorldWidth, 0f));
        }

        /// <summary>
        /// Return a cached parent-relative polyline, rebuilding only on a shape /
        /// attractor / sample-count change. Does not call
        /// <see cref="TwoBody.StateFromElements"/> on a hit.
        /// </summary>
        private static CachedOrbit GetOrRebuild(Dictionary<int, CachedOrbit> dict, int key,
            double mu, OrbitalElements elements, int attractorId, int samples)
        {
            if (dict.TryGetValue(key, out var cached) && cached.Matches(elements, attractorId, samples))
                return cached;

            var reuse = cached != null && cached.ParentRelative != null
                        && cached.ParentRelative.Length == samples
                ? cached.ParentRelative
                : null;

            if (!TryBuildSamples(mu, elements, samples, reuse, out var points, out var loop))
            {
                dict.Remove(key);
                return null;
            }

            cached ??= new CachedOrbit();
            cached.ParentRelative = points;
            cached.Count = points.Length;
            cached.Loop = loop;
            cached.RememberShape(elements, attractorId, samples);
            dict[key] = cached;
            return cached;
        }

        private ForwardOrbitPath.Result GetOrRebuildVesselPath(
            Sim.World.World world, int key, RailsVessel vessel, int samples, bool burning)
        {
            var el = vessel.Elements;
            CachedVesselPath cached;
            if (!burning
                && _vesselPathCache.TryGetValue(key, out cached)
                && cached.Matches(el, vessel.DominantBodyId, samples)
                && PathStillValid(cached.Path, world.UniversalTime))
                return cached.Path;

            var path = ForwardOrbitPath.Sample(
                vessel,
                world.Bodies,
                world.BodyPositions,
                world.BodyVelocities,
                world.UniversalTime,
                samples);

            if (path.Current.Count < 2)
            {
                _vesselPathCache.Remove(key);
                return null;
            }

            cached = new CachedVesselPath
            {
                Path = path,
                SemiMajorAxis = el.SemiMajorAxis,
                Eccentricity = el.Eccentricity,
                Inclination = el.Inclination,
                Lan = el.LongitudeOfAscendingNode,
                Aop = el.ArgumentOfPeriapsis,
                Epoch = el.Epoch,
                MeanAnomaly = el.MeanAnomaly,
                AttractorId = vessel.DominantBodyId,
                Samples = samples
            };
            _vesselPathCache[key] = cached;
            return path;
        }

        static bool PathStillValid(ForwardOrbitPath.Result path, double ut)
        {
            if (path == null || path.Current.Count == 0)
                return false;
            if (path.Loop)
                return true;
            // Past the predicted crossing but still on the old body: resample.
            return path.Current[path.Current.Count - 1].Ut >= ut - 1e-3;
        }

        /// <summary>
        /// Sample a planet Keplerian in parent-relative sim metres (float64).
        /// Bound: one closed period from epoch. Hyperbolic: open arc around periapsis.
        /// Crafts use <see cref="ForwardOrbitPath"/> instead.
        /// </summary>
        private static bool TryBuildSamples(double mu, OrbitalElements elements, int samples,
            Vec3[] reuse, out Vec3[] points, out bool loop)
        {
            points = null;
            loop = false;
            if (samples < 3 || mu <= 0.0)
                return false;

            var dest = reuse != null && reuse.Length == samples
                ? reuse
                : new Vec3[samples];

            var a = elements.SemiMajorAxis;
            var e = elements.Eccentricity;

            try
            {
                if (a > 0.0 && e < 1.0)
                {
                    // Equal true anomaly, not equal time: equal-UT clusters at
                    // apoapsis and leaves periapsis as a long chord.
                    for (var i = 0; i < samples; i++)
                    {
                        var nu = System.Math.PI * 2.0 * i / samples;
                        var state = TwoBody.StateFromTrueAnomaly(mu, elements, nu);
                        if (!IsFinite(state.Position))
                            return false;
                        dest[i] = state.Position;
                    }

                    points = dest;
                    loop = true;
                    return true;
                }

                if (a < 0.0 && e > 1.0)
                {
                    var n = TwoBody.MeanMotion(mu, a);
                    if (n <= 0.0 || double.IsNaN(n) || double.IsInfinity(n))
                        return false;

                    var tPeri = elements.Epoch - elements.MeanAnomaly / n;
                    const double span = 6.0;
                    var half = span / n;
                    var denom = samples - 1;
                    for (var i = 0; i < samples; i++)
                    {
                        var t = tPeri + half * (2.0 * i / denom - 1.0);
                        var state = TwoBody.StateFromElements(mu, elements, t);
                        if (!IsFinite(state.Position))
                            return false;
                        dest[i] = state.Position;
                    }

                    points = dest;
                    loop = false;
                    return true;
                }
            }
            catch (System.ArgumentOutOfRangeException)
            {
                return false;
            }

            return false;
        }

        /// <summary>
        /// Project parent-relative sim metres through the same double (parent + rel − origin)
        /// path bodies use, so the line does not jitter against the planet.
        /// </summary>
        private void ProjectRelative(LineRenderer line, Vec3[] src, int count, int attractorId,
            Sim.World.World world, Vec3 originFallback, bool loop)
        {
            if (count < 2)
            {
                line.positionCount = 0;
                return;
            }

            if (_projectBuffer.Length < count)
                _projectBuffer = new Vector3[count];

            var parent = DisplayScale.ResolveBodyInertial(attractorId, world);
            var origin = DisplayScale.ResolveOrigin(originFallback);
            for (var i = 0; i < count; i++)
                _projectBuffer[i] = DisplayScale.SimToDisplay((parent + src[i]) - origin);

            line.loop = loop;
            line.positionCount = count;
            line.SetPositions(_projectBuffer);
        }

        private void DrawForwardSegment(
            LineRenderer line,
            IReadOnlyList<ForwardOrbitPath.Point> pts,
            int attractorId,
            Sim.World.World world,
            Vec3 originFallback,
            double ut,
            bool loop)
        {
            var start = 0;
            if (!loop)
            {
                start = StartIndex(pts, ut);
                if (pts.Count - start < 2)
                {
                    line.gameObject.SetActive(false);
                    return;
                }
            }
            else
            {
                start = StartIndex(pts, ut);
            }

            var n = loop ? pts.Count : pts.Count - start;
            if (n < 2)
            {
                line.gameObject.SetActive(false);
                return;
            }

            if (_projectBuffer.Length < n)
                _projectBuffer = new Vector3[n];

            var parent = DisplayScale.ResolveBodyInertial(attractorId, world);
            var origin = DisplayScale.ResolveOrigin(originFallback);
            for (var i = 0; i < n; i++)
            {
                var src = loop ? pts[(start + i) % pts.Count] : pts[start + i];
                _projectBuffer[i] = DisplayScale.SimToDisplay((parent + src.Relative) - origin);
            }

            line.loop = loop;
            line.positionCount = n;
            line.SetPositions(_projectBuffer);
        }

        private static int StartIndex(IReadOnlyList<ForwardOrbitPath.Point> pts, double ut)
        {
            for (var i = 0; i < pts.Count; i++)
            {
                if (pts[i].Ut >= ut - 1e-6)
                    return i;
            }
            return pts.Count;
        }

        private static bool IsFinite(Vec3 v) =>
            !double.IsNaN(v.X) && !double.IsInfinity(v.X)
            && !double.IsNaN(v.Y) && !double.IsInfinity(v.Y)
            && !double.IsNaN(v.Z) && !double.IsInfinity(v.Z);

        LineRenderer GetOrCreateLine(Dictionary<int, LineRenderer> dict,
            int key, float width, Color color)
        {
            if (dict.TryGetValue(key, out var existing) && existing != null)
                return existing;

            var go = new GameObject($"OrbitLine_{key}");
            // Same parent as the body spheres (SimHost). Unparented lines live in
            // scene-root space; a non-identity host would slide planets off their
            // ellipses. Local identity, camera-relative display coords.
            go.transform.SetParent(transform, false);
            go.transform.localPosition = Vector3.zero;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = Vector3.one;
            var lr = go.AddComponent<LineRenderer>();
            lr.startWidth = width;
            lr.endWidth = width;
            // Local space on an identity-at-origin GO. Positions are already
            // camera-origin-relative display coords from DisplayScale — same as
            // world space here. Do not flip useWorldSpace; parenting is unchanged.
            lr.useWorldSpace = false;
            lr.loop = true;
            lr.numCapVertices = 2;
            lr.startColor = Color.white;
            lr.endColor = Color.white;

            // Use Periapsis/OrbitLine shader — supports tint + alpha blend.
            Shader orbitShader = Shader.Find("Periapsis/OrbitLine");
            var mat = new Material(orbitShader ?? Shader.Find("Sprites/Default"));
            mat.color = color;
            lr.material = mat;

            dict[key] = lr;
            return lr;
        }

        private static void RemoveStale(Dictionary<int, LineRenderer> dict,
            Dictionary<int, CachedOrbit> cache, HashSet<int> seen)
        {
            var stale = new List<int>();
            foreach (var kv in dict)
            {
                if (!seen.Contains(kv.Key))
                    stale.Add(kv.Key);
            }
            foreach (var id in stale)
            {
                if (dict.TryGetValue(id, out var lr) && lr != null)
                    Object.Destroy(lr.gameObject);
                dict.Remove(id);
                cache.Remove(id);
            }
        }

        private static void RemoveStale(Dictionary<int, LineRenderer> dict, HashSet<int> seen)
        {
            var stale = new List<int>();
            foreach (var kv in dict)
            {
                if (!seen.Contains(kv.Key))
                    stale.Add(kv.Key);
            }
            foreach (var id in stale)
            {
                if (dict.TryGetValue(id, out var lr) && lr != null)
                    Object.Destroy(lr.gameObject);
                dict.Remove(id);
            }
        }

        private static BodyRecord FindBody(IReadOnlyList<BodyRecord> bodies, int id)
        {
            for (var i = 0; i < bodies.Count; i++)
                if (bodies[i].Id == id) return bodies[i];
            throw new System.InvalidOperationException($"Body id {id} not found.");
        }

        /// <summary>Get parent body's equatorial radius for moon orbit scaling.</summary>
        private static double? GetParentDisplay(int bodyId, Sim.World.World world)
        {
            foreach (var b in world.Bodies)
            {
                if (b.Id == bodyId && b.EquatorialRadius.HasValue)
                    return b.EquatorialRadius;
            }
            return null;
        }
    }
}
