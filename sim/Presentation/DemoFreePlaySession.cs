using Periapsis.Data.Content;
using Periapsis.Data.Craft;
using Periapsis.Data.Parts;
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Config;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Periapsis.Sim.Orbit;
using Periapsis.Sim.Vessel;
using SimWorld = Periapsis.Sim.World.World;

namespace Periapsis.Sim.Presentation;

/// <summary>
/// Thin rails free-play session for presentation hosts (Unity U2, tests).
/// Demo content only — no reference-install load (U4). No UnityEngine types.
/// </summary>
public sealed class DemoFreePlaySession
{
    public const int DefaultBodyId = 2;
    public const double DefaultAltitudeMetres = 200_000;
    public const double RailsMaxStep = 60.0;

    private DemoFreePlaySession(
        SimWorld world,
        string? demoRoot,
        string bodiesSource,
        string? craftSource)
    {
        World = world;
        DemoRoot = demoRoot;
        BodiesSource = bodiesSource;
        CraftSource = craftSource;
    }

    public SimWorld World { get; }
    public string? DemoRoot { get; }
    public string BodiesSource { get; }
    public string? CraftSource { get; }
    public double UniversalTime => World.UniversalTime;
    public int VesselCount => World.Vessels.Count;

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

        return new DemoFreePlaySession(world, demoRoot, bodiesSource, craftSource);
    }

    /// <summary>Advance rails by <paramref name="deltaTime"/> seconds (clamped ≥ 0).</summary>
    public void Step(double deltaTime)
    {
        if (deltaTime < 0)
            throw new ArgumentOutOfRangeException(nameof(deltaTime));
        if (deltaTime == 0)
            return;
        World.AdvanceRails(deltaTime, RailsMaxStep);
    }

    /// <summary>Camera-local presentation frame (origin = primary vessel by default).</summary>
    public RenderFrameSnapshot CaptureFrame(Vec3? cameraOriginInertial = null, int primaryVesselIndex = 0) =>
        SimPresentationAdapter.Capture(World, cameraOriginInertial, primaryVesselIndex);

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
