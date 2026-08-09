using Periapsis.Sim.Bodies;
using Periapsis.Sim.Config;
using Periapsis.Sim.Math;
using Periapsis.Sim.Orbit;
using Periapsis.Sim.Vessel;
using Periapsis.Sim.World;

namespace Periapsis.Headless;

/// <summary>
/// Console host: demo body catalogue + circular orbit vessel, advance rails N steps.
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
        var bodyId = 2; // demo primary planet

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

        if (steps < 0 || dt <= 0 || every < 1)
        {
            Console.Error.WriteLine("Invalid steps/dt/every.");
            return 2;
        }

        var session = HeadlessSession.CreateFromDemoContent(bodiesPath, bodyId);
        Console.Error.WriteLine($"bodies: {session.BodiesSource}");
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
              --body ID       Dominant body id for probe (default 2)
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

    public HeadlessSession(World world, double mu, double bodyRadius, string bodiesSource)
    {
        _world = world;
        _mu = mu;
        _bodyRadius = bodyRadius;
        BodiesSource = bodiesSource;
    }

    public World World => _world;
    public string BodiesSource { get; }

    /// <summary>Load demo bodies (or override path) and place a circular probe above the chosen body.</summary>
    public static HeadlessSession CreateFromDemoContent(string? bodiesPath = null, int bodyId = 2)
    {
        var (path, text) = LoadBodiesText(bodiesPath);
        var cat = BodyCatalogueConfig.Parse(text);
        if (!cat.Bodies.TryGetValue(bodyId, out var body))
            throw new InvalidOperationException($"Body id {bodyId} not in catalogue ({path}).");

        var R = body.EquatorialRadius ?? 600_000;
        const double h = 200_000;
        var a = R + h;

        // Single-body world for the probe SOI (multi-body fixed centres need ephemerides).
        // Catalogue still loaded from demo content; only the selected body is registered.
        var single = body with { ParentId = null }; // treat as root SOI for this session
        var positions = new Dictionary<int, Vec3> { [bodyId] = Vec3.Zero };
        var world = new World(new[] { single }, positions, universalTime: 0);
        var el = new OrbitalElements(a, 0, 0, 0, 0, 0, 0, bodyId);
        world.AddVessel(new RailsVessel(bodyId, el, 0, "HeadlessProbe"));
        return new HeadlessSession(world, body.Mu, R, path);
    }

    /// <summary>Legacy hardcoded single body (fallback if content missing).</summary>
    public static HeadlessSession CreateDefault()
    {
        try
        {
            return CreateFromDemoContent();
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

        foreach (var c in EnumerateBodiesCandidates())
        {
            if (File.Exists(c))
                return (c, File.ReadAllText(c));
        }

        throw new FileNotFoundException(
            "content/demo-bodies.cfg not found. Pass --bodies <path> or run from repo root.");
    }

    public static IEnumerable<string> EnumerateBodiesCandidates()
    {
        yield return Path.Combine(Directory.GetCurrentDirectory(), "content", "demo-bodies.cfg");
        yield return Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "content", "demo-bodies.cfg"));
        // tools/Headless/bin/Debug/net8.0 → repo root
        yield return Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "content", "demo-bodies.cfg"));
        yield return Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "content", "demo-bodies.cfg"));

        var dir = new DirectoryInfo(Directory.GetCurrentDirectory());
        while (dir is not null)
        {
            yield return Path.Combine(dir.FullName, "content", "demo-bodies.cfg");
            dir = dir.Parent;
        }
    }
}
