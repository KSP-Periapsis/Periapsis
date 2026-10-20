// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Periapsis.Data.Localization;
using Periapsis.Data.Parts;
using Periapsis.Data.Physics;
using Periapsis.Data.Scene;
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Config;
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Presentation;

/// <summary>
/// Everything a presentation head needs to turn an install root and an entry intent into a <see cref="DemoFreePlaySession"/>:
/// stock body catalogue, elevation sampler and KSC site flatten, part catalogue, resource densities, physics config, drag
/// cubes, localization, runway spawn resolution and the session itself. Engine-free: the Unity host and the Godot head both
/// call it, and each supplies only its own logging through <see cref="FlightSessionRequest.Log"/> and
/// <see cref="FlightSessionRequest.Warn"/>.
/// </summary>
public static class FlightSessionBootstrap
{
    /// <summary>The home body in stock content (Kerbin).</summary>
    public const int HomeBodyId = 5;

    /// <summary>The id the demo configuration used before stock bodies existed; remapped to <see cref="HomeBodyId"/>.</summary>
    public const int LegacyDemoBodyId = 2;

    /// <summary>Builds a session. Optional inputs may be left at their defaults; the install root is required.</summary>
    /// <param name="request">The entry intent and content roots.</param>
    /// <returns>The session plus the loaded catalogues the heads read afterwards.</returns>
    /// <exception cref="StockBodiesLoadException">The stock body catalogue could not be built from the install.</exception>
    public static FlightSessionBootstrapResult Create(FlightSessionRequest request)
    {
        // DemoFreePlaySession.Create reads the install root from a process-wide environment variable (physics config,
        // ladders, RCS). Set it only for this call and put the previous value back: left set, it leaks into every later
        // session in the process, which broke ControlFrame089Tests' "no physics config" fixture in the full suite
        // (CoastingHoldTests documents the same trap).
        var previous = Environment.GetEnvironmentVariable(DemoFreePlaySession.InstallRootEnvironmentVariable);
        try
        {
            return CreateCore(request);
        }
        finally
        {
            Environment.SetEnvironmentVariable(DemoFreePlaySession.InstallRootEnvironmentVariable, previous);
        }
    }

