using Periapsis.Data.Craft;
using Periapsis.Data.Parts;
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Config;
using Periapsis.Sim.Math;
using Periapsis.Sim.Orbit;
using Periapsis.Sim.Vessel;
using Periapsis.Sim.World;

namespace Periapsis.Headless;

/// <summary>
/// Console host: demo body catalogue + circular orbit vessel (probe or demo craft), advance rails N steps.
/// </summary>
public static class Program
{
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
        var bodyId = 2; // demo primary planet
        var alt = 200_000.0;
        var useProbe = false;

        for (var i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--steps" when i + 1 < args.Length:
                    steps = int.Parse(args[++i]);
                    break;
                case "--dt" when i + 1 < args.Length:
                    dt = double.Parse(args[++i], System.Globalization.CultureInfo.InvariantCulture);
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
                case "--alt" when i + 1 < args.Length:
                    alt = double.Parse(args[++i], System.Globalization.CultureInfo.InvariantCulture);
                    break;
                case "--probe":
                    useProbe = true;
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

        if (steps < 0 || dt <= 0 || every < 1 || alt < 0)
        {
            Console.Error.WriteLine("Invalid steps/dt/every/alt.");
            return 2;
        }

        var session = HeadlessSession.Create(
            bodiesPath, bodyId, alt, craftPath, partsPath, preferDemoCraft: !useProbe);
        Console.Error.WriteLine($"bodies: {session.BodiesSource}");
        if (session.CraftSource is not null)
            Console.Error.WriteLine($"craft: {session.CraftSource}");
        if (session.Mass is double mass)
            Console.Error.WriteLine($"mass: {mass.ToString(System.Globalization.CultureInfo.InvariantCulture)}");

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
            Periapsis headless session (rails tick; demo content)

            Usage:
              dotnet run --project tools/Headless -- [options]

            Options:
              --steps N       Advance steps (default 100)
              --dt S          Seconds per step (default 1)
              --every K       Print every K steps (default 1)
              --bodies PATH   BODY catalogue cfg (default: content/demo-bodies.cfg)
              --body ID       Dominant body id (default 2)
              --alt M         Altitude above surface, m (default 200000)
              --craft PATH    .craft file (default: content/demo-craft.craft if present)
              --parts PATH    PART catalogue cfg (default: content/demo-parts.cfg if present)
              --probe         Force hardcoded probe vessel (ignore demo craft)
              -h, --help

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

    public HeadlessSession(
        World world,
        double mu,
        double bodyRadius,
        string bodiesSource,
        string? craftSource = null,
        double? mass = null)
    {
        _world = world;
        _mu = mu;
        _bodyRadius = bodyRadius;
        BodiesSource = bodiesSource;
        CraftSource = craftSource;
        Mass = mass;
    }

    public World World => _world;
    public string BodiesSource { get; }
    public string? CraftSource { get; }
    public double? Mass { get; }

    /// <summary>
    /// Load demo bodies and spawn either demo craft (if files found / requested) or a probe.
    /// Explicit <paramref name="craftPath"/> / <paramref name="partsPath"/> must exist or throw.
    /// </summary>
    public static HeadlessSession Create(
        string? bodiesPath = null,
        int bodyId = 2,
        double altitudeAboveSurface = 200_000,
        string? craftPath = null,
        string? partsPath = null,
        bool preferDemoCraft = true)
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
        double? mass = null;

        var craftResolved = ResolveContentPath(craftPath, "demo-craft.craft", preferDemoCraft || craftPath is not null);
        var partsResolved = ResolveContentPath(partsPath, "demo-parts.cfg", preferDemoCraft || partsPath is not null);

        if (craftPath is not null && craftResolved is null)
            throw new FileNotFoundException($"Craft file not found: {Path.GetFullPath(craftPath)}");
        if (partsPath is not null && partsResolved is null)
            throw new FileNotFoundException($"Parts file not found: {Path.GetFullPath(partsPath)}");

        if (craftResolved is not null && partsResolved is not null)
        {
            var craft = CraftDocument.Parse(File.ReadAllText(craftResolved));
            var parts = PartCatalogue.FromText(File.ReadAllText(partsResolved));
            var spawn = CraftSpawn.ToCircularOrbit(
                craft, parts, single, altitudeAboveSurface, universalTime: 0, useAssemblyCom: true);
            world.AddVessel(spawn.Vessel);
            craftSource = craftResolved;
            mass = spawn.Inventory.TotalMass;
        }
        else if (craftPath is not null || partsPath is not null)
        {
            // One of craft/parts was explicit but the pair is incomplete
            if (craftResolved is null)
                throw new FileNotFoundException(
                    "Craft file required. Pass --craft <path> or place content/demo-craft.craft.");
            throw new FileNotFoundException(
                "Parts file required. Pass --parts <path> or place content/demo-parts.cfg.");
        }
        else
        {
            // Probe fallback
            var a = R + altitudeAboveSurface;
            var el = new OrbitalElements(a, 0, 0, 0, 0, 0, 0, bodyId);
            world.AddVessel(new RailsVessel(bodyId, el, 0, "HeadlessProbe"));
            craftSource = null;
            mass = null;
        }

        return new HeadlessSession(world, body.Mu, R, bodiesResolved, craftSource, mass);
    }

    /// <summary>Load demo bodies (or override path) and place a circular probe above the chosen body.</summary>
    public static HeadlessSession CreateFromDemoContent(string? bodiesPath = null, int bodyId = 2) =>
        Create(bodiesPath, bodyId, preferDemoCraft: false);

    /// <summary>Legacy hardcoded single body (fallback if content missing).</summary>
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
            return new HeadlessSession(world, mu, R, "(hardcoded fallback)");
        }
    }

    public void Step(double dt)
    {
        var maxStep = System.Math.Max(dt, 1e-3);
        _world.AdvanceRails(dt, maxStep);
    }

    public string FormatLine()
    {
        if (_world.Vessels.Count == 0)
            return $"UT={_world.UniversalTime:F3} (no vessels)";

        var v = _world.Vessels[0].Vessel;
        var st = v.RelativeState(_mu);
        var r = st.Position.Magnitude;
        var alt = r - _bodyRadius;
        var speed = st.Velocity.Magnitude;
        var sit = OrbitSituationClassifier.Classify(v.Elements);
        return $"UT={_world.UniversalTime:F3} r={r:F1} alt={alt:F1} speed={speed:F3} mode=Rails sit={sit} name={v.Name}";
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

    /// <summary>
    /// Resolve explicit path (must exist) or search default content file when <paramref name="searchDefault"/> is true.
    /// Returns null if not found and search allowed.
    /// </summary>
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
        // tools/Headless/bin/Debug/net8.0 → repo root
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
