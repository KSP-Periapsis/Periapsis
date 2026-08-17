using Periapsis.Data.Content;
using Periapsis.Data.Craft;
using Periapsis.Data.Parts;
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Config;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Periapsis.Sim.Orbit;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Resources;
using Periapsis.Sim.Time;
using Periapsis.Sim.Vessel;
using SimWorld = Periapsis.Sim.World.World;

namespace Periapsis.Sim.Presentation;

/// <summary>
/// Thin free-play session for presentation hosts (Unity U2, tests).
/// Default <see cref="Step"/> is rails-only; <see cref="SetControls"/> enables a powered path.
/// Demo content only — no reference-install load (U4). No UnityEngine types.
/// </summary>
public sealed class DemoFreePlaySession
{
    public const int DefaultBodyId = 2;
    public const double DefaultAltitudeMetres = 200_000;
    public const double RailsMaxStep = 60.0;
    public const double PhysicsMaxStep = 0.05;
    public const int PrimaryVesselIndex = 0;

    private FlightControls _controls;
    private FlightSession? _flight;
    private readonly SimpleThruster _thruster;

    private DemoFreePlaySession(
        SimWorld world,
        string? demoRoot,
        string bodiesSource,
        string? craftSource,
        SimpleThruster thruster,
        FlightControls controls)
    {
        World = world;
        DemoRoot = demoRoot;
        BodiesSource = bodiesSource;
        CraftSource = craftSource;
        _thruster = thruster;
        _controls = controls;
    }

    public SimWorld World { get; }
    public string? DemoRoot { get; }
    public string BodiesSource { get; }
    public string? CraftSource { get; }
    public double UniversalTime => World.UniversalTime;
    public int VesselCount => World.Vessels.Count;

    /// <summary>Last commanded / integrated controls (seeded at create, updated by <see cref="Step"/>).</summary>
    public FlightControls CurrentControls => _controls;

    /// <summary>Rails unless a live physics session is in progress.</summary>
    public FlightMode FlightMode =>
        _flight is { Mode: FlightMode.Physics } ? FlightMode.Physics : FlightMode.Rails;

    /// <summary>Primary vessel inventory, or null when the probe fallback has no tanks.</summary>
    public ResourceInventory? PrimaryInventory =>
        World.Vessels.Count > PrimaryVesselIndex
            ? World.Vessels[PrimaryVesselIndex].Inventory
            : null;

    /// <summary>
    /// When true, a powered step still burns for thrust but the pre-step inventory
    /// is written back (FreePlay debug). Default false so tests drain normally.
    /// </summary>
    public bool UnlimitedPropellant { get; set; }

