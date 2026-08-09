using Periapsis.Sim.Bodies;
using Periapsis.Sim.Math;
using Periapsis.Sim.Orbit;
using Periapsis.Sim.Vessel;
using Periapsis.Sim.World;

namespace Periapsis.Headless;

/// <summary>
/// Console host: synthetic circular-orbit vessel, advance rails N steps, print summary.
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

        var session = HeadlessSession.CreateDefault();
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
            Periapsis headless session (rails tick, synthetic body)

            Usage:
              dotnet run --project tools/Headless -- [--steps N] [--dt S] [--every K]

            Options:
              --steps N   Number of advance steps (default 100)
              --dt S      Seconds per step (default 1)
              --every K   Print every K steps (default 1)
              -h, --help  This help

            Exit: 0 ok, 1 error, 2 usage
            """);
    }
}

/// <summary>Reusable synthetic world tick for CLI and unit smoke.</summary>
public sealed class HeadlessSession
{
    private readonly World _world;
    private readonly double _mu;
    private readonly double _bodyRadius;

    public HeadlessSession(World world, double mu, double bodyRadius)
    {
        _world = world;
        _mu = mu;
        _bodyRadius = bodyRadius;
    }

    public World World => _world;

    public static HeadlessSession CreateDefault()
    {
        const double mu = 1e14;
        const double R = 6e6;
        const double h = 200_000;
        var body = new BodyRecord(1, mu, 1e12, null, R);
        var positions = new Dictionary<int, Vec3> { [1] = Vec3.Zero };
        var world = new World(new[] { body }, positions, universalTime: 0);
        var el = new OrbitalElements(R + h, 0, 0, 0, 0, 0, 0, 1);
        world.AddVessel(new RailsVessel(1, el, 0, "HeadlessProbe"));
        return new HeadlessSession(world, mu, R);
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
}
