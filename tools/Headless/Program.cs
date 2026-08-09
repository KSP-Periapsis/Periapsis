using System.Globalization;
using Periapsis.Data.Craft;
using Periapsis.Data.Parts;
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Config;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Periapsis.Sim.Orbit;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Resources;
using Periapsis.Sim.Vessel;
using Periapsis.Sim.World;

namespace Periapsis.Headless;

/// <summary>
/// Console host: demo content + circular orbit vessel; rails or vacuum physics + optional burn.
/// </summary>
public static class Program
{
    // Fixed synthetic thruster (not stock) — see content/README.md
    public const string ThrusterPropellant = "LiquidFuel";
    public const double ThrusterIspSeconds = 250;
    public const double ThrusterMassFlowKgPerSec = 0.02;

    public static int Main(string[] args)
    {
        try
        {
            return Run(args);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"error: {ex.Message}");
            return 1;
        }
    }

    private static int Run(string[] args)
    {
        var steps = 100;
        var dt = 1.0;
        var every = 1;
        string? bodiesPath = null;
        string? craftPath = null;
        string? partsPath = null;
        string? resourcesPath = null;
        var bodyId = 2;
        var alt = 200_000.0;
        var useProbe = false;
        var physics = false;
        var burnSeconds = 0.0;

        for (var i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--steps" when i + 1 < args.Length:
                    steps = int.Parse(args[++i]);
                    break;
                case "--dt" when i + 1 < args.Length:
                    dt = double.Parse(args[++i], CultureInfo.InvariantCulture);
                    break;
                case "--every" when i + 1 < args.Length:
                    every = int.Parse(args[++i]);
                    break;
                case "--bodies" when i + 1 < args.Length:
                    bodiesPath = args[++i];
                    break;
                case "--body" when i + 1 < args.Length:
                    bodyId = int.Parse(args[++i]);
                    break;
                case "--craft" when i + 1 < args.Length:
                    craftPath = args[++i];
                    break;
                case "--parts" when i + 1 < args.Length:
                    partsPath = args[++i];
                    break;
                case "--resources" when i + 1 < args.Length:
                    resourcesPath = args[++i];
                    break;
                case "--alt" when i + 1 < args.Length:
                    alt = double.Parse(args[++i], CultureInfo.InvariantCulture);
                    break;
                case "--probe":
                    useProbe = true;
                    break;
                case "--physics":
                    physics = true;
                    break;
                case "--burn-seconds" when i + 1 < args.Length:
                    burnSeconds = double.Parse(args[++i], CultureInfo.InvariantCulture);
                    break;
                case "-h":
                case "--help":
                    PrintHelp();
                    return 0;
                default:
                    Console.Error.WriteLine($"Unknown argument: {args[i]}");
                    PrintHelp();
                    return 2;
            }
        }

        if (steps < 0 || dt <= 0 || every < 1 || alt < 0 || burnSeconds < 0)
        {
            Console.Error.WriteLine("Invalid steps/dt/every/alt/burn-seconds.");
            return 2;
        }

        var session = HeadlessSession.Create(
            bodiesPath, bodyId, alt, craftPath, partsPath, resourcesPath,
            preferDemoCraft: !useProbe, physicsMode: physics, burnSeconds: burnSeconds);

        Console.Error.WriteLine($"bodies: {session.BodiesSource}");
        if (session.CraftSource is not null)
            Console.Error.WriteLine($"craft: {session.CraftSource}");
        if (session.ResourcesSource is not null)
            Console.Error.WriteLine($"resources: {session.ResourcesSource}");
        if (session.DryMass is double dry && session.Mass is double wet)
        {
            Console.Error.WriteLine(
                $"dryMass: {dry.ToString(CultureInfo.InvariantCulture)} wetMass: {wet.ToString(CultureInfo.InvariantCulture)} propMass: {(wet - dry).ToString(CultureInfo.InvariantCulture)}");
        }
        else if (session.Mass is double massOnly)
        {
            Console.Error.WriteLine($"mass: {massOnly.ToString(CultureInfo.InvariantCulture)}");
        }

        if (physics)
        {
            Console.Error.WriteLine(
                $"physics: vacuum thruster={ThrusterPropellant} Isp={ThrusterIspSeconds} mDot={ThrusterMassFlowKgPerSec} burnSeconds={burnSeconds.ToString(CultureInfo.InvariantCulture)}");
        }

        for (var s = 0; s < steps; s++)
        {
            session.Step(dt);
            if ((s + 1) % every == 0 || s == steps - 1)
                Console.WriteLine(session.FormatLine());
        }

        return 0;
    }

    private static void PrintHelp()
    {
        Console.WriteLine("""
            Periapsis headless session (rails or vacuum physics; demo content)

            Usage:
              dotnet run --project tools/Headless -- [options]

            Options:
              --steps N         Advance steps (default 100)
              --dt S            Seconds per step (default 1)
              --every K         Print every K steps (default 1)
              --bodies PATH     BODY catalogue cfg (default: content/demo-bodies.cfg)
              --body ID         Dominant body id (default 2)
              --alt M           Altitude above surface, m (default 200000)
              --craft PATH      .craft file (default: content/demo-craft.craft if present)
              --parts PATH      PART catalogue cfg (default: content/demo-parts.cfg if present)
              --resources PATH  RESOURCE_DEFINITION cfg (default: content/demo-resources.cfg)
              --probe           Force hardcoded probe vessel (ignore demo craft)
              --physics         Advance with PoweredPhysics (vacuum; no atmosphere)
              --burn-seconds N  Fire thruster for first N sim seconds (default 0)
              -h, --help

            Thruster (physics): LiquidFuel, Isp=250 s, mDot=0.02 kg/s, prograde.

            Exit: 0 ok, 1 error, 2 usage
            """);
    }
}

