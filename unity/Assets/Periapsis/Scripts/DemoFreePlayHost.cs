// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
// csc warnings: CS8632 — Unity does not enable nullable ref types by default;
// pragma avoids annotating every file with #nullable for a project-wide setting.
#pragma warning disable CS8632
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Time;
using Periapsis.Data.Scene;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Bootstrap MonoBehaviour: creates a demo free-play session, steps the sim
    /// each frame, and drives placeholder transforms via the presentation adapter.
    /// Attach to an empty GameObject in WorldScene.
    ///
    /// Also ensures the required services (<see cref="ContentRootService"/> and
    /// <see cref="PartRegistry"/>) exist and are wired up, so the scene does not
    /// need manual GameObject setup for textured-part loading.
    ///
    /// When a reference install is configured, builds a stock body catalogue from
    /// the install's scene data (docs/15) and uses real orbital elements instead of
    /// the 3-body demo config.
    /// </summary>
    public class DemoFreePlayHost : MonoBehaviour
    {
        // #region 022a Deferred spawn — space center entry support
        // Fields populated from EditorLaunchHandoff at Start().
        private WorldEntryIntent _entryIntent;
        private bool _kscAnchorPlaced;
        private int _kscAnchorAttempts;
        private bool _vesselSpawned;

        /// <summary>
        /// True from the moment a surface launch (pad or runway) hides its vessel and freezes the
        /// session pending its landing facility, until <see cref="TryRevealLaunchSurfaceIfPending"/>
        /// reveals it. See that method for why this exists — the runway (or pad, on a cold entry)
        /// used to take several seconds of progressive building to appear, during which the already-
        /// visible, already-simulating craft sat over bare terrain or the wrong ground height.
        /// </summary>
        private bool _launchSurfaceRevealPending;
        private int _launchSurfaceRevealAttempts;
        private Periapsis.Data.Parts.PartCatalogue _partCatalogue;
        private IReadOnlyDictionary<string, double> _resourceDensities;
        // #endregion

        // #region 022a KSC hub visual anchor — persists for 022b+ to add building meshes
        /// <summary>
        /// Empty GameObject placed on the Kerbin surface at the launch pad. Children added here
        /// (buildings, markers, text labels) form the whole Space Center site.
        /// <para>
        /// Parented under <b>SimHost</b>, not the body mesh, and driven per-frame from
        /// double-precision sim data by <see cref="RefreshKscAnchorPlacement"/>. It used to be
        /// parented under the body mesh on the theory that riding the body transform avoided
        /// "frame-to-frame jitter from display-space math". Measured, that is backwards at
        /// <c>WorldScale.Factor == 1</c>: the body transform sits one body radius (~600,118
        /// display units) from the scene origin, where float32 has a 0.0625 m quantum, and the
        /// pad's own small world position is produced by <i>cancelling</i> two ~600,000-magnitude
        /// float32 vectors. The site therefore snapped to a 6.25 cm grid that slid every frame as
        /// the body orbited its star — 1–2 ULP of wobble against a rock-solid vessel.
        /// </para>
        /// </summary>
        [Header("Hub")]
        [SerializeField]
        private GameObject kscAnchor;

        /// <summary>The root transform used for all Surface Center structures.</summary>
        public Transform KscTransform
        {
            get
            {
                // Serialized "None" is a Unity fake-null: C# `?.` still dereferences it and
                // throws UnassignedReferenceException. Use Unity's overloaded `==`.
                if (kscAnchor == null)
                    return null;
                return kscAnchor.transform;
            }
        }

        /// <summary>
        /// The body's spin transform, read each frame for the anchor's ROTATION only.
        /// Rotations are precision-safe; it is positions that must not be inherited from it.
        /// </summary>
        private Transform _kscAnchorBodySpin;

        /// <summary>The facility contact probe, driven explicitly after each Session.Step (042b).</summary>
        private VesselCollisionProbe _collisionProbe;
        private double _lastImpactShownTime;
        private double _lastDebrisLossShownTime = double.NegativeInfinity;
        private int _flightEndShownSerial;
        private double _lastOverheatShownTime = double.NegativeInfinity;
        private int _lastControlMessageSerial;
        private double _lastCrewLossShownTime = double.NegativeInfinity;
        private double _lastCrewEventShownTime = double.NegativeInfinity;

        /// <summary>
        /// Surface-align rotation of the anchor expressed in the body-spin frame, so that
        /// <c>anchor.rotation = _kscAnchorBodySpin.rotation * _kscAnchorSurfaceAlign</c>
        /// reproduces exactly what parenting under the body mesh used to give for free.
        /// </summary>
        private Quaternion _kscAnchorSurfaceAlign = Quaternion.identity;

        /// <summary>Yaw applied to the space-centre site about its local up (plan 059); see the
        /// remarks where <see cref="_kscAnchorSurfaceAlign"/> is set for the measurement.</summary>
        private const float SiteHeadingCorrectionDegrees = 90f;

        /// <summary>
        /// True once <see cref="PlaceKscAnchor"/> has succeeded and <see cref="KscTransform"/> is
        /// being driven per-frame. Consumers must gate on THIS rather than on the anchor's world
        /// position being non-zero: the anchor is now camera-relative, so when the camera origin is
        /// the pad (hub mode) or a craft parked beside it (flight mode) the anchor legitimately sits
        /// at ≈0 and a magnitude test would wait forever.
        /// </summary>
        public bool KscAnchorPlaced => _kscAnchorPlaced;
        // #endregion

        [Header("Sim")]
        [Tooltip("Fixed time step for the sim (seconds).")]
        public double simDt = 1.0;

        [Tooltip("Max sim steps per frame (prevents spiral of death).")]
        public int maxStepsPerFrame = 10;

        [Tooltip("1 = real-time. 1–5× may run physics; 10–1000× is on-rails Kepler only.")]
        public float timeScale = 1f;

        [Tooltip("Throttle ramp per second (Left Shift / Left Ctrl by default, both remappable in Settings → Controls).")]
        public float throttleRampPerSecond = 1f;

        [Tooltip("Pitch / yaw / roll rate while a key is held, degrees per second.")]
        public float attitudeRateDegrees = 45f;

        [Header("Demo")]
        [Tooltip("Body id for the primary orbit (default 5 = the home body in stock, 2 = demo planet).")]
        public int bodyId = DefaultBodyId;

        [Tooltip("Altitude above surface in metres.")]
        public double altitudeMetres = 100_000;

        [Tooltip("Load real part models for the vessel (PartVesselRenderer) instead of a " +
                 "plain placeholder cube (PlaceholderRenderer).")]
        public bool loadRealParts = true;

        [Header("Craft")]
        [Tooltip("Craft file path relative to install root (e.g. saves/default/Ships/VAB/MyRocket.craft). Empty = probe fallback.")]
        [SerializeField]
        private string craftPath = "saves/test/Ships/VAB/demo.craft";

        [Tooltip("Start parked on the launch pad instead of in a circular orbit.")]
        public bool spawnOnPad = false;

        [Tooltip("DEVELOPER CHEAT: never consume propellant. Also toggleable in flight (F8 by default, remappable).")]
        public bool unlimitedPropellant;

        [Tooltip("Record per-frame flight/force data to a CSV in persistentDataPath. Toggleable in flight (F6 by default, remappable).")]
        public bool logFlightData;

        /// <summary>Default body id: 5 for stock (the home body), 2 for demo.</summary>
        public static int DefaultBodyId => 5;

        /// <summary>Craft file path relative to install root. Empty = demo craft.</summary>
        public string CraftPath => craftPath;

        public DemoFreePlaySession Session { get; private set; }

        private static Periapsis.Data.Localization.LocalizationDictionary _partLocalization;
        private static string _partLocalizationRoot;

        /// <summary>
        /// The install's stock dictionary (GameData/Squad/Localization/dictionary.cfg), loaded once per
        /// install root. Null when missing or unreadable; titles then fall back to the part name.
        /// </summary>
        private static Periapsis.Data.Localization.LocalizationDictionary LoadPartLocalization(string installRoot)
        {
            if (string.IsNullOrEmpty(installRoot))
                return null;
            if (_partLocalizationRoot == installRoot)
                return _partLocalization;
            _partLocalizationRoot = installRoot;
            _partLocalization = null;
            var path = System.IO.Path.Combine(installRoot, "GameData", "Squad", "Localization", "dictionary.cfg");
            try
            {
                if (System.IO.File.Exists(path))
                    _partLocalization = Periapsis.Data.Localization.LocalizationDictionary.Load(System.IO.File.ReadAllText(path));
            }
            catch (System.Exception ex)
            {
                Debug.LogWarning($"[Periapsis] Part localization not loaded from {path}: {ex.Message}");
            }
            return _partLocalization;
        }
        public RenderFrameSnapshot LastFrame { get; private set; }

        /// <summary>Stock body catalogue, built from install when available.</summary>
        public BodyCatalogue? StockBodies { get; private set; }

        /// <summary>
        /// Plan 221 (harness only): when set, a non-resume launch world starts at this UT instead of 0, to debug spawns at
        /// a later time. Null in normal play.
        /// </summary>
        public static double? LaunchStartUtOverride;

        /// <summary>
        /// Plan 219: the UT a fresh world starts at, with the sun <see cref="DemoFreePlaySession.NewGameSunElevationDegrees"/>
        /// above the pad's horizon in the morning. Falls back to 0 (and logs) when it cannot be computed.
        /// </summary>
        private static double NewGameStartUniversalTime(string bodiesConfigText, int bodyId)
        {
            try
            {
                var bodies = Periapsis.Sim.Config.BodyCatalogueConfig.Parse(bodiesConfigText).ToList();
                var ut = DemoFreePlaySession.ComputeNewGameUniversalTime(bodies, bodyId);
                Debug.Log($"[Periapsis] Fresh world starts at UT={ut:F0} (sun {DemoFreePlaySession.NewGameSunElevationDegrees:F0} deg above the pad horizon)");
                return ut;
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[Periapsis] Daylight start time not computed (" + e.Message + "); starting at UT 0.");
                return 0;
            }
        }

        void Start()
        {
            EnsureServices();
            EnsureRenderer();

            var contentService = FindFirstObjectByType<ContentRootService>();
            if (contentService?.Roots?.InstallRoot == null)
            {
                Debug.LogError("[Periapsis] No KSP install root configured. " +
                               "Set the install path in SettingsUI or PathPicker.");
                return;
            }

            // Make install root visible to DemoFreePlaySession physics config loader.
            System.Environment.SetEnvironmentVariable("PERIAPSIS_KSP_INSTALL", contentService.Roots.InstallRoot);

            // #region 022a Consume world-entry intent
            _entryIntent = EditorLaunchHandoff.ConsumePendingRequest();
            var isSpaceCenter = _entryIntent.Mode == WorldMode.SpaceCenter;
            var isResume = _entryIntent.IsResume;
            // #endregion

            // Build stock body catalogue from install (required)
            string stockConfigText;
            try
            {
                var kspDataDir = System.IO.Path.Combine(contentService.Roots.InstallRoot, "KSP_x64_Data");
                StockBodies = BodyCatalogue.BuildFromInstall(kspDataDir);
                // Pass kspDataDir: without it Generate emits only atmTop (the space/camera line)
                // and no pressure/molar-mass/temperature keys, so BodyCatalogueConfig builds ZERO
                // AtmosphereSources and every physics step runs with atmosphere: null — no drag,
                // no lift, no aerodynamic torque anywhere in the game.
                stockConfigText = StockBodyConfigGenerator.Generate(StockBodies, kspDataDir);
                Debug.Log($"[Periapsis] Stock body catalogue: {StockBodies.Count} bodies loaded from install");

                int bodiesWithOrbits = 0;
                foreach (var body in StockBodies.AllBodies)
                {
                    if (body.Orbit != null)
                    {
                        bodiesWithOrbits++;
                        Debug.Log($"[Periapsis] {body.Name}: sma={body.Orbit.SemiMajorAxisMetres:E4}m");
                    }
                    else
                    {
                        Debug.Log($"[Periapsis] {body.Name}: NO ORBIT DATA");
                    }
                }
                Debug.Log($"[Periapsis] Bodies with orbital data: {bodiesWithOrbits}/{StockBodies.Count}");

                if (bodyId == 2)
                    bodyId = DefaultBodyId;
            }
            catch (System.Exception ex)
            {
                Debug.LogError($"[Periapsis] Failed to load stock bodies: {ex.Message}");
                return;
            }

            BodyHeightMapLoader.EnsureCatalog(contentService.Roots.InstallRoot);

            // Level the ground under the space centre. Its geometry is one rigid flat slab
            // (docs/17 SS5.3: every facility node sits at the same site-frame y), so terrain that
            // is not equally flat pokes through the buildings near the pad and drops away beneath
            // them further out - measured at 6 m under the runway, which pulled a craft spawned
            // there down off the strip. Registered on the sampler so the surface query, the
            // rendered terrain and the 039d wheel collider all read the same ground.
            //
            // Done here rather than inside BodyHeightMapLoader because only this scope knows which
            // body the space centre is on and how big it is; an earlier cut guessed the id and got
            // it wrong (the home body is 5, not 1).
            {
                var sampler = BodyHeightMapLoader.GetElevationSampler();
                if (sampler == null)
                {
                    // Warned, not silent: a missing flatten does not fail loudly on its own, it
                    // just leaves every building standing over a hole, which is expensive to
                    // diagnose from the symptom alone.
                    Debug.LogWarning("[Periapsis] KSC site flatten NOT registered: no elevation "
                                     + "sampler yet (height-map catalogue did not load).");
                }
                else if (sampler.SiteFlattens.Count > 0)
                {
                    Debug.LogWarning("[Periapsis] KSC site flatten already present ("
                                     + sampler.SiteFlattens.Count + ") - not re-registering.");
                }
                else
                {
                    var kscBody = System.Linq.Enumerable.FirstOrDefault(
                        Periapsis.Sim.Config.BodyCatalogueConfig.Parse(stockConfigText).ToList(),
                        b => b.Id == bodyId);
                    if (kscBody.EquatorialRadius is not double kscRadiusCheck || kscRadiusCheck <= 0)
                    {
                        Debug.LogWarning("[Periapsis] KSC site flatten NOT registered: body "
                                         + bodyId + " has no equatorial radius in the catalogue.");
                    }
                    if (kscBody.EquatorialRadius is double kscRadius and > 0)
                    {
                        // The convention conversion this needs is subtle enough that it lives in
                        // tested sim code, not here - see CreateSpaceCentreSiteFlatten for the
                        // geodetic-vs-elevation-map longitude trap it exists to avoid.
                        var flatten = DemoFreePlaySession.CreateSpaceCentreSiteFlatten(
                            bodyId, kscRadius);
                        sampler.AddSiteFlatten(flatten);
                        // Plan 256: procedural relief on top of the elevation map. Registered with the
                        // flatten so it never exists without the site that keeps it off the pad.
                        sampler.SetTerrainDetail(bodyId, new Periapsis.Data.Scene.TerrainDetail(seed: 256));
                        Debug.LogWarning($"[Periapsis] KSC site flatten registered on body {bodyId} "
                                         + $"radius={kscRadius:F0} "
                                         + $"inner={flatten.InnerRadiusMetres:F0} "
                                         + $"outer={flatten.OuterRadiusMetres:F0} "
                                         + $"drop={flatten.RenderDropMetres:F2} "
                                         + $"elevLat={flatten.LatitudeRadians * 180.0 / System.Math.PI:F6} "
                                         + $"elevLon={flatten.LongitudeRadians * 180.0 / System.Math.PI:F6} "
                                         + $"(geodetic {DemoFreePlaySession.StockPadLatitudeDegrees:F6}, "
                                         + $"{DemoFreePlaySession.StockPadLongitudeDegrees:F6})");
                    }
                }
            }

            // Resolve craft path. ConsumePendingRequest already ate the handoff — do not
            // call ConsumePendingCraftPath() again (that was dropping editor Launch onto
            // the inspector demo.craft / probe). Absolute paths (launch.craft in
            // persistentDataPath) must not be prefixed with the install root.
            string resolvedCraftPath = null;
            if (!isSpaceCenter)
            {
                var pending = _entryIntent.HasCraft ? _entryIntent.CraftPath : craftPath;
                resolvedCraftPath = ResolveExistingCraftPath(pending, contentService.Roots.InstallRoot);
            }

            Periapsis.Data.Parts.PartCatalogue partCatalogue = null;
            var gameDataForParts = System.IO.Path.Combine(contentService.Roots.InstallRoot, "GameData");
            if (System.IO.Directory.Exists(gameDataForParts))
            {
                var (catalogue, errors) = Periapsis.Data.Parts.PartCatalogue.FromDirectory(gameDataForParts);
                partCatalogue = catalogue;
                _partCatalogue = catalogue;
                Debug.Log($"[Periapsis] Part catalogue: {catalogue.Parts.Count} parts from GameData");
                if (errors.Count > 0)
                    Debug.LogWarning($"[Periapsis] Part catalogue errors: {errors.Count} files failed to parse");
            }
            else
            {
                Debug.LogWarning($"[Periapsis] GameData not found at {gameDataForParts}");
            }

            // Scan GameData for RESOURCE_DEFINITION nodes (stock densities in tonnes/unit,
            // ×1000 → kg/unit for the sim).
            IReadOnlyDictionary<string, double>? stockResourceDensities = null;
            {
                var gameDataPath = System.IO.Path.Combine(contentService.Roots.InstallRoot, "GameData");
                if (System.IO.Directory.Exists(gameDataPath))
                {
                    stockResourceDensities = Periapsis.Sim.Config.ResourceDefinitionConfig
                        .DensitiesKgPerUnitFromDirectory(gameDataPath);
                    _resourceDensities = stockResourceDensities;
                    Debug.Log($"[Periapsis] Resource densities: {stockResourceDensities.Count} resources from GameData");
                }
            }

            // Physics.cfg lives in the install root (not GameData). Attitude dynamics needs it, so
            // load it here and hand it to the session explicitly rather than relying on the
            // environment variable — a failure to find it is worth a warning, not silence.
            Periapsis.Data.Physics.PhysicsConfig physicsConfig = null;
            var physicsCfgPath = System.IO.Path.Combine(contentService.Roots.InstallRoot, "Physics.cfg");
            try
            {
                physicsConfig = Periapsis.Data.Physics.PhysicsConfig.ParseFile(physicsCfgPath);
                Debug.Log($"[Periapsis] Physics.cfg loaded from {physicsCfgPath}");
            }
            catch (System.Exception ex)
            {
                Debug.LogWarning($"[Periapsis] Physics.cfg not loaded from {physicsCfgPath} " +
                                 $"({ex.GetType().Name}: {ex.Message}) — attitude dynamics will be " +
                                 "disabled and rotation falls back to the kinematic path.");
            }

            // Drag cubes live in PartDatabase.cfg in the install root, not in the part .cfg files
            // (only 33 of 358 stock parts carry an inline DRAG_CUBE node).
            Periapsis.Data.Parts.DragCubeSet dragCubes = null;
            var partDbPath = System.IO.Path.Combine(contentService.Roots.InstallRoot, "PartDatabase.cfg");
            try
            {
                dragCubes = Periapsis.Data.Parts.DragCubeSet.ParseFile(partDbPath);
                Debug.Log($"[Periapsis] Drag cubes: {dragCubes.Parts.Count} parts from {partDbPath}");
            }
            catch (System.Exception ex)
            {
                Debug.LogWarning($"[Periapsis] PartDatabase.cfg not loaded from {partDbPath} " +
                                 $"({ex.GetType().Name}: {ex.Message}) — most parts will have no drag data.");
            }

            // A spaceplane-hangar launch starts on the runway lying level, not stood on the pad.
            // Resolved here (not inside Create) so the pad stays the session's PadBodyFixedPosition
            // — the deck footprint test then correctly reports "not on the deck" out on the strip,
            // and the craft is held by terrain contact, which is also what wheels need.
            Periapsis.Sim.Math.Vec3? runwaySpawn = null;
            Periapsis.Sim.Math.Vec3? runwayNose = null;
            if (!isSpaceCenter && !isResume
                && _entryIntent.Site == LaunchSite.Runway)
            {
                var bodyForRunway = System.Linq.Enumerable.FirstOrDefault(
                    Periapsis.Sim.Config.BodyCatalogueConfig.Parse(stockConfigText).ToList(),
                    b => b.Id == bodyId);
                if (bodyForRunway.EquatorialRadius is > 0)
                {
                    // Position and height are measured constants keyed to the pad (see
                    // DemoFreePlaySession.StockRunwayLatitudeDegrees) rather than anything derived
                    // here: the space centre is anchored to the pad, and the site is a flat plane
                    // laid tangent at it, so neither sampled terrain nor the raw marker heights
                    // give the right answer on their own.
                    runwaySpawn = DemoFreePlaySession.ResolveRunwayBodyFixedPosition(
                        bodyForRunway, BodyHeightMapLoader.GetElevationSampler());
                    runwayNose = DemoFreePlaySession.ResolveRunwayNoseBodyFixed(runwaySpawn.Value);
                    Debug.Log($"[Periapsis] Runway launch: spawning at {runwaySpawn.Value}");
                }
                else
                {
                    Debug.LogWarning("[Periapsis] Runway launch requested but body " + bodyId +
                                     " has no equatorial radius — falling back to the pad.");
                }
            }

            Session = DemoFreePlaySession.Create(
                bodyId: bodyId,
                altitudeAboveSurface: altitudeMetres,
                bodiesConfigText: stockConfigText,
                // When resuming a saved game the resume block below loads vessels from the save
                // directly — spawning a default pad vessel first would leave stale presentation
                // state (SpawnedOnPad, PrimaryInventory) pointing at a vessel the world no longer
                // contains, which is what made the craft appear sitting on the pad after load.
                // A runway launch is a surface spawn too — it must not fall through to the orbital
                // branch just because the scene's inspector default says otherwise.
                spawnOnPad: isResume ? false : (spawnOnPad || runwaySpawn is not null),
                elevationSampler: BodyHeightMapLoader.GetElevationSampler(),
                externalCraftPath: isSpaceCenter ? null : resolvedCraftPath,
                externalPartCatalogue: partCatalogue,
                externalResourceDensities: stockResourceDensities,
                physicsConfig: physicsConfig,
                dragCubes: dragCubes,
                suppressProbeFallback: isSpaceCenter,
                surfaceSpawnBodyFixed: runwaySpawn,
                surfaceSpawnNoseBodyFixed: runwayNose,
                // Plan 062 and 097: part titles and the craft's vessel name are localization keys in stock
                // content; the dictionary must be there for the first spawn, so it goes in here.
                localization: LoadPartLocalization(contentService.Roots.InstallRoot),
                // Plan 219/221: nothing carries the clock between scene loads, so every fresh (non-resume) world, hub or
                // launch, starts at the daylight UT rather than the UT 0 night. Launches could not until plan 221 fixed
                // the spawn velocity at a later UT. The harness override wins for launches; a resume sets its own clock.
                startUniversalTime: isResume
                    ? 0
                    : (!isSpaceCenter && LaunchStartUtOverride is double launchUt
                        ? launchUt
                        : NewGameStartUniversalTime(stockConfigText, bodyId)));

            // Carry the cheat flag onto the session. Set here rather than passed to Create so the
            // F8 toggle and this field write the same one property, and so a session rebuilt by the
            // hub round-trip picks the field up again.
            Session.UnlimitedPropellant = unlimitedPropellant;

            // Plan 210: which biome a point is in, over the maps built at load beside the elevation sampler.
            var biomeCatalogue = BodyHeightMapLoader.GetBiomeCatalogue();
            if (biomeCatalogue != null)
                Session.Biomes = new Periapsis.Sim.Bodies.BiomeLookup(
                    biomeCatalogue, LoadPartLocalization(contentService.Roots.InstallRoot));

            // Plan 208: where ore is found, read from the install's resource configs (what a drill digs out of the ground).
            if (System.IO.Directory.Exists(gameDataForParts))
                Session.ResourceAbundance = Periapsis.Data.Parts.ResourceAbundanceTable.FromDirectory(gameDataForParts);

            // Plan 048 Decision 2: report parts whose drag cube fell back to the first stored label.
            var dragCubeLabelReport = Session.DragCubeLabelReport;
            if (dragCubeLabelReport != null)
                Debug.Log("[Periapsis] " + dragCubeLabelReport);

            // 051: RCS direction resolution failure, reported once instead of per-part console spam.
            var rcsResolutionFailure = Session.RcsResolutionFailure;
            if (rcsResolutionFailure != null)
                Debug.LogWarning("[Periapsis] " + rcsResolutionFailure);

            // Remember which building this flight launched from, so Revert-to-launch-site
            // (RevertToPad) can put the craft back on the SAME surface instead of always the pad —
            // see WorldState.LastLaunchSite. Not written on a Space Center entry (no craft) or a
            // resume (the save itself is the source of truth for where the craft is).
            if (!isSpaceCenter && !isResume)
            {
                WorldState.LastLaunchSite = runwaySpawn is not null
                    ? LaunchSite.Runway
                    : LaunchSite.Pad;
                Session.PrimaryLaunchSite = WorldState.LastLaunchSite.ToString();

                // Plan 071a: the crew come from the active game's roster, not a fresh one.
                UseGameRosterForLaunch();

                // Ask the site to build that one facility first, unthrottled (see
                // SpaceCenterController.RequestPrioritySurface), and hide the vessel's mesh until
                // it either exists or the wait times out. Without this the craft popped in
                // immediately over whatever ground happened to be there yet: usually nothing, or
                // the wrong height, until the facility's own progressive build (which used to run
                // at 8 ms/frame across the WHOLE 19-node roster) finally reached it, several
                // seconds later on a cold entry.
                //
                // Mesh-only, deliberately NOT Session.Frozen: ground contact is already analytic
                // (BodyElevationSampler / SurfaceQuery.ContactRadius) and does not depend on the
                // facility's Unity GameObject existing at all, so physics needs no pause here — and
                // Update()'s Frozen branch unconditionally calls SolarSystemCamera.ApplyHubOrigin(),
                // which would yank the camera onto the PAD's framing even for a runway launch. The
                // craft is hidden, not paused; nothing depends on it being motionless meanwhile.
                var siteController = GetComponent<SpaceCenterController>();
                if (siteController != null)
                {
                    siteController.RequestPrioritySurface(
                        runwaySpawn is not null ? "Runway" : "LaunchPad");
                }

                var revealRenderer = GetComponent<PartVesselRenderer>();
                if (revealRenderer != null)
                {
                    revealRenderer.HidePrimaryVessel = true;
                    _launchSurfaceRevealPending = true;
                    _launchSurfaceRevealAttempts = 0;
                }
                // No PartVesselRenderer (loadRealParts off — placeholder rendering): nothing to
                // hide, and the placeholder never reads terrain height in a way this race affects.
            }

            // Handle resume intent: load vessels from the saved game
            if (isResume && !string.IsNullOrEmpty(_entryIntent.GameSlug))
            {
                var folder = GameSaveService.GetGameFolder();
                var gameSlug = _entryIntent.GameSlug;
                var savePointName = _entryIntent.SavePointName ?? Periapsis.Sim.Save.GameFolder.PersistentName;
                var persistentText = folder.ReadSavePointSfs(gameSlug, savePointName);
                if (!string.IsNullOrEmpty(persistentText))
                {
                    try
                    {
                        var loadedWorld = Periapsis.Sim.World.World.FromFlightSave(
                            persistentText,
                            Session.World.Bodies,
                            Session.World.BodyPositions,
                            Session.World.BodyVelocities);

                        // Log any skipped vessels due to unknown references
                        if (loadedWorld.SkippedUnknownRef != null && loadedWorld.SkippedUnknownRef.Count > 0)
                        {
                            Debug.LogWarning($"[Periapsis] Resume: {loadedWorld.SkippedUnknownRef.Count} vessel(s) " +
                                           $"skipped due to unknown body references:");
                            foreach (var skipped in loadedWorld.SkippedUnknownRef)
                                Debug.LogWarning($"[Periapsis]   - {skipped}");
                        }

                        // Clear the default vessels from the newly created session
                        while (Session.World.Vessels.Count > 0)
                            Session.World.RemoveVessel(Session.World.Vessels.Count - 1);

                        // Load all vessels from the saved world
                        foreach (var loadedVessel in loadedWorld.Vessels)
                        {
                            // The whole record is forwarded, so every field the save round-trips
                            // reaches the player: OnRails (block 5), and since 051 the lit engines,
                            // chute states and manoeuvre plan. A field-by-field copy here silently
                            // dropped whichever fields it forgot, and the save itself was correct.
                            Session.World.AddVessel(loadedVessel);
                        }

                        // Plan 071a: the roster travels with the save.
                        Session.World.SetRoster(loadedWorld.Roster);

                        // Set the mission clock to the save's UT. SetUniversalTime is the right call
                        // here precisely because it "does not re-propagate vessels": the loaded
                        // vessels already carry the orbital elements they had at the save epoch, so
                        // they are correct where they stand.
                        //
                        // AdvanceRails must NOT be used for this, even though it also moves the
                        // clock. It Kepler-propagates every rails vessel by deltaTime and syncs
                        // their UTs to the new clock — so seeding the clock with
                        // (savedUt - freshUt) would advance the just-loaded vessels by the entire
                        // save UT and silently restore them to the wrong positions. That failure
                        // looks like a working resume, which is what makes it expensive.
                        Session.World.SetUniversalTime(loadedWorld.UniversalTime);

                        // Lit engines and the manoeuvre plan came back on the vessel records; the
                        // session's own thruster and plan are rebuilt from them (051).
                        Session.ApplyLoadedVesselState();

                        // Remember which game and save point we resumed from.
                        WorldState.ActiveGameSlug = gameSlug;
                        WorldState.ActiveSavePointName = savePointName;

                        Debug.Log($"[Periapsis] Resume: Loaded {Session.World.Vessels.Count} vessel(s) " +
                                $"from save at UT={Session.World.UniversalTime:F1}");
                    }
                    catch (System.Exception ex)
                    {
                        Debug.LogError($"[Periapsis] Resume failed: {ex.GetType().Name}: {ex.Message}\n{ex.StackTrace}");
                        FlightMessage.ShowAfterSceneLoad($"Resume failed — {gameSlug}/{savePointName} — returning to menu");
                        SceneManager.LoadScene("StartMenu");
                        return;
                    }
                }
                else
                {
                    Debug.LogError($"[Periapsis] Resume: Could not read save point '{savePointName}' from game '{gameSlug}'");
                    FlightMessage.ShowAfterSceneLoad($"Resume failed — {gameSlug}/{savePointName} not found");
                    SceneManager.LoadScene("StartMenu");
                    return;
                }
            }

            // A save taken in the space centre holds no vessel. Resuming it as a flight leaves the
            // player in an empty scene (black void), so it re-enters the hub instead.
            if (isResume && Session.VesselCount == 0)
                isSpaceCenter = true;

            if (!string.IsNullOrEmpty(resolvedCraftPath))
                WorldState.SelectedCraftPath = resolvedCraftPath;

            Debug.Log($"[Periapsis] Session created: {Session.VesselCount} vessel(s), " +
                      $"UT={Session.UniversalTime:F1}, bodies={Session.BodiesSource}" +
                      (unlimitedPropellant ? ", CHEAT: infinite propellant ON" : ""));

            // #region 022a Track whether a vessel was actually spawned
            _vesselSpawned = Session.VesselCount > 0;
            WorldState.CurrentMode = isSpaceCenter ? WorldMode.SpaceCenter : WorldMode.Flight;
            // #endregion

            // Diagnostic: log craft mass/thrust/TWR to verify unit conversions
            if (Session.VesselCount > 0)
            {
                var inv = Session.PrimaryInventory;
                var thrust = Session.ThrustForceNewtons;
                var twr = Session.InitialTWR;
                var dryMass = inv?.DryMassKg ?? 0;
                var totalMass = inv?.TotalMassKg ?? 0;
                Debug.Log($"[Periapsis] Craft diag: dryMass={dryMass:F2}kg totalMass={totalMass:F2}kg " +
                          $"thrust={thrust:F1}N TWR={twr:F4} tanks={inv?.Tanks?.Count ?? 0}");
                if (inv != null)
                {
                    foreach (var tank in inv.Tanks)
                        Debug.Log($"[Periapsis]   tank: {tank.Definition.Name} amount={tank.Amount:F1} " +
                                  $"density={tank.Definition.DensityKgPerUnit:F4} mass={tank.ContentsMassKg:F2}kg");
                }
            }

            // #region 022a Only auto-focus when a vessel exists (Space Center has none).
            // Auto-focus the primary vessel so the camera starts on the craft,
            // not the Sun (SolarSystemCamera defaults to _lastBodyId = 1).
            var solarCam = GetComponent<SolarSystemCamera>();
            if (solarCam != null && Session.VesselCount > 0)
            {
                // Plan 060: read camera from the save point's camera.cfg string.
                GameSaveService.CameraPose? savedCamera = null;
                if (isResume && !string.IsNullOrEmpty(_entryIntent.GameSlug))
                {
                    var camFolder = GameSaveService.GetGameFolder();
                    var camCfg = camFolder.ReadSavePointCamera(
                        _entryIntent.GameSlug,
                        _entryIntent.SavePointName ?? Periapsis.Sim.Save.GameFolder.PersistentName);
                    savedCamera = GameSaveService.ParseCameraCfg(camCfg);
                }
                if (savedCamera is GameSaveService.CameraPose cam)
                {
                    // Resume frames the craft as it was saved (051).
                    solarCam.orbitMetres = cam.OrbitMetres;
                    solarCam.distance = (float)(cam.OrbitMetres * WorldScale.Factor);
                    solarCam.pitch = cam.Pitch;
                    solarCam.yaw = cam.Yaw;
                    solarCam.FocusVessel(DemoFreePlaySession.PrimaryVesselIndex, keepOrbitDistance: true);
                }
                else if (isResume && Session.FlightMode == Periapsis.Sim.Physics.FlightMode.Physics)
                {
                    // A save with no camera pose (pre-051) of a craft in flight: the orbital framing
                    // below puts the camera 0.35 × the distance from the body's centre, hundreds of
                    // kilometres out for a craft mid-ascent. Frame it like a launch instead.
                    solarCam.orbitMetres = SolarSystemCamera.PadLaunchOrbitMetres;
                    solarCam.distance = (float)(SolarSystemCamera.PadLaunchOrbitMetres * WorldScale.Factor);
                    solarCam.FocusVessel(DemoFreePlaySession.PrimaryVesselIndex, keepOrbitDistance: true);
                }
                else if (Session.SpawnedOnPad)
                {
                    solarCam.orbitMetres = SolarSystemCamera.PadLaunchOrbitMetres;
                    solarCam.distance = (float)SolarSystemCamera.PadLaunchOrbitMetres;
                    solarCam.FocusVessel(DemoFreePlaySession.PrimaryVesselIndex, keepOrbitDistance: true);
                }
                else
                {
                    solarCam.FocusVessel(DemoFreePlaySession.PrimaryVesselIndex);
                }
                Debug.Log($"[Periapsis] WorldScale.Factor = {WorldScale.Factor}");
            }
            else if (isSpaceCenter)
            {
                // Booting straight into the hub. There is no vessel to focus, and an
                // unconfigured camera does not stay put — it falls through to the body branch
                // of UpdateOrigin with _lastBodyId = 1, the Sun, whose inertial position is
                // exactly (0,0,0). Hub mode must be entered HERE and not left to the Update
                // toggle, which cannot fire on this path: CurrentMode is already SpaceCenter
                // by the time Update first runs, so the toggle's own guard rejects it.
                EnterSpaceCenterMode();
            }
            // #endregion
        }

        /// <summary>
        /// Ensure ContentRootService and PartRegistry exist in the scene and
        /// wire the GameData path from the content roots into the registry.
        /// Both services are DontDestroyOnLoad singletons, so creating them
        /// here is safe even if another scene already spawned them.
        /// </summary>
        private void EnsureServices()
        {
            // ContentRootService
            var contentService = FindFirstObjectByType<ContentRootService>();
            if (contentService == null)
            {
                var go = new GameObject("ContentRootService");
                contentService = go.AddComponent<ContentRootService>();
                Debug.Log("[Periapsis] Created ContentRootService");
            }

            // Ensure ContentRootService has loaded its settings (Start() may not have run yet)
            if (contentService.Roots == null)
            {
                contentService.Reload();
            }

            // PartRegistry
            var registry = FindFirstObjectByType<PartRegistry>();
            if (registry == null)
            {
                var go = new GameObject("PartRegistry");
                registry = go.AddComponent<PartRegistry>();
                Debug.Log("[Periapsis] Created PartRegistry");
            }

            // Wire GameData path from content roots → registry
            if (contentService.Roots != null)
            {
                var installRoot = contentService.Roots.InstallRoot;
                if (!string.IsNullOrEmpty(installRoot))
                {
                    var gameDataPath = System.IO.Path.Combine(installRoot, "GameData");
                    registry.SetGameDataPath(gameDataPath);
                    Debug.Log($"[Periapsis] WorldScene: GameData path = {gameDataPath}");
                }
                else
                {
                    Debug.LogWarning("[Periapsis] WorldScene: No install path configured. " +
                                     "Use PathPicker or SettingsUI to set one.");
                }
            }
        }

        /// <summary>
        /// Ensure a vessel renderer (real parts or placeholder, per <see cref="loadRealParts"/>),
        /// BodyRenderer, OrbitLineRenderer, and SolarSystemCamera exist.
        /// </summary>
        private void EnsureRenderer()
        {
            if (loadRealParts)
            {
                if (GetComponent<PartVesselRenderer>() == null)
                {
                    gameObject.AddComponent<PartVesselRenderer>();
                    Debug.Log("[Periapsis] Added PartVesselRenderer");
                }
            }
            else if (GetComponent<PlaceholderRenderer>() == null)
            {
                gameObject.AddComponent<PlaceholderRenderer>();
                Debug.Log("[Periapsis] Added PlaceholderRenderer (loadRealParts is off)");
            }

            var bodyRenderer = GetComponent<BodyRenderer>();
            if (bodyRenderer == null)
            {
                gameObject.AddComponent<BodyRenderer>();
                Debug.Log("[Periapsis] Added BodyRenderer");
            }

            var orbitRenderer = GetComponent<OrbitLineRenderer>();
            if (orbitRenderer == null)
            {
                gameObject.AddComponent<OrbitLineRenderer>();
                Debug.Log("[Periapsis] Added OrbitLineRenderer");
            }

            var solarCam = GetComponent<SolarSystemCamera>();
            if (solarCam == null)
            {
                gameObject.AddComponent<SolarSystemCamera>();
                Debug.Log("[Periapsis] Added SolarSystemCamera");
            }

            // Manoeuvre node editing (plan 033). Both are lazily added here as well as being
            // baked by SceneBuilder: scenes are generated and gitignored, so a scene built
            // before 033 landed would otherwise silently have no node interaction at all and
            // the feature would look absent rather than broken.
            var nodeInteraction = GetComponent<ManoeuvreNodeInteraction>();
            if (nodeInteraction == null)
            {
                gameObject.AddComponent<ManoeuvreNodeInteraction>();
                Debug.Log("[Periapsis] Added ManoeuvreNodeInteraction");
            }

            var deltaVPanel = GetComponent<ManoeuvreDeltaVPanel>();
            if (deltaVPanel == null)
            {
                gameObject.AddComponent<ManoeuvreDeltaVPanel>();
                Debug.Log("[Periapsis] Added ManoeuvreDeltaVPanel");
            }

            // Plan 071c's crew list now lives in the flight tool rail's Crew tool (plan 077).

            // Plan 072a: right-click part info windows.
            if (GetComponent<PartActionWindows>() == null)
                gameObject.AddComponent<PartActionWindows>();

            // Plan 234: the flight-end report window (pauses the sim while open).
            FlightReportUI.EnsureOn(gameObject);

            // Flight-scene ground collider (plan 039d) — a raycast-only true-scale terrain patch for
            // wheel contact, built and recentred around the active vessel only while it is grounded
            // and wheeled. Same belt-and-braces lazy-attach as the components above.
            if (GetComponent<FlightGroundCollider>() == null)
            {
                gameObject.AddComponent<FlightGroundCollider>();
                Debug.Log("[Periapsis] Added FlightGroundCollider");
            }

            // Facility collision probe (plan 042 Block 6) — measures the vessel's collision spheres
            // against the FacilityCollision layer and reports contacts to the session. Driven
            // explicitly from Update after Session.Step (plan 042b Block 2), not from its own
            // LateUpdate, so the measure/step ordering is visible at the call site.
            _collisionProbe = GetComponent<VesselCollisionProbe>();
            if (_collisionProbe == null)
            {
                _collisionProbe = gameObject.AddComponent<VesselCollisionProbe>();
                Debug.Log("[Periapsis] Added VesselCollisionProbe");
            }

            // Space Center site (plan 022b) — terrain and structures under the KSC anchor.
            if (GetComponent<SpaceCenterController>() == null)
            {
                gameObject.AddComponent<SpaceCenterController>();
                Debug.Log("[Periapsis] Added SpaceCenterController");
            }

            if (GetComponent<SpaceCenterUI>() == null)
            {
                gameObject.AddComponent<SpaceCenterUI>();
                Debug.Log("[Periapsis] Added SpaceCenterUI");
            }

            // Disable old CameraFollow if present (replaced by SolarSystemCamera).
            var oldCam = GetComponent<CameraFollow>();
            if (oldCam != null)
            {
                oldCam.enabled = false;
                Debug.Log("[Periapsis] Disabled CameraFollow (replaced by SolarSystemCamera)");
            }
        }

        [Tooltip("Flight autosave interval in real seconds; 0 disables the timer (quit still saves).")]
        public float flightAutosaveIntervalSeconds = 300f;

        private float _flightAutosaveTimer;

        // Plan 089: real seconds spent holding a site launch until the site's colliders exist, and the
        // cap after which the sim steps anyway (a site that never reports ready must not freeze the game).
        private float _siteCollisionWaitSeconds;
        private const float MaxSiteCollisionWaitSeconds = 20f;

        /// <summary>
        /// Write the current flight to the persistent save point of the active game (or create
        /// a "Sandbox" game when there is none), so Resume returns to it. Flight only, and only
        /// with a vessel: a space-centre session has nothing a save would carry.
        /// </summary>
        /// <summary>
        /// Plan 071a: seat the launched craft from the active game's roster, read from its persistent save.
        /// A game with no save yet keeps the session's default roster. The launch manifest (071c) comes
        /// from the editor handoff when one was chosen.
        /// </summary>
        private void UseGameRosterForLaunch()
        {
            if (Session == null)
                return;
            var manifest = LaunchManifestByPartId();
            EditorLaunchHandoff.CrewManifestByPartIndex = null;
            var roster = Session.Roster.Clone();
            var slug = WorldState.ActiveGameSlug;
            try
            {
                var text = string.IsNullOrEmpty(slug)
                    ? null
                    : GameSaveService.GetGameFolder().ReadSavePointSfs(slug, Periapsis.Sim.Save.GameFolder.PersistentName);
                if (!string.IsNullOrEmpty(text))
                    roster = Periapsis.Sim.World.World.FromFlightSave(
                        text, Session.World.Bodies, Session.World.BodyPositions, Session.World.BodyVelocities).Roster.Clone();
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[Periapsis] Launch crew: could not read the game's roster, using the default: " + e.Message);
            }
            if (manifest != null || !string.IsNullOrEmpty(slug))
                Session.UseRosterForLaunch(roster, manifest);
        }

        /// <summary>The editor's manifest (by part index) as craft part ids of the launched vessel, or null.</summary>
        private System.Collections.Generic.IReadOnlyDictionary<string, System.Collections.Generic.IReadOnlyList<string>> LaunchManifestByPartId()
        {
            var byIndex = EditorLaunchHandoff.CrewManifestByPartIndex;
            var parts = Session.World.Vessels.Count > 0 ? Session.World.Vessels[0].AssemblyParts : null;
            if (byIndex == null || parts == null)
                return null;
            var manifest = new System.Collections.Generic.Dictionary<string, System.Collections.Generic.IReadOnlyList<string>>();
            foreach (var kv in byIndex)
            {
                if (kv.Key >= 0 && kv.Key < parts.Count)
                    manifest[parts[kv.Key].PartInstanceId] = kv.Value;
            }
            return manifest;
        }

        private string _lastPrimaryKey;
        private int _flagsPlanted;

        /// <summary>Camera distance for a person outside, m. [H]</summary>
        public const double EvaCameraMetres = 6.0;

        /// <summary>Camera distance when control returns to a craft from a person outside, m. [H]</summary>
        public const double CraftCameraMetres = 25.0;

        /// <summary>
        /// Plan 071c §15/§17: crew keys, and while a person outside is controlled, their controls built
        /// straight from the keys (ground: W/S walk, A/D turn; free flight: W/S, A/D, Shift/Ctrl thrust,
        /// Q/E roll, I/K pitch, J/L turn). Returns true when the craft controls must not be applied.
        /// Also refocuses the camera when control moves to another vessel.
        /// </summary>
        private bool HandleCrewInput(Keyboard keyboard, SolarSystemCamera solarCam)
        {
            RetargetCameraOnSwitch(solarCam);

            if (keyboard[InputBindings.Crew.TakeControl].wasPressedThisFrame && solarCam != null
                && solarCam.focusVesselIndex > DemoFreePlaySession.PrimaryVesselIndex)
            {
                var failed = Session.SwitchControlTo(solarCam.focusVesselIndex);
                if (failed != null)
                    FlightMessage.Show("Cannot take control: " + failed);
                RetargetCameraOnSwitch(solarCam);
            }

            if (Session.PrimaryKind == Periapsis.Sim.World.VesselKind.Craft)
            {
                if (keyboard[InputBindings.Crew.GoOutside].wasPressedThisFrame)
                {
                    string first = null;
                    foreach (var names in Session.PrimaryCrew.Values)
                    {
                        if (names.Count > 0)
                        {
                            first = names[0];
                            break;
                        }
                    }
                    var failed = first == null ? "nobody aboard" : Session.GoEva(first);
                    if (failed != null)
                        FlightMessage.Show("Cannot go outside: " + failed);
                    RetargetCameraOnSwitch(solarCam);
                }
                return false;
            }

            if (Session.PrimaryKind != Periapsis.Sim.World.VesselKind.Eva)
                return false;

            if (keyboard[InputBindings.Crew.Board].wasPressedThisFrame)
            {
                var failed = Session.Board();
                if (failed != null)
                    FlightMessage.Show("Cannot board: " + failed);
                RetargetCameraOnSwitch(solarCam);
                return true;
            }
            if (keyboard[InputBindings.Crew.PlantFlag].wasPressedThisFrame)
            {
                _flagsPlanted++;
                var failed = Session.PlantFlag("Flag " + _flagsPlanted.ToString(System.Globalization.CultureInfo.InvariantCulture));
                if (failed != null)
                    FlightMessage.Show("Cannot plant a flag: " + failed);
            }

            if (keyboard[InputBindings.Crew.GrabLadder].wasPressedThisFrame)
            {
                var holding = Session.EvaHeld;
                var failed = holding ? Session.ReleaseLadder() : Session.GrabLadder();
                if (failed != null)
                    FlightMessage.Show((holding ? "Cannot let go: " : "Cannot grab: ") + failed);
            }

            if (keyboard[InputBindings.Crew.EvaChute].wasPressedThisFrame)
            {
                var failed = Session.ToggleEvaChute();
                if (failed != null)
                    FlightMessage.Show("Chute: " + failed);
            }

            var forward = KeyAxis(keyboard, InputBindings.Flight.PitchNoseDown, InputBindings.Flight.PitchNoseUp);
            var sideways = KeyAxis(keyboard, InputBindings.Flight.YawPositive, InputBindings.Flight.YawNegative);
            Periapsis.Sim.Physics.EvaInput input;
            if (Session.EvaHeld)
            {
                // Holding a ladder: W and S climb, and the jetpack-up key jumps off.
                input = new Periapsis.Sim.Physics.EvaInput(Forward: forward,
                    Up: keyboard[InputBindings.Flight.ThrottleUp].isPressed ? 1 : 0);
            }
            else if (Session.EvaOnGround)
            {
                input = new Periapsis.Sim.Physics.EvaInput(Forward: forward, Turn: sideways,
                    Up: keyboard[InputBindings.Flight.ThrottleUp].isPressed ? 1 : 0);
            }
            else
            {
                input = new Periapsis.Sim.Physics.EvaInput(
                    Forward: forward,
                    Right: sideways,
                    Up: KeyAxis(keyboard, InputBindings.Flight.ThrottleUp, InputBindings.Flight.ThrottleDown),
                    Pitch: KeyAxis(keyboard, InputBindings.Flight.TranslateUpPositive, InputBindings.Flight.TranslateUpNegative),
                    Turn: KeyAxis(keyboard, InputBindings.Flight.TranslateRightPositive, InputBindings.Flight.TranslateRightNegative),
                    Roll: KeyAxis(keyboard, InputBindings.Flight.RollPositive, InputBindings.Flight.RollNegative));
            }
            // Two steps: a frame may run more than one sim step; the next frame replaces it.
            Session.SetEvaInputOverride(input, 2);
            return true;
        }

        private static double KeyAxis(Keyboard keyboard, Key positive, Key negative) =>
            (keyboard[positive].isPressed ? 1.0 : 0.0) - (keyboard[negative].isPressed ? 1.0 : 0.0);

        /// <summary>
        /// Plan 123: the Vessels tool's switch button. Same body as the take-control key: switch, tell the player
        /// on failure, and move the camera onto the new vessel.
        /// </summary>
        public void SwitchControlFromTool(int index)
        {
            if (Session == null) return;
            var failed = Session.SwitchControlTo(index);
            if (failed != null)
                FlightMessage.Show("Cannot take control: " + failed);
            RetargetCameraOnSwitch(GetComponent<SolarSystemCamera>());
        }

        /// <summary>When control has moved to another vessel, focus the camera on it (closer for a person outside).</summary>
        private void RetargetCameraOnSwitch(SolarSystemCamera solarCam)
        {
            if (Session == null || Session.World.Vessels.Count == 0)
                return;
            var primary = Session.World.Vessels[DemoFreePlaySession.PrimaryVesselIndex];
            var parts = primary.AssemblyParts;
            // The switch count is in the key: two copies of one craft share part ids and a name (plan 122).
            var key = primary.Kind + "|" + (parts != null && parts.Count > 0 ? parts[0].PartInstanceId : primary.Vessel.Name)
                + "|" + Session.ControlSwitchCount.ToString(System.Globalization.CultureInfo.InvariantCulture);
            if (key == _lastPrimaryKey)
                return;
            var first = _lastPrimaryKey == null;
            var wasEva = _lastPrimaryKey != null && _lastPrimaryKey.StartsWith("Eva|", System.StringComparison.Ordinal);
            _lastPrimaryKey = key;
            if (first || solarCam == null)
                return;
            solarCam.FocusVessel(DemoFreePlaySession.PrimaryVesselIndex, keepOrbitDistance: true);
            if (primary.Kind == Periapsis.Sim.World.VesselKind.Eva)
            {
                solarCam.orbitMetres = EvaCameraMetres;
                solarCam.distance = (float)(EvaCameraMetres * WorldScale.Factor);
            }
            else if (wasEva)
            {
                solarCam.orbitMetres = CraftCameraMetres;
                solarCam.distance = (float)(CraftCameraMetres * WorldScale.Factor);
            }
        }

        private void AutosaveFlight(string reason)
        {
            if (WorldState.CurrentMode != WorldMode.Flight || Session == null || Session.VesselCount == 0)
                return;

            var folder = GameSaveService.GetGameFolder();
            var slug = WorldState.ActiveGameSlug;
            if (slug == null)
            {
                slug = GameSaveService.FindOrCreateSandbox(folder);
                WorldState.ActiveGameSlug = slug;
            }

            var error = GameSaveService.SaveToSlot(slug, Periapsis.Sim.Save.GameFolder.PersistentName, this);
            if (error != null)
                Debug.LogWarning($"[Periapsis] Autosave ({reason}) failed: {error}");
            else
                Debug.Log($"[Periapsis] Autosaved ({reason}) to game '{slug}' at UT={Session.World.UniversalTime:F1}");
        }

        void OnDestroy()
        {
            // The KSC anchor is ours (created in PlaceKscAnchor) and DontSave; never leave it behind.
            if (kscAnchor != null)
                Destroy(kscAnchor);
        }

        void OnApplicationQuit()
        {
            // Also runs when Play mode stops in the Editor.
            AutosaveFlight("quit");
        }

        void Update()
        {
            if (flightAutosaveIntervalSeconds > 0f)
            {
                _flightAutosaveTimer += Time.unscaledDeltaTime;
                if (_flightAutosaveTimer >= flightAutosaveIntervalSeconds)
                {
                    _flightAutosaveTimer = 0f;
                    AutosaveFlight("interval");
                }
            }

            // Anchor placement needs BodyRenderer's body transform, which does not exist yet
            // when Start() enters hub mode. Retry until it does.
            TryPlaceKscAnchorIfPending();

            // Reveal a surface-launch vessel once its landing facility exists (or the wait times
            // out) — see the field doc on _launchSurfaceRevealPending.
            TryRevealLaunchSurfaceIfPending();

            if (Session == null) return;

            var keyboard = Keyboard.current;
            if (keyboard != null && WorldState.CurrentMode == WorldMode.Flight)
            {
                if (keyboard[InputBindings.Flight.Quicksave].wasPressedThisFrame)
                    HandleQuicksave();
                if (keyboard[InputBindings.Flight.Quickload].wasPressedThisFrame)
                    HandleQuickload();
            }

            var solarCam = GetComponent<SolarSystemCamera>();

            // Frozen hub: do not step (a leftover physics vessel can have UT ahead of
            // the world clock and AdvanceRails throws). Still publish a frame so
            // BodyRenderer is not stuck on a stale flight origin — that is the
            // "KSC visible, planet missing" return path.
            if (Session.Frozen)
            {
                DisplayScale.ClearInterpolation();
                if (solarCam != null)
                    solarCam.ApplyHubOrigin();
                var hubOrigin = solarCam != null
                    ? solarCam.CameraOriginInertial
                    : (Periapsis.Sim.Math.Vec3?)null;
                LastFrame = Session.CaptureFrame(hubOrigin);
                return;
            }

            // Capture pre-step UT + body/vessel inertial positions for interpolation.
            // Doubles, not float32: solar-system metres (~1e10) lose kilometres in a float.
            // Rails-only warp is refused below the space boundary (player's rule: at 10x+, hitting
            // "not in space" drops to 1x, on every body). The session owns the rule because it knows
            // the altitude and the body; the host just obeys it, and writing it back to timeScale
            // means the HUD's warp readout and the next frame both see the clamped value.
            var clampedWarp = Session.ClampWarpRate(timeScale);
            if (clampedWarp != timeScale)
            {
                Debug.Log($"[Periapsis] warp {timeScale:F0}x -> {clampedWarp:F0}x (clamped)");
                timeScale = (float)clampedWarp;
            }

            var prevUt = Session.UniversalTime;
            var prevBodies = SnapshotBodyPositions(Session);
            var prevVessels = SnapshotVesselInertial(Session);

            // Pause menu open (Esc): no input, no step. The rest of the frame still runs with a
            // zero step, so the scene and HUD keep rendering the paused state.
            if (!SettingsUI.IsPaused)
            {
                HandleWarpKeys();
                ApplyFlightInput(solarCam);

                // Plan 089: a craft launched at a site is held at its spawn point until the site's
                // collision is built. The space centre builds its colliders over several frames after
                // the scene loads, and those frames are long. A plane stepped through them fell onto
                // the bare terrain under the runway, then found itself 0.3 m inside the runway slab
                // when its collider appeared, and the push-out threw it over onto its back.
                var waitingForSite = !Session.FacilityCollisionReady && Session.SpawnedOnPad
                    && _siteCollisionWaitSeconds < MaxSiteCollisionWaitSeconds;
                if (waitingForSite)
                    _siteCollisionWaitSeconds += Time.unscaledDeltaTime;

                // deltaTime is already frame-rate independent. Advance sim by real elapsed time.
                try
                {
                    if (!waitingForSite)
                        Session.Step(Time.deltaTime * timeScale, timeScale);
                }
                catch (System.ArgumentOutOfRangeException ex)
                {
                    Debug.LogWarning("[Periapsis] Session.Step skipped this frame: " + ex.Message);
                }
            }

            // Plan 042b Block 2: measure facility contacts against the pose the step just produced,
            // and report them. The session applies them at the head of its NEXT step, ahead of
            // ApplySurfaceHold — one frame of latency, the same the ground contact path has.
            //
            // Called explicitly here rather than left to the probe's own LateUpdate. The ordering
            // between measuring and stepping is the whole correctness argument of this plan, and an
            // ordering that lives in the call site can be read; one that lives in Unity's execution
            // model cannot. 042 relied on the implicit version and the surface hold overwrote every
            // correction.
            if (_collisionProbe != null && !SettingsUI.IsPaused)
                _collisionProbe.MeasureAndReport();

            // Plan 062: show a FlightMessage when an impact destroys parts.
            if (Session.LastImpact is { } impact && impact.Time > _lastImpactShownTime
                && impact.Destroyed.Count > 0)
            {
                _lastImpactShownTime = impact.Time;
                var msg = string.Format(
                    System.Globalization.CultureInfo.InvariantCulture,
                    "Impact {0:F1} m/s: {1}",
                    impact.Speed, impact.FormattedMessage);
                FlightMessage.Show(msg);
            }

            // Plan 070: overheated parts, said once per batch; and the heat line for the hottest part.
            if (Session.LastOverheat is { } overheat && overheat.Time > _lastOverheatShownTime)
            {
                _lastOverheatShownTime = overheat.Time;
                FlightMessage.Show(overheat.Message);
            }

            // Plan 121: an unmanned craft without charge cannot be steered or staged; said once per message.
            if (Session.LastControlMessage is { } controlMessage && controlMessage.Serial > _lastControlMessageSerial)
            {
                _lastControlMessageSerial = controlMessage.Serial;
                FlightMessage.Show(controlMessage.Message);
            }
            var thermal = Session.ThermalReadouts;
            if (thermal.Count > 0 && !Session.IsCrashed)
                HeatIndicator.Set(thermal[0].Title, thermal[0].Kelvin, thermal[0].Ratio);
            else
                HeatIndicator.Hide();

            // Plan 071c: going outside, boarding and flags, said once each.
            if (Session.LastCrewEvent is { } crewEvent && crewEvent.Time > _lastCrewEventShownTime)
            {
                _lastCrewEventShownTime = crewEvent.Time;
                FlightMessage.Show(crewEvent.Message);
            }

            // Plan 071a: people lost with their part or vessel, said once per loss.
            if (Session.LastCrewLoss is { } crewLoss && crewLoss.Time > _lastCrewLossShownTime)
            {
                _lastCrewLossShownTime = crewLoss.Time;
                FlightMessage.Show("Crew lost: " + string.Join(", ", crewLoss.Names));
            }

            // Plan 067: debris destroyed by the ground, said once per loss.
            if (Session.LastDebrisLoss is { } loss && loss.Time > _lastDebrisLossShownTime)
            {
                _lastDebrisLossShownTime = loss.Time;
                FlightMessage.Show(loss.Message);
            }

            // Plan 064: a total wreck is no longer drawn. Plan 234: the flight-end report (below) says what happened
            // and how to get out, replacing the one-line message that used to be shown here.
            var wreckRenderer = GetComponent<PartVesselRenderer>();
            if (wreckRenderer != null)
            {
                var destroyed = Session.IsCrashed;
                wreckRenderer.HidePrimaryWreck = destroyed;
            }

            // Plan 234: a destroyed craft or a lost command part opens the report once; the sim pauses while it is up.
            if (Session.FlightEndSerial != _flightEndShownSerial)
            {
                _flightEndShownSerial = Session.FlightEndSerial;
                if (Session.LastFlightEnd is { } flightEnd)
                    FlightReportUI.EnsureOn(gameObject).Show(flightEnd);
            }

            var stepDt = Session.UniversalTime - prevUt;

            var currVessels = SnapshotVesselInertial(Session);

            // Pin InterpolatedOrigin to the focused entity from the SAME mixed snapshot.
            // Craft focus must not use LodFocusBodyId (that stacked the craft on Kerbin).
            // It also must not fall back to last LateUpdate's CameraOriginInertial — that
            // is one step behind, so the craft sat at (current − previous) while the
            // camera looked at Unity 0. Zoomed in, that is a visible jump even at 1×.
            // Hub mode pins the render origin to the PAD (see SolarSystemCamera.UpdateOrigin),
            // and the sim is frozen, so there is nothing to interpolate. Pinning interpolation
            // to a focus body here is actively harmful: LodFocusBodyId is the pad BODY, so
            // InterpolatedOrigin would become that body's CENTRE, and the `origin` fallback
            // below prefers InterpolatedOrigin — silently discarding the pad origin and
            // re-centring the scene on the planet's core. At Factor 1 that leaves the ground a
            // full body radius (600 km) from the origin, which renders as empty space with the
            // planet visible only in the Scene view.
            var hubMode = solarCam != null && solarCam.HubMode;
            var interpBodyId = (!hubMode && solarCam != null && !solarCam.HasCraftFocus)
                ? solarCam.LodFocusBodyId
                : -1;
            var interpVessel = (!hubMode && solarCam != null && solarCam.HasCraftFocus)
                ? solarCam.focusVesselIndex
                : -1;
            DisplayScale.InitInterpolation(prevUt, Session.UniversalTime, stepDt,
                prevBodies,
                Session.World.BodyPositions,
                interpBodyId,
                prevVessels,
                currVessels,
                interpVessel);

            // Capture after interpolation so LastFrame shares InterpolatedOrigin.
            var origin = DisplayScale.InterpolatedOrigin
                ?? (solarCam != null ? solarCam.CameraOriginInertial : (Periapsis.Sim.Math.Vec3?)null);
            LastFrame = Session.CaptureFrame(origin);

            // Per-frame CSV, appended after LastFrame so the forces logged are the ones this frame
            // actually published (the row would otherwise trail the state by a frame).
            if (logFlightData)
                AppendFlightLogRow();
        }

        static Dictionary<int, Periapsis.Sim.Math.Vec3> SnapshotBodyPositions(DemoFreePlaySession session)
        {
            var src = session.World.BodyPositions;
            var copy = new Dictionary<int, Periapsis.Sim.Math.Vec3>(src.Count);
            foreach (var kv in src)
                copy[kv.Key] = kv.Value;
            return copy;
        }

        static Dictionary<int, Periapsis.Sim.Math.Vec3> SnapshotVesselInertial(DemoFreePlaySession session)
        {
            var world = session.World;
            var copy = new Dictionary<int, Periapsis.Sim.Math.Vec3>(world.Vessels.Count);
            for (var i = 0; i < world.Vessels.Count; i++)
            {
                copy[i] = VesselInertialForSnapshot(session, world, i);
            }
            return copy;
        }

        /// <summary>
        /// Inertial position for the interpolation snapshot, preferring the LIVE physics state over
        /// the rails round-trip for the primary vessel.
        /// <para>
        /// <c>SimPresentationAdapter.VesselInertialPosition</c> propagates orbital elements
        /// (<c>TwoBody.StateFromElements</c>). For a landed craft those elements are re-derived
        /// from the pinned physics state every single frame — <c>PinToRadius</c> →
        /// <c>CommitFlightToWorld</c> → <c>ToRails</c>/<c>ElementsFromState</c> — and the pinned
        /// direction itself wobbles slightly, so the <c>state → elements → state</c> round-trip
        /// yields a different answer each frame.
        /// </para>
        /// <para>
        /// That noise is invisible on the vessel itself, because in craft focus the vessel is drawn
        /// at <c>vesselPos − origin</c> and both operands come from this one snapshot, so it cancels
        /// exactly. It is very visible on everything else: this value becomes
        /// <c>InterpolatedOrigin</c>/<c>CameraOriginInertial</c>, and every body mesh — with the
        /// whole KSC site and runway parented underneath — is positioned at
        /// <c>(stableBodyPos − noisyOrigin) × Factor</c>. Reading the pinned physics position
        /// directly removes the round-trip from the origin.
        /// </para>
        /// </summary>
        static Periapsis.Sim.Math.Vec3 VesselInertialForSnapshot(
            DemoFreePlaySession session, Sim.World.World world, int index)
        {
            if (index == DemoFreePlaySession.PrimaryVesselIndex
                && session.PrimaryPhysics is { } phys)
            {
                // PhysicsState.Position is body-centred inertial (RelativeState => new(Position,
                // Velocity)), the same convention RailsVessel.InertialState adds the body centre
                // to — so this is a drop-in replacement, minus the element conversion.
                world.BodyPositions.TryGetValue(phys.DominantBodyId, out var centre);
                return phys.Position + centre;
            }

            return SimPresentationAdapter.VesselInertialPosition(world, world.Vessels[index].Vessel);
        }

        /// <summary>
        /// Plan 010 S7: original-game default flight keys, only while a craft is focused.
        /// Session primary is vessel 0 — burns apply only when that craft is focused.
        /// </summary>
        private void ApplyFlightInput(SolarSystemCamera solarCam)
        {
            var keyboard = Keyboard.current;
            if (keyboard == null || Session == null) return;

            if (keyboard[InputBindings.Flight.DockWithTarget].wasPressedThisFrame)
                Session.TryDockWithTarget();

            // Plan 071c: going outside, boarding, flags, taking control, and the person's own controls.
            if (HandleCrewInput(keyboard, solarCam))
                return;

            var canBurn = solarCam != null && solarCam.focusVesselIndex == DemoFreePlaySession.PrimaryVesselIndex;
            var prev = Session.CurrentControls;
            if (!canBurn)
            {
                Session.SetControls(new FlightControls(0, prev.Attitude));
                return;
            }

            var throttle = prev.Throttle;
            var dt = Time.deltaTime;
            if (keyboard[InputBindings.Flight.ThrottleUp].isPressed)
                throttle += throttleRampPerSecond * dt;
            if (keyboard[InputBindings.Flight.ThrottleDown].isPressed)
                throttle -= throttleRampPerSecond * dt;
            if (keyboard[InputBindings.Flight.ThrottleMax].wasPressedThisFrame)
                throttle = 1;
            if (keyboard[InputBindings.Flight.ThrottleCut].wasPressedThisFrame)
                throttle = 0;
            if (throttle < 0) throttle = 0;
            if (throttle > 1) throttle = 1;

            var rate = attitudeRateDegrees * Mathf.Deg2Rad;
            // Defaults (remappable): W = nose down (positive pitch about +right), S = nose up.
            var pitch = 0.0;
            if (keyboard[InputBindings.Flight.PitchNoseDown].isPressed) pitch += rate;
            if (keyboard[InputBindings.Flight.PitchNoseUp].isPressed) pitch -= rate;
            var yaw = 0.0;
            if (keyboard[InputBindings.Flight.YawPositive].isPressed) yaw += rate;
            if (keyboard[InputBindings.Flight.YawNegative].isPressed) yaw -= rate;
            var roll = 0.0;
            if (keyboard[InputBindings.Flight.RollPositive].isPressed) roll += rate;
            if (keyboard[InputBindings.Flight.RollNegative].isPressed) roll -= rate;

            // R toggles RCS, T toggles stability assist — both mirroring the original's default
            // bindings (remappable), and both off at spawn. Without SAS the wheels only act on axes
            // you are commanding, so a craft holds whatever rotation it has and an aerodynamic flip
            // is free to build.
            if (keyboard[InputBindings.Flight.ToggleRcs].wasPressedThisFrame)
            {
                var enabled = Session.ToggleRcs();
                Debug.Log($"[Periapsis] RCS {(enabled ? "enabled" : "disabled")}");
            }

            if (keyboard[InputBindings.Flight.ToggleStabilityAssist].wasPressedThisFrame)
            {
                var enabled = Session.ToggleStabilityAssist();
                Debug.Log($"[Periapsis] Stability assist {(enabled ? "enabled" : "disabled")}");
            }

            // G (remappable, plan 072c): toggle all landing legs.
            if (keyboard[InputBindings.Flight.Gear].wasPressedThisFrame)
            {
                var result = Session.ExecuteAction(
                    DemoFreePlaySession.PrimaryVesselIndex, "", DemoFreePlaySession.ActionToggleGear);
                if (result != null)
                {
                    FlightMessage.Show("Gear: " + result);
                    Debug.Log($"[Periapsis] Gear toggle: {result}");
                }
                else
                    Debug.Log("[Periapsis] Gear toggled");
            }

            // F8 (remappable): infinite propellant, a DEVELOPER CHEAT and not a game feature.
            //
            // DemoFreePlaySession.UnlimitedPropellant has existed since the session was written and
            // DebugOverlay has always printed "fuel inf" for it, but nothing ever set it — there was
            // no key and no field, so the flag was unreachable from a running game. Added so the
            // orbital hold modes (prograde / normal / radial) can actually be flown to and tested;
            // reaching orbit by hand on every iteration is not a test loop.
            //
            // F8 because the 023 key census (docs/plans/023-flight-hud-and-orbital-ops.md, shared
            // decision 3) records every letter as spoken for, F10 is the 025 force overlay, and F9 is
            // reserved for 023c's move of the CoM/CoT debug-marker toggle off L.
            if (keyboard[InputBindings.Flight.DevInfinitePropellant].wasPressedThisFrame)
            {
                Session.UnlimitedPropellant = !Session.UnlimitedPropellant;
                Debug.Log($"[Periapsis] CHEAT: infinite propellant " +
                          $"{(Session.UnlimitedPropellant ? "ON" : "off")}");
            }

            // F6 (remappable): start / stop the per-frame CSV recorder.
            if (keyboard[InputBindings.Flight.DevToggleCsvLog].wasPressedThisFrame)
            {
                logFlightData = !logFlightData;
                if (!logFlightData)
                    CloseFlightLog();
                Debug.Log("[Periapsis] flight data log " + (logFlightData ? "STARTED -> " + FlightLogPath : "stopped"));
            }

            // F7 (remappable): one-shot torque-balance dump to the console.
            //
            // Exists because the numbers that distinguish "the craft is unbalanced" from "a torque is
            // being applied in the wrong frame" cannot be read off the screen, and neither the Editor
            // command sandbox (no Periapsis.Sim reference) nor reflection (blocked) can reach them
            // from outside. Logging is the one channel that gets a running flight's per-axis figures
            // out intact.
            if (keyboard[InputBindings.Flight.DevDumpTorque].wasPressedThisFrame)
                LogTorqueBalance();

            if (keyboard[InputBindings.Flight.CycleTarget].wasPressedThisFrame)
            {
                if (keyboard.leftShiftKey.isPressed)
                    Session.ClearTarget();
                else
                    Session.CycleTarget();
            }

            var translateRight = 0.0;
            if (keyboard[InputBindings.Flight.TranslateRightPositive].isPressed) translateRight += 1.0;
            if (keyboard[InputBindings.Flight.TranslateRightNegative].isPressed) translateRight -= 1.0;
            var translateUp = 0.0;
            if (keyboard[InputBindings.Flight.TranslateUpPositive].isPressed) translateUp += 1.0;
            if (keyboard[InputBindings.Flight.TranslateUpNegative].isPressed) translateUp -= 1.0;
            var translateForward = 0.0;
            if (keyboard[InputBindings.Flight.TranslateForwardPositive].isPressed) translateForward += 1.0;
            if (keyboard[InputBindings.Flight.TranslateForwardNegative].isPressed) translateForward -= 1.0;
            PeriapsisHarness.ApplyTranslateOverrides(ref translateRight, ref translateUp, ref translateForward);

            // Plan 039f: wheel brake. No change to how pitch/yaw/roll are gathered above — they are
            // the same poll as always; DemoFreePlaySession reinterprets Pitch/YawRate as throttle
            // and steer downstream, while grounded and wheeled (plan 039c), not here.
            var brake = keyboard[InputBindings.Flight.Brake].isPressed ? 1.0 : 0.0;

            var stageRequested = keyboard[InputBindings.Flight.Stage].wasPressedThisFrame;
            PeriapsisHarness.ApplyInputOverrides(ref pitch, ref stageRequested);
            PeriapsisHarness.ApplyThrottleOverride(ref throttle);
            PeriapsisHarness.ApplyAttitudeOverrides(ref pitch, ref yaw, ref roll);

            Session.SetControls(new FlightControls(
                throttle,
                prev.Attitude,
                pitch,
                yaw,
                roll,
                StageRequested: stageRequested,
                TranslateRight: translateRight,
                TranslateUp: translateUp,
                TranslateForward: translateForward,
                Brake: brake));
        }

        /// <summary>
        /// Original-game default warp keys (remappable): . faster, , slower, / reset.
        /// Ladder is <see cref="TimeWarp.Steps"/> (1–5 physics, 10–1000 rails).
        /// Independent of craft focus.
        /// </summary>
        private void HandleWarpKeys()
        {
            var keyboard = Keyboard.current;
            if (keyboard == null) return;

            var up = Pressed(keyboard, InputBindings.Flight.WarpFaster) || Pressed(keyboard, InputBindings.Flight.WarpFasterAlt);
            var down = Pressed(keyboard, InputBindings.Flight.WarpSlower);
            var reset = Pressed(keyboard, InputBindings.Flight.WarpReset) || Pressed(keyboard, InputBindings.Flight.WarpResetAlt);
            if (!up && !down && !reset) return;

            if (reset)
            {
                timeScale = 1f;
                return;
            }

            var i = TimeWarp.StepIndex(timeScale);
            if (up)
                i = Mathf.Min(TimeWarp.Steps.Length - 1, i + 1);
            if (down)
                i = Mathf.Max(0, i - 1);
            timeScale = (float)TimeWarp.Steps[i];
        }

        static bool Pressed(Keyboard keyboard, Key key)
        {
            var control = keyboard[key];
            return control != null && control.wasPressedThisFrame;
        }

        // #region 022a Deferred spawn entry points — stubs for later parts

        /// <summary>
        /// Spawn a craft from an absolute path onto the launch pad and switch the world
        /// into Flight mode. Called by <c>022c</c> (InteractiveMarkers — when the player
        /// clicks the pad marker from the hub). Reuses the existing CraftSpawn path via
        /// <see cref="Session"/> internals — do not duplicate the craft-loading logic here.
        /// </summary>
        /// <summary>
        /// One-shot per-axis torque balance for the primary vessel, to the console (F7).
        /// <para>
        /// The question this answers is "is a persistent rotation the craft's own imbalance, or a
        /// torque applied in the wrong frame?" — and it needs the moments broken out per axis with
        /// their application points, which no on-screen readout carries. Body-frame axes throughout:
        /// X = pitch, Y = yaw, Z = roll, matching FlightControls' convention.
        /// </para>
        /// <para>
        /// Read it like this. A persistent rotation about a BODY axis that tracks thrust magnitude is
        /// a thrust line that misses the centre of mass — real imbalance. One that stays fixed in the
        /// WORLD while the craft turns cannot be imbalance at all, and points at a body/world frame
        /// confusion in whichever term is largest here.
        /// </para>
        /// </summary>
        private void LogTorqueBalance() => Debug.Log(DescribeTorqueBalance());

        /// <summary>
        /// The same dump as a returned string, so it can be pulled from outside the game.
        /// <para>
        /// <b>Signature deliberately mentions no <c>Periapsis.Sim</c> type.</b> The Editor's command
        /// sandbox compiles against Unity plus this assembly but NOT against <c>Periapsis.Sim</c>, and
        /// it forbids <c>System.Reflection</c> — so any member whose signature exposes a sim type
        /// (<c>Session</c>, <c>LastFrame</c>) is unreachable from there, while a <c>string</c>-returning
        /// method that touches those types internally is fine. That is the whole reason this exists
        /// separately from the F7 path: it lets a live flight be inspected without asking the player
        /// to press a key, which is worth the one extra method.
        /// </para>
        /// </summary>
        public string DescribeTorqueBalance()
        {
            if (Session == null)
                return "[Periapsis] no session (not in flight?)";

            var c = Session.CurrentControls;
            var omega = Session.AngularVelocity;
            var sb = new System.Text.StringBuilder();
            sb.AppendLine("[Periapsis] ==== torque balance (body frame: X=pitch Y=yaw Z=roll) ====");
            sb.AppendLine($"  assist={Session.StabilityAssistEnabled} rcs={Session.RcsEnabled} " +
                          $"hold={Session.StabilityHoldMode} dynamics={Session.AttitudeDynamicsActive} " +
                          $"landed={Session.IsLanded}");
            sb.AppendLine($"  stick pitch={c.PitchRate:F4} yaw={c.YawRate:F4} roll={c.RollRate:F4} " +
                          $"throttle={c.Throttle:F2}");
            sb.AppendLine($"  omega=({omega.X:F5}, {omega.Y:F5}, {omega.Z:F5}) rad/s  |{omega.Magnitude:F5}|");
            sb.AppendLine($"  I={Session.MomentOfInertiaAboutCom:F0} kg.m2");

            var frame = LastFrame;
            var found = false;
            if (frame != null)
            {
                foreach (var v in frame.Vessels)
                {
                    if (v.Index != DemoFreePlaySession.PrimaryVesselIndex || v.ForceSnapshot == null)
                        continue;
                    found = true;
                    var f = v.ForceSnapshot.Value;

                    var thrustForce = f.ThrustAcceleration.SqrMagnitude > 0
                        ? f.ThrustAcceleration.Normalized * f.ThrustMagnitudeNewtons
                        : Periapsis.Sim.Math.Vec3.Zero;

                    var thrustM = Periapsis.Sim.Math.Vec3.Cross(f.ThrustApplicationPointBodyFrame, thrustForce);
                    var dragM = Periapsis.Sim.Math.Vec3.Cross(f.DragApplicationPointBodyFrame, f.DragForce);
                    var liftM = Periapsis.Sim.Math.Vec3.Cross(f.LiftApplicationPointBodyFrame, f.LiftForce);

                    sb.AppendLine($"  thrust {f.ThrustMagnitudeNewtons:F0} N at " +
                                  $"({f.ThrustApplicationPointBodyFrame.X:F4}, {f.ThrustApplicationPointBodyFrame.Y:F4}, {f.ThrustApplicationPointBodyFrame.Z:F4})");
                    sb.AppendLine($"  drag   {f.DragMagnitudeNewtons:F0} N at " +
                                  $"({f.DragApplicationPointBodyFrame.X:F4}, {f.DragApplicationPointBodyFrame.Y:F4}, {f.DragApplicationPointBodyFrame.Z:F4})");
                    sb.AppendLine($"  lift   {f.LiftMagnitudeNewtons:F0} N at " +
                                  $"({f.LiftApplicationPointBodyFrame.X:F4}, {f.LiftApplicationPointBodyFrame.Y:F4}, {f.LiftApplicationPointBodyFrame.Z:F4})");
                    sb.AppendLine($"  MOMENT thrust=({thrustM.X:F1}, {thrustM.Y:F1}, {thrustM.Z:F1}) |{thrustM.Magnitude:F1}|");
                    sb.AppendLine($"  MOMENT drag  =({dragM.X:F1}, {dragM.Y:F1}, {dragM.Z:F1}) |{dragM.Magnitude:F1}|");
                    sb.AppendLine($"  MOMENT lift  =({liftM.X:F1}, {liftM.Y:F1}, {liftM.Z:F1}) |{liftM.Magnitude:F1}|");
                    sb.AppendLine($"  CONTROL wheels=({f.ReactionWheelTorque.X:F1}, {f.ReactionWheelTorque.Y:F1}, {f.ReactionWheelTorque.Z:F1}) |{f.ReactionWheelTorque.Magnitude:F1}|");
                    sb.AppendLine($"  CONTROL gimbal=({f.GimbalTorque.X:F1}, {f.GimbalTorque.Y:F1}, {f.GimbalTorque.Z:F1}) |{f.GimbalTorque.Magnitude:F1}|");
                    sb.AppendLine($"  CONTROL rcs   =({f.RcsTorque.X:F1}, {f.RcsTorque.Y:F1}, {f.RcsTorque.Z:F1}) |{f.RcsTorque.Magnitude:F1}|");
                    sb.AppendLine($"  gimbal deflection pitch={v.GimbalPitchRadians:F5} yaw={v.GimbalYawRadians:F5} rad");
                    break;
                }
            }

            if (!found)
                sb.AppendLine("  (no force snapshot for the primary vessel this frame)");

            return sb.ToString();
        }

        // ---- per-frame flight data recorder -------------------------------------------------
        //
        // Written as a CSV rather than to the console on purpose: a spin-out is a time series, and
        // the question "what torque appears, in which frame, at which moment" cannot be answered
        // from a handful of sampled lines. The console also truncates and is awkward to pull out
        // whole. A file can be read and analysed directly.
        //
        // Body-frame convention throughout, matching FlightControls: X = pitch, Y = yaw, Z = roll.

        private System.IO.StreamWriter _flightLog;

        /// <summary>Where the CSV lands. Sits beside the editor's saved craft files.</summary>
        public string FlightLogPath =>
            System.IO.Path.Combine(Application.persistentDataPath, "flight-log.csv");

        internal void CloseFlightLog()
        {
            if (_flightLog == null)
                return;
            _flightLog.Flush();
            _flightLog.Dispose();
            _flightLog = null;
        }

        void OnDisable() => CloseFlightLog();

        private void AppendFlightLogRow()
        {
            if (Session == null)
                return;

            var snapshot = Session.BuildFlightHudSnapshot();
            if (snapshot == null)
                return;
            var hud = snapshot.Value;

            if (_flightLog == null)
            {
                try
                {
                    _flightLog = new System.IO.StreamWriter(FlightLogPath, false);
                }
                catch (System.Exception ex)
                {
                    Debug.LogError("[Periapsis] cannot open flight log: " + ex.Message);
                    logFlightData = false;
                    return;
                }

                _flightLog.WriteLine(string.Join(",", new[]
                {
                    "ut", "aslAlt", "radarAlt", "surfSpeed", "orbSpeed",
                    "heading", "pitch", "roll", "aoaDeg",
                    "omegaX", "omegaY", "omegaZ", "omegaMag", "inertia",
                    "stickPitch", "stickYaw", "stickRoll", "throttle", "assist", "hold", "dynActive", "holdResolved", "holdErrDeg",
                    "thrustN", "thrustPtX", "thrustPtY", "thrustPtZ",
                    "dragN", "dragFX", "dragFY", "dragFZ", "dragPtX", "dragPtY", "dragPtZ",
                    "liftN", "liftFX", "liftFY", "liftFZ", "liftPtX", "liftPtY", "liftPtZ",
                    "thrustAccX", "thrustAccY", "thrustAccZ",
                    "mDragX", "mDragY", "mDragZ",
                    "mLiftX", "mLiftY", "mLiftZ",
                    "wheelX", "wheelY", "wheelZ",
                    "gimbalX", "gimbalY", "gimbalZ",
                    "rcsX", "rcsY", "rcsZ",
                    "gimbalDefPitch", "gimbalDefYaw",
                    "chutes"
                }));
            }

            var c = Session.CurrentControls;
            var omega = Session.AngularVelocity;

            // Angle of attack: between the nose and the surface-relative flight path. Zero on a
            // clean vertical climb, and the driver of any aerodynamic moment.
            var aoa = 0.0;
            if (Session.TryGetPrimaryRelativeState(out var rel, out var relBody))
            {
                var surfVel = rel.Velocity - Periapsis.Sim.Frames.BodyFixedFrame.SurfaceVelocity(
                    rel.Position, relBody.RotationPeriod);
                if (surfVel.Magnitude > 1.0)
                {
                    var nose = Session.EffectiveAttitude.Rotate(Periapsis.Sim.Math.Vec3.UnitZ).Normalized;
                    var dot = Periapsis.Sim.Math.Vec3.Dot(nose, surfVel.Normalized);
                    dot = System.Math.Max(-1.0, System.Math.Min(1.0, dot));
                    aoa = System.Math.Acos(dot) * 180.0 / System.Math.PI;
                }
            }

            var thrustPt = Periapsis.Sim.Math.Vec3.Zero;
            var dragF = Periapsis.Sim.Math.Vec3.Zero;
            var dragPt = Periapsis.Sim.Math.Vec3.Zero;
            var liftF = Periapsis.Sim.Math.Vec3.Zero;
            var liftPt = Periapsis.Sim.Math.Vec3.Zero;
            var thrustAcc = Periapsis.Sim.Math.Vec3.Zero;
            var mDrag = Periapsis.Sim.Math.Vec3.Zero;
            var mLift = Periapsis.Sim.Math.Vec3.Zero;
            var wheel = Periapsis.Sim.Math.Vec3.Zero;
            var gimbal = Periapsis.Sim.Math.Vec3.Zero;
            var rcs = Periapsis.Sim.Math.Vec3.Zero;
            var thrustN = 0.0;
            var dragN = 0.0;
            var liftN = 0.0;
            var defPitch = 0.0;
            var defYaw = 0.0;

            if (LastFrame != null)
            {
                foreach (var v in LastFrame.Vessels)
                {
                    if (v.Index != DemoFreePlaySession.PrimaryVesselIndex || v.ForceSnapshot == null)
                        continue;
                    var f = v.ForceSnapshot.Value;
                    thrustN = f.ThrustMagnitudeNewtons;
                    dragN = f.DragMagnitudeNewtons;
                    liftN = f.LiftMagnitudeNewtons;
                    thrustPt = f.ThrustApplicationPointBodyFrame;
                    dragF = f.DragForce;
                    dragPt = f.DragApplicationPointBodyFrame;
                    liftF = f.LiftForce;
                    liftPt = f.LiftApplicationPointBodyFrame;
                    wheel = f.ReactionWheelTorque;
                    gimbal = f.GimbalTorque;
                    rcs = f.RcsTorque;
                    defPitch = v.GimbalPitchRadians;
                    defYaw = v.GimbalYawRadians;

                    // ThrustAcceleration is logged RAW, not crossed with the application point.
                    // The first version of this recorder computed a thrust moment as
                    // Cross(ThrustApplicationPointBodyFrame, ThrustAcceleration) and produced a
                    // constant -35,422 N.m that was pure artefact: the point is explicitly body
                    // frame, the acceleration is not, so the cross product mixed two frames and
                    // reported a huge moment for a thrust that is exactly on the centreline. Logging
                    // the vector and leaving the algebra to analysis avoids inventing a moment.
                    thrustAcc = f.ThrustAcceleration;
                    mDrag = Periapsis.Sim.Math.Vec3.Cross(dragPt, dragF);
                    mLift = Periapsis.Sim.Math.Vec3.Cross(liftPt, liftF);
                    break;
                }
            }

            var inv = System.Globalization.CultureInfo.InvariantCulture;
            var row = new System.Text.StringBuilder(700);
            row.Append(Session.UniversalTime.ToString("F3", inv)).Append(',');
            row.Append(hud.SeaLevelAltitudeMetres.ToString("F1", inv)).Append(',');
            row.Append(hud.RadarAltitudeMetres.ToString("F1", inv)).Append(',');
            row.Append(hud.SurfaceSpeedMetresPerSecond.ToString("F2", inv)).Append(',');
            row.Append(hud.OrbitalSpeedMetresPerSecond.ToString("F2", inv)).Append(',');
            row.Append(hud.HeadingDegrees.ToString("F2", inv)).Append(',');
            row.Append(hud.PitchDegrees.ToString("F2", inv)).Append(',');
            row.Append(hud.RollDegrees.ToString("F2", inv)).Append(',');
            row.Append(aoa.ToString("F2", inv)).Append(',');
            AppendVec(row, omega, "F6", inv);
            row.Append(omega.Magnitude.ToString("F6", inv)).Append(',');
            row.Append(Session.MomentOfInertiaAboutCom.ToString("F1", inv)).Append(',');
            row.Append(c.PitchRate.ToString("F4", inv)).Append(',');
            row.Append(c.YawRate.ToString("F4", inv)).Append(',');
            row.Append(c.RollRate.ToString("F4", inv)).Append(',');
            row.Append(c.Throttle.ToString("F3", inv)).Append(',');
            row.Append(Session.StabilityAssistEnabled ? "1" : "0").Append(',');
            row.Append(Session.StabilityHoldMode.ToString()).Append(',');
            row.Append(Session.AttitudeDynamicsActive ? "1" : "0").Append(',');
            row.Append(Session.DirectionalHoldResolved ? "1" : "0").Append(',');
            row.Append(Session.HoldAttitudeErrorDegrees.ToString("F3", inv)).Append(',');
            row.Append(thrustN.ToString("F1", inv)).Append(',');
            AppendVec(row, thrustPt, "F4", inv);
            row.Append(dragN.ToString("F1", inv)).Append(',');
            AppendVec(row, dragF, "F2", inv);
            AppendVec(row, dragPt, "F4", inv);
            row.Append(liftN.ToString("F1", inv)).Append(',');
            AppendVec(row, liftF, "F2", inv);
            AppendVec(row, liftPt, "F4", inv);
            AppendVec(row, thrustAcc, "F4", inv);
            AppendVec(row, mDrag, "F2", inv);
            AppendVec(row, mLift, "F2", inv);
            AppendVec(row, wheel, "F2", inv);
            AppendVec(row, gimbal, "F2", inv);
            AppendVec(row, rcs, "F2", inv);
            row.Append(defPitch.ToString("F6", inv)).Append(',');
            row.Append(defYaw.ToString("F6", inv)).Append(',');

            // Parachute states (plan 050): phase:fraction for each chute, separated by |
            var chutes = Session.ParachuteStates;
            if (chutes is { Count: > 0 })
            {
                var chuteList = new System.Collections.Generic.List<string>();
                foreach (var entry in chutes)
                {
                    var state = entry.Value;
                    var phaseName = state.Phase.ToString();
                    chuteList.Add(phaseName + ":" + state.DeployFraction.ToString("F3", inv));
                }
                row.Append(string.Join("|", chuteList));
            }

            _flightLog.WriteLine(row.ToString());
            _flightLog.Flush();   // flushed every row: a spin-out often ends in a stop, and a
                                  // buffered tail is exactly the part worth reading.
        }

        private static void AppendVec(
            System.Text.StringBuilder sb,
            Periapsis.Sim.Math.Vec3 v,
            string fmt,
            System.Globalization.CultureInfo inv)
        {
            sb.Append(v.X.ToString(fmt, inv)).Append(',');
            sb.Append(v.Y.ToString(fmt, inv)).Append(',');
            sb.Append(v.Z.ToString(fmt, inv)).Append(',');
        }

        /// <summary>
        /// Plan 122 harness seam: add one more craft from <paramref name="absoluteCraftPath"/> in a circular orbit around
        /// body <paramref name="bodyId"/>, leaving the primary and every other vessel as they are, so control can be
        /// switched to it. Returns the new vessel's index, or -1 with a warning.
        /// </summary>
        public int AddVesselInOrbit(string absoluteCraftPath, int bodyId, double altitudeMetres, double meanAnomalyDegrees)
        {
            if (Session == null || _partCatalogue == null)
            {
                Debug.LogWarning("[Periapsis] AddVesselInOrbit: no session or part catalogue");
                return -1;
            }
            var index = Session.TryAddOrbitalVessel(
                absoluteCraftPath, _partCatalogue, _resourceDensities, bodyId, altitudeMetres, meanAnomalyDegrees);
            if (index < 0)
                Debug.LogWarning("[Periapsis] AddVesselInOrbit: could not add " + absoluteCraftPath + " around body " + bodyId);
            return index;
        }

        /// <summary>
        /// Spawn a craft onto a specific site — the pad (VAB) or the runway (SPH). The site is
        /// always explicit at the call site rather than defaulted, because its two callers need
        /// different answers: the pad's own craft picker (<c>CraftPickerUI</c>) always means the
        /// pad regardless of what was last flown, while <see cref="RevertToPad"/> means "wherever
        /// this flight actually launched from" (<see cref="WorldState.LastLaunchSite"/>). A default
        /// here would silently be wrong for one of the two.
        /// </summary>
        public void SpawnVesselFromPath(string absoluteCraftPath, LaunchSite site)
        {
            FlightReportUI.CloseIfOpen();
            if (string.IsNullOrEmpty(absoluteCraftPath))
            {
                Debug.LogWarning("[Periapsis] SpawnVesselFromPath: empty craft path");
                return;
            }

            var path = ResolveExistingCraftPath(absoluteCraftPath, null);
            if (string.IsNullOrEmpty(path))
            {
                Debug.LogWarning("[Periapsis] SpawnVesselFromPath: craft not found: " + absoluteCraftPath);
                return;
            }

            if (Session == null)
                return;

            if (_partCatalogue == null)
            {
                Debug.LogWarning("[Periapsis] SpawnVesselFromPath: no part catalogue — cannot load craft");
                return;
            }

            Periapsis.Sim.Math.Vec3? surfaceSpawn = null;
            Periapsis.Sim.Math.Vec3? surfaceNose = null;
            if (site == LaunchSite.Runway && TryResolveRunwaySpawn(out var runwayPos, out var runwayNoseDir))
            {
                surfaceSpawn = runwayPos;
                surfaceNose = runwayNoseDir;
            }
            else if (site == LaunchSite.Runway)
            {
                Debug.LogWarning("[Periapsis] SpawnVesselFromPath: runway requested but could not be "
                                 + "resolved — falling back to the pad.");
            }

            if (!Session.TrySpawnCraftOnSurface(
                    path, _partCatalogue, _resourceDensities, surfaceSpawn, surfaceNose))
            {
                Debug.LogWarning("[Periapsis] SpawnVesselFromPath: CraftSpawn.ToSurface failed for " + path);
                return;
            }

            _vesselSpawned = true;
            WorldState.SelectedCraftPath = path;
            WorldState.LastLaunchSite = surfaceSpawn is not null ? LaunchSite.Runway : LaunchSite.Pad;
            Session.PrimaryLaunchSite = WorldState.LastLaunchSite.ToString();
            Debug.Log($"[Periapsis] Spawned craft from {path} to {WorldState.LastLaunchSite} "
                     + $"({Session.VesselCount} vessel(s))");
            LeaveSpaceCenterForFlight();

            var solarCam = GetComponent<SolarSystemCamera>();
            if (solarCam != null)
            {
                solarCam.orbitMetres = SolarSystemCamera.PadLaunchOrbitMetres;
                solarCam.distance = (float)SolarSystemCamera.PadLaunchOrbitMetres;
                solarCam.FocusVessel(DemoFreePlaySession.PrimaryVesselIndex, keepOrbitDistance: true);
            }
        }

        /// <summary>
        /// Runway spawn position/nose for the CURRENT session's pad body, computed exactly the way
        /// <see cref="Start"/> computes <c>runwaySpawn</c>/<c>runwayNose</c> for the initial launch —
        /// duplicated rather than shared because Start's copy runs before Session exists (it feeds
        /// Create), while this one runs against an already-live Session and reads the body straight
        /// off <c>Session.World.Bodies</c> instead of re-parsing the stock config text.
        /// </summary>
        private bool TryResolveRunwaySpawn(
            out Periapsis.Sim.Math.Vec3 spawn, out Periapsis.Sim.Math.Vec3 nose)
        {
            spawn = default;
            nose = default;
            if (Session == null)
                return false;

            Periapsis.Sim.Bodies.BodyRecord? body = null;
            foreach (var b in Session.World.Bodies)
            {
                if (b.Id != Session.PadBodyId) continue;
                body = b;
                break;
            }
            if (body is not { } bodyRecord || bodyRecord.EquatorialRadius is not > 0)
                return false;

            spawn = DemoFreePlaySession.ResolveRunwayBodyFixedPosition(
                bodyRecord, BodyHeightMapLoader.GetElevationSampler());
            nose = DemoFreePlaySession.ResolveRunwayNoseBodyFixed(spawn);
            return true;
        }

        /// <summary>
        /// Editor handoff writes an absolute path under persistentDataPath; the inspector
        /// default is relative to the install root. Do not Combine an already-rooted path.
        /// </summary>
        private static string ResolveExistingCraftPath(string path, string installRoot)
        {
            if (string.IsNullOrEmpty(path))
                return null;
            if (path.EndsWith(".sfs", System.StringComparison.OrdinalIgnoreCase))
            {
                Debug.LogWarning($"[Periapsis] Craft path '{path}' is a .sfs file, ignoring");
                return null;
            }

            if (System.IO.Path.IsPathRooted(path) && System.IO.File.Exists(path))
                return path;

            if (!string.IsNullOrEmpty(installRoot))
            {
                var combined = System.IO.Path.Combine(installRoot, path);
                if (System.IO.File.Exists(combined))
                    return combined;
                Debug.LogWarning("[Periapsis] Craft file not found: " + combined);
            }
            else
            {
                Debug.LogWarning("[Periapsis] Craft file not found: " + path);
            }

            return null;
        }

        /// <summary>
        /// Drop hub camera, unfreeze the session, and hand control back to the solar
        /// camera. Called from the pad-click path; does not spawn a vessel.
        /// </summary>
        public void LeaveSpaceCenterForFlight()
        {
            WorldState.CurrentMode = WorldMode.Flight;
            if (Session != null)
            {
                Session.Frozen = false;
                Session.SpawnedOnPad = true;
            }

            ExitHubCamera();
            Debug.Log("[Periapsis] Left Space Center hub mode for Flight");
        }

        /// <summary>
        /// Return to the hub without ending the flight: freeze the session, keep every
        /// vessel, switch the camera to the site. Pad click resumes via
        /// <see cref="ResumeFlightFromHub"/>.
        /// </summary>
        public void ReturnToHubKeepingFlight()
        {
            if (Session == null)
                return;
            FlightReportUI.CloseIfOpen();

            Session.Frozen = true;
            DisplayScale.ClearInterpolation();
            var solarCam = GetComponent<SolarSystemCamera>();
            if (solarCam != null)
                solarCam.ClearFocus();
            EnterSpaceCenterMode();
            Debug.Log("[Periapsis] Returned to Space Center (flight kept)");
        }

        /// <summary>
        /// Leave the hub and continue the vessels already in the world. Does not pin
        /// the craft to the pad — that flag stays whatever the flight last set.
        /// </summary>
        public void ResumeFlightFromHub()
        {
            if (Session == null || Session.VesselCount <= 0)
                return;

            WorldState.CurrentMode = WorldMode.Flight;
            Session.Frozen = false;
            ExitHubCamera();

            var solarCam = GetComponent<SolarSystemCamera>();
            if (solarCam != null)
                solarCam.FocusVessel(DemoFreePlaySession.PrimaryVesselIndex);

            Debug.Log("[Periapsis] Resumed flight from Space Center");
        }

        /// <summary>
        /// Open the tracking station: focus the primary vessel and enter map view over it,
        /// exactly as pressing M does in flight (plan 037). Returns false (and leaves the hub
        /// untouched) when there is nothing to track — the caller should surface a notice.
        /// </summary>
        public bool EnterTrackingStation()
        {
            if (Session == null || Session.VesselCount <= 0)
                return false;

            WorldState.CurrentMode = WorldMode.Flight;
            Session.Frozen = false;
            ExitHubCamera();

            var solarCam = GetComponent<SolarSystemCamera>();
            if (solarCam != null)
            {
                solarCam.FocusVessel(DemoFreePlaySession.PrimaryVesselIndex);
                solarCam.EnterMapView();
            }

            Debug.Log("[Periapsis] Tracking station: map view over the active vessel");
            return true;
        }

        /// <summary>
        /// Wipe the current flight and respawn the last launched craft on the pad.
        /// </summary>
        public void RevertToPad()
        {
            var path = WorldState.SelectedCraftPath;
            if (string.IsNullOrEmpty(path))
            {
                Debug.LogWarning("[Periapsis] Revert to pad: no craft path recorded for this flight");
                return;
            }

            // Despite the method's name (kept for the existing Settings-menu button binding),
            // this reverts onto whichever building the flight actually launched from — see
            // WorldState.LastLaunchSite.
            SpawnVesselFromPath(path, CurrentLaunchSite);
        }

        /// <summary>
        /// The launch site of the vessel being flown: the one saved with it when known (so a loaded
        /// save remembers it), otherwise <see cref="WorldState.LastLaunchSite"/>.
        /// </summary>
        public LaunchSite CurrentLaunchSite =>
            System.Enum.TryParse<LaunchSite>(Session?.PrimaryLaunchSite, out var saved)
                ? saved
                : WorldState.LastLaunchSite;

        /// <summary>
        /// Wipes the current vessels and puts two copies of the docking craft (dock.craft, else the selected
        /// craft) in a 100 km circular orbit, 40 m apart and closing slowly, with the second already
        /// targeted and RCS on. Then switches to flight mode. Called by the Docking tool's "orbit pair"
        /// button and the settings menu entry.
        /// </summary>
        public void SpawnOrbitalDockingPair() => SpawnOrbital(pair: true);

        /// <summary>
        /// Wipes the current vessels and puts one copy of the docking craft (dock.craft, else the selected
        /// craft) in a 100 km circular orbit, untargeted, RCS on. Then switches to flight mode. Plan 034's
        /// single-craft fixture; nothing binds it to a key or button at present (F5 is quicksave).
        /// </summary>
        public void SpawnSingleOrbital() => SpawnOrbital(pair: false);

        private void SpawnOrbital(bool pair)
        {
            if (Session == null)
                return;
            var label = pair ? "Docking pair" : "Single orbital craft";
            if (_partCatalogue == null)
            {
                Debug.LogWarning("[Periapsis] " + label + ": no part catalogue");
                return;
            }

            var path = ResolveDockingPairCraftPath();
            if (string.IsNullOrEmpty(path))
            {
                Debug.LogWarning(
                    "[Periapsis] " + label + ": dock.craft not found in the active game's Ships/VAB " +
                    "(and no SelectedCraftPath)");
                return;
            }

            var spawned = pair
                ? Session.TrySpawnOrbitalDockingPair(path, _partCatalogue, _resourceDensities)
                : Session.TrySpawnSingleCraftOrbital(path, _partCatalogue, _resourceDensities);
            if (!spawned)
            {
                Debug.LogWarning("[Periapsis] " + label + ": spawn failed for " + path);
                return;
            }

            WorldState.SelectedCraftPath = path;
            WorldState.CurrentMode = WorldMode.Flight;
            Session.Frozen = false;
            ExitHubCamera();

            var solarCam = GetComponent<SolarSystemCamera>();
            if (solarCam != null)
                solarCam.FocusVessel(DemoFreePlaySession.PrimaryVesselIndex);

            Debug.Log("[Periapsis] " + label + " at 100 km from " + path);
        }

        private static string ResolveDockingPairCraftPath()
        {
            // Plan 060: check the active game's Ships/VAB first.
            var slug = WorldState.ActiveGameSlug;
            if (!string.IsNullOrEmpty(slug))
            {
                var folder = GameSaveService.GetGameFolder();
                var gameDock = System.IO.Path.Combine(folder.ShipsVabPath(slug), "dock.craft");
                if (System.IO.File.Exists(gameDock))
                    return gameDock;
            }

            var selected = WorldState.SelectedCraftPath;
            if (!string.IsNullOrEmpty(selected) && System.IO.File.Exists(selected))
                return selected;
            return null;
        }

        private void ExitHubCamera()
        {
            var solarCam = GetComponent<SolarSystemCamera>();
            if (solarCam != null)
            {
                solarCam.HubMode = false;
                solarCam.CancelMapViewForFlight();
            }

            var site = GetComponent<SpaceCenterController>();
            if (site != null)
                site.SetFlightMode();

            if (kscAnchor != null)
            {
                var hubOrbit = kscAnchor.GetComponent<HubCameraOrbit>();
                if (hubOrbit != null)
                    hubOrbit.enabled = false;
            }
        }

        /// <summary>
        /// Tear down the currently focused vessel (and any remaining vessels) and switch
        /// the world back to Space Center mode. Called by <c>022d</c> (HubRoundTrips —
        /// Return-to-Hub button on the navball / pause menu while in Flight mode).
        /// Reuses whatever teardown path the session provides — do not duplicate it here.
        /// </summary>
        public void TearDownVesselAndReturnToHub()
        {
            if (Session == null)
                return;

            // Freeze first so Host.Update cannot AdvanceRails a physics vessel whose UT
            // is ahead of the world clock (that throw skipped CaptureFrame and left
            // BodyRenderer on a stale origin).
            Session.Frozen = true;
            Session.SpawnedOnPad = false;
            _vesselSpawned = false;
            DisplayScale.ClearInterpolation();

            while (Session.VesselCount > 0)
                Session.World.RemoveVessel(Session.VesselCount - 1);

            var solarCam = GetComponent<SolarSystemCamera>();
            if (solarCam != null)
                solarCam.ClearFocus();

            EnterSpaceCenterMode();
            Debug.Log("[Periapsis] Torn down vessel and returned to Space Center");
        }

        /// <summary>
        /// Put world state and the camera into Space Center hub mode. Idempotent, and
        /// deliberately keyed off <see cref="SolarSystemCamera.HubMode"/> rather than
        /// <see cref="WorldState.CurrentMode"/>: the two answer different questions — "which mode
        /// is the game in" versus "has the camera actually been configured for it" — and
        /// conflating them is what left the camera parked on the Sun when booting into the hub.
        /// Does not remove vessels; the caller decides whether a craft needs tearing down.
        /// </summary>
        private void EnterSpaceCenterMode()
        {
            WorldState.CurrentMode = WorldMode.SpaceCenter;
            _vesselSpawned = false;

            // Freeze sim (no body propagation jitter).
            Session.Frozen = true;

            // Position the KSC hub anchor on the Kerbin mesh at PadBodyFixedPosition.
            // This call is EXPECTED to fail when EnterSpaceCenterMode runs from Start():
            // BodyRenderer creates the body transforms in its own LateUpdate (execution order
            // -10), and no LateUpdate has run yet at Start() time, so there is no body mesh to
            // parent to. It is retried from Update until it takes — see
            // TryPlaceKscAnchorIfPending. Until it succeeds the anchor has identity rotation,
            // whose "up" is world +Y, which is why HubCameraOrbit is deliberately NOT
            // initialised here: pointing it at an unplaced anchor is what pinned camera-up to
            // world +Y regardless of the site's latitude.
            TryPlaceKscAnchorIfPending();

            // Configure SolarSystemCamera for hub: seed focus body, point look-at target
            // at the KSC anchor, and lock factor at full-metre scale. When pressing 'M'
            // for map view while still in Space Center, the camera will frame KSC instead
            ///  of the raw body center — improving over pre-022a behaviour where map always
            ///  centered on the geometric origin.
            var solarCam = GetComponent<SolarSystemCamera>();
            if (solarCam != null)
            {
                solarCam.ApplyHubOrigin();
                // 100 m above the pad — default hub framing (same as HubCameraOrbit).
                solarCam.distance = HubCameraOrbit.DefaultDistance;
                solarCam.orbitMetres = HubCameraOrbit.DefaultDistance;
                solarCam.pitch = 15f;       // slightly elevated angle looking down toward pad
                solarCam.yaw = 0f;          // default azimuth — hub orbit changes this via mouse
            }

            // Publish a pad-origin frame now so BodyRenderer does not spend a frame
            // at solar-system metres × Factor 1 (home body at 1.36e10, no visible globe).
            LastFrame = Session.CaptureFrame(
                solarCam != null ? solarCam.CameraOriginInertial : (Periapsis.Sim.Math.Vec3?)null);

            // Same-scene return (flight → hub) disables HubCameraOrbit on the way out.
            // If the anchor is already placed, TryPlaceKscAnchorIfPending is a no-op and
            // would leave the orbit camera off — re-enable it here.
            if (kscAnchor != null)
            {
                var hubOrbit = kscAnchor.GetComponent<HubCameraOrbit>();
                if (hubOrbit == null && _kscAnchorPlaced)
                    hubOrbit = kscAnchor.AddComponent<HubCameraOrbit>();
                if (hubOrbit != null)
                {
                    hubOrbit.enabled = true;
                    hubOrbit.Initialize(kscAnchor.transform);
                }
            }

            Debug.Log("[Periapsis] Entered Space Center hub mode");
        }

        /// <summary>
        /// Place the KSC anchor, and wire the orbit camera to it, as soon as the body mesh
        /// exists. Safe and cheap to call every frame; does nothing once placement has
        /// succeeded. Exists because anchor placement depends on <see cref="BodyRenderer"/>
        /// having already built the body transform, which cannot be true during
        /// <see cref="Start"/>.
        /// </summary>
        private void TryPlaceKscAnchorIfPending()
        {
            if (_kscAnchorPlaced || Session == null)
                return;
            // Site is needed in Flight too (editor Launch / pad launch) so the
            // buildings exist around the craft. Hub camera is hub-only.
            // ...and whenever the vessel is anywhere in the pad body's sphere of influence (owner,
            // 2026-10-08: "always build it"). A save resumed with the craft parked at the space centre
            // was neither of the above, so the site was never built; a craft coming home from orbit is
            // covered the same way. Built once; SpaceCenterController only shows it within 80 km.
            var needSite = WorldState.CurrentMode == WorldMode.SpaceCenter || Session.SpawnedOnPad
                || Session.PrimaryDistanceToPadMetres.HasValue;
            if (!needSite)
                return;

            _kscAnchorAttempts++;
            if (!PlaceKscAnchor())
            {
                // ~2 seconds at 60 fps. Retrying forever in silence would hide a real failure
                // (body never rendered, bad pad body id) behind a camera that merely looks odd.
                if (_kscAnchorAttempts == 120)
                    Debug.LogWarning("[Periapsis] KSC anchor still unplaced after 120 frames — " +
                                     $"body {Session.PadBodyId} is not being rendered. Hub camera " +
                                     "orientation will stay at world +Y until it is.");
                return;
            }

            _kscAnchorPlaced = true;

            if (WorldState.CurrentMode != WorldMode.SpaceCenter)
                return;

            // HubCameraOrbit drives Camera.main.transform directly in LateUpdate, reading the
            // anchor's surface frame. Wire it only now that that frame is real.
            var hubOrbit = kscAnchor.GetComponent<HubCameraOrbit>();
            if (hubOrbit == null)
                hubOrbit = kscAnchor.AddComponent<HubCameraOrbit>();
            hubOrbit.Initialize(kscAnchor.transform);
            hubOrbit.enabled = true;
        }

        /// <summary>
        /// Un-hide and un-freeze a surface-launch vessel once its landing facility has been built —
        /// see <c>Start()</c>'s launch-site block and <see
        /// cref="SpaceCenterController.RequestPrioritySurface"/>. Polled every frame from
        /// <see cref="Update"/>; a no-op once nothing is pending.
        /// <para>
        /// Times out rather than waiting forever, on the same ~2-second/120-frame pattern as
        /// <see cref="TryPlaceKscAnchorIfPending"/>: a missing SpaceCenterController, an empty
        /// facility catalogue, or a body with no roster match must not leave the player's own
        /// vessel invisible for good.
        /// </para>
        /// </summary>
        private void TryRevealLaunchSurfaceIfPending()
        {
            if (!_launchSurfaceRevealPending)
                return;

            var siteController = GetComponent<SpaceCenterController>();
            _launchSurfaceRevealAttempts++;

            var ready = siteController == null || siteController.IsLaunchSurfaceResolved;
            if (!ready && _launchSurfaceRevealAttempts < 120)
                return;

            if (siteController != null && !ready)
            {
                Debug.LogWarning("[Periapsis] Launch surface still not resolved after 120 frames — "
                                 + "revealing the vessel anyway rather than hiding it forever.");
            }
            else if (siteController != null && !siteController.LaunchSurfaceBuilt)
            {
                Debug.LogWarning("[Periapsis] Launch surface failed to build — revealing the "
                                 + "vessel over whatever ground exists.");
            }

            var revealRenderer = GetComponent<PartVesselRenderer>();
            if (revealRenderer != null)
                revealRenderer.HidePrimaryVessel = false;

            _launchSurfaceRevealPending = false;
        }

        /// <summary>
        /// Parent <see cref="kscAnchor"/> under the body mesh so it rotates natively
        /// with Kerbin and never jitters from display-space recomputation. Called once when
        /// entering hub mode (boot or toggle). If no anchor was provided in the inspector,
        /// creates one automatically.
        /// </summary>
        private bool PlaceKscAnchor()
        {
            if (kscAnchor == null)
            {
                // Parented at once (placement below re-parents to the same host): a DontSave object
                // outside any scene survives scene unloads, and every session whose placement never
                // succeeded left an empty "KSC" behind (plan 077 review). OnDestroy is the backstop.
                kscAnchor = new GameObject("KSC");
                kscAnchor.transform.SetParent(transform, false);
            }
            kscAnchor.hideFlags = HideFlags.DontSave;

            // Find the body transform on the host's BodyRenderer.
            var bodyRenderer = GetComponent<BodyRenderer>();
            if (bodyRenderer == null || !bodyRenderer.TryGetBodyTransform(Session.PadBodyId, out var bodyT))
            {
                // Not an error on early frames — the caller retries. See
                // TryPlaceKscAnchorIfPending for the escalation if it never succeeds.
                return false;
            }

            // Convert PadBodyFixedPosition to the body-mesh local coordinate system, then set parent.
            var padPos = Session.PadBodyFixedPosition;

            // World.Bodies is an IReadOnlyList, NOT keyed by body id — Bodies[PadBodyId] indexes
            // by POSITION and silently returns the wrong body. It returned a 200 km body for a
            // pad body of 600 km, so BodyFixedToMeshLocal's 0.5 * (magnitude / radius) came out
            // at 1.5 instead of 0.5 and the anchor landed at 3x the body radius — the camera
            // ended up 1,200 km above the ground with a 20 km far clip, i.e. looking at nothing.
            // Search by id, which is what TryPlaceOnSessionPad already does.
            double padBodyRadius = 0;
            foreach (var b in Session.World.Bodies)
            {
                if (b.Id != Session.PadBodyId) continue;
                padBodyRadius = b.EquatorialRadius ?? 0;
                break;
            }
            if (padBodyRadius <= 0)
            {
                Debug.LogWarning($"[Periapsis] PlaceKscAnchor: body {Session.PadBodyId} has no " +
                                 "equatorial radius — cannot place the anchor.");
                return false;
            }

            var localPos = BodyRenderer.BodyFixedToMeshLocal(padPos, padBodyRadius);

            if (localPos.sqrMagnitude < 1e-12f)
            {
                Debug.LogWarning("[Periapsis] PlaceKscAnchor: pad resolved to the body centre " +
                                 "— cannot derive a surface normal. Check the body's radius.");
                return false;
            }

            // Parent under SimHost (identity transform at the scene origin) rather than the body
            // mesh, so the anchor's world position is a SMALL number written from double-precision
            // sim data instead of the cancellation of two ~600,000-magnitude float32 vectors. See
            // the kscAnchor field doc for the measurement that drove this.
            //
            // localScale is pinned to one: SpaceCenterController's FitWorldScale /
            // MetresToSiteLocal and the pad-marker anchoring are all written relative to the
            // anchor's lossyScale, so they self-adapt — the site ends up metres-at-Factor either
            // way. Under the body mesh the anchor's lossyScale was ~1.2e6 and the site root's
            // became ~8.33e-7; here they are 1 and Factor, composing to the same world scale.
            kscAnchor.transform.SetParent(transform, false);
            kscAnchor.transform.localScale = Vector3.one;
            _kscAnchorBodySpin = bodyT;

            // Surface-align the anchor IN THE PARENT'S FRAME. Two traps here, both of which the
            // previous version hit, and which together tipped the horizon on its side:
            //
            // 1. Axis convention. BodyFixedToMeshLocal swaps sim Z-up → Unity Y-up
            //    (Vector3(X, Z, Y)), so localPos is in Unity axes. Taking the normal straight
            //    from the sim vector — Vector3(X, Y, Z) of padPos.Normalized — skips that swap
            //    and produces an "up" with Y and Z transposed. For a near-equatorial site like
            //    the pad, the sim radial is mostly equatorial (sim Z is polar), so the result
            //    lands roughly 90° from the true normal: the ground ends up beside the camera
            //    rather than beneath it. Deriving the normal from localPos instead keeps ONE
            //    source of truth, so the up vector cannot disagree with the position.
            // 2. Local vs world. Transform.up is a WORLD-space setter, but this vector is
            //    expressed in the body-mesh frame, which carries the body's own spin. Stored as
            //    _kscAnchorSurfaceAlign and composed as bodySpin.rotation * align each frame by
            //    RefreshKscAnchorPlacement — the same value the old `localRotation` produced when
            //    the anchor was a child of the body mesh, so the horizon orientation is unchanged.
            //
            // The body mesh is a sphere centred on its own origin, so the outward radial in
            // mesh-local space is simply the normalized local position.
            var localUp = localPos.normalized;
            var localTangent = Vector3.Cross(localUp, Vector3.right);
            if (localTangent.sqrMagnitude < 1e-8f)
                localTangent = Vector3.Cross(localUp, Vector3.forward);
            // Plan 059: the tangent above is an arbitrary mesh axis, and it left the site turned 90°:
            // runway End09 → End27 measured heading 000° and VAB → pad bearing 000° in the navball
            // frame (harness, 2026-09-28), where the original runs the runway east–west (End09 at the
            // west end, heading 090°) with the pad east of the VAB. Yaw the site about its own up by
            // SiteHeadingCorrectionDegrees (about the anchor, i.e. the pad, so the pad stays put).
            _kscAnchorSurfaceAlign = Quaternion.LookRotation(localTangent.normalized, localUp)
                * Quaternion.AngleAxis(SiteHeadingCorrectionDegrees, Vector3.up);

            RefreshKscAnchorPlacement();

            Debug.Log($"[Periapsis] KSC anchor placed on body {Session.PadBodyId}, meshLocal={localPos}");
            return true;
        }

        /// <summary>
        /// Position and orient the KSC anchor for this frame. Called from <see cref="LateUpdate"/>
        /// (default order 0, i.e. after BodyRenderer's −10 has posed the body transforms, so
        /// <c>_kscAnchorBodySpin.rotation</c> is current).
        /// <para>
        /// Position comes from a single double-precision subtraction against the camera origin and
        /// one float cast — the same discipline <c>DisplayScale.GetVesselDisplayPosition</c> uses —
        /// so the anchor lands within a few nanometres of where the sim says the pad is instead of
        /// on the 6.25 cm float32 grid of the body transform it used to inherit.
        /// </para>
        /// </summary>
        public void RefreshKscAnchorPlacement()
        {
            if (kscAnchor == null || _kscAnchorBodySpin == null || Session == null)
                return;

            var world = Session.World;
            if (world == null)
                return;

            var padBodyId = Session.PadBodyId;
            Periapsis.Sim.Bodies.BodyRecord padBody = default;
            var found = false;
            foreach (var b in world.Bodies)
            {
                if (b.Id != padBodyId) continue;
                padBody = b;
                found = true;
                break;
            }
            if (!found)
                return;

            // Pad body-fixed → inertial: rotate by the body's sidereal angle, then offset by the
            // body centre. Both steps are double precision.
            var thetaNow = padBody.RotationAngleAt(Session.UniversalTime);
            var padInertial = Periapsis.Sim.Frames.BodyFixedFrame.ToInertial(
                                  Session.PadBodyFixedPosition, thetaNow)
                              + DisplayScale.ResolveBodyInertial(padBodyId, world);

            var origin = LastFrame != null
                ? LastFrame.CameraOriginInertial
                : DisplayScale.ResolveOrigin(Periapsis.Sim.Math.Vec3.Zero);

            var at = kscAnchor.transform;
            // In surface/rover mode project through the same body-fixed frame as
            // DisplayScale.GetBodyDisplayPosition so the KSC stays locked to the
            // rotating ground (plan 041). NaN → inertial for orbital/map modes.
            double siteTheta = double.NaN;
            if (Session.EffectiveViewMode is FlightViewMode.Surface or FlightViewMode.Rover)
                siteTheta = padBody.RotationAngleAt(Session.UniversalTime);
            at.localPosition = DisplayScale.SimToDisplay(padInertial - origin, siteTheta);
            // Derive rotation from the sim's own double θ, not from the Unity body mesh spin.
            // In surface mode BodyRenderer zeroes Spin's yaw for the body-fixed frame (plan 041),
            // so reading it would lose the planet's rotation entirely.
            // Plan 059: negated to match the body mesh visual rotation (R_y(−θ) in Unity).
            // CORRECTION (2026-09-29): this passed θ in radians to Euler (degrees) and applied it in
            // surface mode too, where the body mesh is not spun (spinY = 0) — the site yawed by a
            // few degrees over a day against its own ground. Same rule as BodyRenderer's spinY now.
            var spinQuat = double.IsNaN(siteTheta)
                ? Quaternion.Euler(0f, -(float)(thetaNow * Mathf.Rad2Deg), 0f)
                : Quaternion.identity;
            at.rotation = spinQuat * _kscAnchorSurfaceAlign;
        }

        void LateUpdate()
        {
            RefreshKscAnchorPlacement();
        }

        // #endregion

        // ===== Quicksave / Quickload (plan 056) =====

        internal void HandleQuicksave()
        {
            var session = Session;
            if (session == null || session.World == null)
                return;

            var folder = GameSaveService.GetGameFolder();
            var slug = WorldState.ActiveGameSlug;
            if (slug == null)
            {
                slug = GameSaveService.FindOrCreateSandbox(folder);
                WorldState.ActiveGameSlug = slug;
            }

            var error = GameSaveService.SaveToSlot(slug, Periapsis.Sim.Save.GameFolder.QuicksaveName, this);
            if (error != null)
            {
                FlightMessage.Show("Quicksave failed: " + error);
                Debug.LogError($"[Periapsis] Quicksave failed: {error}");
            }
            else
            {
                FlightMessage.Show("Quicksaved");
                Debug.Log($"[Periapsis] Quicksaved to game '{slug}'");
            }
        }

        internal void HandleQuickload()
        {
            var slug = WorldState.ActiveGameSlug;
            if (string.IsNullOrEmpty(slug))
            {
                FlightMessage.Show("No quicksave yet");
                return;
            }

            var folder = GameSaveService.GetGameFolder();
            var sfsContent = folder.ReadSavePointSfs(slug, Periapsis.Sim.Save.GameFolder.QuicksaveName);
            if (string.IsNullOrEmpty(sfsContent))
            {
                FlightMessage.Show("No quicksave yet");
                return;
            }

            FlightMessage.ShowAfterSceneLoad("Quickloaded");
            EditorLaunchHandoff.RequestResume(slug, Periapsis.Sim.Save.GameFolder.QuicksaveName);
            SceneManager.LoadScene("WorldScene");
        }
    }
}