    private static FlightSessionBootstrapResult CreateCore(FlightSessionRequest request)
    {
        if (request == null) throw new ArgumentNullException(nameof(request));
        if (string.IsNullOrEmpty(request.InstallRoot))
            throw new ArgumentException("An install root is required.", nameof(request));

        var root = request.InstallRoot;
        var log = new Logger(request.Log, request.Warn);
        var spaceCentre = request.SpaceCentre;
        var resume = request.Resume;

        // Make the install root visible to the DemoFreePlaySession physics config loader (restored by Create).
        Environment.SetEnvironmentVariable(DemoFreePlaySession.InstallRootEnvironmentVariable, root);

        // Stock body catalogue (required).
        var bodyId = request.BodyId;
        var kspDataDir = Path.Combine(root, "KSP_x64_Data");
        Periapsis.Data.Scene.BodyCatalogue stockBodies;
        string stockConfigText;
        try
        {
            stockBodies = Periapsis.Data.Scene.BodyCatalogue.BuildFromInstall(kspDataDir);
            // Pass kspDataDir: without it Generate emits only atmTop (the space/camera line) and no pressure/molar-mass/
            // temperature keys, so BodyCatalogueConfig builds ZERO AtmosphereSources and every physics step runs with
            // atmosphere: null — no drag, no lift, no aerodynamic torque anywhere in the game.
            stockConfigText = StockBodyConfigGenerator.Generate(stockBodies, kspDataDir);
            log.Info($"[Periapsis] Stock body catalogue: {stockBodies.Count} bodies loaded from install");

            int bodiesWithOrbits = 0;
            foreach (var body in stockBodies.AllBodies)
            {
                if (body.Orbit != null)
                {
                    bodiesWithOrbits++;
                    log.Info($"[Periapsis] {body.Name}: sma={body.Orbit.SemiMajorAxisMetres:E4}m");
                }
                else
                {
                    log.Info($"[Periapsis] {body.Name}: NO ORBIT DATA");
                }
            }
            log.Info($"[Periapsis] Bodies with orbital data: {bodiesWithOrbits}/{stockBodies.Count}");

            if (bodyId == LegacyDemoBodyId)
                bodyId = HomeBodyId;
        }
        catch (Exception ex)
        {
            throw new StockBodiesLoadException(ex.Message, ex);
        }

        var bodies = BodyCatalogueConfig.Parse(stockConfigText).ToList();

        // Elevation sampler and biome maps: the caller's catalogue if it has one (the Unity host shares its cache), else
        // a fresh parse. One sampler per catalogue, so the flatten below is seen by every later reader.
        var elevation = request.ElevationCatalog ?? BodyElevationCatalog.Load(root, log.Info, log.Warn);
        var sampler = elevation?.Sampler;

        // Level the ground under the space centre. Its geometry is one rigid flat slab (docs/17 SS5.3: every facility node
        // sits at the same site-frame y), so terrain that is not equally flat pokes through the buildings near the pad and
        // drops away beneath them further out. Registered on the sampler so the surface query, the rendered terrain and the
        // wheel collider all read the same ground. Done here because only this scope knows which body the space centre is
        // on and how big it is.
        if (sampler == null)
        {
            // Warned, not silent: a missing flatten does not fail loudly on its own, it just leaves every building standing
            // over a hole, which is expensive to diagnose from the symptom alone.
            log.Warn("[Periapsis] KSC site flatten NOT registered: no elevation sampler yet (height-map catalogue did not load).");
        }
        else if (sampler.SiteFlattens.Count > 0)
        {
            log.Warn("[Periapsis] KSC site flatten already present (" + sampler.SiteFlattens.Count + ") - not re-registering.");
        }
        else
        {
            var kscBody = bodies.FirstOrDefault(b => b.Id == bodyId);
            if (kscBody.EquatorialRadius is not double kscRadius || kscRadius <= 0)
            {
                log.Warn("[Periapsis] KSC site flatten NOT registered: body " + bodyId
                         + " has no equatorial radius in the catalogue.");
            }
            else
            {
                // The convention conversion this needs is subtle enough that it lives in tested sim code — see
                // CreateSpaceCentreSiteFlatten for the geodetic-vs-elevation-map longitude trap it exists to avoid.
                var flatten = DemoFreePlaySession.CreateSpaceCentreSiteFlatten(bodyId, kscRadius);
                sampler.AddSiteFlatten(flatten);
                // Plan 256: procedural relief on top of the elevation map. Registered with the flatten so it never exists
                // without the site that keeps it off the pad.
                sampler.SetTerrainDetail(bodyId, new TerrainDetail(seed: 256));
                // Plan 346: level the ground under the other placed sites too (the island airfield, the second space centre, the mobile pads).
                try
                {
                    var surfaceRecords = SurfaceObjectCatalogue.ReadInstall(root);
                    if (surfaceRecords is not null)
                    {
                        foreach (var (siteName, siteFlatten) in SurfaceSites.Flattens(surfaceRecords, sampler, bodyId, kscRadius))
                        {
                            sampler.AddSiteFlatten(siteFlatten);
                            log.Warn($"[Periapsis] site flatten registered for '{siteName}': inner={siteFlatten.InnerRadiusMetres:F0} outer={siteFlatten.OuterRadiusMetres:F0} "
                                     + $"pinned={(siteFlatten.CentreElevationMetres is { } pin ? pin.ToString("F2") : "natural")}");
                        }
                    }
                }
                catch (Exception ex)
                {
                    log.Warn("[Periapsis] surface-object site flattens NOT registered: " + ex.Message);
                }
                log.Warn($"[Periapsis] KSC site flatten registered on body {bodyId} "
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

        // Craft path. Absolute paths (launch.craft in persistentDataPath) must not be prefixed with the install root.
        string? resolvedCraftPath = null;
        if (!spaceCentre)
            resolvedCraftPath = ResolveExistingCraftPath(request.CraftPath, root, log);

        var gameData = Path.Combine(root, "GameData");

        PartCatalogue? partCatalogue = null;
        if (Directory.Exists(gameData))
        {
            var (catalogue, errors) = PartCatalogue.FromDirectory(gameData);
            partCatalogue = catalogue;
            log.Info($"[Periapsis] Part catalogue: {catalogue.Parts.Count} parts from GameData");
            if (errors.Count > 0)
                log.Warn($"[Periapsis] Part catalogue errors: {errors.Count} files failed to parse");
        }
        else
        {
            log.Warn($"[Periapsis] GameData not found at {gameData}");
        }

        // RESOURCE_DEFINITION nodes (stock densities in tonnes/unit, ×1000 → kg/unit for the sim).
        IReadOnlyDictionary<string, double>? resourceDensities = null;
        if (Directory.Exists(gameData))
        {
            resourceDensities = ResourceDefinitionConfig.DensitiesKgPerUnitFromDirectory(gameData);
            log.Info($"[Periapsis] Resource densities: {resourceDensities.Count} resources from GameData");
        }

        // Physics.cfg lives in the install root (not GameData). A failure to find it is worth a warning, not silence.
        PhysicsConfig? physicsConfig = null;
        var physicsCfgPath = Path.Combine(root, "Physics.cfg");
        try
        {
            physicsConfig = PhysicsConfig.ParseFile(physicsCfgPath);
            log.Info($"[Periapsis] Physics.cfg loaded from {physicsCfgPath}");
        }
        catch (Exception ex)
        {
            log.Warn($"[Periapsis] Physics.cfg not loaded from {physicsCfgPath} " +
                     $"({ex.GetType().Name}: {ex.Message}) — attitude dynamics will be " +
                     "disabled and rotation falls back to the kinematic path.");
        }

        // Drag cubes live in PartDatabase.cfg in the install root, not in the part .cfg files (only 33 of 358 stock parts
        // carry an inline DRAG_CUBE node).
        DragCubeSet? dragCubes = null;
        var partDbPath = Path.Combine(root, "PartDatabase.cfg");
        try
        {
            dragCubes = DragCubeSet.ParseFile(partDbPath);
            log.Info($"[Periapsis] Drag cubes: {dragCubes.Parts.Count} parts from {partDbPath}");
        }
        catch (Exception ex)
        {
            log.Warn($"[Periapsis] PartDatabase.cfg not loaded from {partDbPath} " +
                     $"({ex.GetType().Name}: {ex.Message}) — most parts will have no drag data.");
        }

        // A spaceplane-hangar launch starts on the runway lying level, not stood on the pad. Resolved here (not inside
        // Create) so the pad stays the session's PadBodyFixedPosition.
        Vec3? runwaySpawn = null;
        Vec3? runwayNose = null;
        if (!spaceCentre && !resume && request.RequestRunway)
        {
            var bodyForRunway = bodies.FirstOrDefault(b => b.Id == bodyId);
            if (bodyForRunway.EquatorialRadius is > 0)
            {
                // Position and height are measured constants keyed to the pad (see
                // DemoFreePlaySession.StockRunwayLatitudeDegrees); the site is a flat plane laid tangent at the pad.
                runwaySpawn = DemoFreePlaySession.ResolveRunwayBodyFixedPosition(bodyForRunway, sampler);
                runwayNose = DemoFreePlaySession.ResolveRunwayNoseBodyFixed(runwaySpawn.Value);
                // Plan 417: a game whose pad and runway are not at the top level starts on the strip those levels have.
                if (request.RunwayMarkers is { } markers)
                {
                    var pad = DemoFreePlaySession.ResolvePadBodyFixedPosition(bodyForRunway, sampler);
                    (runwaySpawn, runwayNose) = RunwayStripRules.SpawnOf(RunwayStripRules.Resolve(pad, markers), DemoFreePlaySession.RunwaySpawnClearanceMetres);
                }
                log.Info($"[Periapsis] Runway launch: spawning at {runwaySpawn.Value}");
            }
            else
            {
                log.Warn("[Periapsis] Runway launch requested but body " + bodyId +
                         " has no equatorial radius — falling back to the pad.");
            }
        }

        // Part localization: titles and the craft's vessel name are localization keys in stock content.
        var localization = LoadPartLocalization(root, log);

        // Plan 219/221: every fresh (non-resume) world starts at the daylight UT, unless a harness override is set for a launch.
        double startUniversalTime = resume
            ? 0
            : (!spaceCentre && request.StartUniversalTimeOverride is double launchUt
                ? launchUt
                : !spaceCentre && request.StartSunElevationDegrees is double sunElevation
                    ? SunElevationStartUniversalTime(stockConfigText, bodyId, sunElevation, log)
                    : NewGameStartUniversalTime(stockConfigText, bodyId, log));

        var session = DemoFreePlaySession.Create(
            bodyId: bodyId,
            altitudeAboveSurface: request.AltitudeMetres,
            bodiesConfigText: stockConfigText,
            // A resume loads its vessels from the save; spawning a default pad vessel first would leave stale presentation
            // state pointing at a vessel the world no longer contains. A runway launch is a surface spawn too.
            spawnOnPad: resume ? false : (request.SpawnOnPad || runwaySpawn is not null),
            elevationSampler: sampler,
            externalCraftPath: spaceCentre ? null : resolvedCraftPath,
            externalPartCatalogue: partCatalogue,
            externalResourceDensities: resourceDensities,
            physicsConfig: physicsConfig,
            dragCubes: dragCubes,
            suppressProbeFallback: spaceCentre,
            surfaceSpawnBodyFixed: runwaySpawn,
            surfaceSpawnNoseBodyFixed: runwayNose,
            localization: localization,
            startUniversalTime: startUniversalTime);

        // Plan 210: which biome a point is in, over the maps built at load beside the elevation sampler.
        var biomes = elevation?.Biomes;
        if (biomes != null)
            session.Biomes = new BiomeLookup(biomes, localization);

        // Plan 208: where ore is found, read from the install's resource configs (what a drill digs out of the ground).
        if (Directory.Exists(gameData))
            session.ResourceAbundance = ResourceAbundanceTable.FromDirectory(gameData);

        // Plan 404: the science definitions and each body's multipliers and thresholds, read once (no gameplay yet; the debug window shows the subject).
        try
        {
            session.ScienceExperiments = Periapsis.Data.Science.ExperimentCatalogue.FromInstall(root, localization);
            session.ScienceBodies = new Periapsis.Sim.Science.BodyScienceTable(
                Periapsis.Data.Science.BodyScienceReader.ReadFromDataDirectory(kspDataDir));
        }
        catch (Exception ex)
        {
            log.Warn("[Periapsis] Science definitions not loaded: " + ex.Message);
        }

        // Plan 408: the crew traits (what each trait does at a level).
        try
        {
            session.CrewTraitCatalogue = Periapsis.Data.Crew.TraitCatalogue.FromInstall(root, localization);
        }
        catch (Exception ex)
        {
            log.Warn("[Periapsis] Crew traits not loaded: " + ex.Message);
        }

        // Plan 415: the costs of a craft come from the part catalogue and the resource definitions' unit costs.
        session.TechParts ??= partCatalogue;
        if (Directory.Exists(gameData))
            session.ResourceUnitCosts = ResourceDefinitionConfig.UnitCostsFromDirectory(gameData);
        // Plan 417: a craft's launch mass (the pad's and the runway's limit) needs what its tanks hold in tonnes.
        session.ResourceDensitiesKgPerUnit = resourceDensities;

        // Plan 407: the tech tree (nodes, links, costs) and the catalogue its nodes list their parts from.
        try
        {
            session.TechTree = Periapsis.Data.Science.TechTreeCatalogue.FromInstall(root, localization);
            session.TechParts = partCatalogue;
        }
        catch (Exception ex)
        {
            log.Warn("[Periapsis] Tech tree not loaded: " + ex.Message);
        }

        // Plan 421: the contract definitions (types, base rewards, deadlines, agencies) and the words contracts are written in.
        try
        {
            session.ContractCatalogue = Periapsis.Data.Contracts.ContractsCatalogue.FromInstall(root);
            session.ContractTexts = new Periapsis.Sim.Contracts.ContractTexts(localization);
            foreach (var problem in session.ContractCatalogue.Problems)
                log.Warn("[Periapsis] Contracts.cfg: " + problem);
        }
        catch (Exception ex)
        {
            log.Warn("[Periapsis] Contract definitions not loaded: " + ex.Message);
        }

        // Plan 048 Decision 2: report parts whose drag cube fell back to the first stored label.
        var dragCubeLabelReport = session.DragCubeLabelReport;
        if (dragCubeLabelReport != null)
            log.Info("[Periapsis] " + dragCubeLabelReport);

        // 051: RCS direction resolution failure, reported once instead of per-part console spam.
        var rcsResolutionFailure = session.RcsResolutionFailure;
        if (rcsResolutionFailure != null)
            log.Warn("[Periapsis] " + rcsResolutionFailure);

        session.RunwayMarkers = request.RunwayMarkers;
        return new FlightSessionBootstrapResult(
            session,
            stockBodies,
            stockConfigText,
            bodyId,
            partCatalogue,
            resourceDensities,
            localization,
            physicsConfig,
            dragCubes,
            elevation,
            resolvedCraftPath,
            runwaySpawn,
            runwayNose);
    }

    /// <summary>
    /// The part localization dictionary (GameData/Squad/Localization/dictionary.cfg). Null when missing or unreadable;
    /// titles then fall back to the part name.
    /// </summary>
    private static LocalizationDictionary? LoadPartLocalization(string installRoot, Logger log)
    {
        var path = Path.Combine(installRoot, "GameData", "Squad", "Localization", "dictionary.cfg");
        try
        {
            if (File.Exists(path))
                return LocalizationDictionary.Load(File.ReadAllText(path));
        }
        catch (Exception ex)
        {
            log.Warn($"[Periapsis] Part localization not loaded from {path}: {ex.Message}");
        }
        return null;
    }

    /// <summary>Plan 280, harness-only: the UT the sun next rises through <paramref name="elevationDegrees"/> (negative: night) at the pad. 0 on failure.</summary>
    private static double SunElevationStartUniversalTime(string bodiesConfigText, int bodyId, double elevationDegrees, Logger log)
    {
        try
        {
            var bodies = BodyCatalogueConfig.Parse(bodiesConfigText).ToList();
            var ut = SiteDaylight.NextUtWithSunElevation(
                bodies, bodyId,
                DemoFreePlaySession.StockPadLatitudeDegrees * System.Math.PI / 180.0,
                DemoFreePlaySession.StockPadLongitudeDegrees * System.Math.PI / 180.0,
                fromUt: 0, elevationDegrees, rising: true);
            log.Info($"[Periapsis] Harness start at UT={ut:F0} (sun {elevationDegrees:F0} deg above the pad horizon)");
            return ut;
        }
        catch (Exception e)
        {
            log.Warn("[Periapsis] Sun-elevation start time not computed (" + e.Message + "); starting at UT 0.");
            return 0;
        }
    }

    /// <summary>Daylight start UT (plan 219): the UT the sun is <see cref="DemoFreePlaySession.NewGameSunElevationDegrees"/> above the pad's horizon. 0 on failure.</summary>
    private static double NewGameStartUniversalTime(string bodiesConfigText, int bodyId, Logger log)
    {
        try
        {
            var bodies = BodyCatalogueConfig.Parse(bodiesConfigText).ToList();
            var ut = DemoFreePlaySession.ComputeNewGameUniversalTime(bodies, bodyId);
            log.Info($"[Periapsis] Fresh world starts at UT={ut:F0} (sun {DemoFreePlaySession.NewGameSunElevationDegrees:F0} deg above the pad horizon)");
            return ut;
        }
        catch (Exception e)
        {
            log.Warn("[Periapsis] Daylight start time not computed (" + e.Message + "); starting at UT 0.");
            return 0;
        }
    }

    /// <summary>
    /// A craft path is either absolute and existing, or relative to the install root. Anything else is null, with a warning.
    /// An editor handoff writes an absolute path under persistentDataPath; the inspector default is relative to the install root.
    /// </summary>
    private static string? ResolveExistingCraftPath(string? path, string installRoot, Logger log)
    {
        if (string.IsNullOrEmpty(path))
            return null;
        if (path!.EndsWith(".sfs", StringComparison.OrdinalIgnoreCase))
        {
            log.Warn($"[Periapsis] Craft path '{path}' is a .sfs file, ignoring");
            return null;
        }

        if (Path.IsPathRooted(path) && File.Exists(path))
            return path;

        var combined = Path.Combine(installRoot, path);
        if (File.Exists(combined))
            return combined;
        log.Warn("[Periapsis] Craft file not found: " + combined);
        return null;
    }

    private sealed class Logger
    {
        private readonly Action<string>? _info;
        private readonly Action<string>? _warn;

        public Logger(Action<string>? info, Action<string>? warn)
        {
            _info = info;
            _warn = warn;
        }

        public void Info(string message) => _info?.Invoke(message);

        public void Warn(string message) => (_warn ?? _info)?.Invoke(message);
    }
}

/// <summary>Inputs for <see cref="FlightSessionBootstrap.Create"/>. Set only what the entry intent needs.</summary>
public sealed class FlightSessionRequest
{
    /// <summary>The install root (the directory holding <c>GameData</c>, <c>KSP_x64_Data</c>, <c>Physics.cfg</c>).</summary>
    public string InstallRoot { get; set; } = string.Empty;

    /// <summary>
    /// The craft file: absolute, or relative to <see cref="InstallRoot"/>. Null or empty means no craft. Ignored for a
    /// space-centre entry.
    /// </summary>
    public string? CraftPath { get; set; }

    /// <summary>Enter the space centre with no vessel (no craft, no probe fallback).</summary>
    public bool SpaceCentre { get; set; }

    /// <summary>Resume a saved game. The vessels come from the save, so the session is not spawned on the pad.</summary>
    public bool Resume { get; set; }

    /// <summary>Launch from the runway (spaceplane hangar). Falls back to the pad when the body has no radius.</summary>
    public bool RequestRunway { get; set; }

    /// <summary>Plan 417: the pad's and the runway's markers at the levels the buildings stand at; null uses the measured level-3 strip. The session keeps them for later runway launches.</summary>
    public RunwaySiteMarkers? RunwayMarkers { get; set; }

    /// <summary>The body id, as the host supplies it. 2 is remapped to <see cref="FlightSessionBootstrap.HomeBodyId"/>.</summary>
    public int BodyId { get; set; } = FlightSessionBootstrap.HomeBodyId;

    /// <summary>Altitude above the surface, metres, for an orbital spawn.</summary>
    public double AltitudeMetres { get; set; } = 100_000;

    /// <summary>Spawn parked on the launch pad instead of in a circular orbit.</summary>
    public bool SpawnOnPad { get; set; }

    /// <summary>Harness-only: a non-resume launch starts at this UT instead of the daylight UT. Null in normal play.</summary>
    public double? StartUniversalTimeOverride { get; set; }

    /// <summary>Plan 280, harness-only: a non-resume launch starts when the sun next rises through this elevation (degrees; negative is night) at the pad. Ignored when <see cref="StartUniversalTimeOverride"/> is set.</summary>
    public double? StartSunElevationDegrees { get; set; }

    /// <summary>
    /// A catalogue the caller already loaded (the Unity host shares its cache so the 552 MB install is parsed once).
    /// Null loads a fresh one from <see cref="InstallRoot"/>.
    /// </summary>
    public BodyElevationCatalog? ElevationCatalog { get; set; }

    /// <summary>Informational messages. Null discards them.</summary>
    public Action<string>? Log { get; set; }

    /// <summary>Warnings. Null sends them to <see cref="Log"/>.</summary>
    public Action<string>? Warn { get; set; }
}

/// <summary>What <see cref="FlightSessionBootstrap.Create"/> built, and the catalogues the heads read afterwards.</summary>
public sealed class FlightSessionBootstrapResult
{
    internal FlightSessionBootstrapResult(
        DemoFreePlaySession session,
        Periapsis.Data.Scene.BodyCatalogue stockBodies,
        string stockBodiesConfigText,
        int bodyId,
        PartCatalogue? partCatalogue,
        IReadOnlyDictionary<string, double>? resourceDensities,
        LocalizationDictionary? localization,
        PhysicsConfig? physicsConfig,
        DragCubeSet? dragCubes,
        BodyElevationCatalog? elevationCatalog,
        string? resolvedCraftPath,
        Vec3? runwaySpawnBodyFixed,
        Vec3? runwayNoseBodyFixed)
    {
        Session = session;
        StockBodies = stockBodies;
        StockBodiesConfigText = stockBodiesConfigText;
        BodyId = bodyId;
        PartCatalogue = partCatalogue;
        ResourceDensities = resourceDensities;
        Localization = localization;
        PhysicsConfig = physicsConfig;
        DragCubes = dragCubes;
        ElevationCatalog = elevationCatalog;
        ResolvedCraftPath = resolvedCraftPath;
        RunwaySpawnBodyFixed = runwaySpawnBodyFixed;
        RunwayNoseBodyFixed = runwayNoseBodyFixed;
    }

    /// <summary>The session, with biomes and resource abundance attached. Unlimited propellant and the like are the host's to set.</summary>
    public DemoFreePlaySession Session { get; }

    /// <summary>The stock body catalogue built from the install.</summary>
    public Periapsis.Data.Scene.BodyCatalogue StockBodies { get; }

    /// <summary>The generated stock body config text the session was built from.</summary>
    public string StockBodiesConfigText { get; }

    /// <summary>The body id after the 2 → 5 remap. Use this, not the request's value.</summary>
    public int BodyId { get; }

    /// <summary>The part catalogue from GameData (null when GameData is missing). Heads keep it for later vessel adds.</summary>
    public PartCatalogue? PartCatalogue { get; }

    /// <summary>Stock resource densities, kg per unit (null when GameData is missing).</summary>
    public IReadOnlyDictionary<string, double>? ResourceDensities { get; }

    /// <summary>Part localization, or null when the dictionary is missing.</summary>
    public LocalizationDictionary? Localization { get; }

    /// <summary>Physics.cfg, or null when it could not be read.</summary>
    public PhysicsConfig? PhysicsConfig { get; }

    /// <summary>Drag cubes from PartDatabase.cfg, or null when it could not be read.</summary>
    public DragCubeSet? DragCubes { get; }

    /// <summary>The elevation catalogue the session samples, or null when the install has no elevation data.</summary>
    public BodyElevationCatalog? ElevationCatalog { get; }

    /// <summary>The resolved craft path (absolute), or null when there was no usable craft.</summary>
    public string? ResolvedCraftPath { get; }

    /// <summary>The runway spawn position when the launch is from the runway, else null (a pad or orbital spawn).</summary>
    public Vec3? RunwaySpawnBodyFixed { get; }

    /// <summary>The runway nose position paired with <see cref="RunwaySpawnBodyFixed"/>, else null.</summary>
    public Vec3? RunwayNoseBodyFixed { get; }

    /// <summary>True when the spawn is the runway (not the pad fallback).</summary>
    public bool LaunchedFromRunway => RunwaySpawnBodyFixed is not null;
}

/// <summary>The stock body catalogue could not be built from the install. <see cref="Exception.Message"/> is the underlying message.</summary>
public sealed class StockBodiesLoadException : Exception
{
    public StockBodiesLoadException(string message, Exception inner)
        : base(message, inner)
    {
    }
}