/// <summary>Reusable synthetic/demo world tick for CLI and tests.</summary>
public sealed class HeadlessSession
{
    private readonly World _world;
    private readonly double _mu;
    private readonly double _bodyRadius;
    private readonly bool _physicsMode;
    private PhysicsState? _physics;
    private ResourceInventory? _inventory;
    private SimpleThruster? _thruster;
    private double _burnSecondsRemaining;
    private string? _vesselName;

    public HeadlessSession(
        World world,
        double mu,
        double bodyRadius,
        string bodiesSource,
        string? craftSource = null,
        string? resourcesSource = null,
        double? mass = null,
        double? dryMass = null,
        bool physicsMode = false,
        PhysicsState? physics = null,
        ResourceInventory? inventory = null,
        SimpleThruster? thruster = null,
        double burnSeconds = 0,
        string? vesselName = null)
    {
        _world = world;
        _mu = mu;
        _bodyRadius = bodyRadius;
        BodiesSource = bodiesSource;
        CraftSource = craftSource;
        ResourcesSource = resourcesSource;
        Mass = mass;
        DryMass = dryMass;
        _physicsMode = physicsMode;
        _physics = physics;
        _inventory = inventory;
        _thruster = thruster;
        _burnSecondsRemaining = burnSeconds;
        _vesselName = vesselName;
    }

    public World World => _world;
    public string BodiesSource { get; }
    public string? CraftSource { get; }
    public string? ResourcesSource { get; }
    public double? Mass { get; private set; }
    public double? DryMass { get; }
    public ResourceInventory? Inventory => _inventory;
    public PhysicsState? Physics => _physics;

