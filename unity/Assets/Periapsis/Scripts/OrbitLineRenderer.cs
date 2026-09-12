// csc warnings: CS8632 — Unity does not enable nullable ref types by default;
// pragma avoids annotating every file with #nullable for a project-wide setting.
#pragma warning disable CS8632
using System.Collections.Generic;
using UnityEngine;
using TMPro;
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
        /// <summary>
        /// Small component holding the node index for a marker GameObject.
        /// Attached to each node marker so interaction code can identify which node it represents.
        /// </summary>
        /// <summary>
        /// Carries the plan index of the node a marker represents, so the map-side
        /// interaction can resolve a raycast hit back to a node. Public because that
        /// interaction lives in a separate script.
        /// </summary>
        public sealed class NodeMarkerIndex : MonoBehaviour
        {
            public int NodeIndex { get; set; }
        }

        /// <summary>
        /// Layer for manoeuvre node markers, reserved and dedicated so map picking
        /// can raycast only this layer without hitting other objects.
        /// </summary>
        public const int ManoeuvreNodeMarkerLayer = 20;
        private DemoFreePlayHost _host;
        private SolarSystemCamera _camera;
        private BodyRenderer _bodyRenderer;
        private Camera _unityCamera;

        [Header("Orbit")]
        [Tooltip("Number of sample points per orbit path. Body ellipses need " +
                 "thousands: 128 chords on a home-body year sit ~3 body-diameters inside the real path.")]
        public int samplesPerOrbit = 2048;

        [Tooltip("Sample count for the active vessel's own path while it is under thrust. " +
                 "A burning vessel's elements change every tick, so its path is rebuilt up to " +
                 "20x/sec instead of served from cache; at 2048 samples each rebuild measured " +
                 "~22 ms and cost half the frame rate (267 -> 150 fps). The orbit is a moving " +
                 "target while burning, so a coarser polyline is visually equivalent. Coasting " +
                 "vessels keep the full count — their path is cached and costs nothing.")]
        public int samplesPerOrbitWhileBurning = 256;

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

        /// <summary>
        /// Camera-to-craft distance (metres) below which the active vessel's predicted path is
        /// hidden. At closer range the orbit is a huge arc through the camera that obscures the
        /// craft itself. Absolute, not relative to the body being orbited.
        /// </summary>
        public float craftOrbitHideMetres = 400f;

        private readonly Dictionary<int, LineRenderer> _bodyLines = new();
        private readonly Dictionary<int, LineRenderer> _vesselLines = new();
        private readonly Dictionary<int, LineRenderer> _vesselPatchLines = new();
        private readonly Dictionary<int, LineRenderer> _ghostLines = new();
        private readonly Dictionary<int, LineRenderer> _ghostPatchLines = new();
        private readonly Dictionary<int, LineRenderer> _ghostTransferLines = new();
        private readonly Dictionary<int, CachedOrbit> _bodyCache = new();
        private readonly Dictionary<int, CachedVesselPath> _vesselPathCache = new();

        // Cache for chained segment preview to avoid expensive recalculation every frame
        private int _cachedNodeCount = -1;
        private IReadOnlyList<ForwardOrbitPath.Result>? _cachedChainedSegments;
        private int _cachedVesselIndex = -1;
        private float _lastPreviewCalcTime = -1f; // Real time of last calculation

        /// <summary>
        /// Ghost-orbit sample points pre-converted to the inertial frame using the same
        /// body positions the async preview captured.  Rendering these with
        /// <c>DrawForwardSegmentInertial</c> avoids the body-drift bug: the old code added
        /// the <em>current</em> body position to <em>capture-time</em> relative positions,
        /// shifting the entire ghost orbit (and node markers) by however far the body
        /// moved between capture and render — easily enough to put the node on the wrong
        /// side of the planet.
        /// </summary>
        private IReadOnlyList<ChainedSegmentInertial>? _cachedGhostInertial;
        private IReadOnlyDictionary<int, Vec3>? _capturedBodyPositions;
        /// <summary>Body positions that were used to convert <see cref="_cachedGhostInertial"/>.
        /// Updated only when a task result is accepted — never when a new task starts —
        /// so drift compensation always matches the cached inertial data.</summary>
        private IReadOnlyDictionary<int, Vec3>? _cachedCapturedBodyPositions;

        // Manoeuvre node markers — pool of spheres (one per node) on ghost lines.
        // Each marker has a NodeMarkerIndex component to track its node index.
        private List<GameObject> _nodeMarkers = new();
        // Per-node arrows showing Δv direction from basis at that node's epoch.
        private List<GameObject> _burnDirectionArrows = new();

        // Apoapsis / periapsis markers for the primary vessel's orbit.
        private GameObject? _peMarker;
        private GameObject? _apMarker;
        private GameObject? _peLabel;
        private GameObject? _apLabel;
        private const float ApPeMarkerScale = 0.015f;
        private static readonly Color PeColor = new Color(1f, 0.55f, 0.1f, 1f);
        private static readonly Color ApColor = new Color(0.2f, 0.75f, 1f, 1f);

        // Async preview calculation for chained segments
        private System.Threading.Tasks.Task<IReadOnlyList<ForwardOrbitPath.Result>?>? _previewTask;
        private int _previewTaskVesselIndex = -1;
        private int _previewTaskNodeCount = -1;
        private int _cachedPlanHash;
        private int _previewTaskPlanHash;
        private float _lastPreviewLaunchTime;

        /// <summary>
        /// Minimum interval between preview task launches. During a burn the node's Δv changes
        /// every tick, which would otherwise launch a new async chain computation continuously.
        /// 200 ms is visually indistinguishable from per-frame for a slowly-shrinking ghost orbit.
        /// </summary>
        private const float PreviewLaunchThrottle = 0.2f;

        private readonly List<ForwardOrbitPath.Result> _pickablePaths = new List<ForwardOrbitPath.Result>();
        private Vec3 _lastRenderOrigin;

        /// <summary>
        /// The trajectories drawn this frame that a manoeuvre node can be placed on: the primary
        /// vessel's own forward path plus one planned segment per node. Published so map
        /// interaction hit-tests the very geometry on screen instead of re-sampling the sim
        /// itself — re-sampling was both ruinously slow per frame and used a different origin,
        /// so the picked point did not line up with the drawn line.
        /// </summary>
        public IReadOnlyList<ForwardOrbitPath.Result> PickablePaths { get { return _pickablePaths; } }

        /// <summary>
        /// Number of pickable trajectories published this frame. Exposed as a plain int so it
        /// can be inspected from tooling that cannot reference the sim assembly.
        /// </summary>
        public int PickablePathCount { get { return _pickablePaths.Count; } }

        // ── Temporary instrumentation (plan 033 perf investigation) ──
        /// <summary>Milliseconds spent in the body-orbit pass last frame.</summary>
        public double ProfileBodyOrbitsMs;
        /// <summary>Milliseconds spent in the vessel-orbit pass last frame.</summary>
        public double ProfileVesselOrbitsMs;
        /// <summary>Milliseconds spent in the manoeuvre ghost pass last frame.</summary>
        public double ProfileGhostMs;
        /// <summary>Milliseconds spent projecting points and uploading to LineRenderers.</summary>
        public double ProfileDrawSegmentMs;
        /// <summary>Points uploaded to LineRenderers last frame.</summary>
        public int ProfilePointsUploaded;

        /// <summary>Camera origin used for this frame's projection; pair with <see cref="PickablePaths"/>.</summary>
        public Vec3 LastRenderOrigin { get { return _lastRenderOrigin; } }

        /// <summary>Seconds before the preview is recomputed even if the plan has not changed.</summary>
        private const float PreviewRefreshSeconds = 0.25f;

        /// <summary>Minimum seconds between vessel orbit path rebuilds (~20 Hz).
        /// During a burn the elements change every frame; recomputing the full
        /// ForwardOrbitPath.Sample each time tanks the frame rate.</summary>
        private const float VesselPathRebuildInterval = 0.05f;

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
        /// <summary>
        /// Relative tolerance for comparing orbital elements across a rails cache lookup.
        /// <para>
        /// <c>RailsPropagator.Step</c> round-trips the vessel's state through
        /// <c>SphereOfInfluence.TransitionToBody</c> on EVERY physics tick, even while coasting
        /// with no burn — the state→elements conversion is not the bit-exact inverse of
        /// elements→state, so a, e, i, Ω, ω pick up ~1e-12 relative noise each tick. Comparing
        /// with <c>==</c> (as this used to) therefore never matches twice in a row: the vessel
        /// path cache missed every single frame, and the full 2048-sample
        /// <c>ForwardOrbitPath.Sample</c> re-ran synchronously in <c>LateUpdate</c> — measured at
        /// ~116 ms of a ~54 ms frame (18 fps) with a single coasting vessel and no manoeuvre
        /// nodes at all. A real burn changes these elements by many orders of magnitude more
        /// than this tolerance, so it is not lost in the noise floor.
        /// </para>
        /// </summary>
        private const double ElementsRelativeTolerance = 1e-9;

        private static bool ElementsNearlyEqual(double a, double b) =>
            System.Math.Abs(a - b)
                <= ElementsRelativeTolerance * System.Math.Max(1.0, System.Math.Max(System.Math.Abs(a), System.Math.Abs(b)));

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
                && ElementsNearlyEqual(SemiMajorAxis, el.SemiMajorAxis)
                && ElementsNearlyEqual(Eccentricity, el.Eccentricity)
                && ElementsNearlyEqual(Inclination, el.Inclination)
                && ElementsNearlyEqual(Lan, el.LongitudeOfAscendingNode)
                && ElementsNearlyEqual(Aop, el.ArgumentOfPeriapsis);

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
            public float LastRebuildTime;

            public bool Matches(in OrbitalElements el, int attractorId, int samples) =>
                Path != null
                && Samples == samples
                && AttractorId == attractorId
                && ElementsNearlyEqual(SemiMajorAxis, el.SemiMajorAxis)
                && ElementsNearlyEqual(Eccentricity, el.Eccentricity)
                && ElementsNearlyEqual(Inclination, el.Inclination)
                && ElementsNearlyEqual(Lan, el.LongitudeOfAscendingNode)
                && ElementsNearlyEqual(Aop, el.ArgumentOfPeriapsis);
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
            _lastRenderOrigin = origin;
            _pickablePaths.Clear();
            ProfileDrawSegmentMs = 0;
            ProfilePointsUploaded = 0;
            var displayCache = new Dictionary<int, Vector3>();

            // Compute LOD tier independently (same pure function as BodyRenderer).
            var focusBodyId = _camera != null ? _camera.LodFocusBodyId : -1;
            var cameraDistance = _camera != null ? _camera.distance : float.MaxValue;
            var bodyDisplayRadius = _camera != null ? _camera.FocusedBodyDisplayRadius : 0f;
            var closeMultiplier = _bodyRenderer != null ? _bodyRenderer.closeLodMultiplier : 8f;
            var soiMultiplier = _bodyRenderer != null ? _bodyRenderer.soiLodMultiplier : 15f;

            var tier = BodyRenderer.ComputeTier(
                cameraDistance, bodyDisplayRadius, closeMultiplier, soiMultiplier);

            var _swBody = System.Diagnostics.Stopwatch.StartNew();
            UpdateBodyOrbits(world, origin, displayCache, tier, focusBodyId, cameraDistance);
            _swBody.Stop();
            ProfileBodyOrbitsMs = _swBody.Elapsed.TotalMilliseconds;

            // Craft close-up: the predicted path is a huge arc sweeping through the camera
            // and hides the vessel, so it is suppressed when the camera is right on the craft.
            //
            // This was previously `cameraDistance < bodyDisplayRadius * 1.25f`. Both sides are
            // display units (display = metres x WorldScale.Factor), so the Factor cancels and
            // the test reduces to `cameraMetres < bodyRadiusMetres * 1.25` — about 750 km at
            // home-body scale. In normal flight view the camera is always far nearer the craft
            // than that, so the vessel's own path was hidden at every zoom level and only map
            // view ever showed it. The cut-off is about how close the camera is to the CRAFT,
            // which has nothing to do with the body's radius, so it is now an absolute distance.
            var cameraMetres = WorldScale.Factor > 0f
                ? cameraDistance / WorldScale.Factor
                : float.MaxValue;
            var hideVesselOrbit = _camera != null
                && _camera.HasCraftFocus
                && !_camera.IsMapView
                && cameraMetres < craftOrbitHideMetres;
            var _swVessel = System.Diagnostics.Stopwatch.StartNew();
            UpdateVesselOrbits(world, origin, displayCache, cameraDistance, hideVesselOrbit, tier);
            _swVessel.Stop();
            ProfileVesselOrbitsMs = _swVessel.Elapsed.TotalMilliseconds;

            // Update ghost (preview) line for the primary vessel's manoeuvre plan.
            var _swGhost = System.Diagnostics.Stopwatch.StartNew();
            UpdatePrimaryGhostLine(world, origin);
            _swGhost.Stop();
            ProfileGhostMs = _swGhost.Elapsed.TotalMilliseconds;
        }

        private void UpdatePrimaryGhostLine(Sim.World.World world, Vec3 origin)
        {
            var plan = _host?.Session?.ManoeuvrePlan;
            if (plan == null || plan.Count == 0)
            {
                // Hide all ghost lines and markers when no plan exists.
                foreach (var kv in _ghostLines)
                    if (kv.Value != null)
                        kv.Value.gameObject.SetActive(false);
                foreach (var kv in _ghostPatchLines)
                    if (kv.Value != null)
                        kv.Value.gameObject.SetActive(false);
                foreach (var kv in _ghostTransferLines)
                    if (kv.Value != null)
                        kv.Value.gameObject.SetActive(false);
                HideNodeMarkers();
                HideBurnDirectionArrows();
                _cachedNodeCount = -1; // Invalidate cache
                _cachedGhostInertial = null;
                _cachedCapturedBodyPositions = null;
                _previewTask = null; // Cancel any pending async calculation
                return;
            }

            var vesselIndex = DemoFreePlaySession.PrimaryVesselIndex;
            if (vesselIndex < 0 || vesselIndex >= world.Vessels.Count)
                return;

            var vessel = world.Vessels[vesselIndex].Vessel;

            // Check if we have a pending async calculation that just completed
            if (_previewTask != null && _previewTask.IsCompleted)
            {
                try
                {
                    _cachedChainedSegments = _previewTask.Result;
                    _cachedVesselIndex = _previewTaskVesselIndex;
                    _cachedNodeCount = _previewTaskNodeCount;

                    // Convert to inertial using the SAME body positions the async task
                    // used for computation.  This is the body-drift fix: the old code
                    // rendered relative positions + current body position, but the body
                    // moves between capture and render, shifting the ghost orbit and
                    // node markers by the body displacement.
                    if (_cachedChainedSegments != null && _capturedBodyPositions != null)
                    {
                        _cachedGhostInertial = ConvertToInertial(_cachedChainedSegments, _capturedBodyPositions);
                        _cachedCapturedBodyPositions = _capturedBodyPositions;
                    }
                    else
                    {
                        _cachedGhostInertial = null;
                        _cachedCapturedBodyPositions = null;
                    }

                    // Accept the result even if the plan changed while the task was
                    // running — display it immediately so the ghost orbit never flashes
                    // away.  Store the task's plan hash so the cache validity check
                    // below sees the mismatch and starts a fresh task right away.
                    _cachedPlanHash = _previewTaskPlanHash;
                    _lastPreviewCalcTime = UnityEngine.Time.realtimeSinceStartup;
                }
                catch
                {
                    _cachedChainedSegments = null;
                    _cachedGhostInertial = null;
                }
                _previewTask = null;
            }

            // Cache validity. This used to key on vessel index and node COUNT alone, which
            // meant editing a node's Δv never invalidated it — the preview simply never
            // recomputed, and even a 16 km/s prograde burn drew the unchanged path. The hash
            // covers every node's epoch and all three components, and the timer additionally
            // refreshes so the path keeps up with the vessel as it moves along its orbit.
            var planHash = ComputePlanHash(plan);
            var age = UnityEngine.Time.realtimeSinceStartup - _lastPreviewCalcTime;
            bool cacheValid = _cachedChainedSegments != null
                && _cachedVesselIndex == vesselIndex
                && _cachedNodeCount == plan.Count
                && _cachedPlanHash == planHash
                && age >= 0f && age < PreviewRefreshSeconds;

            if (!cacheValid && _previewTask == null)
            {
                // Throttle: during a burn the hash changes every tick. Don't launch a new
                // async chain computation more often than PreviewLaunchThrottle — the ghost
                // orbit shape changes slowly enough that 200 ms is visually indistinguishable.
                var now = UnityEngine.Time.realtimeSinceStartup;
                if (now - _lastPreviewLaunchTime < PreviewLaunchThrottle
                    && _cachedChainedSegments != null
                    && _cachedNodeCount == plan.Count)
                {
                    // Keep stale segments visible; skip launch this frame.
                }
                else
                {
                    // Only clear the displayed segments when the node count changed —
                    // that is the case where the marker loop could index past the new
                    // plan's count.  When only the delta-v changed (same count), keep
                    // the old segments visible so the ghost orbit and node markers
                    // don't vanish during the async recomputation.  On completion the
                    // task's own hash is stored, so the very next frame sees a mismatch
                    // and queues a fresh task (subject to the throttle above) — that is
                    // what keeps Δv handle drags responsive without a dirty flag.
                    if (_cachedNodeCount != plan.Count)
                    {
                        _cachedChainedSegments = null;
                        _cachedGhostInertial = null;
                    }

                    // Start async calculation on background thread
                    _previewTaskVesselIndex = vesselIndex;
                    _previewTaskNodeCount = plan.Count;
                    _previewTaskPlanHash = planHash;
                    _lastPreviewLaunchTime = now;

                    // Capture data needed for calculation (must be done on main thread)
                    var bodies = world.Bodies;
                    var bodyPositions = world.BodyPositions;
                    var bodyVelocities = world.BodyVelocities;

                    // Snapshot the body positions so we can convert the result to inertial
                    // using the SAME positions the async task used (body-drift fix).
                    _capturedBodyPositions = new Dictionary<int, Vec3>(bodyPositions);

                    _previewTask = System.Threading.Tasks.Task.Run(() =>
                        plan.GetChainedSegments(vessel, bodies, bodyPositions, bodyVelocities, maxSamplesPerSegment: 200));
                }
            }

            var attractorId = vessel.DominantBodyId;
            var currentUt = world.UniversalTime;

            // Update all ghost segments (one per node)
            // Planned segments are pickable too — that is what lets a node be placed on the
            // path an earlier node produces.
            if (_cachedChainedSegments != null)
            {
                for (int i = 0; i < _cachedChainedSegments.Count; i++)
                    if (_cachedChainedSegments[i] != null)
                        _pickablePaths.Add(_cachedChainedSegments[i]);
            }

            UpdateChainedGhostLines(vesselIndex, _cachedGhostInertial, plan, attractorId, world, origin, currentUt);

            // Update all node markers and burn-direction arrows
            UpdateNodeMarkersAndArrows(plan, _cachedGhostInertial, vessel, world, origin);
        }

        /// <summary>
        /// Content hash of the plan: every node's burn epoch and all three Δv components.
        /// Any edit changes it, which is what forces the preview to be recomputed.
        /// </summary>
        private static int ComputePlanHash(Sim.Vessel.ManoeuvrePlan plan)
        {
            unchecked
            {
                var h = 17;
                var nodes = plan.Nodes;
                for (int i = 0; i < nodes.Count; i++)
                {
                    var n = nodes[i];
                    h = h * 31 + n.UniversalTime.GetHashCode();
                    h = h * 31 + n.DeltaVPrograde.GetHashCode();
                    h = h * 31 + n.DeltaVNormal.GetHashCode();
                    h = h * 31 + n.DeltaVRadial.GetHashCode();
                }
                return h;
            }
        }

        // ── Manoeuvre node rendering ──

        /// <summary>
        /// Update all ghost line segments, one per node, from chained preview.
        /// Uses inertial-converted points so the ghost orbit is not shifted by body drift.
        /// </summary>
        private void UpdateChainedGhostLines(
            int vesselIndex,
            IReadOnlyList<ChainedSegmentInertial>? segments,
            Periapsis.Sim.Vessel.ManoeuvrePlan plan,
            int attractorId,
            Sim.World.World world,
            Vec3 origin,
            double ut)
        {
            if (segments == null || segments.Count == 0)
            {
                // Hide all ghost lines when segments unavailable
                foreach (var kv in _ghostLines)
                    if (kv.Value != null)
                        kv.Value.gameObject.SetActive(false);
                foreach (var kv in _ghostPatchLines)
                    if (kv.Value != null)
                        kv.Value.gameObject.SetActive(false);
                foreach (var kv in _ghostTransferLines)
                    if (kv.Value != null)
                        kv.Value.gameObject.SetActive(false);
                return;
            }

            var ghostColor = new Color(0f, 1f, 1f, 0.8f); // Cyan for current SOI
            var ghostSoiColor = new Color(0f, 0.7f, 0.7f, 0.6f); // Darker cyan for next SOI
            var ghostTransferColor = new Color(0.5f, 1f, 1f, 0.7f); // Bright cyan for transfer arc

            var cameraDistance = _camera != null ? _camera.distance : float.MaxValue;
            var lineWidth = PixelConstantWorldWidth(vesselOrbitWidth, cameraDistance);

            // Hide old segments beyond what we need
            for (int i = segments.Count; i < 100; i++)
            {
                var keyMain = vesselIndex * 1000 + i;
                var keyPatch = vesselIndex * 1000 + i + 100;
                var keyTransfer = vesselIndex * 1000 + i + 200;

                if (_ghostLines.TryGetValue(keyMain, out var line) && line != null)
                    line.gameObject.SetActive(false);
                if (_ghostPatchLines.TryGetValue(keyPatch, out var patch) && patch != null)
                    patch.gameObject.SetActive(false);
                if (_ghostTransferLines.TryGetValue(keyTransfer, out var transfer) && transfer != null)
                    transfer.gameObject.SetActive(false);
            }

            // Draw one segment per node
            for (int i = 0; i < segments.Count; i++)
            {
                var segment = segments[i];
                if (segment == null || segment.Current.Length < 2)
                    continue;

                var keyMain = vesselIndex * 1000 + i;
                var line = GetOrCreateLine(_ghostLines, keyMain, vesselOrbitWidth, ghostColor);
                line.gameObject.SetActive(true);
                line.startWidth = lineWidth;
                line.endWidth = lineWidth;
                line.material.SetColor("_Color", ghostColor);

                var segmentAttractorId = attractorId;
                DrawForwardSegmentInertial(line, segment.Current, segmentAttractorId, world, origin, ut, loop: segment.Loop);

                // Draw SOI patch if available
                if (segment.Next.Length >= 2 && segment.NextBodyId is int nextId)
                {
                    var keyPatch = vesselIndex * 1000 + i + 100;
                    var patch = GetOrCreateLine(_ghostPatchLines, keyPatch, vesselOrbitWidth, ghostSoiColor);
                    patch.gameObject.SetActive(true);
                    patch.startWidth = lineWidth;
                    patch.endWidth = lineWidth;
                    patch.material.SetColor("_Color", ghostSoiColor);
                    DrawForwardSegmentInertial(patch, segment.Next, nextId, world, origin, ut, loop: false);
                }
                else
                {
                    var keyPatch = vesselIndex * 1000 + i + 100;
                    if (_ghostPatchLines.TryGetValue(keyPatch, out var patch) && patch != null)
                        patch.gameObject.SetActive(false);
                }

                // Draw transfer arc for interplanetary if available
                if (segment.Transfer.Length >= 2 && segment.TransferAttractorId is int transferId)
                {
                    var keyTransfer = vesselIndex * 1000 + i + 200;
                    var transfer = GetOrCreateLine(_ghostTransferLines, keyTransfer, vesselOrbitWidth, ghostTransferColor);
                    transfer.gameObject.SetActive(true);
                    transfer.startWidth = lineWidth;
                    transfer.endWidth = lineWidth;
                    transfer.material.SetColor("_Color", ghostTransferColor);
                    DrawForwardSegmentInertial(transfer, segment.Transfer, transferId, world, origin, ut, loop: false);
                }
                else
                {
                    var keyTransfer = vesselIndex * 1000 + i + 200;
                    if (_ghostTransferLines.TryGetValue(keyTransfer, out var transfer) && transfer != null)
                        transfer.gameObject.SetActive(false);
                }
            }
        }

        /// <summary>
        /// Update node markers (one per node) and burn-direction arrows from cached segments.
        /// Uses inertial-converted points so node markers are not shifted by body drift.
        /// </summary>
        private void UpdateNodeMarkersAndArrows(
            Periapsis.Sim.Vessel.ManoeuvrePlan plan,
            IReadOnlyList<ChainedSegmentInertial>? segments,
            Periapsis.Sim.Vessel.RailsVessel liveVessel,
            Sim.World.World world,
            Vec3 origin)
        {
            if (segments == null || segments.Count == 0)
            {
                HideNodeMarkers();
                HideBurnDirectionArrows();
                return;
            }

            var cameraDistance = _camera != null ? _camera.distance : float.MaxValue;
            var markerSize = PixelConstantWorldWidth(12f, cameraDistance);
            var arrowSize = PixelConstantWorldWidth(6f, cameraDistance);
            var arrowWidth = PixelConstantWorldWidth(1.5f, cameraDistance);

            // Ensure we have enough markers and arrows
            while (_nodeMarkers.Count < segments.Count)
                _nodeMarkers.Add(CreateNodeMarker());
            while (_burnDirectionArrows.Count < segments.Count)
                _burnDirectionArrows.Add(CreateBurnDirectionArrow());

            // Hide extra markers and arrows
            for (int i = segments.Count; i < _nodeMarkers.Count; i++)
                if (_nodeMarkers[i] != null)
                    _nodeMarkers[i].SetActive(false);
            for (int i = segments.Count; i < _burnDirectionArrows.Count; i++)
                if (_burnDirectionArrows[i] != null)
                    _burnDirectionArrows[i].SetActive(false);

            var selectedIndex = plan.SelectedIndex;
            var attractorId = liveVessel.DominantBodyId;
            var bodies = world.Bodies;
            var bodyPositions = world.BodyPositions;
            var bodyVelocities = world.BodyVelocities;

            // Drift compensation for node markers — same logic as DrawForwardSegmentInertial.
            var currentBodyPos = DisplayScale.ResolveBodyInertial(attractorId, world);
            var capturedBodyPos = _cachedCapturedBodyPositions != null
                && _cachedCapturedBodyPositions.TryGetValue(attractorId, out var cbp2)
                ? cbp2 : currentBodyPos;
            var markerDrift = currentBodyPos - capturedBodyPos;

            // Compute all node bases once (O(N)) instead of per-node (O(N²)).
            var allBases = plan.GetAllNodeBasesAtEpoch(liveVessel, bodies, bodyPositions, bodyVelocities);

            // Update each marker and arrow
            for (int i = 0; i < segments.Count; i++)
            {
                var segment = segments[i];
                if (segment == null || segment.Current.Length < 2)
                {
                    if (_nodeMarkers[i] != null)
                        _nodeMarkers[i].SetActive(false);
                    if (_burnDirectionArrows[i] != null)
                        _burnDirectionArrows[i].SetActive(false);
                    continue;
                }

                var nodeMarker = _nodeMarkers[i];
                var arrowMarker = _burnDirectionArrows[i];

                var node = plan.Nodes[i];
                var nodeUt = node.UniversalTime;

                // Find position on segment for marker — inertial, with drift compensation
                // so the marker follows the body during time warp.
                Vec3 markerWorldPos = FindNodePositionOnSegmentInertial(segment.Current, nodeUt) + markerDrift;
                if (!markerWorldPos.Equals(Vec3.Zero) || nodeUt > 0)
                {
                    nodeMarker.SetActive(true);
                    // Project from sim to display space, subtracting the camera origin
                    var displayPos = DisplayScale.SimToDisplay(markerWorldPos - origin);
                    nodeMarker.transform.position = displayPos;
                    nodeMarker.transform.localScale = Vector3.one * markerSize;

                    // Visual distinction for selected node
                    var markerRenderer = nodeMarker.GetComponent<Renderer>();
                    if (markerRenderer != null)
                    {
                        var mat = markerRenderer.sharedMaterial;
                        if (i == selectedIndex)
                        {
                            // Bright green for selected
                            mat.color = new Color(0f, 1f, 0f, 1f);
                        }
                        else
                        {
                            // Bright blue for unselected
                            mat.color = new Color(0.2f, 0.5f, 1f, 1f);
                        }
                    }
                }
                else
                {
                    nodeMarker.SetActive(false);
                }

                // Update burn-direction arrow at node epoch
                var basis = allBases != null && i < allBases.Length ? allBases[i] : null;
                if (basis.HasValue && markerWorldPos.Magnitude > 0.0)
                {
                    arrowMarker.SetActive(true);
                    // NOTE: the arrow's LineRenderer runs useWorldSpace = false on a GameObject
                    // parented at identity, exactly like the orbit lines below (see the comment at
                    // BuildLine). The positions fed to it are already camera-origin-relative display
                    // coords, so local == world. Do NOT set transform.position here: that moves the
                    // GameObject off identity and the already-origin-relative points are then offset
                    // a second time, drawing the arrow far from its node.

                    // Build Δv vector in the orbital frame
                    var deltaVFrame = new Vec3(
                        node.DeltaVRadial,
                        node.DeltaVPrograde,
                        node.DeltaVNormal);

                    // Convert to inertial via basis
                    var basisValue = basis.Value;
                    var deltaVInertial = basisValue.Radial * deltaVFrame.X
                        + basisValue.Prograde * deltaVFrame.Y
                        + basisValue.Normal * deltaVFrame.Z;

                    // Arrow in display space for pixel-constant sizing
                    if (deltaVInertial.Magnitude > 1e-6)
                    {
                        var startDisplay = DisplayScale.SimToDisplay(markerWorldPos - origin);

                        // Normalize the Δv direction and scale in display space
                        var arrowDir = deltaVInertial / deltaVInertial.Magnitude;

                        // Convert direction to display space by testing two points
                        var testPoint = markerWorldPos + arrowDir * 1000.0;
                        var testDisplay = DisplayScale.SimToDisplay(testPoint - origin);
                        var displayDir = testDisplay - startDisplay;

                        if (displayDir.magnitude > 1e-6f)
                        {
                            displayDir = displayDir.normalized;
                            var endDisplay = startDisplay + displayDir * arrowSize;
                            UpdateBurnDirectionArrow(arrowMarker, startDisplay, endDisplay, arrowWidth);
                        }
                        else
                        {
                            arrowMarker.SetActive(false);
                        }
                    }
                    else
                    {
                        arrowMarker.SetActive(false);
                    }
                }
                else
                {
                    arrowMarker.SetActive(false);
                }
            }
        }

        /// <summary>
        /// Find the position of a node on its segment by interpolating the sample points.
        /// Returns the inertial position of the node, or zero if not found.
        /// </summary>
        private Vec3 FindNodePositionOnSegment(
            ForwardOrbitPath.Result segment,
            double nodeUt,
            int attractorId,
            Sim.World.World world,
            Vec3 origin)
        {
            if (segment == null || segment.Current.Count < 2 || nodeUt < 0)
                return Vec3.Zero;

            var pts = segment.Current;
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

            // Convert to inertial
            var parent = DisplayScale.ResolveBodyInertial(attractorId, world);
            return parent + relPos;
        }

        /// <summary>
        /// Create a new node marker GameObject (small sphere).
        /// </summary>
        private GameObject CreateNodeMarker()
        {
            var marker = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            marker.name = "ManoeuvreNodeMarker";
            marker.transform.SetParent(transform, false);

            // Keep the collider (do NOT destroy it)
            var collider = marker.GetComponent<Collider>();
            if (collider != null)
            {
                collider.enabled = true;
            }

            // Add the node index component
            marker.AddComponent<NodeMarkerIndex>();

            // Set layer to dedicated layer
            marker.layer = ManoeuvreNodeMarkerLayer;

            // Use the DebugMarker shader
            var markerShader = Shader.Find("Periapsis/DebugMarker");
            var mat = new Material(markerShader ?? Shader.Find("Standard"));
            mat.color = new Color(0.2f, 0.5f, 1f, 1f); // Bright blue
            marker.GetComponent<Renderer>().sharedMaterial = mat;

            marker.SetActive(false);
            return marker;
        }

        /// <summary>
        /// Create a burn-direction arrow (display-only, no collider).
        /// </summary>
        private GameObject CreateBurnDirectionArrow()
        {
            var arrow = new GameObject("BurnDirectionArrow");
            arrow.transform.SetParent(transform, false);
            arrow.layer = ManoeuvreNodeMarkerLayer;

            // Add a simple line renderer for the arrow
            var line = arrow.AddComponent<LineRenderer>();
            line.startWidth = 0.1f;
            line.endWidth = 0.05f;
            line.useWorldSpace = false;

            var arrowShader = Shader.Find("Periapsis/DebugMarker");
            var mat = new Material(arrowShader ?? Shader.Find("Standard"));
            mat.color = new Color(1f, 0.7f, 0f, 1f); // Orange
            line.material = mat;

            arrow.SetActive(false);
            return arrow;
        }

        /// <summary>
        /// Update a burn-direction arrow to point from start to end (both in display space).
        /// </summary>
        private void UpdateBurnDirectionArrow(
            GameObject arrow, Vector3 startDisplay, Vector3 endDisplay, float width)
        {
            var line = arrow.GetComponent<LineRenderer>();
            if (line == null) return;

            // Width must be refreshed every frame, not just at creation: map view rescales
            // WorldScale.Factor, so a width fixed in world units is invisible at one end of
            // the zoom range and enormous at the other.
            line.startWidth = width;
            line.endWidth = width * 0.5f;
            line.positionCount = 2;
            line.SetPositions(new Vector3[] { startDisplay, endDisplay });
        }

        /// <summary>Hide all node markers.</summary>
        private void HideNodeMarkers()
        {
            foreach (var marker in _nodeMarkers)
                if (marker != null)
                    marker.SetActive(false);
        }

        /// <summary>Hide all burn-direction arrows.</summary>
        private void HideBurnDirectionArrows()
        {
            foreach (var arrow in _burnDirectionArrows)
                if (arrow != null)
                    arrow.SetActive(false);
        }

        private GameObject CreateApPeMarker(string name, Color color)
        {
            var marker = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            marker.name = name;
            marker.transform.SetParent(transform, false);
            marker.transform.localScale = Vector3.one * ApPeMarkerScale;

            var collider = marker.GetComponent<Collider>();
            if (collider != null)
                Object.Destroy(collider);

            var markerShader = Shader.Find("Periapsis/DebugMarker");
            var mat = new Material(markerShader ?? Shader.Find("Standard"));
            mat.color = color;
            marker.GetComponent<Renderer>().sharedMaterial = mat;

            marker.SetActive(false);
            return marker;
        }

        private GameObject CreateApPeLabel(string name, string text, Color color)
        {
            var labelGo = new GameObject(name);
            labelGo.transform.SetParent(transform, false);

            var tmp = labelGo.AddComponent<TextMeshPro>();
            tmp.text = text;
            tmp.fontSize = 0.15f;
            tmp.color = color;
            tmp.alignment = TextAlignmentOptions.Center;
            if (TMP_Settings.defaultFontAsset != null)
                tmp.font = TMP_Settings.defaultFontAsset;

            var mat = tmp.fontMaterial;
            if (mat != null && mat.HasProperty("_ZTestMode"))
                mat.SetFloat("_ZTestMode", (float)UnityEngine.Rendering.CompareFunction.Always);

            labelGo.SetActive(false);
            return labelGo;
        }

        private void UpdateApPeMarkers(RailsVessel vessel, Sim.World.World world, Vec3 origin)
        {
            var elements = vessel.Elements;
            var attractorId = vessel.DominantBodyId;

            BodyRecord? attractor = null;
            for (var b = 0; b < world.Bodies.Count; b++)
            {
                if (world.Bodies[b].Id == attractorId)
                {
                    attractor = world.Bodies[b];
                    break;
                }
            }
            if (attractor == null || attractor.Value.Mu <= 0)
            {
                HideApPeMarkers();
                return;
            }

            var mu = attractor.Value.Mu;

            Vec3? peInertial = null;
            Vec3? apInertial = null;

            if (elements.Eccentricity < 1.0 - 1e-10)
            {
                var peState = TwoBody.StateFromTrueAnomaly(mu, elements, 0.0);
                peInertial = peState.Position;

                var apState = TwoBody.StateFromTrueAnomaly(mu, elements, System.Math.PI);
                apInertial = apState.Position;
            }
            else
            {
                var peState = TwoBody.StateFromTrueAnomaly(mu, elements, 0.0);
                peInertial = peState.Position;
            }

            Vec3? attractorInertial = null;
            if (world.BodyPositions != null)
            {
                foreach (var kv in world.BodyPositions)
                {
                    if (kv.Key == attractorId)
                    {
                        attractorInertial = kv.Value;
                        break;
                    }
                }
            }
            if (attractorInertial == null)
            {
                HideApPeMarkers();
                return;
            }

            if (_peMarker == null)
                _peMarker = CreateApPeMarker("PeMarker", PeColor);
            if (_apMarker == null)
                _apMarker = CreateApPeMarker("ApMarker", ApColor);
            if (_peLabel == null)
                _peLabel = CreateApPeLabel("PeLabel", "PE", PeColor);
            if (_apLabel == null)
                _apLabel = CreateApPeLabel("ApLabel", "AP", ApColor);

            if (peInertial.HasValue)
            {
                var peFull = peInertial.Value + attractorInertial.Value;
                var peDisplay = DisplayScale.SimToDisplay(peFull - origin);
                _peMarker!.transform.localPosition = peDisplay;
                _peMarker.SetActive(true);
                _peLabel!.transform.localPosition = peDisplay + Vector3.up * ApPeMarkerScale * 2f;
                _peLabel.SetActive(true);
            }
            else
            {
                _peMarker!.SetActive(false);
                _peLabel!.SetActive(false);
            }

            if (apInertial.HasValue)
            {
                var apFull = apInertial.Value + attractorInertial.Value;
                var apDisplay = DisplayScale.SimToDisplay(apFull - origin);
                _apMarker!.transform.localPosition = apDisplay;
                _apMarker.SetActive(true);
                _apLabel!.transform.localPosition = apDisplay + Vector3.up * ApPeMarkerScale * 2f;
                _apLabel.SetActive(true);
            }
            else
            {
                _apMarker!.SetActive(false);
                _apLabel!.SetActive(false);
            }

            if (_unityCamera != null)
            {
                _peLabel!.transform.rotation = _unityCamera.transform.rotation;
                _apLabel!.transform.rotation = _unityCamera.transform.rotation;
            }
        }

        private void HideApPeMarkers()
        {
            if (_peMarker != null) _peMarker.SetActive(false);
            if (_apMarker != null) _apMarker.SetActive(false);
            if (_peLabel != null) _peLabel.SetActive(false);
            if (_apLabel != null) _apLabel.SetActive(false);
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
            // Only the primary vessel's path is drawn below, and IsThrusting describes that same
            // vessel — so one sample count covers the loop. While burning, the elements change
            // every tick and the path cannot be cached, so sample it coarsely; the orbit is a
            // moving target and the visual difference is nil. Coasting keeps full resolution.
            var burning = _host != null && _host.Session != null && _host.Session.IsThrusting;
            var samples = Mathf.Max(3, burning ? samplesPerOrbitWhileBurning : samplesPerOrbit);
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
                    HideApPeMarkers();
                    continue;
                }

                var isSunOrbit = VesselDisplay.IsSolarOrbit(vessel.DominantBodyId);

                // The vessel's own path is shown in normal flight view as well as map view.
                // The "not when very close" half of that rule is already handled above by
                // hideForCloseCraft (plan 013's close-up cut-off: inside ~1.25 body display
                // radii the path is a huge arc sweeping through the camera and hides the
                // craft), which disables the lines before reaching here.
                //
                // This previously also required cameraDistance <= ScaleLegacyDisplay(120f),
                // which made the line effectively map-view-only: ScaleLegacyDisplay rescales
                // by Factor/LegacyFactor, and close-up flight drives Factor down towards
                // 1/6000, collapsing the threshold far below any real camera distance. The
                // upper bound was doing the job of the near cut-off, badly and in the wrong
                // units. Only the System tier is still excluded — at that zoom a single
                // vessel's orbit is sub-pixel noise over the body orbits.
                var inMapView = _camera != null && _camera.IsMapView;
                var visible = isSunOrbit
                    || inMapView
                    || tier != BodyLodTier.System;

                seen.Add(i);
                var line = GetOrCreateLine(_vesselLines, i, vesselOrbitWidth, vesselOrbitColor);
                var patch = GetOrCreateLine(_vesselPatchLines, i, vesselOrbitWidth, vesselSoiColor);
                line.gameObject.SetActive(visible);
                if (!visible)
                {
                    patch.gameObject.SetActive(false);
                    HideApPeMarkers();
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
                    HideApPeMarkers();
                    continue;
                }

                if (i == DemoFreePlaySession.PrimaryVesselIndex)
                    _pickablePaths.Add(path);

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

                UpdateApPeMarkers(vessel, world, origin);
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

        // ── Temporary instrumentation (plan 033 perf investigation) ──
        /// <summary>Cache misses on the vessel path this session, for diagnosing recurring cost.</summary>
        public int ProfileVesselCacheMisses;
        /// <summary>Relative delta on the largest-changed shape field at the last cache miss.</summary>
        public double ProfileLastMissRelativeDelta;
        /// <summary>Which field produced <see cref="ProfileLastMissRelativeDelta"/>.</summary>
        public string ProfileLastMissField = "";
        /// <summary>Live eccentricity at the last cache miss — near 0 makes Aop ill-conditioned.</summary>
        public double ProfileLiveEccentricity;
        /// <summary>Live inclination (radians) at the last cache miss — near 0/π makes Lan ill-conditioned.</summary>
        public double ProfileLiveInclination;
        /// <summary>Largest relative delta seen this session, for the field named by <see cref="ProfileLastMissField"/> at the time.</summary>
        public double ProfileMaxMissRelativeDelta;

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

            // Throttle rebuilds to ~20 Hz.  During a burn the elements change every
            // frame, but recomputing a full ForwardOrbitPath.Sample each time tanks
            // the frame rate.  The orbit shape changes slowly enough that 50 ms
            // between rebuilds is visually indistinguishable.
            var now = UnityEngine.Time.realtimeSinceStartup;
            if (cached != null
                && cached.Path != null
                && cached.AttractorId == vessel.DominantBodyId
                && cached.Samples == samples
                && now - cached.LastRebuildTime < VesselPathRebuildInterval
                && PathStillValid(cached.Path, world.UniversalTime))
                return cached.Path;

            if (cached != null)
            {
                ProfileVesselCacheMisses++;
                RecordMissDelta(cached, el);
            }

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
                Samples = samples,
                LastRebuildTime = UnityEngine.Time.realtimeSinceStartup
            };
            _vesselPathCache[key] = cached;
            return path;
        }

        /// <summary>Diagnostic only: record which shape field diverged furthest at a cache miss, and by how much.</summary>
        private void RecordMissDelta(CachedVesselPath old, in OrbitalElements el)
        {
            var candidates = new (string Name, double A, double B)[]
            {
                ("SemiMajorAxis", old.SemiMajorAxis, el.SemiMajorAxis),
                ("Eccentricity", old.Eccentricity, el.Eccentricity),
                ("Inclination", old.Inclination, el.Inclination),
                ("Lan", old.Lan, el.LongitudeOfAscendingNode),
                ("Aop", old.Aop, el.ArgumentOfPeriapsis),
            };

            var worstName = "";
            var worstRel = 0.0;
            foreach (var (name, a, b) in candidates)
            {
                var scale = System.Math.Max(1.0, System.Math.Max(System.Math.Abs(a), System.Math.Abs(b)));
                var rel = System.Math.Abs(a - b) / scale;
                if (rel > worstRel)
                {
                    worstRel = rel;
                    worstName = name;
                }
            }

            ProfileLastMissRelativeDelta = worstRel;
            ProfileLastMissField = worstName;
            ProfileLiveEccentricity = el.Eccentricity;
            ProfileLiveInclination = el.Inclination;
            if (worstRel > ProfileMaxMissRelativeDelta)
                ProfileMaxMissRelativeDelta = worstRel;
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
            UploadPositions(line, writeCount);
        }

        /// <summary>
        /// Exactly-sized upload buffer. <c>LineRenderer.SetPositions(Vector3[])</c> uploads the
        /// WHOLE array and sets <c>positionCount</c> from its length, so handing it the shared
        /// grow-only <c>_projectBuffer</c> uploaded its full capacity every frame — thousands of
        /// stale points per line — and then truncating with <c>positionCount</c> afterwards
        /// rebuilt the line mesh a second time. Plan 028 records the same overload biting before.
        /// Reallocated only when the point count actually changes.
        /// </summary>
        private Vector3[] _uploadBuffer = new Vector3[0];

        private void UploadPositions(LineRenderer line, int count)
        {
            if (count < 2)
            {
                line.positionCount = 0;
                return;
            }

            if (_uploadBuffer.Length != count)
                _uploadBuffer = new Vector3[count];

            System.Array.Copy(_projectBuffer, _uploadBuffer, count);

            line.positionCount = count;
            line.SetPositions(_uploadBuffer);
            ProfilePointsUploaded += count;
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
            var _sw = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                DrawForwardSegmentCore(line, pts, attractorId, world, originFallback, ut, loop);
            }
            finally
            {
                _sw.Stop();
                ProfileDrawSegmentMs += _sw.Elapsed.TotalMilliseconds;
            }
        }

        private void DrawForwardSegmentCore(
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
            UploadPositions(line, writeIdx);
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

        // ── Inertial ghost-orbit helpers (body-drift fix, plan 033) ──

        /// <summary>
        /// Ghost-orbit sample points with <see cref="Inertial"/> positions pre-computed
        /// from the async task's captured body positions.  <see cref="AttractorId"/> is
        /// carried through so the inertial draw path can look up the body radius for
        /// surface clipping.
        /// </summary>
        private sealed class ChainedSegmentInertial
        {
            public ForwardOrbitPath.Point[] Current = System.Array.Empty<ForwardOrbitPath.Point>();
            public ForwardOrbitPath.Point[] Next = System.Array.Empty<ForwardOrbitPath.Point>();
            public ForwardOrbitPath.Point[] Transfer = System.Array.Empty<ForwardOrbitPath.Point>();
            public int? NextBodyId;
            public int? TransferAttractorId;
            public bool Loop;
        }

        /// <summary>
        /// Convert chained segments from body-relative to inertial positions using the
        /// same body positions the async preview captured.  After this conversion the
        /// points can be rendered without adding the (possibly drifted) current body
        /// position, eliminating the ghost-orbit / node-marker shift.
        /// </summary>
        private static List<ChainedSegmentInertial> ConvertToInertial(
            IReadOnlyList<ForwardOrbitPath.Result> segments,
            IReadOnlyDictionary<int, Vec3> bodyPositions)
        {
            var result = new List<ChainedSegmentInertial>(segments.Count);
            for (int i = 0; i < segments.Count; i++)
            {
                var seg = segments[i];
                if (seg == null)
                {
                    result.Add(new ChainedSegmentInertial());
                    continue;
                }
                var inertial = new ChainedSegmentInertial
                {
                    Current = ToInertialPoints(seg.Current, bodyPositions),
                    Next = ToInertialPoints(seg.Next, bodyPositions),
                    Transfer = ToInertialPoints(seg.Transfer, bodyPositions),
                    NextBodyId = seg.NextBodyId,
                    TransferAttractorId = seg.TransferAttractorId,
                    Loop = seg.Loop,
                };
                result.Add(inertial);
            }
            return result;
        }

        private static ForwardOrbitPath.Point[] ToInertialPoints(
            IReadOnlyList<ForwardOrbitPath.Point> pts,
            IReadOnlyDictionary<int, Vec3> bodyPositions)
        {
            if (pts == null || pts.Count == 0)
                return System.Array.Empty<ForwardOrbitPath.Point>();
            var result = new ForwardOrbitPath.Point[pts.Count];
            for (int j = 0; j < pts.Count; j++)
            {
                var p = pts[j];
                var bodyPos = bodyPositions.TryGetValue(p.AttractorId, out var bp) ? bp : Vec3.Zero;
                result[j] = new ForwardOrbitPath.Point(p.Ut, p.Relative + bodyPos, p.AttractorId);
            }
            return result;
        }

        /// <summary>
        /// Inertial variant of <see cref="DrawForwardSegmentCore"/>: points already carry
        /// the body position, so we project them directly instead of adding the (possibly
        /// drifted) current body position.
        /// </summary>
        private void DrawForwardSegmentInertial(
            LineRenderer line,
            ForwardOrbitPath.Point[] pts,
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
                if (pts.Length - start < 2)
                {
                    line.gameObject.SetActive(false);
                    return;
                }
            }
            // When loop is true, always draw from index 0.  A closed ellipse looks
            // the same from any starting point, and rotating the start index during
            // time warp causes the LineRenderer buffer to jump abruptly.

            var n = loop ? pts.Length : pts.Length - start;
            if (n < 2)
            {
                line.gameObject.SetActive(false);
                return;
            }

            var bodyRadius = GetBodyEquatorialRadius(attractorId, world);
            if (_projectBuffer.Length < n)
                _projectBuffer = new Vector3[n];

            var bodyPos = DisplayScale.ResolveBodyInertial(attractorId, world);
            var origin = DisplayScale.ResolveOrigin(originFallback);

            // Drift compensation: the inertial points were baked with the body position
            // at async-capture time.  During time warp the body moves rapidly, so we
            // add the drift (current − captured) to keep the ghost orbit glued to the
            // body instead of jumping each time the async task refreshes.
            // Uses _cachedCapturedBodyPositions (frozen at result-accept time), NOT
            // _capturedBodyPositions (overwritten when a new task starts).
            var capturedBodyPos = _cachedCapturedBodyPositions != null
                && _cachedCapturedBodyPositions.TryGetValue(attractorId, out var cbp)
                ? cbp : bodyPos;
            var drift = bodyPos - capturedBodyPos;

            var writeIdx = 0;
            for (var i = 0; i < n; i++)
            {
                var src = loop ? pts[(start + i) % pts.Length] : pts[start + i];
                // Surface clipping: distance from the captured body centre (orbit shape
                // is unchanged by drift, only its inertial position moves).
                var distFromBody = (src.Relative - capturedBodyPos).SqrMagnitude;
                if (bodyRadius > 0 && distFromBody < bodyRadius * bodyRadius)
                    continue;

                _projectBuffer[writeIdx] = DisplayScale.SimToDisplay((src.Relative + drift) - origin);
                writeIdx++;
            }

            if (writeIdx < 2)
            {
                line.gameObject.SetActive(false);
                return;
            }

            if (loop && writeIdx > 0)
            {
                if (_projectBuffer.Length < writeIdx + 1)
                    _projectBuffer = new Vector3[writeIdx + 1];
                _projectBuffer[writeIdx] = _projectBuffer[0];
                writeIdx++;
            }

            line.loop = false;
            UploadPositions(line, writeIdx);
        }

        /// <summary>
        /// Inertial variant of <see cref="FindNodePositionOnSegment"/>: points already
        /// carry the body position, so the returned value is directly an inertial position
        /// — no need to add the (possibly drifted) current body position.
        /// </summary>
        private static Vec3 FindNodePositionOnSegmentInertial(
            ForwardOrbitPath.Point[] pts,
            double nodeUt)
        {
            if (pts == null || pts.Length < 2 || nodeUt < 0)
                return Vec3.Zero;

            int idx = FindSampleIndexAtUt(pts, nodeUt);
            if (idx <= 0)
                return pts[0].Relative;
            if (idx >= pts.Length)
                return pts[pts.Length - 1].Relative;

            var p0 = pts[idx - 1];
            var p1 = pts[idx];
            var span = p1.Ut - p0.Ut;
            var t = span > 1e-9 ? (nodeUt - p0.Ut) / span : 0.0;
            t = System.Math.Max(0.0, System.Math.Min(1.0, t));
            return new Vec3(
                p0.Relative.X + (p1.Relative.X - p0.Relative.X) * t,
                p0.Relative.Y + (p1.Relative.Y - p0.Relative.Y) * t,
                p0.Relative.Z + (p1.Relative.Z - p0.Relative.Z) * t);
        }
    }
}