    /// <summary>
    /// Create a demo free-play world: circular orbit on <paramref name="bodyId"/> at
    /// <paramref name="altitudeAboveSurface"/> using demo craft when present, else a probe.
    /// </summary>
    public static DemoFreePlaySession Create(
        string? demoRoot = null,
        int bodyId = DefaultBodyId,
        double altitudeAboveSurface = DefaultAltitudeMetres,
        string? currentDirectory = null,
        string? assemblyBaseDirectory = null,
        string? bodiesFileName = null,
        string? bodiesConfigText = null)
    {
        demoRoot ??= ContentRootResolver.ResolveDemoRoot(currentDirectory, assemblyBaseDirectory);

        // If config text is provided directly (e.g. from stock body extraction), use it.
        // Otherwise load from file.
        IReadOnlyList<BodyRecord> bodies;
        string bodiesSource;

        if (!string.IsNullOrEmpty(bodiesConfigText))
        {
            var cat = BodyCatalogueConfig.Parse(bodiesConfigText);
            bodies = cat.ToList();
            bodiesSource = "<generated>";
        }
        else
        {
            if (demoRoot is null || !Directory.Exists(demoRoot))
            {
                throw new DirectoryNotFoundException(
                    "Demo content root not found (expected content/ with demo-bodies.cfg). " +
                    "Run from repo root or pass demoRoot.");
            }

            var bodiesFile = bodiesFileName ?? ContentRootResolver.DemoMarkerFileName;
            var bodiesPath = Path.Combine(demoRoot, bodiesFile);
            if (!File.Exists(bodiesPath))
                throw new FileNotFoundException($"{bodiesFile} missing under demo root.", bodiesPath);

            var cat = BodyCatalogueConfig.Parse(File.ReadAllText(bodiesPath));
            bodies = cat.ToList();
            bodiesSource = bodiesPath;
        }

        if (!bodies.Any(b => b.Id == bodyId))
            throw new InvalidOperationException($"Body id {bodyId} not in catalogue.");

        var body = bodies.First(b => b.Id == bodyId);
        var positions = HasAnyEphemeris(bodies)
            ? BodyPropagator.ComputePositions(bodies, universalTime: 0)
            : BodyLayout.DemoLayout(bodies);
        var velocities = HasAnyEphemeris(bodies)
            ? BodyPropagator.ComputeVelocities(bodies, universalTime: 0)
            : null;
        var world = new SimWorld(bodies, positions, universalTime: 0, velocities);

        string? craftSource = null;
        var thruster = DemoEngineModule.CreateFallbackThruster();
        // Craft loading only works when demoRoot is available (not for generated configs)
        if (demoRoot != null)
        {
            var craftPath = Path.Combine(demoRoot, "demo-craft.craft");
            var partsPath = Path.Combine(demoRoot, "demo-parts.cfg");
            var resourcesPath = Path.Combine(demoRoot, "demo-resources.cfg");

            if (File.Exists(craftPath) && File.Exists(partsPath))
            {
                var craft = CraftDocument.Parse(File.ReadAllText(craftPath));
                var parts = PartCatalogue.FromText(File.ReadAllText(partsPath));
                IReadOnlyDictionary<string, double>? densities = null;
                if (File.Exists(resourcesPath))
                {
                    var defs = ResourceDefinitionConfig.ParseAll(File.ReadAllText(resourcesPath));
                    densities = CraftResourceBuilder.DensityMap(defs);
                }

                var assembly = CraftAssembly.Build(craft, parts);
                var partNames = assembly.Parts.Select(p => p.PartName).ToList();

                var spawn = CraftSpawn.ToCircularOrbit(
                    craft,
                    parts,
                    body,
                    altitudeAboveSurface,
                    universalTime: 0,
                    useAssemblyCom: true,
                    resourceDensities: densities,
                    currentStage: 1);
                world.AddVessel(spawn.Vessel, spawn.Inventory, partNames, sit: null);
                craftSource = craftPath;

                if (DemoEngineModule.TryFindFirst(craft, parts, out var spec))
                    thruster = DemoEngineModule.ToThruster(spec);
            }
        }

        // Probe fallback when no craft files available
        if (world.Vessels.Count == 0)
        {
            var R = body.EquatorialRadius ?? 600_000;
            var radius = R + altitudeAboveSurface;
            var elements = new OrbitalElements(radius, 0, 0, 0, 0, 0, 0, bodyId);
            world.AddVessel(new RailsVessel(bodyId, elements, universalTime: 0, name: "DemoProbe"));
        }

        var controls = new FlightControls(0, SeedAttitude(world));
        return new DemoFreePlaySession(world, demoRoot, bodiesSource, craftSource, thruster, controls);
    }

    /// <summary>Replace the commanded controls (consumed on the next <see cref="Step"/>).</summary>
    public void SetControls(FlightControls controls) => _controls = controls;

    /// <summary>
    /// Advance by <paramref name="deltaTime"/> seconds (clamped ≥ 0).
    /// With default / idle controls this is today's <see cref="SimWorld.AdvanceRails"/> path.
    /// <paramref name="warpRate"/> above <see cref="TimeWarp.PhysicsMaxRate"/> is rails-only:
    /// physics is dropped to Kepler and the engine is not stepped, even under throttle.
    /// </summary>
    public void Step(double deltaTime, double warpRate = 1.0)
    {
        if (deltaTime < 0)
            throw new ArgumentOutOfRangeException(nameof(deltaTime));
        if (deltaTime == 0)
            return;
        TimeWarp.ValidateRate(warpRate);

        var railsOnly = !TimeWarp.AllowsPhysics(warpRate);

        // Don't integrate body rates by the warped sim Δt — at 1000× a held key
        // would spin the craft through many turns per frame.
        if (!railsOnly)
            _controls = FlightControls.Integrate(_controls, deltaTime);

        if (_controls.StageRequested)
        {
            if (PrimaryInventory is ResourceInventory staged)
                World.ReplaceInventory(PrimaryVesselIndex, Staging.ActivateStage(staged));
            _controls = _controls with { StageRequested = false };
        }

        if (railsOnly)
        {
            DropPhysicsToRails();
            World.AdvanceRails(deltaTime, RailsMaxStep);
            return;
        }

        var inPhysics = _flight is { Mode: FlightMode.Physics };
        if (_controls.Throttle > 0 || inPhysics)
            StepPowered(deltaTime);
        else
            World.AdvanceRails(deltaTime, RailsMaxStep);
    }