    /// <summary>
    /// Load demo bodies and spawn either demo craft (if files found / requested) or a probe.
    /// </summary>
    public static HeadlessSession Create(
        string? bodiesPath = null,
        int bodyId = 2,
        double altitudeAboveSurface = 200_000,
        string? craftPath = null,
        string? partsPath = null,
        string? resourcesPath = null,
        bool preferDemoCraft = true,
        bool physicsMode = false,
        double burnSeconds = 0)
    {
        var (bodiesResolved, bodiesText) = LoadBodiesText(bodiesPath);
        var cat = BodyCatalogueConfig.Parse(bodiesText);
        if (!cat.Bodies.TryGetValue(bodyId, out var body))
            throw new InvalidOperationException($"Body id {bodyId} not in catalogue ({bodiesResolved}).");

        var R = body.EquatorialRadius ?? 600_000;
        var single = body with { ParentId = null };
        var positions = new Dictionary<int, Vec3> { [bodyId] = Vec3.Zero };
        var world = new World(new[] { single }, positions, universalTime: 0);

        string? craftSource = null;
        string? resourcesSource = null;
        double? mass = null;
        double? dryMass = null;
        ResourceInventory? inventory = null;
        PhysicsState? physics = null;
        SimpleThruster? thruster = null;
        string? vesselName = null;

        var craftResolved = ResolveContentPath(craftPath, "demo-craft.craft", preferDemoCraft || craftPath is not null);
        var partsResolved = ResolveContentPath(partsPath, "demo-parts.cfg", preferDemoCraft || partsPath is not null);
        var resourcesResolved = ResolveContentPath(
            resourcesPath, "demo-resources.cfg", searchDefault: true);

        if (craftPath is not null && craftResolved is null)
            throw new FileNotFoundException($"Craft file not found: {Path.GetFullPath(craftPath)}");
        if (partsPath is not null && partsResolved is null)
            throw new FileNotFoundException($"Parts file not found: {Path.GetFullPath(partsPath)}");
        if (resourcesPath is not null && resourcesResolved is null)
            throw new FileNotFoundException($"Resources file not found: {Path.GetFullPath(resourcesPath)}");

        IReadOnlyDictionary<string, double>? densities = null;
        if (resourcesResolved is not null)
        {
            var defs = ResourceDefinitionConfig.ParseAll(File.ReadAllText(resourcesResolved));
            densities = CraftResourceBuilder.DensityMap(defs);
            resourcesSource = resourcesResolved;
        }

        if (craftResolved is not null && partsResolved is not null)
        {
            var craft = CraftDocument.Parse(File.ReadAllText(craftResolved));
            var parts = PartCatalogue.FromText(File.ReadAllText(partsResolved));
            var spawn = CraftSpawn.ToCircularOrbit(
                craft, parts, single, altitudeAboveSurface, universalTime: 0,
                useAssemblyCom: true, resourceDensities: densities);
            craftSource = craftResolved;
            inventory = spawn.Inventory;
            mass = spawn.Inventory.TotalMass;
            dryMass = spawn.DryMass;
            vesselName = spawn.Vessel.Name ?? craft.Ship;

            if (physicsMode)
            {
                physics = PhysicsState.FromRails(spawn.Vessel, single.Mu, spawn.Inventory.TotalMass);
                thruster = new SimpleThruster(
                    Program.ThrusterPropellant,
                    Program.ThrusterIspSeconds,
                    Program.ThrusterMassFlowKgPerSec);
                // Keep vessel on world for name bookkeeping; physics owns motion.
                world.AddVessel(spawn.Vessel);
            }
            else
            {
                world.AddVessel(spawn.Vessel);
            }

            foreach (var w in spawn.ResourceWarnings ?? Array.Empty<string>())
                Console.Error.WriteLine($"warning: {w}");
        }
        else if (craftPath is not null || partsPath is not null)
        {
            if (craftResolved is null)
                throw new FileNotFoundException(
                    "Craft file required. Pass --craft <path> or place content/demo-craft.craft.");
            throw new FileNotFoundException(
                "Parts file required. Pass --parts <path> or place content/demo-parts.cfg.");
        }
        else
        {
            if (physicsMode)
                throw new InvalidOperationException(
                    "Physics mode requires a craft with propellant tanks (use demo craft or --craft/--parts).");

            var a = R + altitudeAboveSurface;
            var el = new OrbitalElements(a, 0, 0, 0, 0, 0, 0, bodyId);
            world.AddVessel(new RailsVessel(bodyId, el, 0, "HeadlessProbe"));
            vesselName = "HeadlessProbe";
        }

        return new HeadlessSession(
            world, body.Mu, R, bodiesResolved, craftSource, resourcesSource,
            mass, dryMass, physicsMode, physics, inventory, thruster, burnSeconds, vesselName);
    }

    public static HeadlessSession CreateFromDemoContent(string? bodiesPath = null, int bodyId = 2) =>
        Create(bodiesPath, bodyId, preferDemoCraft: false);

    public static HeadlessSession CreateDefault()
    {
        try
        {
            return Create(preferDemoCraft: true);
        }
        catch (FileNotFoundException)
        {
            const double mu = 1e14;
            const double R = 6e6;
            const double h = 200_000;
            var body = new BodyRecord(1, mu, 1e12, null, R);
            var world = new World(new[] { body }, new Dictionary<int, Vec3> { [1] = Vec3.Zero }, 0);
            world.AddVessel(new RailsVessel(1, new OrbitalElements(R + h, 0, 0, 0, 0, 0, 0, 1), 0, "HeadlessProbe"));
            return new HeadlessSession(world, mu, R, "(hardcoded fallback)", vesselName: "HeadlessProbe");
        }
    }

