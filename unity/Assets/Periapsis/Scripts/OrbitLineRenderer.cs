// csc warnings: CS8632 — Unity does not enable nullable ref types by default;
// pragma avoids annotating every file with #nullable for a project-wide setting.
#pragma warning disable CS8632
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
        private readonly Dictionary<int, LineRenderer> _ghostLines = new();
        private readonly Dictionary<int, LineRenderer> _ghostPatchLines = new();
        private readonly Dictionary<int, LineRenderer> _ghostTransferLines = new();
        private readonly Dictionary<int, CachedOrbit> _bodyCache = new();
        private readonly Dictionary<int, CachedVesselPath> _vesselPathCache = new();

        // Cache for ghost line preview to avoid expensive recalculation every frame
        private int _cachedNodeCount = -1;
        private double _cachedNodeUt = -1;
        private ForwardOrbitPath.Result? _cachedPreview;
        private int _cachedVesselIndex = -1;
        private float _lastPreviewCalcTime = -1f; // Real time of last calculation

        // Manoeuvre node marker — small sphere on the ghost line at the burn location.
        private GameObject _nodeMarker;
        
        // Async preview calculation
        private System.Threading.Tasks.Task<ForwardOrbitPath.Result?>? _previewTask;
        private int _previewTaskVesselIndex = -1;
        private int _previewTaskNodeCount = -1;
        private double _previewTaskNodeUt = -1;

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
                && Aop == el.ArgumentOfPeriapsis;
                // Epoch and MeanAnomaly excluded: the path shape depends only on the
                // orbital elements, not the current position. DrawForwardSegment selects
                // the portion to draw based on UT. Including them caused the cache to miss
                // every frame in physics mode (elements change by tiny amounts each step).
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

            var tier = BodyRenderer.ComputeTier(
                cameraDistance, bodyDisplayRadius, closeMultiplier, soiMultiplier);

            UpdateBodyOrbits(world, origin, displayCache, tier, focusBodyId, cameraDistance);

            // Craft close-up: the predicted path is a huge arc through the camera
            // and hides the vessel. Show it again once zoomed out past the body disc.
            var hideVesselOrbit = _camera != null && _camera.HasCraftFocus
                && bodyDisplayRadius > 0f
                && cameraDistance < bodyDisplayRadius * 1.25f;
            UpdateVesselOrbits(world, origin, displayCache, cameraDistance, hideVesselOrbit, tier);

            // Update ghost (preview) line for the primary vessel's manoeuvre plan.
            UpdatePrimaryGhostLine(world, origin);
        }

        private void UpdatePrimaryGhostLine(Sim.World.World world, Vec3 origin)
        {
            var plan = _host?.Session?.ManoeuvrePlan;
            if (plan == null || plan.Count == 0)
            {
                // Hide all ghost lines when no plan exists.
                foreach (var kv in _ghostLines)
                    if (kv.Value != null)
                        kv.Value.gameObject.SetActive(false);
                foreach (var kv in _ghostPatchLines)
                    if (kv.Value != null)
                        kv.Value.gameObject.SetActive(false);
                foreach (var kv in _ghostTransferLines)
                    if (kv.Value != null)
                        kv.Value.gameObject.SetActive(false);
                _cachedNodeCount = -1; // Invalidate cache
                _previewTask = null; // Cancel any pending async calculation
                if (_nodeMarker != null)
                    _nodeMarker.SetActive(false);
                return;
            }

            var vesselIndex = DemoFreePlaySession.PrimaryVesselIndex;
            if (vesselIndex < 0 || vesselIndex >= world.Vessels.Count)
                return;

            var vessel = world.Vessels[vesselIndex].Vessel;
            var selectedNode = plan.SelectedNode;

            // Check if we have a pending async calculation that just completed
            if (_previewTask != null && _previewTask.IsCompleted)
            {
                try
                {
                    _cachedPreview = _previewTask.Result;
                    _cachedVesselIndex = _previewTaskVesselIndex;
                    _cachedNodeCount = _previewTaskNodeCount;
                    _cachedNodeUt = _previewTaskNodeUt;
                    _lastPreviewCalcTime = UnityEngine.Time.realtimeSinceStartup;
                }
                catch
                {
                    _cachedPreview = null;
                }
                _previewTask = null;
            }

            // Check if cache is still valid
            bool cacheValid = _cachedPreview != null
                && _cachedVesselIndex == vesselIndex
                && _cachedNodeCount == plan.Count
                && selectedNode.HasValue
                && _cachedNodeUt == selectedNode.Value.UniversalTime;

            var nodeUt = selectedNode.HasValue ? selectedNode.Value.UniversalTime : -1.0;

            if (!cacheValid && _previewTask == null)
            {
                // Start async calculation on background thread
                _previewTaskVesselIndex = vesselIndex;
                _previewTaskNodeCount = plan.Count;
                _previewTaskNodeUt = nodeUt;
                
                // Capture data needed for calculation (must be done on main thread)
                var bodies = world.Bodies;
                var bodyPositions = world.BodyPositions;
                var bodyVelocities = world.BodyVelocities;
                var ut = world.UniversalTime;
                
                _previewTask = System.Threading.Tasks.Task.Run(() =>
                    plan.Preview(vessel, bodies, bodyPositions, bodyVelocities, ut));
            }

            var attractorId = vessel.DominantBodyId;
            var currentUt = world.UniversalTime;

            UpdateGhostLine(vesselIndex, _cachedPreview, attractorId, world, origin, currentUt);

            // Position the node marker on the ghost line at the burn location.
            UpdateNodeMarker(_cachedPreview, nodeUt, attractorId, world, origin);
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

                // Planet (solar) orbits only once moons are off — System LOD.
                // Moon orbits: SOI / craft-near the parent; gone at System.
                bool visible;
                float alphaMultiplier = 1f;

                if (!isMoonOrbit)
                {
                    visible = tier == BodyLodTier.System;
                }
                else if (tier == BodyLodTier.System)
                {
                    visible = false;
                }
                else if (_camera != null && _camera.HasCraftFocus)
                {
                    visible = parentId == focusBodyId;
                }
                else if (cameraDistance > DisplayScale.ScaleLegacyDisplay(120f))
                {
                    visible = false;
                }
                else
                {
                    switch (tier)
                    {
                        case BodyLodTier.Soi:
                            visible = isMoonOfFocused;
                            alphaMultiplier = isFocusedBody ? dimmedOrbitAlpha : 1f;
                            break;
                        default:
                            visible = false;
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

        private void UpdateVesselOrbits(Sim.World.World world, Vec3 origin, Dictionary<int, Vector3> displayCache, float cameraDistance, bool hideForCloseCraft, BodyLodTier tier)
        {
            var seen = new HashSet<int>();
            var samples = Mathf.Max(3, samplesPerOrbit);
            var lineWidth = PixelConstantWorldWidth(vesselOrbitWidth, cameraDistance);
            var primaryIndex = DemoFreePlaySession.PrimaryVesselIndex;

            for (var i = 0; i < world.Vessels.Count; i++)
            {
                // Only draw orbit lines for the primary (controlled) vessel.
                if (i != primaryIndex)
                {
                    seen.Add(i);
                    if (_vesselLines.TryGetValue(i, out var otherLine))
                        otherLine.gameObject.SetActive(false);
                    if (_vesselPatchLines.TryGetValue(i, out var otherPatch))
                        otherPatch.gameObject.SetActive(false);
                    continue;
                }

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

                var isSunOrbit = VesselDisplay.IsSolarOrbit(vessel.DominantBodyId);
                // Show orbit line in map view or when camera is far enough to see it.
                // The ghost line (manoeuvre preview) is always visible when a node exists,
                // so the orbit line should match that behavior.
                var inMapView = _camera != null && _camera.IsMapView;
                var visible = isSunOrbit
                    || inMapView
                    || (tier != BodyLodTier.System
                        && cameraDistance <= DisplayScale.ScaleLegacyDisplay(120f));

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

                var path = GetOrRebuildVesselPath(world, i, vessel, samples);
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
            RemoveStale(_ghostLines, seen);
            RemoveStale(_ghostPatchLines, seen);
            RemoveStale(_ghostTransferLines, seen);
        }

        /// <summary>
        /// Update the ghost (preview) line for a vessel's manoeuvre plan.
        /// Called by the host when a manoeuvre node preview is available.
        /// Pass <c>null</c> for <paramref name="previewPath"/> to hide the line.
        /// </summary>
        public void UpdateGhostLine(int vesselIndex, ForwardOrbitPath.Result previewPath,
            int attractorId, Sim.World.World world, Vec3 origin, double ut)
        {
            if (previewPath == null || previewPath.Current.Count < 2)
            {
                if (_ghostLines.TryGetValue(vesselIndex, out var existing) && existing != null)
                    existing.gameObject.SetActive(false);
                if (_ghostPatchLines.TryGetValue(vesselIndex, out var existingPatch) && existingPatch != null)
                    existingPatch.gameObject.SetActive(false);
                if (_nodeMarker != null)
                    _nodeMarker.SetActive(false);
                if (_ghostTransferLines.TryGetValue(vesselIndex, out var existingTransfer) && existingTransfer != null)
                    existingTransfer.gameObject.SetActive(false);
                return;
            }

            var ghostColor = new Color(0f, 1f, 1f, 0.8f); // Cyan for current SOI
            var ghostSoiColor = new Color(0f, 0.7f, 0.7f, 0.6f); // Darker cyan for next SOI
            var ghostTransferColor = new Color(0.5f, 1f, 1f, 0.7f); // Bright cyan for transfer arc

            var line = GetOrCreateLine(_ghostLines, vesselIndex, vesselOrbitWidth, ghostColor);
            line.gameObject.SetActive(true);

            var cameraDistance = _camera != null ? _camera.distance : float.MaxValue;
            var lineWidth = PixelConstantWorldWidth(vesselOrbitWidth, cameraDistance);
            line.startWidth = lineWidth;
            line.endWidth = lineWidth;
            line.material.SetColor("_Color", ghostColor);

            DrawForwardSegment(line, previewPath.Current, attractorId, world, origin, ut, loop: false);

            // Draw the next SOI segment if available (intra-SOI patch after SOI change)
            if (previewPath.Next.Count >= 2 && previewPath.NextBodyId is int nextId)
            {
                var patch = GetOrCreateLine(_ghostPatchLines, vesselIndex, vesselOrbitWidth, ghostSoiColor);
                patch.gameObject.SetActive(true);
                patch.startWidth = lineWidth;
                patch.endWidth = lineWidth;
                patch.material.SetColor("_Color", ghostSoiColor);
                DrawForwardSegment(patch, previewPath.Next, nextId, world, origin, ut, loop: false);
            }
            else
            {
                if (_ghostPatchLines.TryGetValue(vesselIndex, out var patch) && patch != null)
                    patch.gameObject.SetActive(false);
            }

            // Draw the heliocentric transfer arc for interplanetary departures
            if (previewPath.Transfer.Count >= 2 && previewPath.TransferAttractorId is int transferAttractorId)
            {
                var transfer = GetOrCreateLine(_ghostTransferLines, vesselIndex, vesselOrbitWidth, ghostTransferColor);
                transfer.gameObject.SetActive(true);
                transfer.startWidth = lineWidth;
                transfer.endWidth = lineWidth;
                transfer.material.SetColor("_Color", ghostTransferColor);
                DrawForwardSegment(transfer, previewPath.Transfer, transferAttractorId, world, origin, ut, loop: false);
            }
            else
            {
                if (_ghostTransferLines.TryGetValue(vesselIndex, out var transfer) && transfer != null)
                    transfer.gameObject.SetActive(false);
            }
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

            var widthCap = DisplayScale.ScaleLegacyDisplay(Mathf.Max(maxOrbitWorldWidth, 0f));
            return Mathf.Min(pixelWidth * worldPerPixel, widthCap);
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
            Sim.World.World world, int key, RailsVessel vessel, int samples)
        {
            var el = vessel.Elements;
            CachedVesselPath cached;
            // The element comparison in Matches already handles staleness from
            // burns — the old !burning guard caused 70K body propagations per
            // frame for coasting crafts in physics mode.
            if (_vesselPathCache.TryGetValue(key, out cached)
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

            // Close the loop manually — see DrawForwardSegment (plan 028).
            var writeCount = count;
            if (loop && writeCount > 0)
            {
                if (_projectBuffer.Length < writeCount + 1)
                    _projectBuffer = new Vector3[writeCount + 1];
                _projectBuffer[writeCount] = _projectBuffer[0];
                writeCount++;
            }

            line.loop = false;
            line.SetPositions(_projectBuffer);
            line.positionCount = writeCount;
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

            // Look up the attractor body's equatorial radius for surface clipping.
            // Points inside the body radius are skipped so the line does not pass
            // through the planet sphere.
            var bodyRadius = GetBodyEquatorialRadius(attractorId, world);

            if (_projectBuffer.Length < n)
                _projectBuffer = new Vector3[n];

            var parent = DisplayScale.ResolveBodyInertial(attractorId, world);
            var origin = DisplayScale.ResolveOrigin(originFallback);
            var writeIdx = 0;
            for (var i = 0; i < n; i++)
            {
                var src = loop ? pts[(start + i) % pts.Count] : pts[start + i];

                // Skip points inside the attracting body's radius.
                if (bodyRadius > 0 && src.Relative.SqrMagnitude < bodyRadius * bodyRadius)
                    continue;

                _projectBuffer[writeIdx] = DisplayScale.SimToDisplay((parent + src.Relative) - origin);
                writeIdx++;
            }

            if (writeIdx < 2)
            {
                line.gameObject.SetActive(false);
                return;
            }

            // Close the loop manually instead of using line.loop = true.
            // Unity's LineRenderer.loop + useWorldSpace=false causes the near-side
            // half of the orbit to vanish (plan 028). Duplicating the first point
            // at the end produces the same visual loop without the bug.
            if (loop && writeIdx > 0)
            {
                if (_projectBuffer.Length < writeIdx + 1)
                    _projectBuffer = new Vector3[writeIdx + 1];
                _projectBuffer[writeIdx] = _projectBuffer[0];
                writeIdx++;
            }

            line.loop = false;
            line.SetPositions(_projectBuffer);
            line.positionCount = writeIdx;
        }

        /// <summary>
        /// Look up a body's equatorial radius (sim metres). Returns 0 when unknown.
        /// </summary>
        private static double GetBodyEquatorialRadius(int bodyId, Sim.World.World world)
        {
            foreach (var b in world.Bodies)
            {
                if (b.Id == bodyId && b.EquatorialRadius is double r && r > 0)
                    return r;
            }
            return 0;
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

        /// <summary>
        /// Lazily create the manoeuvre node marker — a small sphere using the
        /// <c>Periapsis/DebugMarker</c> shader (ZTest Always) so it is visible
        /// through planet geometry.
        /// </summary>
        private GameObject GetOrCreateNodeMarker()
        {
            if (_nodeMarker != null)
                return _nodeMarker;

            _nodeMarker = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            _nodeMarker.name = "ManoeuvreNodeMarker";
            _nodeMarker.transform.SetParent(transform, false);

            // Remove the default collider — it is a visual-only marker.
            var collider = _nodeMarker.GetComponent<Collider>();
            if (collider != null)
                Object.Destroy(collider);

            // Use the DebugMarker shader (ZTest Always) so the sphere is visible
            // through planet geometry. The shader fragment returns _Color and
            // ignores vertex colour, so the colour must be set on the material.
            var markerShader = Shader.Find("Periapsis/DebugMarker");
            var mat = new Material(markerShader ?? Shader.Find("Standard"));
            mat.color = new Color(0.2f, 0.5f, 1f, 1f); // Bright blue
            _nodeMarker.GetComponent<Renderer>().sharedMaterial = mat;

            return _nodeMarker;
        }

        /// <summary>
        /// Position and show the node marker at the manoeuvre node's location on
        /// the ghost (preview) line. Hides the marker when the preview is null or
        /// the node UT is outside the sample range.
        /// </summary>
        private void UpdateNodeMarker(ForwardOrbitPath.Result preview, double nodeUt,
            int attractorId, Sim.World.World world, Vec3 originFallback)
        {
            if (preview == null || preview.Current.Count < 2 || nodeUt < 0)
            {
                if (_nodeMarker != null)
                    _nodeMarker.SetActive(false);
                return;
            }

            var pts = preview.Current;

            // Find the two samples bracketing the node UT and interpolate.
            int idx = FindSampleIndexAtUt(pts, nodeUt);
            Vec3 relPos;
            if (idx <= 0)
            {
                relPos = pts[0].Relative;
            }
            else if (idx >= pts.Count)
            {
                relPos = pts[pts.Count - 1].Relative;
            }
            else
            {
                var p0 = pts[idx - 1];
                var p1 = pts[idx];
                var span = p1.Ut - p0.Ut;
                var t = span > 1e-9 ? (nodeUt - p0.Ut) / span : 0.0;
                t = System.Math.Max(0.0, System.Math.Min(1.0, t));
                relPos = new Vec3(
                    p0.Relative.X + (p1.Relative.X - p0.Relative.X) * t,
                    p0.Relative.Y + (p1.Relative.Y - p0.Relative.Y) * t,
                    p0.Relative.Z + (p1.Relative.Z - p0.Relative.Z) * t);
            }

            // Convert sim → display (same projection as the ghost line).
            var parent = DisplayScale.ResolveBodyInertial(attractorId, world);
            var origin = DisplayScale.ResolveOrigin(originFallback);
            var displayPos = DisplayScale.SimToDisplay((parent + relPos) - origin);

            var marker = GetOrCreateNodeMarker();
            marker.SetActive(true);
            marker.transform.position = displayPos;

            // Small dot — pixel-constant like orbit lines, slightly smaller than the vessel line.
            var cameraDistance = _camera != null ? _camera.distance : float.MaxValue;
            var dotSize = PixelConstantWorldWidth(4f, cameraDistance);
            marker.transform.localScale = Vector3.one * dotSize;
        }

        /// <summary>
        /// Find the index of the first sample at or after <paramref name="ut"/>.
        /// Returns 0 when the UT is before all samples, <c>count</c> when after all.
        /// </summary>
        private static int FindSampleIndexAtUt(IReadOnlyList<ForwardOrbitPath.Point> pts, double ut)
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
            // Transparent orbit lines must not cast shadows — they are overlay
            // polylines, not solid geometry.
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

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