    /// <summary>
    /// Re-elementise any live physics state and drop the flight session so the next
    /// advance is Kepler-only. Used when entering rails warp (10×+).
    /// </summary>
    private void DropPhysicsToRails()
    {
        if (_flight is not { Mode: FlightMode.Physics, ActivePhysics: { } phys })
        {
            _flight = null;
            return;
        }

        if (World.Vessels.Count > PrimaryVesselIndex)
        {
            var body = FindBody(World, phys.DominantBodyId);
            World.ReplaceVessel(PrimaryVesselIndex, phys.ToRails(body.Mu, _flight.Name));
        }

        _flight = null;
    }

    /// <summary>Camera-local presentation frame (origin = primary vessel by default).</summary>
    public RenderFrameSnapshot CaptureFrame(Vec3? cameraOriginInertial = null, int primaryVesselIndex = 0) =>
        SimPresentationAdapter.Capture(World, cameraOriginInertial, primaryVesselIndex, _controls.Attitude);

    private void StepPowered(double deltaTime)
    {
        if (World.Vessels.Count <= PrimaryVesselIndex)
        {
            World.AdvanceRails(deltaTime, RailsMaxStep);
            return;
        }

        var entry = World.Vessels[PrimaryVesselIndex];
        if (entry.Inventory is not ResourceInventory inventory)
        {
            World.AdvanceRails(deltaTime, RailsMaxStep);
            return;
        }

        if (_flight is not { Mode: FlightMode.Physics })
            _flight = FlightSession.FromRails(entry.Vessel);

        var inventoryBefore = inventory;
        (_flight, inventory) = _flight.AdvancePowered(
            deltaTime,
            PhysicsMaxStep,
            World.Bodies,
            World.BodyPositions,
            inventory,
            _thruster,
            _controls.Throttle,
            World.BodyVelocities,
            tryRailsHandoffWhenCoasting: true,
            atmosphere: null,
            thrustDirectionOverride: _controls.Forward);

        World.AdvanceRailsExcept(PrimaryVesselIndex, deltaTime, RailsMaxStep);

        RailsVessel rails;
        if (_flight.Mode == FlightMode.Rails)
        {
            rails = _flight.Rails!;
            _flight = null;
        }
        else
        {
            var body = FindBody(World, _flight.DominantBodyId);
            rails = _flight.ActivePhysics!.Value.ToRails(body.Mu, _flight.Name);
        }

        World.ReplaceVessel(PrimaryVesselIndex, rails);
        World.ReplaceInventory(PrimaryVesselIndex, UnlimitedPropellant ? inventoryBefore : inventory);
    }

    private static Quat SeedAttitude(SimWorld world)
    {
        if (world.Vessels.Count == 0)
            return Quat.Identity;

        var vessel = world.Vessels[0].Vessel;
        var body = FindBody(world, vessel.DominantBodyId);
        var rel = vessel.RelativeState(body.Mu);
        if (rel.Velocity.SqrMagnitude == 0)
            return Quat.Identity;

        var upHint = rel.Position.SqrMagnitude > 0 ? rel.Position : Vec3.UnitY;
        return FlightControls.LookRotation(rel.Velocity, upHint);
    }

    private static BodyRecord FindBody(SimWorld world, int id)
    {
        foreach (var b in world.Bodies)
        {
            if (b.Id == id)
                return b;
        }

        throw new InvalidOperationException($"Unknown body id {id}.");
    }

    private static bool HasAnyEphemeris(IReadOnlyList<BodyRecord> bodies)
    {
        for (var i = 0; i < bodies.Count; i++)
        {
            if (bodies[i].Ephemeris is not null)
                return true;
        }
        return false;
    }
}