    public void Step(double dt)
    {
        if (!_physicsMode)
        {
            var maxStep = System.Math.Max(dt, 1e-3);
            _world.AdvanceRails(dt, maxStep);
            return;
        }

        if (_physics is null || _inventory is null || _thruster is null)
            throw new InvalidOperationException("Physics session missing state/inventory/thruster.");

        var remaining = dt;
        while (remaining > 1e-15)
        {
            var fire = _burnSecondsRemaining > 0;
            var stepDt = remaining;
            if (fire && _burnSecondsRemaining < remaining)
                stepDt = _burnSecondsRemaining;

            (_physics, _inventory, _) = PoweredPhysics.Step(
                _physics.Value,
                _inventory,
                _mu,
                stepDt,
                _thruster,
                firing: fire,
                atmosphere: null,
                aeroProfile: null,
                flowMode: ResourceFlowMode.AllVessel);

            if (fire)
                _burnSecondsRemaining = System.Math.Max(0, _burnSecondsRemaining - stepDt);

            remaining -= stepDt;
            Mass = _inventory.TotalMass;
        }
    }

    public string FormatLine()
    {
        if (_physicsMode && _physics is PhysicsState phys)
        {
            var r = phys.Position.Magnitude;
            var alt = r - _bodyRadius;
            var speed = phys.Velocity.Magnitude;
            var mass = _inventory?.TotalMass ?? phys.Mass;
            var prop = 0.0;
            if (_inventory is not null && _thruster is not null)
                prop = _inventory.PropellantMass(_thruster.PropellantName);
            var fire = _burnSecondsRemaining > 0 ? "Burn" : "Coast";
            return string.Create(CultureInfo.InvariantCulture,
                $"UT={phys.UniversalTime:F3} r={r:F1} alt={alt:F1} speed={speed:F3} mass={mass:F6} prop={prop:F4} mode=Physics/{fire} name={_vesselName ?? "?"}");
        }

        if (_world.Vessels.Count == 0)
            return $"UT={_world.UniversalTime:F3} (no vessels)";

        var v = _world.Vessels[0].Vessel;
        var st = v.RelativeState(_mu);
        var rr = st.Position.Magnitude;
        var aa = rr - _bodyRadius;
        var sp = st.Velocity.Magnitude;
        var sit = OrbitSituationClassifier.Classify(v.Elements);
        var massStr = Mass is double m
            ? string.Create(CultureInfo.InvariantCulture, $" mass={m:F6}")
            : "";
        return string.Create(CultureInfo.InvariantCulture,
            $"UT={_world.UniversalTime:F3} r={rr:F1} alt={aa:F1} speed={sp:F3}{massStr} mode=Rails sit={sit} name={v.Name}");
    }

    public static (string Path, string Text) LoadBodiesText(string? explicitPath)
    {
        if (!string.IsNullOrWhiteSpace(explicitPath))
        {
            var full = Path.GetFullPath(explicitPath);
            if (!File.Exists(full))
                throw new FileNotFoundException($"Bodies file not found: {full}");
            return (full, File.ReadAllText(full));
        }

        foreach (var c in EnumerateContentCandidates("demo-bodies.cfg"))
        {
            if (File.Exists(c))
                return (c, File.ReadAllText(c));
        }

        throw new FileNotFoundException(
            "content/demo-bodies.cfg not found. Pass --bodies <path> or run from repo root.");
    }

    public static string? ResolveContentPath(string? explicitPath, string defaultFileName, bool searchDefault)
    {
        if (!string.IsNullOrWhiteSpace(explicitPath))
        {
            var full = Path.GetFullPath(explicitPath);
            return File.Exists(full) ? full : null;
        }

        if (!searchDefault)
            return null;

        foreach (var c in EnumerateContentCandidates(defaultFileName))
        {
            if (File.Exists(c))
                return c;
        }

        return null;
    }

    public static IEnumerable<string> EnumerateBodiesCandidates() =>
        EnumerateContentCandidates("demo-bodies.cfg");

    public static IEnumerable<string> EnumerateContentCandidates(string fileName)
    {
        yield return Path.Combine(Directory.GetCurrentDirectory(), "content", fileName);
        yield return Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "content", fileName));
        yield return Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "content", fileName));
        yield return Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "content", fileName));

        var dir = new DirectoryInfo(Directory.GetCurrentDirectory());
        while (dir is not null)
        {
            yield return Path.Combine(dir.FullName, "content", fileName);
            dir = dir.Parent;
        }
    }
}
