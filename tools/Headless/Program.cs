using System.Globalization;
using Periapsis.Data.Content;
using Periapsis.Data.Craft;
using Periapsis.Data.Parts;
using Periapsis.Data.Physics;
using Periapsis.Sim.Aero;
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Config;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Periapsis.Sim.Orbit;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Resources;
using Periapsis.Sim.Thermal;
using Periapsis.Sim.Time;
using Periapsis.Sim.Vessel;
using Periapsis.Sim.World;

namespace Periapsis.Headless;

/// <summary>
/// Console host: demo content + circular orbit vessel; rails or dual-mode physics + optional burn.
/// </summary>
public static class Program
{
    // Fixed synthetic thruster (not stock) — see content/README.md
    public const string ThrusterPropellant = "LiquidFuel";
    public const double ThrusterIspSeconds = 250;
    public const double ThrusterMassFlowKgPerSec = 0.025;

    /// <summary>
    /// Synthetic aero (not stock drag cubes): Cd · A used with demo body atmosphere.
    /// Small product so low-altitude coasts stay numerically stable at dt≈1 s
    /// (demo µ/R yield ~2.4 km/s circular speeds; stock-like Cd·A would explode RK4).
    /// </summary>
    public const double DemoDragCoefficient = 0.2;
    public const double DemoReferenceArea = 0.001; // m²

    /// <summary>Demo spawn default vessel stage (stage-1 tanks preferred under StagePriority).</summary>
    public const int DemoCurrentStage = 1;

    // Synthetic thermal profile for --thermal (not stock) — high max T so normal coasts stay safe.
    public const double ThermalHeatCapacity = 5e4;      // J/K
    public const double ThermalRadiatingArea = 2.0;     // m²
    public const double ThermalEmissivity = 0.8;
    public const double ThermalMaxTemperature = 5000;   // K
    public const double ThermalInitialTemperature = 300; // K

    public static ThermalProfile DemoThermalProfile { get; } = ThermalProfile.Create(
        ThermalHeatCapacity,
        ThermalRadiatingArea,
        ThermalEmissivity,
        ThermalMaxTemperature);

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
        var noHandoff = false;
        var flowMode = ResourceFlowMode.AllVessel;
        var currentStage = DemoCurrentStage;
        var useAtmosphere = false;
        double? activateStageAt = null;
        var stageDryDrop = 0.0;
        var dvPrograde = 0.0;
        var dvNormal = 0.0;
        var dvRadial = 0.0;
        var dvAt = 0.0;
        double? hohmannToAlt = null;
        double? targetAlt = null;
        var targetPhaseDeg = 0.0;
        var tryDock = false;
        var dockDistance = 1000.0;
        var dockMaxRelSpeed = 50.0;
        string? savePath = null;
        string? loadPath = null;
        var tryUndock = false;
        var undockAt = 0.0;
        var undockFraction = 0.5;
        var undockSep = 10.0;
        var useThermal = false;
        var useAttitude = false;
        var surface = false;
        var warp = TimeWarp.DefaultRate;
        double? decoupleAt = null;
        var decoupleFraction = 0.5;
        var decoupleSep = 10.0;
        int? nearBodyId = null;
        var printStatus = true;
        string? installCli = null;
        var demoOnly = false;
        var printContentRoots = false;
        var clearInstallSettings = false;
        string? settingsPathCli = null;
        (string Url, string Label, Vec3 Velocity, double Mach, double Density)? dragCubeProbe = null;
        var dragBreakdown = false;
        (string CurveSet, double AoaDeg, double Speed, double Mach, double Density, double Area)? liftSurfaceProbe = null;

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
                case "--no-handoff":
                    noHandoff = true;
                    break;
                case "--flow-mode" when i + 1 < args.Length:
                    flowMode = ResourceFlowModeParser.Parse(args[++i], out var warn);
                    if (warn is not null)
                        Console.Error.WriteLine($"warning: {warn}");
                    break;
                case "--stage" when i + 1 < args.Length:
                    currentStage = int.Parse(args[++i]);
                    break;
                case "--atmosphere":
                    useAtmosphere = true;
                    break;
                case "--drag-cube-probe" when i + 5 < args.Length:
                    dragCubeProbe = (
                        Url: args[++i],
                        Label: args[++i],
                        Velocity: ParseVec3(args[++i]),
                        Mach: double.Parse(args[++i], CultureInfo.InvariantCulture),
                        Density: double.Parse(args[++i], CultureInfo.InvariantCulture));
                    break;
                case "--drag-breakdown":
                    dragBreakdown = true;
                    break;
                case "--lift-surface-probe" when i + 6 < args.Length:
                    liftSurfaceProbe = (
                        CurveSet: args[++i],
                        AoaDeg: double.Parse(args[++i], CultureInfo.InvariantCulture),
                        Speed: double.Parse(args[++i], CultureInfo.InvariantCulture),
                        Mach: double.Parse(args[++i], CultureInfo.InvariantCulture),
                        Density: double.Parse(args[++i], CultureInfo.InvariantCulture),
                        Area: double.Parse(args[++i], CultureInfo.InvariantCulture));
                    break;
                case "--activate-stage-at" when i + 1 < args.Length:
                    activateStageAt = double.Parse(args[++i], CultureInfo.InvariantCulture);
                    break;
                case "--stage-dry-drop" when i + 1 < args.Length:
                    stageDryDrop = double.Parse(args[++i], CultureInfo.InvariantCulture);
                    break;
                case "--dv-prograde" when i + 1 < args.Length:
                    dvPrograde = double.Parse(args[++i], CultureInfo.InvariantCulture);
                    break;
                case "--dv-normal" when i + 1 < args.Length:
                    dvNormal = double.Parse(args[++i], CultureInfo.InvariantCulture);
                    break;
                case "--dv-radial" when i + 1 < args.Length:
                    dvRadial = double.Parse(args[++i], CultureInfo.InvariantCulture);
                    break;
                case "--dv-at" when i + 1 < args.Length:
                    dvAt = double.Parse(args[++i], CultureInfo.InvariantCulture);
                    break;
                case "--hohmann-to-alt" when i + 1 < args.Length:
                    hohmannToAlt = double.Parse(args[++i], CultureInfo.InvariantCulture);
                    break;
                case "--target-alt" when i + 1 < args.Length:
                    targetAlt = double.Parse(args[++i], CultureInfo.InvariantCulture);
                    break;
                case "--target-phase-deg" when i + 1 < args.Length:
                    targetPhaseDeg = double.Parse(args[++i], CultureInfo.InvariantCulture);
                    break;
                case "--try-dock":
                    tryDock = true;
                    break;
                case "--dock-distance" when i + 1 < args.Length:
                    dockDistance = double.Parse(args[++i], CultureInfo.InvariantCulture);
                    break;
                case "--dock-max-rel-speed" when i + 1 < args.Length:
                    dockMaxRelSpeed = double.Parse(args[++i], CultureInfo.InvariantCulture);
                    break;
                case "--save" when i + 1 < args.Length:
                    savePath = args[++i];
                    break;
                case "--load" when i + 1 < args.Length:
                    loadPath = args[++i];
                    break;
                case "--try-undock":
                    tryUndock = true;
                    break;
                case "--undock-at" when i + 1 < args.Length:
                    undockAt = double.Parse(args[++i], CultureInfo.InvariantCulture);
                    break;
                case "--undock-fraction" when i + 1 < args.Length:
                    undockFraction = double.Parse(args[++i], CultureInfo.InvariantCulture);
                    break;
                case "--undock-sep" when i + 1 < args.Length:
                    undockSep = double.Parse(args[++i], CultureInfo.InvariantCulture);
                    break;
                case "--thermal":
                    useThermal = true;
                    break;
                case "--attitude":
                    useAttitude = true;
                    break;
                case "--surface":
                    surface = true;
                    break;
                case "--warp" when i + 1 < args.Length:
                    warp = double.Parse(args[++i], CultureInfo.InvariantCulture);
                    break;
                case "--decouple-at" when i + 1 < args.Length:
                    decoupleAt = double.Parse(args[++i], CultureInfo.InvariantCulture);
                    break;
                case "--decouple-fraction" when i + 1 < args.Length:
                    decoupleFraction = double.Parse(args[++i], CultureInfo.InvariantCulture);
                    break;
                case "--decouple-sep" when i + 1 < args.Length:
                    decoupleSep = double.Parse(args[++i], CultureInfo.InvariantCulture);
                    break;
                case "--near-body" when i + 1 < args.Length:
                    nearBodyId = int.Parse(args[++i]);
                    break;
                case "--no-status":
                    printStatus = false;
                    break;
                case "--install" when i + 1 < args.Length:
                    installCli = args[++i];
                    break;
                case "--demo-only":
                    demoOnly = true;
                    break;
                case "--print-content-roots":
                    printContentRoots = true;
                    break;
                case "--clear-install-settings":
                    clearInstallSettings = true;
                    break;
                case "--settings-path" when i + 1 < args.Length:
                    // Test / power-user override; default is %AppData%/Periapsis/content-root.json
                    settingsPathCli = args[++i];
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

        var settingsPath = ContentRootSettingsStore.ResolveSettingsPath(settingsPathCli);

        if (demoOnly && installCli is not null)
        {
            Console.Error.WriteLine(
                "error: --demo-only cannot be combined with --install (omit one).");
            return 2;
        }

        if (clearInstallSettings)
        {
            var cleared = ContentRootSettingsStore.Clear(settingsPath);
            Console.Error.WriteLine(
                cleared
                    ? $"content-root: cleared settings ({settingsPath})"
                    : $"content-root: no settings file to clear ({settingsPath})");
        }

        // Resolve content roots: CLI --install (saved by default) > saved settings > demo-only.
        // --demo-only ignores saved install for this run (does not delete settings unless --clear).
        ContentRootSettings contentSettings;
        if (demoOnly)
        {
            contentSettings = ContentRootSettings.DemoOnly;
        }
        else if (installCli is not null)
        {
            var cliValidation = InstallValidator.Validate(installCli);
            if (!cliValidation.IsValid)
            {
                Console.Error.WriteLine($"error: invalid --install: {cliValidation.Message}");
                return 2;
            }

            contentSettings = ContentRootSettings.WithInstall(cliValidation.InstallRoot!);
            // Save by default so headless / future Unity share the path (ADR-015).
            ContentRootSettingsStore.Save(contentSettings, settingsPath);
            Console.Error.WriteLine($"content-root: saved install path → {settingsPath}");
        }
        else
        {
            contentSettings = ContentRootSettingsStore.Load(settingsPath);
            if (contentSettings.Mode == ContentRootMode.InstallAndDemo)
            {
                var savedValidation = InstallValidator.Validate(contentSettings.InstallPath);
                if (!savedValidation.IsValid)
                {
                    Console.Error.WriteLine(
                        $"error: saved reference install is invalid: {savedValidation.Message}");
                    Console.Error.WriteLine(
                        "hint: pass --demo-only, or --install <path>, or --clear-install-settings");
                    return 2;
                }

                contentSettings = ContentRootSettings.WithInstall(savedValidation.InstallRoot!);
            }
        }

        var contentRoots = ContentRootResolver.Resolve(contentSettings);
        if (printContentRoots)
            Console.Error.WriteLine(contentRoots.FormatSummary());

        if (!contentRoots.IsReady && contentRoots.InstallValidation is { IsValid: false } bad)
        {
            Console.Error.WriteLine($"error: reference install not ready: {bad.Message}");
            return 2;
        }

        // Standalone diagnostics: no vessel/attitude/World needed, just PartDatabase.cfg/Physics.cfg
        // from the same --install root other flags already use. Run and exit before session creation.
        if (dragBreakdown)
            return RunDragBreakdown(contentRoots.InstallRoot, craftPath);

        if (dragCubeProbe is not null || liftSurfaceProbe is not null)
            return RunProbes(contentRoots.InstallRoot, dragCubeProbe, liftSurfaceProbe);

        if (steps < 0 || dt <= 0 || every < 1 || alt < 0 || burnSeconds < 0 || stageDryDrop < 0 || dvAt < 0)
        {
            Console.Error.WriteLine("Invalid steps/dt/every/alt/burn-seconds/stage-dry-drop/dv-at.");
            return 2;
        }

        if (warp < 1.0 || warp > TimeWarp.MaxRate)
        {
            Console.Error.WriteLine(
                $"error: --warp must be in [1, {TimeWarp.MaxRate.ToString(CultureInfo.InvariantCulture)}] (rails free-play only).");
            return 2;
        }

        if (physics && warp != 1.0)
        {
            Console.Error.WriteLine(
                "error: --warp rate ≠ 1 requires rails mode (omit --physics). Physics warp is out of scope.");
            return 2;
        }

        if (hohmannToAlt is double hBad && hBad < 0)
        {
            Console.Error.WriteLine("error: --hohmann-to-alt must be ≥ 0.");
            return 2;
        }

        if (targetAlt is double tBad && tBad < 0)
        {
            Console.Error.WriteLine("error: --target-alt must be ≥ 0.");
            return 2;
        }

        if (dockDistance < 0 || dockMaxRelSpeed < 0)
        {
            Console.Error.WriteLine("error: dock distance / max rel speed must be ≥ 0.");
            return 2;
        }

        if (undockAt < 0 || undockSep < 0 || undockFraction <= 0 || undockFraction >= 1)
        {
            Console.Error.WriteLine("error: invalid undock-at / undock-sep / undock-fraction (fraction in (0,1)).");
            return 2;
        }

        if (decoupleAt is double dAt && dAt < 0)
        {
            Console.Error.WriteLine("error: --decouple-at must be ≥ 0.");
            return 2;
        }

        if (decoupleSep < 0 || decoupleFraction <= 0 || decoupleFraction >= 1)
        {
            Console.Error.WriteLine("error: invalid decouple-sep / decouple-fraction (fraction in (0,1)).");
            return 2;
        }

        if (decoupleAt is not null && physics)
        {
            Console.Error.WriteLine(
                "error: --decouple-at requires rails World session (omit --physics).");
            return 2;
        }

        var hasDv = dvPrograde != 0 || dvNormal != 0 || dvRadial != 0;
        if (hasDv && physics)
        {
            Console.Error.WriteLine(
                "error: impulsive Δv flags require rails mode (omit --physics). Use continuous burn under --physics.");
            return 2;
        }

        if (hohmannToAlt is not null && physics)
        {
            Console.Error.WriteLine(
                "error: --hohmann-to-alt requires rails mode (omit --physics).");
            return 2;
        }

        if (hohmannToAlt is not null && hasDv)
        {
            Console.Error.WriteLine(
                "error: --hohmann-to-alt is mutually exclusive with non-zero --dv-prograde/normal/radial.");
            return 2;
        }

        if (targetAlt is not null && physics)
        {
            Console.Error.WriteLine(
                "error: --target-alt multi-vessel is rails-only (omit --physics).");
            return 2;
        }

        if (useThermal && !physics)
        {
            Console.Error.WriteLine("error: --thermal requires --physics (rails thermal is out of scope).");
            return 2;
        }

        if (useAttitude && !physics)
        {
            Console.Error.WriteLine("error: --attitude requires --physics (rails attitude dynamics is out of scope).");
            return 2;
        }

        if (useAttitude && string.IsNullOrWhiteSpace(contentRoots.InstallRoot))
        {
            Console.Error.WriteLine(
                "error: --attitude requires --install <path> (real Physics.cfg/PartDatabase.cfg supply " +
                "angularDragMultiplier, drag curves, and per-part drag cubes).");
            return 2;
        }

        if (surface && hasDv)
        {
            Console.Error.WriteLine(
                "error: --surface is incompatible with non-zero --dv-prograde/normal/radial (not a circular departure).");
            return 2;
        }

        if (surface && hohmannToAlt is not null)
        {
            Console.Error.WriteLine(
                "error: --surface is incompatible with --hohmann-to-alt (use orbit spawn for Hohmann).");
            return 2;
        }

        if (surface && targetAlt is not null)
        {
            Console.Error.WriteLine(
                "error: --surface is incompatible with --target-alt (orbit multi-vessel only this brief).");
            return 2;
        }

        if (surface && loadPath is not null)
        {
            Console.Error.WriteLine("error: --surface is mutually exclusive with --load.");
            return 2;
        }

        if (loadPath is not null)
        {
            if (physics)
            {
                Console.Error.WriteLine("error: --load is rails-only (omit --physics).");
                return 2;
            }

            if (craftPath is not null)
            {
                Console.Error.WriteLine("error: --load is mutually exclusive with --craft.");
                return 2;
            }

            if (targetAlt is not null)
            {
                Console.Error.WriteLine("error: --load is mutually exclusive with --target-alt.");
                return 2;
            }

            if (useProbe)
            {
                Console.Error.WriteLine("error: --load is mutually exclusive with --probe.");
                return 2;
            }
        }

        var session = HeadlessSession.Create(
            bodiesPath: bodiesPath,
            bodyId: bodyId,
            altitudeAboveSurface: alt,
            craftPath: craftPath,
            partsPath: partsPath,
            resourcesPath: resourcesPath,
            preferDemoCraft: !useProbe && loadPath is null,
            physicsMode: physics,
            burnSeconds: burnSeconds,
            enableHandoff: !noHandoff,
            flowMode: flowMode,
            currentStage: currentStage,
            useAtmosphere: useAtmosphere,
            activateStageAt: activateStageAt,
            stageDryDrop: stageDryDrop,
            dvPrograde: dvPrograde,
            dvNormal: dvNormal,
            dvRadial: dvRadial,
            dvAt: dvAt,
            hohmannToAlt: hohmannToAlt,
            targetAlt: targetAlt,
            targetPhaseDeg: targetPhaseDeg,
            tryDock: tryDock,
            dockDistance: dockDistance,
            dockMaxRelSpeed: dockMaxRelSpeed,
            loadPath: loadPath,
            tryUndock: tryUndock,
            undockAt: undockAt,
            undockFraction: undockFraction,
            undockSep: undockSep,
            useThermal: useThermal,
            surfaceSpawn: surface,
            warpRate: warp,
            decoupleAt: decoupleAt,
            decoupleFraction: decoupleFraction,
            decoupleSep: decoupleSep,
            nearBodyId: nearBodyId,
            useAttitude: useAttitude,
            attitudeInstallRoot: contentRoots.InstallRoot);

        Console.Error.WriteLine($"bodies: {session.BodiesSource}");
        if (session.LoadSource is not null)
            Console.Error.WriteLine($"load: {session.LoadSource} vessels={session.VesselCount}");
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

        if (session.VesselCount >= 2)
        {
            var pName = session.World.Vessels[0].Vessel.Name ?? "primary";
            var tName = session.World.Vessels[1].Vessel.Name ?? "Target";
            Console.Error.WriteLine(
                string.Create(CultureInfo.InvariantCulture,
                    $"vessels: {session.VesselCount} primary={pName} target={tName} phaseDeg={targetPhaseDeg} (mean anomaly offset)"));
            if (tryDock)
            {
                Console.Error.WriteLine(
                    string.Create(CultureInfo.InvariantCulture,
                        $"try-dock: maxDistance={dockDistance} maxRelSpeed={dockMaxRelSpeed}"));
            }
        }

        if (physics)
        {
            var atmTag = session.Atmosphere is not null ? "atmosphere+drag" : "vacuum";
            var thr = session.Thruster;
            var res = thr?.PropellantName ?? ThrusterPropellant;
            var isp = thr?.SpecificImpulseSeconds ?? ThrusterIspSeconds;
            var mDot = thr?.PropellantMassFlowKgPerSec ?? ThrusterMassFlowKgPerSec;
            var src = session.ThrusterFromModule ? "demo.engine" : "fallback";
            Console.Error.WriteLine(
                $"physics: {atmTag} thruster={res} Isp={isp.ToString(CultureInfo.InvariantCulture)} mDot={mDot.ToString(CultureInfo.InvariantCulture)} source={src} burnSeconds={burnSeconds.ToString(CultureInfo.InvariantCulture)} flowMode={flowMode} handoff={!noHandoff}");
            if (session.Atmosphere is not null && !useAttitude)
            {
                Console.Error.WriteLine(
                    $"aero: Cd={DemoDragCoefficient.ToString(CultureInfo.InvariantCulture)} A={DemoReferenceArea.ToString(CultureInfo.InvariantCulture)} (synthetic)");
            }

            if (useAttitude)
            {
                Console.Error.WriteLine(
                    string.Create(CultureInfo.InvariantCulture,
                        $"attitude: enabled parts={session.AttitudePartCount} dragCubeMatched={session.AttitudeDragCubeMatchedCount}/{session.AttitudePartCount} momentOfInertia={session.AttitudeMomentOfInertia:G6} (per-part VesselAeroSampler drag; flat synthetic Cd*A profile not applied — see PoweredPhysics double-counting rule)"));
                var perfMicros = session.MeasureVesselAeroSamplerMicroseconds();
                if (perfMicros is double us)
                {
                    Console.Error.WriteLine(
                        string.Create(CultureInfo.InvariantCulture,
                            $"perf: VesselAeroSampler.Sample avg={us:F3} µs/call over {session.AttitudePartCount} parts (rough check only, not a full optimization pass)"));
                }
            }

            if (useThermal)
            {
                Console.Error.WriteLine(
                    string.Create(CultureInfo.InvariantCulture,
                        $"thermal: C={ThermalHeatCapacity} Arad={ThermalRadiatingArea} eps={ThermalEmissivity} Tmax={ThermalMaxTemperature} T0={ThermalInitialTemperature} (synthetic)"));
            }

            if (surface)
                Console.Error.WriteLine("spawn: surface/pad (radial-out thrust while firing; free-play, not a mission)");

            if (activateStageAt is double at)
            {
                Console.Error.WriteLine(
                    $"activate-stage-at: UT={at.ToString(CultureInfo.InvariantCulture)} dryDrop={stageDryDrop.ToString(CultureInfo.InvariantCulture)}");
            }

            Console.Error.WriteLine("mode: physics");
        }
        else if (surface)
        {
            Console.Error.WriteLine("spawn: surface/pad (rails bookkeeping; free-play, not a mission)");
        }

        if (warp != 1.0)
        {
            Console.Error.WriteLine(
                string.Create(CultureInfo.InvariantCulture,
                    $"warp: rate={warp} (rails free-play; sim dt per step = dt×warp; coarse warp may jump past UT gates)"));
        }

        if (hasDv)
        {
            Console.Error.WriteLine(
                string.Create(CultureInfo.InvariantCulture,
                    $"dv: pending prograde={dvPrograde} normal={dvNormal} radial={dvRadial} at UT>={dvAt} (orbital local P/N/R, m/s)"));
            // Apply at start when dv-at is already reached (default UT=0).
            session.TryApplyImpulsiveDvIfDue();
        }

        if (hohmannToAlt is not null)
            session.ExecuteHohmannToAltitude();

        // Free-play telemetry envelope (stderr); sample lines stay on stdout.
        if (printStatus)
            Console.Error.WriteLine(session.FormatStatusBlock());

        for (var s = 0; s < steps; s++)
        {
            session.Step(dt);
            if ((s + 1) % every == 0 || s == steps - 1)
                Console.WriteLine(session.FormatLine());
        }

        if (tryDock && !session.DockSucceeded)
            Console.Error.WriteLine("dock: not in range");

        if (savePath is not null)
            session.SaveFlightState(savePath);

        if (printStatus)
            Console.Error.WriteLine(session.FormatStatusBlock());

        return 0;
    }

    /// <summary>
    /// Parses a comma-separated 3-component vector CLI token (e.g. "10,0,-2.5"), matching the
    /// comma-separated number style already used by <c>PartDatabase.cfg</c>'s <c>cube =</c> lines.
    /// </summary>
    private static Vec3 ParseVec3(string token)
    {
        var parts = token.Split(',');
        if (parts.Length != 3)
            throw new FormatException($"Expected a 3-component 'x,y,z' vector, got '{token}'.");
        return new Vec3(
            double.Parse(parts[0], CultureInfo.InvariantCulture),
            double.Parse(parts[1], CultureInfo.InvariantCulture),
            double.Parse(parts[2], CultureInfo.InvariantCulture));
    }

    /// <summary>
    /// Runs <c>--drag-breakdown</c> (plan 048 Decision 3): whole-vessel drag area for a craft, per
    /// part and per face, unoccluded and occluded, at Mach 0.5 / 1.05 / 2 and density 0.5 kg/m3 with
    /// the flow along the assembly +Y axis (nose-first). Drag area is independent of speed; the
    /// speed passed is Mach x 340 m/s only to give the sampler a nonzero dynamic pressure.
    /// </summary>
    private static int RunDragBreakdown(string? installRoot, string? craftPath)
    {
        if (string.IsNullOrWhiteSpace(installRoot) || craftPath is null || !File.Exists(craftPath))
        {
            Console.Error.WriteLine("error: --drag-breakdown requires --install <path> and an existing --craft <path>.");
            return 2;
        }

        var physicsConfig = PhysicsConfig.ParseFile(Path.Combine(installRoot, "Physics.cfg"));
        var dragCubes = VesselAeroSampler.ResolveByPartName(
            DragCubeSet.ParseFile(Path.Combine(installRoot, "PartDatabase.cfg")));
        var catalogue = PartCatalogue.FromDirectory(Path.Combine(installRoot, "GameData")).Catalogue;
        var assembly = CraftAssembly.Build(CraftDocument.Parse(File.ReadAllText(craftPath)), catalogue.ByName);
        var occlusion = DragOcclusion.Compute(
            assembly.Parts, catalogue.ByName, dragCubes, VesselAeroSampler.DefaultDragCubeLabel);

        var (fallbacks, cubeParts) = DragCubeLabelChoice.CountFallbacks(dragCubes, VesselAeroSampler.DefaultDragCubeLabel);
        var noDefault = dragCubes.Values.Count(c => !c.ByLabel.ContainsKey(VesselAeroSampler.DefaultDragCubeLabel));
        Console.WriteLine($"drag-cube labels: {noDefault} of {cubeParts} part entries have no " +
                          $"'{VesselAeroSampler.DefaultDragCubeLabel}' cube; {fallbacks} of {cubeParts} fall back to their first label");

        const double density = 0.5;
        var flowAssembly = new Vec3(0, 1, 0);
        var ci = CultureInfo.InvariantCulture;
        Console.WriteLine($"drag-breakdown: craft={Path.GetFileName(craftPath)} parts={assembly.Parts.Count} " +
                          string.Create(ci, $"density={density:G4} flow=assembly +Y (nose-first)"));

        foreach (var mach in new[] { 0.5, 1.05, 2.0 })
        {
            var speed = mach * 340.0;
            double totalOpen = 0, totalOccluded = 0;
            Console.WriteLine(string.Create(ci, $"mach {mach:G4}:"));
            foreach (var part in assembly.Parts)
            {
                if (!occlusion.CubeLabels.TryGetValue(part.PartInstanceId, out var label)
                    || !dragCubes.TryGetValue(part.PartName, out var partCubes))
                {
                    Console.WriteLine($"  {part.PartInstanceId,-32} (no drag cube)");
                    continue;
                }
                var cube = partCubes.ByLabel[label];
                occlusion.FaceAreaReductions.TryGetValue(part.PartInstanceId, out var reductions);
                var vPart = part.LocalPose.Rotation.Inverse.Rotate(flowAssembly);
                var open = DragCubeSampler.Sample(cube, vPart, speed, mach, density, physicsConfig).DragArea;
                var occluded = DragCubeSampler.Sample(cube, vPart, speed, mach, density, physicsConfig, reductions).DragArea;
                totalOpen += open;
                totalOccluded += occluded;
                Console.WriteLine(string.Create(ci,
                    $"  {part.PartInstanceId,-32} label={label,-10} CdA open={open,8:F4} m2  occluded={occluded,8:F4} m2"));

                // Per face: isolate face f by reducing every other face to nothing.
                for (var f = 0; f < 6; f++)
                {
                    var only = new double[6];
                    for (var k = 0; k < 6; k++)
                        only[k] = k == f ? 0 : double.MaxValue;
                    var faceOpen = DragCubeSampler.Sample(cube, vPart, speed, mach, density, physicsConfig, only).DragArea;
                    only[f] = reductions is null ? 0 : reductions[f];
                    var faceOccluded = DragCubeSampler.Sample(cube, vPart, speed, mach, density, physicsConfig, only).DragArea;
                    Console.WriteLine(string.Create(ci,
                        $"      face {f}: area={cube.Faces[f].Area,7:F4} reduction={only[f],7:F4} " +
                        $"CdA open={faceOpen,8:F4} occluded={faceOccluded,8:F4}"));
                }
            }
            Console.WriteLine(string.Create(ci, $"  TOTAL CdA open={totalOpen:F4} m2  occluded={totalOccluded:F4} m2"));
        }
        return 0;
    }

    /// <summary>
    /// Runs the <c>--drag-cube-probe</c>/<c>--lift-surface-probe</c> diagnostics: standalone
    /// <see cref="DragCubeSampler"/>/<see cref="LiftingSurfaceSampler"/> evaluations against real
    /// <c>PartDatabase.cfg</c>/<c>Physics.cfg</c> data, given explicit inputs on the command line.
    /// No vessel or attitude is involved — this reads the install and exits.
    /// </summary>
    private static int RunProbes(
        string? installRoot,
        (string Url, string Label, Vec3 Velocity, double Mach, double Density)? dragCubeProbe,
        (string CurveSet, double AoaDeg, double Speed, double Mach, double Density, double Area)? liftSurfaceProbe)
    {
        if (string.IsNullOrWhiteSpace(installRoot))
        {
            Console.Error.WriteLine(
                "error: --drag-cube-probe/--lift-surface-probe require a valid --install <path> " +
                "(reads PartDatabase.cfg/Physics.cfg from the install root).");
            return 2;
        }

        var physicsCfgPath = Path.Combine(installRoot, "Physics.cfg");
        if (!File.Exists(physicsCfgPath))
        {
            Console.Error.WriteLine($"error: Physics.cfg not found at {physicsCfgPath}.");
            return 2;
        }

        PhysicsConfig physicsConfig;
        try
        {
            physicsConfig = PhysicsConfig.ParseFile(physicsCfgPath);
        }
        catch (InvalidOperationException ex)
        {
            Console.Error.WriteLine($"error: {ex.Message}");
            return 2;
        }

        if (dragCubeProbe is { } dc)
        {
            var partDbPath = Path.Combine(installRoot, "PartDatabase.cfg");
            if (!File.Exists(partDbPath))
            {
                Console.Error.WriteLine($"error: PartDatabase.cfg not found at {partDbPath}.");
                return 2;
            }

            var dragCubes = DragCubeSet.ParseFile(partDbPath);
            if (!dragCubes.ByUrl.TryGetValue(dc.Url, out var partCubes))
            {
                Console.Error.WriteLine($"error: no part with url '{dc.Url}' in {partDbPath}.");
                return 2;
            }

            if (!partCubes.ByLabel.TryGetValue(dc.Label, out var cube))
            {
                Console.Error.WriteLine(
                    $"error: part '{dc.Url}' has no drag cube labelled '{dc.Label}' " +
                    $"(available: {string.Join(", ", partCubes.ByLabel.Keys)}).");
                return 2;
            }

            // The velocity token's magnitude doubles as speed (§1.5's dynamic-pressure need) so this
            // probe needs only the 3 values docs/09 §1.5 lists (direction, mach, density) plus the flag
            // itself — DragCubeSampler.Sample separately requires speed because mach alone cannot supply
            // |v| without a local speed of sound this diagnostic has no atmosphere to derive.
            var speed = dc.Velocity.Magnitude;
            var sample = DragCubeSampler.Sample(cube, dc.Velocity, speed, dc.Mach, dc.Density, physicsConfig);

            Console.WriteLine(
                $"drag-cube-probe: url={dc.Url} label={dc.Label} " +
                string.Create(CultureInfo.InvariantCulture,
                    $"v=({dc.Velocity.X:G6},{dc.Velocity.Y:G6},{dc.Velocity.Z:G6}) speed={speed:G6} " +
                    $"mach={dc.Mach:G6} density={dc.Density:G6}"));
            Console.WriteLine(
                string.Create(CultureInfo.InvariantCulture,
                    $"  force=({sample.Force.X:G6},{sample.Force.Y:G6},{sample.Force.Z:G6}) N  " +
                    $"torque=({sample.Torque.X:G6},{sample.Torque.Y:G6},{sample.Torque.Z:G6}) N·m"));
            Console.WriteLine(
                string.Create(CultureInfo.InvariantCulture,
                    $"  dragArea={sample.DragArea:G6} m²  dynamicPressure={sample.DynamicPressure:G6} Pa"));
        }

        if (liftSurfaceProbe is { } ls)
        {
            if (!physicsConfig.LiftingSurfaceCurves.TryGetValue(ls.CurveSet, out var curveSet))
            {
                Console.Error.WriteLine(
                    $"error: no LIFTING_SURFACE_CURVES set named '{ls.CurveSet}' " +
                    $"(available: {string.Join(", ", physicsConfig.LiftingSurfaceCurves.Keys)}).");
                return 2;
            }

            var aoaRadians = ls.AoaDeg * System.Math.PI / 180.0;
            var sample = LiftingSurfaceSampler.Sample(
                curveSet!, aoaRadians, ls.Speed, ls.Mach, ls.Density, ls.Area, physicsConfig);

            Console.WriteLine(
                string.Create(CultureInfo.InvariantCulture,
                    $"lift-surface-probe: curveSet={ls.CurveSet} aoaDeg={ls.AoaDeg:G6} speed={ls.Speed:G6} " +
                    $"mach={ls.Mach:G6} density={ls.Density:G6} area={ls.Area:G6}"));
            Console.WriteLine(
                string.Create(CultureInfo.InvariantCulture,
                    $"  lift={sample.Lift:G6} N  inducedDrag={sample.InducedDrag:G6} N  " +
                    $"Cl={sample.LiftCoefficient:G6} Cd={sample.DragCoefficient:G6} " +
                    $"dynamicPressure={sample.DynamicPressure:G6} Pa"));
        }

        return 0;
    }

    private static void PrintHelp()
    {
        Console.WriteLine("""
            Periapsis headless session (rails or dual-mode physics; demo content)

            Usage:
              dotnet run --project tools/Headless -- [options]

            Options:
              --steps N         Advance steps (default 100)
              --dt S            Seconds per step (default 1)
              --every K         Print every K steps (default 1)
              --bodies PATH     BODY catalogue cfg (default: content/solar-system.cfg)
              --body ID         Dominant body id (default 2)
              --alt M           Altitude above surface, m (default 200000)
              --craft PATH      .craft file (optional)
              --parts PATH      PART catalogue cfg (optional)
              --resources PATH  RESOURCE_DEFINITION cfg (optional)
              --probe           Force hardcoded probe vessel (no craft)
              --physics         Dual-mode: PoweredPhysics then rails handoff
              --burn-seconds N  Fire thruster for first N sim seconds (default 0)
              --no-handoff      Stay in physics for the whole run (no rails return)
              --atmosphere      Enable atm + synthetic drag (stock atmosphere for Kerbin/Eve/Duna/Jool/
                                Laythe when --bodies came from StockBodyConfigGenerator; else the body
                                must define the synthetic atmRho0/atmScaleHeight/atmTop triple)
              --drag-breakdown  Whole-vessel drag area of --craft per part/face, unoccluded vs
                                occluded (plan 048), Mach 0.5/1.05/2, density 0.5. Needs --install.
              --drag-cube-probe URL LABEL VX,VY,VZ MACH DENSITY
                                Standalone diagnostic: print DragCubeSampler force/torque for one
                                PartDatabase.cfg cube (no vessel/attitude). VX,VY,VZ is the velocity in
                                the part frame (comma-separated, no spaces); its magnitude also supplies
                                speed. Requires --install <path> (reads PartDatabase.cfg/Physics.cfg
                                from the install root); exits immediately after printing.
              --lift-surface-probe CURVESET AOA_DEG SPEED MACH DENSITY AREA
                                Standalone diagnostic: print LiftingSurfaceSampler lift/induced-drag for
                                one Physics.cfg LIFTING_SURFACE_CURVES set (Default/BodyLift/
                                CapsuleBottom/SpeedBrake). AOA_DEG is signed, degrees. Requires
                                --install <path>; exits immediately after printing.
              --flow-mode MODE  AllVessel (default) | StagePriority | NoFlow | STAGE_PRIORITY_FLOW
              --stage N         Vessel CurrentStage at spawn (default 1 for demo)
              --activate-stage-at UT  Once when UT >= value, Staging.ActivateStage (after step)
              --stage-dry-drop KG     Dry mass dropped on activate (default 0)
              --dv-prograde M/S   Impulsive Δv along prograde (rails only; default 0)
              --dv-normal M/S     Impulsive Δv along orbit normal (default 0)
              --dv-radial M/S     Impulsive Δv along radial-out (default 0)
              --dv-at UT          Apply impulsive Δv once when UT >= value (default 0)
              --hohmann-to-alt M  Circular→circular Hohmann to altitude (m, rails only)
              --target-alt M      Spawn second circular vessel (Target) at altitude (rails only)
              --target-phase-deg D  Target mean anomaly offset vs primary (deg, default 0)
              --try-dock          Attempt World.TryDock after each rails step
              --dock-distance M   Max dock distance (default 1000 m)
              --dock-max-rel-speed M/S  Max relative speed (default 50)
              --save PATH         Write partial FLIGHTSTATE after run (creates parent dirs)
              --load PATH         Resume from partial FLIGHTSTATE (rails; needs --bodies/demo)
              --try-undock        Enable bookkeeping undock (World.Undock) after prior dock
              --undock-at UT      Undock once when UT >= value (default 0)
              --undock-fraction F Mass fraction to new vessel (default 0.5, in (0,1))
              --undock-sep M      Radial separation of undocked vessel (default 10 m)
              --thermal           Synthetic thermal on --physics path (temp= on sample lines)
              --attitude          Real per-part attitude dynamics (docs/plans/020): CoM torque from
                                  VesselAeroSampler's drag cubes, moment of inertia from the loaded
                                  craft, zero commanded control torque. Requires --physics and --install
                                  <path> (needs real Physics.cfg/PartDatabase.cfg); disables the flat
                                  synthetic Cd*A aero path for this vessel (mutually exclusive — see
                                  PoweredPhysics's double-counting remarks). Adds fwd=/omega= to sample
                                  lines and prints a one-off VesselAeroSampler.Sample perf number.
              --surface           Free-play pad spawn (R+2 m, v≈0); ignores --alt for radius
              --warp RATE         Rails free-play time warp: sim Δt = dt×RATE (default 1; ≥1, ≤1e6)
              --decouple-at UT    Free-play split primary into debris vessel (no prior dock; rails)
              --decouple-fraction F  Mass fraction to new vessel (default 0.5)
              --decouple-sep M    Radial separation metres (default 10)
              --near-body ID      Free-play place primary on circular orbit about body ID (e.g. 3 moon)
              --no-status         Suppress start/end status telemetry blocks (default: print)
              --install PATH      Reference install root (must contain GameData); validates; saves to user settings
              --demo-only         Ignore saved install for this run (demo content only)
              --print-content-roots  stderr: demo/install paths + validation
              --clear-install-settings  Delete saved install path from user settings
              --settings-path PATH  Override settings file (default: %AppData%/Periapsis/content-root.json)
              -h, --help

            Content roots: demo content/ works with no install. Install is read-only (no copy/extract).
            --install validates structure (GameData present) and saves path by default for later runs.
            Env PERIAPSIS_CONTENT_ROOT_SETTINGS also overrides the settings file path.
            Save/load: partial FLIGHTSTATE only (not stock career .sfs). Bodies from catalogue.
            Multi-body free-play: full demo hierarchy with static centres (root/planet/moon); --body 3 for moon LEO.
            --near-body 3: free-play SOI placement about moon (not a mission).
            Status blocks (stderr): free-play telemetry only — no objectives/missions.
            --load exclusive with --craft / --probe / --target-alt / --physics.
            --surface free-play only (not a mission); incompatible with --dv-*, --hohmann-to-alt, --target-alt, --load.
            Surface physics burn aims radial-out (“up”). Default without --surface: circular orbit at --alt.
            --warp is rails-only free-play control (not a mission timer); rate ≠ 1 with --physics errors.
            UT gates (dv-at, undock-at, …) use sim UT — large warp may cross them in one step.
            --thermal requires --physics. Profile: C=5e4 J/K, Arad=2 m², eps=0.8, Tmax=5000 K, T0=300 K.
            Dock then undock: try-dock each step, then undock-at (bookkeeping, not decoupler impulse).
            SOI: stderr "soi: UT=… body=A -> body=B" when primary dominant body changes.
            Overheat: stderr once "thermal: failed T=… max=…" (sticky; does not crash).
            Thruster (physics): from MODULE name=demo.engine when present; else fallback LiquidFuel/Isp=250/mDot=0.02.
            Impulsive Δv: rails-only orbital local frame (P/N/R), m/s; incompatible with --physics.
            Hohmann: rails-only; exclusive with non-zero --dv-*; near-circular departure (e≤1e-6).
            Multi-vessel: --target-alt rails-only; burns (Δv/Hohmann) affect primary only.
            Sample lines include range/relSpeed/phaseDeg when a target exists.
            Aero (with --atmosphere): Cd=0.2, A=0.001 m² synthetic (stable at demo speeds).
            Mode transitions print on stderr: "mode: physics" then "mode: rails".
            Stage activate prints: "stage: A -> B tanks=N".
            Impulsive burn prints: "dv: applied …" then orbit snapshot (SMA, e, situation).
            Hohmann prints: "hohmann: r1=… r2=… dv1=… dv2=… dt=…" then orbit snapshot.
            Dock success prints once: "dock: ok".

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
    private readonly IReadOnlyList<BodyRecord> _bodies;
    private readonly IReadOnlyDictionary<int, Vec3> _bodyPositions;
    private readonly bool _physicsMode;
    private readonly bool _enableHandoff;
    private readonly ResourceFlowMode _flowMode;
    private readonly AtmosphereSource? _atmosphere;
    private readonly AeroProfile? _aeroProfile;
    private readonly double? _activateStageAt;
    private readonly double _stageDryDrop;
    private readonly double _dvPrograde;
    private readonly double _dvNormal;
    private readonly double _dvRadial;
    private readonly double _dvAt;
    private readonly double? _hohmannToAlt;
    private readonly bool _tryDock;
    private readonly double _dockDistance;
    private readonly double _dockMaxRelSpeed;
    private readonly bool _tryUndock;
    private readonly double _undockAt;
    private readonly double _undockFraction;
    private readonly double _undockSep;
    private FlightSession? _flight;
    private ResourceInventory? _inventory;
    private SimpleThruster? _thruster;
    private double _burnSecondsRemaining;
    private string? _vesselName;
    private FlightMode? _lastAnnouncedMode;
    private bool _stageActivated;
    private bool _dvApplied;
    private bool _hohmannExecuted;
    private bool _dockSucceeded;
    private bool _undockSucceeded;
    private bool _undockSkippedWarned;
    private int? _lastPrimaryBodyId;
    private readonly bool _useThermal;
    private readonly ThermalProfile _thermalProfile;
    private ThermalState? _thermal;
    private bool _thermalFailPrinted;
    private readonly bool _surfaceSpawn;
    private readonly double _warpRate;
    private readonly double? _decoupleAt;
    private readonly double _decoupleFraction;
    private readonly double _decoupleSep;
    private bool _decoupleSucceeded;
    private readonly bool _attitudeEnabled;
    private AttitudeState? _attitude;
    private readonly IReadOnlyList<CraftAssemblyPart>? _bodyFrameParts;
    private readonly VesselDragOcclusion? _dragOcclusion;
    private readonly IReadOnlyDictionary<string, PartDragCubes>? _dragCubesByPartName;
    private readonly PhysicsConfig? _vesselPhysicsConfig;
    private readonly double? _momentOfInertia;

    public HeadlessSession(
        World world,
        double mu,
        double bodyRadius,
        IReadOnlyList<BodyRecord> bodies,
        IReadOnlyDictionary<int, Vec3> bodyPositions,
        string bodiesSource,
        string? craftSource = null,
        string? resourcesSource = null,
        double? mass = null,
        double? dryMass = null,
        bool physicsMode = false,
        bool enableHandoff = true,
        ResourceFlowMode flowMode = ResourceFlowMode.AllVessel,
        FlightSession? flight = null,
        ResourceInventory? inventory = null,
        SimpleThruster? thruster = null,
        double burnSeconds = 0,
        string? vesselName = null,
        AtmosphereSource? atmosphere = null,
        AeroProfile? aeroProfile = null,
        double? activateStageAt = null,
        double stageDryDrop = 0,
        bool thrusterFromModule = false,
        double dvPrograde = 0,
        double dvNormal = 0,
        double dvRadial = 0,
        double dvAt = 0,
        double? hohmannToAlt = null,
        bool tryDock = false,
        double dockDistance = 1000,
        double dockMaxRelSpeed = 50,
        bool tryUndock = false,
        double undockAt = 0,
        double undockFraction = 0.5,
        double undockSep = 10,
        bool useThermal = false,
        bool surfaceSpawn = false,
        double warpRate = 1,
        double? decoupleAt = null,
        double decoupleFraction = 0.5,
        double decoupleSep = 10,
        AttitudeState? attitude = null,
        IReadOnlyList<CraftAssemblyPart>? bodyFrameParts = null,
        IReadOnlyDictionary<string, PartDragCubes>? dragCubesByPartName = null,
        PhysicsConfig? vesselPhysicsConfig = null,
        double? momentOfInertia = null,
        VesselDragOcclusion? dragOcclusion = null)
    {
        _world = world;
        _dragOcclusion = dragOcclusion;
        _mu = mu;
        _bodyRadius = bodyRadius;
        _bodies = bodies;
        _bodyPositions = bodyPositions;
        BodiesSource = bodiesSource;
        CraftSource = craftSource;
        ResourcesSource = resourcesSource;
        Mass = mass;
        DryMass = dryMass;
        _physicsMode = physicsMode;
        _enableHandoff = enableHandoff;
        _flowMode = flowMode;
        _flight = flight;
        _inventory = inventory;
        _thruster = thruster;
        _burnSecondsRemaining = burnSeconds;
        _vesselName = vesselName;
        _lastAnnouncedMode = flight?.Mode;
        _atmosphere = atmosphere;
        _aeroProfile = aeroProfile;
        _activateStageAt = activateStageAt;
        _stageDryDrop = stageDryDrop;
        ThrusterFromModule = thrusterFromModule;
        _dvPrograde = dvPrograde;
        _dvNormal = dvNormal;
        _dvRadial = dvRadial;
        _dvAt = dvAt;
        _hohmannToAlt = hohmannToAlt;
        _tryDock = tryDock;
        _dockDistance = dockDistance;
        _dockMaxRelSpeed = dockMaxRelSpeed;
        _tryUndock = tryUndock;
        _undockAt = undockAt;
        _undockFraction = undockFraction;
        _undockSep = undockSep;
        _useThermal = useThermal;
        _thermalProfile = Program.DemoThermalProfile;
        _surfaceSpawn = surfaceSpawn;
        TimeWarp.ValidateRate(warpRate);
        _warpRate = warpRate;
        _decoupleAt = decoupleAt;
        _decoupleFraction = decoupleFraction;
        _decoupleSep = decoupleSep;
        _bodyFrameParts = bodyFrameParts;
        _dragCubesByPartName = dragCubesByPartName;
        _vesselPhysicsConfig = vesselPhysicsConfig;
        _momentOfInertia = momentOfInertia;
        _attitudeEnabled = attitude is not null && bodyFrameParts is not null
            && dragCubesByPartName is not null && vesselPhysicsConfig is not null && momentOfInertia is not null;
        _attitude = attitude;
        if (useThermal)
            _thermal = ThermalState.Create(Program.ThermalInitialTemperature);
        if (world.Vessels.Count > 0)
            _lastPrimaryBodyId = world.Vessels[0].Vessel.DominantBodyId;
    }

    public World World => _world;
    public string BodiesSource { get; }
    public string? CraftSource { get; }
    public string? ResourcesSource { get; }
    public string? LoadSource { get; private set; }
    public double? Mass { get; private set; }
    public double? DryMass { get; }
    public ResourceInventory? Inventory => _inventory;
    public FlightSession? Flight => _flight;
    public FlightMode? Mode => _physicsMode ? _flight?.Mode : FlightMode.Rails;
    public ResourceFlowMode FlowMode => _flowMode;
    public AtmosphereSource? Atmosphere => _atmosphere;
    public AeroProfile? Aero => _aeroProfile;
    public SimpleThruster? Thruster => _thruster;
    public bool ThrusterFromModule { get; }
    public bool StageActivated => _stageActivated;
    public bool ImpulsiveDvApplied => _dvApplied;
    public bool HohmannExecuted => _hohmannExecuted;
    public bool DockSucceeded => _dockSucceeded;
    public bool UndockSucceeded => _undockSucceeded;
    public ThermalState? Thermal => _thermal;
    public bool ThermalEnabled => _useThermal;
    public bool SurfaceSpawn => _surfaceSpawn;
    public double WarpRate => _warpRate;
    public bool DecoupleSucceeded => _decoupleSucceeded;
    /// <summary>Current rotational state (docs/plans/020) when <c>--attitude</c> is enabled; else null.</summary>
    public AttitudeState? Attitude => _attitude;
    public bool AttitudeEnabled => _attitudeEnabled;
    public int? AttitudePartCount => _bodyFrameParts?.Count;
    public double? AttitudeMomentOfInertia => _momentOfInertia;

    /// <summary>
    /// How many of this vessel's parts actually resolved a drag cube via
    /// <see cref="VesselAeroSampler.ResolveByPartName"/>'s join — the project's denominator
    /// discipline applied to <c>--attitude</c>: a silent zero-match join would make every part
    /// contribute no torque without erroring, which would look like "it ran fine" while testing
    /// nothing (docs/plans/020-vessel-attitude-dynamics-task.md Block 3's flagged risk).
    /// </summary>
    public int? AttitudeDragCubeMatchedCount
    {
        get
        {
            if (_bodyFrameParts is null || _dragCubesByPartName is null)
                return null;

            var matched = 0;
            foreach (var p in _bodyFrameParts)
            {
                if (_dragCubesByPartName.ContainsKey(p.PartName))
                    matched++;
            }

            return matched;
        }
    }

    /// <summary>
    /// Rough perf check (docs/plans/020-vessel-attitude-dynamics-task.md Block 5): times
    /// <paramref name="iterations"/> back-to-back <see cref="VesselAeroSampler.Sample"/> calls over
    /// this session's own loaded craft (its real part count and drag-cube join) and returns the
    /// average wall-clock cost per call in microseconds — not a full optimization pass, just a check
    /// that the per-step cost isn't pathological at a realistic part count. Returns null when
    /// <c>--attitude</c> was not enabled (nothing to measure).
    /// </summary>
    public double? MeasureVesselAeroSamplerMicroseconds(int iterations = 2000)
    {
        if (!_attitudeEnabled || _bodyFrameParts is null || _dragCubesByPartName is null || _vesselPhysicsConfig is null)
            return null;

        // Arbitrary but nonzero/non-degenerate body-frame velocity — Sample's cost does not depend
        // on the specific numbers, only on part count and the shape of the per-part join/lookup.
        var velocity = new Vec3(0, 0, -1000.0);
        const double mach = 0.3;
        const double density = 1.0;

        // One untimed warm-up call so JIT/tiering doesn't pollute the measured loop.
        VesselAeroSampler.Sample(
            Quat.Identity, velocity, mach, density, _bodyFrameParts, _dragCubesByPartName, _vesselPhysicsConfig,
            dragOcclusion: _dragOcclusion);

        var sw = System.Diagnostics.Stopwatch.StartNew();
        for (var i = 0; i < iterations; i++)
        {
            VesselAeroSampler.Sample(
                Quat.Identity, velocity, mach, density, _bodyFrameParts, _dragCubesByPartName, _vesselPhysicsConfig,
            dragOcclusion: _dragOcclusion);
        }
        sw.Stop();

        return sw.Elapsed.TotalMilliseconds * 1000.0 / iterations;
    }

    public int VesselCount => _world.Vessels.Count;
    public int? PrimaryBodyId =>
        _world.Vessels.Count > 0 ? _world.Vessels[0].Vessel.DominantBodyId : null;
    public bool HasPendingImpulsiveDv =>
        !_dvApplied && (_dvPrograde != 0 || _dvNormal != 0 || _dvRadial != 0);

    /// <summary>Primary vessel elements (rails world vessel or flight rails after handoff).</summary>
    public OrbitalElements? CurrentElements
    {
        get
        {
            if (_physicsMode && _flight is not null)
            {
                if (_flight.Mode == FlightMode.Rails && _flight.Rails is not null)
                    return _flight.Rails.Elements;
                return null;
            }

            if (_world.Vessels.Count > 0)
                return _world.Vessels[0].Vessel.Elements;
            return null;
        }
    }

    public double CurrentUniversalTime
    {
        get
        {
            if (_physicsMode && _flight is not null)
                return _flight.UniversalTime;
            return _world.UniversalTime;
        }
    }

    /// <summary>
    /// Load demo bodies and spawn either demo craft (if files found / requested) or a probe.
    /// </summary>
    public static HeadlessSession Create(
        string? bodiesPath = null,
        int bodyId = 2,
        string? bodiesConfigText = null,
        double altitudeAboveSurface = 200_000,
        string? craftPath = null,
        string? partsPath = null,
        string? resourcesPath = null,
        bool preferDemoCraft = true,
        bool physicsMode = false,
        double burnSeconds = 0,
        bool enableHandoff = true,
        ResourceFlowMode flowMode = ResourceFlowMode.AllVessel,
        int currentStage = Program.DemoCurrentStage,
        bool useAtmosphere = false,
        double? activateStageAt = null,
        double stageDryDrop = 0,
        double dvPrograde = 0,
        double dvNormal = 0,
        double dvRadial = 0,
        double dvAt = 0,
        double? hohmannToAlt = null,
        double? targetAlt = null,
        double targetPhaseDeg = 0,
        bool tryDock = false,
        double dockDistance = 1000,
        double dockMaxRelSpeed = 50,
        string? loadPath = null,
        bool tryUndock = false,
        double undockAt = 0,
        double undockFraction = 0.5,
        double undockSep = 10,
        bool useThermal = false,
        bool surfaceSpawn = false,
        double warpRate = TimeWarp.DefaultRate,
        double? decoupleAt = null,
        double decoupleFraction = 0.5,
        double decoupleSep = 10,
        int? nearBodyId = null,
        bool useAttitude = false,
        string? attitudeInstallRoot = null)
    {
        if (useThermal && !physicsMode)
            throw new InvalidOperationException("--thermal requires --physics.");
        if (useAttitude && !physicsMode)
            throw new InvalidOperationException("--attitude requires --physics.");
        if (useAttitude && string.IsNullOrWhiteSpace(attitudeInstallRoot))
            throw new InvalidOperationException("--attitude requires a valid install root (real Physics.cfg/PartDatabase.cfg).");
        if (physicsMode && warpRate != 1.0)
            throw new InvalidOperationException(
                "Warp rate ≠ 1 requires rails mode (omit --physics).");
        if (physicsMode && decoupleAt is not null)
            throw new InvalidOperationException(
                "--decouple-at requires rails World session (omit --physics).");
        if (physicsMode && nearBodyId is not null)
            throw new InvalidOperationException(
                "--near-body requires rails free-play (omit --physics).");
        if (decoupleAt is double dAt && dAt < 0)
            throw new ArgumentOutOfRangeException(nameof(decoupleAt), "decouple-at must be ≥ 0.");
        if (decoupleSep < 0 || decoupleFraction <= 0 || decoupleFraction >= 1)
            throw new ArgumentOutOfRangeException(nameof(decoupleFraction), "decouple fraction in (0,1), sep ≥ 0.");
        TimeWarp.ValidateRate(warpRate);
        if (surfaceSpawn && (dvPrograde != 0 || dvNormal != 0 || dvRadial != 0))
            throw new InvalidOperationException(
                "--surface is incompatible with non-zero impulsive Δv flags.");
        if (surfaceSpawn && hohmannToAlt is not null)
            throw new InvalidOperationException(
                "--surface is incompatible with --hohmann-to-alt.");
        if (surfaceSpawn && targetAlt is not null)
            throw new InvalidOperationException(
                "--surface is incompatible with --target-alt.");
        if (surfaceSpawn && loadPath is not null)
            throw new InvalidOperationException(
                "--surface is mutually exclusive with --load.");
        if (physicsMode && (dvPrograde != 0 || dvNormal != 0 || dvRadial != 0))
            throw new InvalidOperationException(
                "Impulsive Δv requires rails mode (omit --physics).");
        if (physicsMode && hohmannToAlt is not null)
            throw new InvalidOperationException(
                "Hohmann transfer requires rails mode (omit --physics).");
        if (physicsMode && targetAlt is not null)
            throw new InvalidOperationException(
                "Multi-vessel --target-alt requires rails mode (omit --physics).");
        if (physicsMode && loadPath is not null)
            throw new InvalidOperationException(
                "--load is rails-only (omit --physics).");
        if (loadPath is not null && craftPath is not null)
            throw new InvalidOperationException("--load is mutually exclusive with --craft.");
        if (loadPath is not null && targetAlt is not null)
            throw new InvalidOperationException("--load is mutually exclusive with --target-alt.");
        if (hohmannToAlt is not null && (dvPrograde != 0 || dvNormal != 0 || dvRadial != 0))
            throw new InvalidOperationException(
                "Hohmann transfer is mutually exclusive with non-zero impulsive Δv flags.");
        if (hohmannToAlt is double h && h < 0)
            throw new ArgumentOutOfRangeException(nameof(hohmannToAlt), "Target altitude must be ≥ 0.");
        if (targetAlt is double ta && ta < 0)
            throw new ArgumentOutOfRangeException(nameof(targetAlt), "Target altitude must be ≥ 0.");
        string bodiesResolved;
        string bodiesText;
        if (!string.IsNullOrWhiteSpace(bodiesConfigText))
        {
            bodiesResolved = "<inline>";
            bodiesText = bodiesConfigText;
        }
        else
        {
            (bodiesResolved, bodiesText) = LoadBodiesText(bodiesPath);
        }
        var cat = BodyCatalogueConfig.Parse(bodiesText);
        if (!cat.Bodies.TryGetValue(bodyId, out var body))
            throw new InvalidOperationException($"Body id {bodyId} not in catalogue ({bodiesResolved}).");

        // Block 6: --atmosphere builds whichever AtmosphereSource the catalogue carries for bodyId — a
        // real StockAtmosphere when the catalogue was generated from the reference install via
        // StockBodyConfigGenerator (Kerbin/Eve/Duna/Jool/Laythe), or the synthetic ExponentialAtmosphere
        // fallback for a hand-authored fixture with atmRho0/atmScaleHeight/atmTop. Either way the aero
        // force applied on this path is still the synthetic flat Cd·A profile (DemoDragCoefficient/
        // DemoReferenceArea) — drag cubes are exercised only via the standalone probe flags below, not
        // wired into the per-step force yet.
        AtmosphereSource? atmosphere = null;
        AeroProfile? aeroProfile = null;
        if (useAtmosphere)
        {
            if (!cat.Atmospheres.TryGetValue(bodyId, out var atm))
            {
                throw new InvalidOperationException(
                    $"--atmosphere requires body id {bodyId} to define an atmosphere: either stock BODY " +
                    "atmosphere keys (from StockBodyConfigGenerator) or the hand-authored atmRho0/" +
                    "atmScaleHeight/atmTop triple (none on catalogue).");
            }

            atmosphere = atm;
            aeroProfile = AeroProfile.Create(Program.DemoDragCoefficient, Program.DemoReferenceArea);
        }

        var R = body.EquatorialRadius ?? 600_000;
        // Full free-play multi-body hierarchy (parent links + static inertial layout).
        var bodies = cat.ToList();
        if (!bodies.Any(b => b.Id == bodyId))
            bodies = bodies.Append(body).ToList();
        var hasEph = bodies.Any(b => b.Ephemeris is not null);
        var positions = hasEph
            ? BodyPropagator.ComputePositions(bodies, universalTime: 0)
            : BodyLayout.DemoLayout(bodies);
        var velocities = hasEph
            ? BodyPropagator.ComputeVelocities(bodies, universalTime: 0)
            : null;

        // --- Resume from partial FLIGHTSTATE (rails vessels only) ---
        if (!string.IsNullOrWhiteSpace(loadPath))
        {
            var fullLoad = Path.GetFullPath(loadPath);
            if (!File.Exists(fullLoad))
                throw new FileNotFoundException($"Load file not found: {fullLoad}");

            var loadedWorld = World.FromFlightSave(File.ReadAllText(fullLoad), bodies, positions, velocities);
            if (loadedWorld.Vessels.Count == 0)
                throw new InvalidOperationException($"No vessels loaded from {fullLoad} (check ORBIT REF vs body catalogue).");

            string? loadVesselName = loadedWorld.Vessels[0].Vessel.Name;
            var loadedSession = new HeadlessSession(
                loadedWorld, body.Mu, R, bodies, positions, bodiesResolved,
                craftSource: null, resourcesSource: null,
                mass: null, dryMass: null, physicsMode: false, enableHandoff: true, flowMode,
                flight: null, inventory: null, thruster: null, burnSeconds: 0,
                vesselName: loadVesselName, atmosphere: null, aeroProfile: null,
                activateStageAt: activateStageAt, stageDryDrop: stageDryDrop,
                thrusterFromModule: false, dvPrograde: dvPrograde, dvNormal: dvNormal,
                dvRadial: dvRadial, dvAt: dvAt, hohmannToAlt: hohmannToAlt,
                tryDock: tryDock, dockDistance: dockDistance, dockMaxRelSpeed: dockMaxRelSpeed,
                tryUndock: tryUndock, undockAt: undockAt, undockFraction: undockFraction,
                undockSep: undockSep, useThermal: false, surfaceSpawn: false, warpRate: warpRate,
                decoupleAt: decoupleAt, decoupleFraction: decoupleFraction, decoupleSep: decoupleSep);
            loadedSession.LoadSource = fullLoad;
            return loadedSession;
        }

        var world = new World(bodies, positions, universalTime: 0, velocities);

        string? craftSource = null;
        string? resourcesSource = null;
        double? mass = null;
        double? dryMass = null;
        ResourceInventory? inventory = null;
        FlightSession? flight = null;
        SimpleThruster? thruster = null;
        string? vesselName = null;
        var thrusterFromModule = false;
        AttitudeState? attitude = null;
        IReadOnlyList<CraftAssemblyPart>? bodyFrameParts = null;
        VesselDragOcclusion? dragOcclusion = null;
        IReadOnlyDictionary<string, PartDragCubes>? dragCubesByPartName = null;
        PhysicsConfig? vesselPhysicsConfig = null;
        double? momentOfInertia = null;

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

        // Block 1 (plan 047): when --craft is given without --parts, load parts and resource
        // densities from the install root (GameData *.cfg files for part definitions + RESOURCE_DEFINITIONs).
        IReadOnlyDictionary<string, double>? installDensities = null;
        PartCatalogue? installCatalogue = null;
        if (craftResolved is not null && partsResolved is null && !string.IsNullOrWhiteSpace(attitudeInstallRoot))
        {
            var gameDataPath = Path.Combine(attitudeInstallRoot, "GameData");
            if (Directory.Exists(gameDataPath))
            {
                var catalogueResult = PartCatalogue.FromDirectory(gameDataPath);
                if (catalogueResult.Catalogue.Parts.Count > 0)
                {
                    // Stock KSP part masses are in tonnes; sim uses kg. Convert.
                    var convertedParts = new List<PartDefinition>(catalogueResult.Catalogue.Parts.Count);
                    foreach (var p in catalogueResult.Catalogue.Parts)
                    {
                        var massKg = p.Mass.HasValue ? p.Mass.Value * 1000.0 : (double?)null;
                        convertedParts.Add(new PartDefinition(p.Name, massKg, p.Title, p.Category, p.AttachRules, p.SourceNode));
                    }
                    installCatalogue = new PartCatalogue(convertedParts);
                    Console.Error.WriteLine($"parts: {installCatalogue.Parts.Count} parts from {gameDataPath} (masses converted t→kg)");
                }

                installDensities = ResourceDefinitionConfig.DensitiesFromDirectory(gameDataPath, tonnesPerUnit: 1000.0);
                Console.Error.WriteLine($"resources: {installDensities.Count} densities from {gameDataPath}");
            }
        }

        IReadOnlyDictionary<string, double>? densities2 = null;
        if (resourcesResolved is not null)
        {
            var defs = ResourceDefinitionConfig.ParseAll(File.ReadAllText(resourcesResolved));
            densities2 = CraftResourceBuilder.DensityMap(defs);
            resourcesSource = resourcesResolved;
        }
        // Prefer explicit --resources densities; fall back to install GameData densities.
        var effectiveDensities = densities2 ?? installDensities;

        if (craftResolved is not null && (partsResolved is not null || installCatalogue is not null))
        {
            var craft = CraftDocument.Parse(File.ReadAllText(craftResolved));
            var parts = partsResolved is not null
                ? PartCatalogue.FromText(File.ReadAllText(partsResolved))
                : installCatalogue!;
            CraftSpawnResult spawn;
            if (surfaceSpawn)
            {
                spawn = CraftSpawn.ToSurface(
                    craft, parts, body, universalTime: 0,
                    padClearanceMetres: CraftSpawn.DefaultPadClearanceMetres,
                    useAssemblyCom: true, resourceDensities: effectiveDensities, currentStage: currentStage);
            }
            else
            {
                spawn = CraftSpawn.ToCircularOrbit(
                    craft, parts, body, altitudeAboveSurface, universalTime: 0,
                    useAssemblyCom: true, resourceDensities: effectiveDensities, currentStage: currentStage);
            }

            craftSource = craftResolved;
            inventory = spawn.Inventory;
            mass = spawn.Inventory.TotalMass;
            dryMass = spawn.DryMass;
            vesselName = spawn.Vessel.Name ?? craft.Ship;

            // Keep wet inventory on World for free-play decouple / dock bookkeeping.
            world.AddVessel(spawn.Vessel, spawn.Inventory);

            if (physicsMode)
            {
                // Try stock engine first (with resource densities for proper mix), then demo.engine
                if (DemoEngineModule.TryCreateStockThruster(craft, parts, effectiveDensities, out var stockThruster))
                {
                    if (surfaceSpawn)
                        stockThruster = new SimpleThruster(
                            stockThruster.PropellantMix, stockThruster.SpecificImpulseSeconds,
                            stockThruster.PropellantMassFlowKgPerSec,
                            fixedInertialDirection: null,
                            aimRadialOut: true,
                            vacuumIspSeconds: stockThruster.VacuumIspSeconds,
                            seaLevelIspSeconds: stockThruster.SeaLevelIspSeconds);
                    thruster = stockThruster;
                    thrusterFromModule = true;
                }
                else if (DemoEngineModule.TryFindFirst(craft, parts, out var engineSpec))
                {
                    thruster = new SimpleThruster(
                        engineSpec.Resource,
                        engineSpec.IspSeconds,
                        engineSpec.MassFlowKgPerSec,
                        aimRadialOut: surfaceSpawn);
                    thrusterFromModule = true;
                }
                else
                {
                    thruster = new SimpleThruster(
                        DemoEngineModule.DefaultResource,
                        DemoEngineModule.DefaultIspSeconds,
                        DemoEngineModule.DefaultMassFlowKgPerSec,
                        aimRadialOut: surfaceSpawn);
                    thrusterFromModule = false;
                    Console.Error.WriteLine(
                        "warning: no MODULE name=demo.engine on craft parts; using fallback thruster constants.");
                }

                if (surfaceSpawn)
                {
                    // Continuous pad state (v=0); do not sample Kepler velocity from rails elements.
                    var phys = CraftSpawn.SurfacePhysicsState(
                        body, universalTime: 0, mass: spawn.Inventory.TotalMass);
                    flight = FlightSession.FromPhysics(phys, HandoffPolicy.Default, vesselName);
                }
                else
                {
                    flight = FlightSession.FromRails(spawn.Vessel, HandoffPolicy.Default)
                        .EnterPhysics(bodies, spawn.Inventory.TotalMass);
                }

                if (useAttitude)
                {
                    var physicsCfgPath = Path.Combine(attitudeInstallRoot!, "Physics.cfg");
                    var partDbPath = Path.Combine(attitudeInstallRoot!, "PartDatabase.cfg");
                    if (!File.Exists(physicsCfgPath))
                        throw new FileNotFoundException($"--attitude requires Physics.cfg at {physicsCfgPath}.");
                    if (!File.Exists(partDbPath))
                        throw new FileNotFoundException($"--attitude requires PartDatabase.cfg at {partDbPath}.");

                    vesselPhysicsConfig = PhysicsConfig.ParseFile(physicsCfgPath);
                    var dragCubeSet = DragCubeSet.ParseFile(partDbPath);
                    dragCubesByPartName = VesselAeroSampler.ResolveByPartName(dragCubeSet);

                    // Assembly-frame CoM rebase (Block 1's rule: must run on raw assembly-frame data),
                    // then AssemblyToBodyPose per part — the same order PhysicsIntegrator.StepWithAttitude's
                    // remarks require of bodyFrameParts (not the reverse).
                    var assembly = CraftAssembly.Build(craft, parts, effectiveDensities);
                    dragOcclusion = DragOcclusion.Compute(
                        assembly.Parts, parts.ByName, dragCubesByPartName, VesselAeroSampler.DefaultDragCubeLabel);
                    momentOfInertia = MomentOfInertia.Compute(assembly.Parts, assembly.CentreOfMass);
                    var comRelative = CraftAssembly.RebaseToCentreOfMass(assembly.Parts, assembly.CentreOfMass);
                    var bodyParts = new List<CraftAssemblyPart>(comRelative.Count);
                    foreach (var p in comRelative)
                        bodyParts.Add(p with { LocalPose = CraftAssembly.AssemblyToBodyPose(p.LocalPose) });
                    bodyFrameParts = bodyParts;

                    // Orient nose toward the spawn velocity (near-zero initial angle of attack) rather
                    // than an arbitrary identity orientation — "up" hint is radial-out.
                    var initialPhys = flight.ActivePhysics!.Value;
                    var forwardHint = initialPhys.Velocity.SqrMagnitude > 0 ? initialPhys.Velocity : Vec3.UnitZ;
                    var upHint = initialPhys.Position.SqrMagnitude > 0 ? initialPhys.Position : Vec3.UnitY;
                    var orientation = FlightControls.LookRotation(forwardHint, upHint);
                    attitude = new AttitudeState(orientation, Vec3.Zero);
                }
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

            if (surfaceSpawn)
            {
                var padR = R + CraftSpawn.DefaultPadClearanceMetres;
                var elPad = new OrbitalElements(padR, 0, 0, 0, 0, 0, 0, bodyId);
                world.AddVessel(new RailsVessel(bodyId, elPad, 0, "HeadlessProbe"));
            }
            else
            {
                var a = R + altitudeAboveSurface;
                var el = new OrbitalElements(a, 0, 0, 0, 0, 0, 0, bodyId);
                world.AddVessel(new RailsVessel(bodyId, el, 0, "HeadlessProbe"));
            }

            vesselName = "HeadlessProbe";
        }

        if (targetAlt is double tAlt)
        {
            if (physicsMode)
                throw new InvalidOperationException(
                    "Multi-vessel --target-alt requires rails mode (omit --physics).");
            var aT = R + tAlt;
            // Mean anomaly offset (radians) = phase for circular orbits (document: mean anomaly).
            var ma = targetPhaseDeg * System.Math.PI / 180.0;
            var elT = new OrbitalElements(aT, 0, 0, 0, 0, MeanAnomaly: ma, Epoch: 0, BodyRefId: bodyId);
            world.AddVessel(new RailsVessel(bodyId, elT, 0, "Target"));
        }

        var session = new HeadlessSession(
            world, body.Mu, R, bodies, positions, bodiesResolved, craftSource, resourcesSource,
            mass, dryMass, physicsMode, enableHandoff, flowMode, flight, inventory, thruster,
            burnSeconds, vesselName, atmosphere, aeroProfile, activateStageAt, stageDryDrop,
            thrusterFromModule, dvPrograde, dvNormal, dvRadial, dvAt, hohmannToAlt,
            tryDock, dockDistance, dockMaxRelSpeed, tryUndock, undockAt, undockFraction, undockSep,
            useThermal, surfaceSpawn, warpRate, decoupleAt, decoupleFraction, decoupleSep,
            attitude, bodyFrameParts, dragCubesByPartName, vesselPhysicsConfig, momentOfInertia, dragOcclusion);

        // Free-play moon SOI placement (after normal spawn about --body).
        if (nearBodyId is int nearId)
            session.PlaceNearBody(nearId, altitudeAboveSurface: System.Math.Max(altitudeAboveSurface, 50_000));

        return session;
    }

    /// <summary>
    /// Free-play: re-place primary on a circular orbit about <paramref name="targetBodyId"/>
    /// (e.g. moon). Reports SOI transition if dominant body changes. Not a mission.
    /// </summary>
    public void PlaceNearBody(int targetBodyId, double altitudeAboveSurface = 50_000)
    {
        if (_physicsMode)
            throw new InvalidOperationException("--near-body requires rails free-play.");
        if (_world.Vessels.Count == 0)
            throw new InvalidOperationException("No vessel to place near body.");
        if (altitudeAboveSurface < 0)
            throw new ArgumentOutOfRangeException(nameof(altitudeAboveSurface));

        BodyRecord? target = null;
        foreach (var b in _bodies)
        {
            if (b.Id == targetBodyId)
            {
                target = b;
                break;
            }
        }

        if (target is null)
            throw new InvalidOperationException($"Body id {targetBodyId} not in catalogue.");
        if (target.Value.EquatorialRadius is not double tR || tR <= 0)
            throw new InvalidOperationException($"Body {targetBodyId} needs EquatorialRadius > 0 for free-play orbit.");

        var a = tR + altitudeAboveSurface;
        if (a >= target.Value.SphereOfInfluenceRadius)
            throw new InvalidOperationException(
                $"Orbit radius {a} is outside body {targetBodyId} SOI ({target.Value.SphereOfInfluenceRadius}).");

        var name = _world.Vessels[0].Vessel.Name;
        var el = new OrbitalElements(a, 0, 0, 0, 0, 0, _world.UniversalTime, targetBodyId);
        var vessel = new RailsVessel(targetBodyId, el, _world.UniversalTime, name);
        _world.ReplaceVessel(0, vessel);
        // FormatLine uses MuOf/RadiusOf for the dominant body.
        ReportSoiIfChanged();
        Console.Error.WriteLine(
            string.Create(CultureInfo.InvariantCulture,
                $"near-body: free-play circular about body={targetBodyId} a={a:G17} alt={altitudeAboveSurface:G17} (not a mission)"));
    }

    private double MuOf(int bodyId)
    {
        foreach (var b in _bodies)
        {
            if (b.Id == bodyId)
                return b.Mu;
        }

        return _mu;
    }

    private double RadiusOf(int bodyId)
    {
        foreach (var b in _bodies)
        {
            if (b.Id == bodyId && b.EquatorialRadius is double r)
                return r;
        }

        return _bodyRadius;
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
            var body = new BodyRecord(1, mu, 1e12, null, R) { Name = "FallbackBody" };
            var bodies = new[] { body };
            var positions = new Dictionary<int, Vec3> { [1] = Vec3.Zero };
            var world = new World(bodies, positions, 0);
            world.AddVessel(new RailsVessel(1, new OrbitalElements(R + h, 0, 0, 0, 0, 0, 0, 1), 0, "HeadlessProbe"));
            return new HeadlessSession(
                world, mu, R, bodies, positions, "(hardcoded fallback)", vesselName: "HeadlessProbe");
        }
    }

    public void Step(double dt)
    {
        if (!_physicsMode)
        {
            // Free-play rails warp: sim time per operator step = dt × warpRate.
            var simDt = TimeWarp.EffectiveDeltaTime(dt, _warpRate);
            var maxStep = System.Math.Max(simDt, 1e-3);
            _world.AdvanceRails(simDt, maxStep);
            // Stage activate after rails step if requested (UT from world).
            TryActivateStage(_world.UniversalTime);
            TryApplyImpulsiveDvIfDue();
            // Dock before undock so undock-at can run on a later UT after capture.
            TryDockIfEnabled();
            TryUndockIfEnabled();
            TryDecoupleIfEnabled();
            ReportSoiIfChanged();
            return;
        }

        if (_flight is null || _inventory is null || _thruster is null)
            throw new InvalidOperationException("Physics session missing flight/inventory/thruster.");

        var remaining = dt;
        while (remaining > 1e-15)
        {
            var fire = _burnSecondsRemaining > 0 && _flight.Mode == FlightMode.Physics;
            var stepDt = remaining;
            if (fire && _burnSecondsRemaining < remaining)
                stepDt = _burnSecondsRemaining;

            var maxStep = System.Math.Max(stepDt, 1e-3);
            if (_flight.Mode == FlightMode.Rails)
            {
                // Already handed off — pure rails advance (no thruster).
                _flight = _flight.Advance(
                    stepDt, maxStep, _bodies, _bodyPositions,
                    extraAcceleration: Vec3.Zero,
                    tryRailsHandoffWhenCoasting: false);
            }
            else if (_attitudeEnabled)
            {
                (_flight, _inventory) = _flight.AdvancePowered(
                    stepDt,
                    maxStep,
                    _bodies,
                    _bodyPositions,
                    _inventory,
                    _thruster,
                    throttle: fire ? 1.0 : 0.0,
                    tryRailsHandoffWhenCoasting: _enableHandoff,
                    atmosphere: _atmosphere,
                    aeroProfile: null, // mutually exclusive with per-part VesselAeroSampler drag
                    flowMode: _flowMode,
                    attitude: _attitude,
                    bodyFrameParts: _bodyFrameParts,
                    dragCubesByPartName: _dragCubesByPartName,
                    vesselPhysics: _vesselPhysicsConfig,
                    momentOfInertia: _momentOfInertia,
                    dragOcclusion: _dragOcclusion);
                _attitude = _flight.Attitude;

                if (fire)
                    _burnSecondsRemaining = System.Math.Max(0, _burnSecondsRemaining - stepDt);

                Mass = _inventory.TotalMass;
                StepThermal(stepDt);
            }
            else
            {
                (_flight, _inventory) = _flight.AdvancePowered(
                    stepDt,
                    maxStep,
                    _bodies,
                    _bodyPositions,
                    _inventory,
                    _thruster,
                    firing: fire,
                    tryRailsHandoffWhenCoasting: _enableHandoff,
                    atmosphere: _atmosphere,
                    aeroProfile: _aeroProfile,
                    flowMode: _flowMode);

                if (fire)
                    _burnSecondsRemaining = System.Math.Max(0, _burnSecondsRemaining - stepDt);

                Mass = _inventory.TotalMass;
                StepThermal(stepDt);
            }

            // After the integration sub-step: fire stage once when UT reaches threshold.
            TryActivateStage(_flight.UniversalTime);
            // Impulsive Δv only on rails branch after handoff.
            if (_flight.Mode == FlightMode.Rails)
                TryApplyImpulsiveDvIfDue();
            ReportSoiIfChanged();
            AnnounceModeIfChanged();
            remaining -= stepDt;
        }
    }

    private void StepThermal(double deltaTime)
    {
        if (!_useThermal || _thermal is null)
            return;
        if (_flight?.Mode != FlightMode.Physics || _flight.ActivePhysics is not PhysicsState phys)
            return;

        _thermal = ThermalModel.Step(
            _thermal.Value,
            _thermalProfile,
            phys.Position,
            phys.Velocity,
            _atmosphere,
            _aeroProfile,
            deltaTime);

        if (_thermal.Value.IsFailed && !_thermalFailPrinted)
        {
            _thermalFailPrinted = true;
            Console.Error.WriteLine(
                string.Create(CultureInfo.InvariantCulture,
                    $"thermal: failed T={_thermal.Value.Temperature:F3} max={_thermalProfile.MaxTemperature:G17}"));
        }
    }

    /// <summary>
    /// Once when UT ≥ <c>--dv-at</c>, apply orbital-local impulsive Δv via
    /// <see cref="RailsPropagator.ApplyImpulsiveDeltaVLocal"/> (rails only).
    /// </summary>
    public void TryApplyImpulsiveDvIfDue()
    {
        if (_dvApplied)
            return;
        if (_dvPrograde == 0 && _dvNormal == 0 && _dvRadial == 0)
            return;

        var ut = CurrentUniversalTime;
        if (ut + 1e-12 < _dvAt)
            return;

        if (_physicsMode)
        {
            if (_flight is null || _flight.Mode != FlightMode.Rails || _flight.Rails is null)
                return; // wait until rails handoff, or never if stuck in physics
            var burned = RailsPropagator.ApplyImpulsiveDeltaVLocal(
                _flight.Rails, _bodies, _bodyPositions, _dvPrograde, _dvNormal, _dvRadial);
            _flight = FlightSession.FromRails(burned, _flight.Policy);
            _dvApplied = true;
            PrintDvApplied(burned, ut);
            return;
        }

        if (_world.Vessels.Count == 0)
            return;

        var vessel = _world.Vessels[0].Vessel;
        var after = RailsPropagator.ApplyImpulsiveDeltaVLocal(
            vessel, _bodies, _bodyPositions, _dvPrograde, _dvNormal, _dvRadial);
        _world.ReplaceVessel(0, after);
        _dvApplied = true;
        PrintDvApplied(after, ut);
    }

    private void PrintDvApplied(RailsVessel vessel, double ut)
    {
        var el = vessel.Elements;
        var sit = OrbitSituationClassifier.Classify(el);
        Console.Error.WriteLine(
            string.Create(CultureInfo.InvariantCulture,
                $"dv: applied prograde={_dvPrograde} normal={_dvNormal} radial={_dvRadial} UT={ut:F3}"));
        Console.Error.WriteLine(
            string.Create(CultureInfo.InvariantCulture,
                $"orbit: UT={ut:F3} sma={el.SemiMajorAxis:F3} e={el.Eccentricity:F6} sit={sit}"));
    }

    /// <summary>
    /// Plan and execute coplanar circular→circular Hohmann to altitude above body surface.
    /// Advances vessel UT through both burns; syncs world clock. Rails only.
    /// </summary>
    public void ExecuteHohmannToAltitude()
    {
        if (_hohmannExecuted)
            return;
        if (_hohmannToAlt is not double targetAlt)
            return;
        if (_physicsMode)
            throw new InvalidOperationException("Hohmann transfer requires rails mode (omit --physics).");
        if (_world.Vessels.Count == 0)
            throw new InvalidOperationException("No vessel for Hohmann transfer.");

        var body = _bodies[0];
        for (var i = 0; i < _bodies.Count; i++)
        {
            if (_bodies[i].Id == _world.Vessels[0].Vessel.DominantBodyId)
            {
                body = _bodies[i];
                break;
            }
        }

        if (body.EquatorialRadius is not double R || R <= 0)
            throw new InvalidOperationException("Hohmann requires body equatorial radius > 0.");

        var r2 = R + targetAlt;
        if (r2 <= 0)
            throw new InvalidOperationException($"Target radius r2={r2} is not positive.");
        if (r2 >= body.SphereOfInfluenceRadius)
            throw new InvalidOperationException(
                $"Target radius r2={r2} is outside SOI ({body.SphereOfInfluenceRadius}).");

        var vessel = _world.Vessels[0].Vessel;
        var (_, _, transfer) = HohmannPlanner.Plan(vessel, _bodies, r2);
        var maxStep = System.Math.Max(1.0, TwoBody.Period(_mu, vessel.Elements.SemiMajorAxis) / 40.0);
        var final = HohmannPlanner.Execute(vessel, _bodies, _bodyPositions, r2, maxStep);

        _world.ReplaceVessel(0, final);
        _world.SetUniversalTime(final.UniversalTime);
        _hohmannExecuted = true;

        Console.Error.WriteLine(
            string.Create(CultureInfo.InvariantCulture,
                $"hohmann: r1={transfer.Radius1:G17} r2={transfer.Radius2:G17} dv1={transfer.DeltaV1Prograde:G17} dv2={transfer.DeltaV2Prograde:G17} dt={transfer.TransferTime:G17}"));
        var el = final.Elements;
        var sit = OrbitSituationClassifier.Classify(el);
        Console.Error.WriteLine(
            string.Create(CultureInfo.InvariantCulture,
                $"orbit: UT={final.UniversalTime:F3} sma={el.SemiMajorAxis:F3} e={el.Eccentricity:F6} sit={sit}"));
    }

    /// <summary>
    /// Once when <paramref name="universalTime"/> ≥ <c>--activate-stage-at</c>, after the step that reaches it.
    /// </summary>
    private void TryActivateStage(double universalTime)
    {
        if (_stageActivated || _activateStageAt is not double at || universalTime + 1e-12 < at)
            return;
        if (_inventory is null)
            return;

        var oldStage = _inventory.CurrentStage;
        var oldTanks = _inventory.Tanks.Count;
        _inventory = Staging.ActivateStage(_inventory, _stageDryDrop);
        _stageActivated = true;
        Mass = _inventory.TotalMass;
        Console.Error.WriteLine(
            string.Create(CultureInfo.InvariantCulture,
                $"stage: {oldStage} -> {_inventory.CurrentStage} tanks={_inventory.Tanks.Count} (was {oldTanks}) UT={universalTime:F3}"));
    }

    private void AnnounceModeIfChanged()
    {
        if (_flight is null)
            return;
        if (_lastAnnouncedMode == _flight.Mode)
            return;
        _lastAnnouncedMode = _flight.Mode;
        var label = _flight.Mode == FlightMode.Rails ? "rails" : "physics";
        Console.Error.WriteLine($"mode: {label}");
    }

    /// <summary>
    /// Free-play session telemetry block (no objectives / scores / mission language).
    /// Stable indented key=value lines for tests and operator glance.
    /// </summary>
    public string FormatStatusBlock()
    {
        var sb = new System.Text.StringBuilder();
        sb.AppendLine("status:");

        var mode = "Rails";
        if (_physicsMode)
        {
            mode = _flight?.Mode == FlightMode.Physics ? "Physics" : "Rails";
        }

        var ut = CurrentUniversalTime;
        sb.Append(CultureInfo.InvariantCulture, $"  ut={ut:F3} vessels={VesselCount} mode={mode} warp={_warpRate:G}");
        sb.AppendLine();

        if (_world.Vessels.Count > 0)
        {
            var v = _world.Vessels[0].Vessel;
            int bodyId;
            StateVector rel;
            double bodyR;
            double muDom;

            if (_physicsMode && _flight?.Mode == FlightMode.Physics && _flight.ActivePhysics is PhysicsState phys)
            {
                bodyId = phys.DominantBodyId;
                rel = phys.RelativeState;
                muDom = MuOf(bodyId);
                bodyR = RadiusOf(bodyId);
            }
            else if (_physicsMode && _flight?.Rails is RailsVessel rails)
            {
                bodyId = rails.DominantBodyId;
                muDom = MuOf(bodyId);
                bodyR = RadiusOf(bodyId);
                rel = rails.RelativeState(muDom);
            }
            else
            {
                bodyId = v.DominantBodyId;
                muDom = MuOf(bodyId);
                bodyR = RadiusOf(bodyId);
                rel = v.RelativeState(muDom);
            }

            var alt = rel.Position.Magnitude - bodyR;
            var sit = _surfaceSpawn && alt < OrbitSituationClassifier.DefaultSurfaceAltitudeThreshold
                && (!_physicsMode || rel.Velocity.Magnitude < OrbitSituationClassifier.DefaultSurfaceSpeedThreshold)
                    ? OrbitSituation.Landed
                    : OrbitSituationClassifier.Classify(muDom, rel, bodyR);

            sb.Append(CultureInfo.InvariantCulture, $"  body={bodyId} sit={sit}");
            sb.AppendLine();

            if (sit == OrbitSituation.Landed || _surfaceSpawn)
            {
                sb.Append(CultureInfo.InvariantCulture,
                    $"  alt={alt:F1} speed={(_surfaceSpawn && !_physicsMode ? 0.0 : rel.Velocity.Magnitude):F3}");
                sb.AppendLine();
            }
            else
            {
                var el = CurrentElements;
                if (el is OrbitalElements o && o.SemiMajorAxis > 0 && o.Eccentricity < 1)
                {
                    sb.Append(CultureInfo.InvariantCulture,
                        $"  sma={o.SemiMajorAxis:F1} e={o.Eccentricity:F6} alt={alt:F1}");
                }
                else
                {
                    sb.Append(CultureInfo.InvariantCulture, $"  sma=n/a e=n/a alt={alt:F1}");
                }

                sb.AppendLine();
            }
        }
        else
        {
            sb.AppendLine("  body=n/a sit=n/a");
            sb.AppendLine("  sma=n/a e=n/a alt=n/a");
        }

        if (Mass is double m)
        {
            double? prop = null;
            if (_inventory is not null && _thruster is not null)
                prop = _inventory.PropellantMass(_thruster.PropellantName);
            else if (_inventory is not null && _inventory.Tanks.Count > 0)
            {
                double sum = 0;
                foreach (var t in _inventory.Tanks)
                    sum += t.ContentsMass;
                prop = sum;
            }

            if (prop is double p)
                sb.Append(CultureInfo.InvariantCulture, $"  mass={m:F6} prop={p:F6}");
            else
                sb.Append(CultureInfo.InvariantCulture, $"  mass={m:F6}");
            sb.AppendLine();
        }
        else
        {
            sb.AppendLine("  mass=n/a");
        }

        if (_thermal is ThermalState th)
            sb.AppendLine(CultureInfo.InvariantCulture, $"  temp={th.Temperature:F2}");

        if (_attitude is AttitudeState att)
        {
            var fwd = att.Orientation.Rotate(Vec3.UnitZ);
            sb.Append(CultureInfo.InvariantCulture,
                $"  fwd=({fwd.X:F4},{fwd.Y:F4},{fwd.Z:F4}) omega={att.AngularVelocity.Magnitude:G6}");
            sb.AppendLine();
        }

        return sb.ToString().TrimEnd();
    }

    public string FormatLine()
    {
        if (_physicsMode && _flight is not null)
        {
            double ut, r, speed;
            string modeTag;
            string sitTag;
            if (_flight.Mode == FlightMode.Physics && _flight.ActivePhysics is PhysicsState phys)
            {
                ut = phys.UniversalTime;
                r = phys.Position.Magnitude;
                speed = phys.Velocity.Magnitude;
                var fire = _burnSecondsRemaining > 0 ? "Burn" : "Coast";
                modeTag = $"Physics/{fire}";
                sitTag = OrbitSituationClassifier.Classify(
                    MuOf(phys.DominantBodyId), phys.RelativeState, RadiusOf(phys.DominantBodyId)).ToString();
            }
            else
            {
                var rails = _flight.Rails!;
                var st = rails.RelativeState(MuOf(rails.DominantBodyId));
                ut = rails.UniversalTime;
                r = st.Position.Magnitude;
                speed = st.Velocity.Magnitude;
                sitTag = OrbitSituationClassifier.Classify(
                    MuOf(rails.DominantBodyId), st, RadiusOf(rails.DominantBodyId)).ToString();
                modeTag = $"Rails sit={sitTag}";
            }

            var altBodyR = _flight.Mode == FlightMode.Physics && _flight.ActivePhysics is PhysicsState p2
                ? RadiusOf(p2.DominantBodyId)
                : (_flight.Rails is not null ? RadiusOf(_flight.Rails.DominantBodyId) : _bodyRadius);
            var alt = r - altBodyR;
            var mass = _inventory?.TotalMass ?? Mass ?? 0;
            var prop = 0.0;
            if (_inventory is not null && _thruster is not null)
                prop = _inventory.PropellantMass(_thruster.PropellantName);
            var tempStr = _thermal is ThermalState th
                ? string.Create(CultureInfo.InvariantCulture, $" temp={th.Temperature:F2}")
                : "";
            // Physics branch already embeds sit in modeTag only for Rails; include sit for physics too.
            var sitExtra = modeTag.StartsWith("Physics", StringComparison.Ordinal)
                ? string.Create(CultureInfo.InvariantCulture, $" sit={sitTag}")
                : "";
            var attitudeStr = FormatAttitudeSuffix();
            return string.Create(CultureInfo.InvariantCulture,
                $"UT={ut:F3} r={r:F1} alt={alt:F1} speed={speed:F3} mass={mass:F6} prop={prop:F4}{tempStr}{sitExtra}{attitudeStr} mode={modeTag} name={_vesselName ?? "?"}");
        }

        if (_world.Vessels.Count == 0)
            return $"UT={_world.UniversalTime:F3} (no vessels)";

        var v = _world.Vessels[0].Vessel;
        var muDom = MuOf(v.DominantBodyId);
        var rBody = RadiusOf(v.DominantBodyId);
        var st0 = v.RelativeState(muDom);
        var rr = st0.Position.Magnitude;
        var aa = rr - rBody;
        // Free-play pad: rails bookkeeping may show circular speed; report Landed when surface spawn.
        var sit0 = _surfaceSpawn && aa < OrbitSituationClassifier.DefaultSurfaceAltitudeThreshold
            ? OrbitSituation.Landed
            : OrbitSituationClassifier.Classify(muDom, st0, rBody);
        // Report near-zero pad speed for surface free-play (physics truth is v=0; rails is bookkeeping).
        var sp = _surfaceSpawn ? 0.0 : st0.Velocity.Magnitude;
        var massStr = Mass is double m
            ? string.Create(CultureInfo.InvariantCulture, $" mass={m:F6}")
            : "";
        var warpStr = _warpRate != 1.0
            ? string.Create(CultureInfo.InvariantCulture, $" warp={_warpRate:G}")
            : "";
        var rel = FormatRelativeSuffix();
        return string.Create(CultureInfo.InvariantCulture,
            $"UT={_world.UniversalTime:F3} r={rr:F1} alt={aa:F1} speed={sp:F3}{massStr}{warpStr} mode=Rails sit={sit0} body={v.DominantBodyId} name={v.Name}{rel}");
    }

    /// <summary>
    /// <c>--attitude</c> telemetry: body-frame forward vector (<c>Orientation.Rotate(+Z)</c>, the
    /// same forward axis <see cref="FlightControls.Forward"/> uses) plus <c>|AngularVelocity|</c>
    /// (rad/s), at the same cadence every other sample-line field already prints at. Empty string
    /// when attitude dynamics are not enabled.
    /// </summary>
    public string FormatAttitudeSuffix()
    {
        if (_attitude is not AttitudeState att)
            return "";

        var fwd = att.Orientation.Rotate(Vec3.UnitZ);
        return string.Create(CultureInfo.InvariantCulture,
            $" fwd=({fwd.X:F4},{fwd.Y:F4},{fwd.Z:F4}) omega={att.AngularVelocity.Magnitude:G6}");
    }

    /// <summary>Distance / rel speed / phase (deg) when a second vessel is present.</summary>
    public string FormatRelativeSuffix()
    {
        if (_world.Vessels.Count < 2)
            return "";
        var metrics = SampleRelativeMetrics();
        if (metrics is null)
            return "";
        var (dist, relSpeed, phaseDeg) = metrics.Value;
        return string.Create(CultureInfo.InvariantCulture,
            $" range={dist:F1} relSpeed={relSpeed:F3} phaseDeg={phaseDeg:F2}");
    }

    /// <summary>
    /// Relative metrics primary→target at world UT (distance m, relSpeed m/s, phase deg).
    /// Phase = true anomaly difference (planar), degrees; positive = target ahead prograde.
    /// </summary>
    public (double Distance, double RelSpeed, double PhaseDeg)? SampleRelativeMetrics()
    {
        if (_world.Vessels.Count < 2)
            return null;
        var a = _world.Vessels[0].Vessel;
        var b = _world.Vessels[1].Vessel;
        if (a.DominantBodyId != b.DominantBodyId)
            return null;
        var muD = MuOf(a.DominantBodyId);
        var sa = a.RelativeState(muD);
        var sb = b.RelativeState(muD);
        var dist = (sb.Position - sa.Position).Magnitude;
        var relSpeed = (sb.Velocity - sa.Velocity).Magnitude;
        var phaseRad = RelativePhase.PhaseAngleFromStates(
            sa.Position, sa.Velocity, sb.Position, sb.Velocity);
        var phaseDeg = phaseRad * 180.0 / System.Math.PI;
        return (dist, relSpeed, phaseDeg);
    }

    public void TryDockIfEnabled()
    {
        if (!_tryDock || _dockSucceeded || _world.Vessels.Count < 2)
            return;
        var result = _world.TryDock(0, 1, _dockDistance, _dockMaxRelSpeed);
        if (result.Success)
        {
            _dockSucceeded = true;
            Console.Error.WriteLine("dock: ok");
            if (_world.Vessels.Count > 0)
                _vesselName = _world.Vessels[0].Vessel.Name ?? _vesselName;
            // Inventory may have merged onto vessel 0 bookkeeping — optional sync
            var inv = _world.Vessels[0].Inventory;
            if (inv is not null)
            {
                _inventory = inv;
                Mass = inv.TotalMass;
            }
        }
    }

    /// <summary>
    /// Bookkeeping undock via <see cref="World.Undock"/> (not a decoupler impulse).
    /// Fires once when UT ≥ <c>--undock-at</c> and a prior dock succeeded this session.
    /// Never-docked / not yet docked → one-time skip warning.
    /// </summary>
    public void TryUndockIfEnabled()
    {
        if (!_tryUndock || _undockSucceeded)
            return;

        var ut = CurrentUniversalTime;
        if (ut + 1e-12 < _undockAt)
            return;

        if (!_dockSucceeded)
        {
            if (!_undockSkippedWarned)
            {
                Console.Error.WriteLine("undock: skipped (no prior dock this session)");
                _undockSkippedWarned = true;
            }

            return;
        }

        if (_world.Vessels.Count < 1)
        {
            if (!_undockSkippedWarned)
            {
                Console.Error.WriteLine("undock: skipped (no vessels)");
                _undockSkippedWarned = true;
            }

            return;
        }

        var result = _world.Undock(0, _undockFraction, _undockSep);
        if (!result.Success)
        {
            if (!_undockSkippedWarned)
            {
                Console.Error.WriteLine($"undock: skipped ({result.Reason})");
                _undockSkippedWarned = true;
            }

            return;
        }

        _undockSucceeded = true;
        if (_world.Vessels.Count > 0)
        {
            var inv = _world.Vessels[0].Inventory;
            if (inv is not null)
            {
                _inventory = inv;
                Mass = inv.TotalMass;
            }
        }

        Console.Error.WriteLine(
            string.Create(CultureInfo.InvariantCulture,
                $"undock: ok newIndex={result.NewVesselIndex} vessels={_world.Vessels.Count} UT={ut:F3}"));
    }

    /// <summary>
    /// Free-play decouple (no prior dock): once when UT ≥ <c>--decouple-at</c>,
    /// <see cref="World.Decouple"/> on primary. Does not call <see cref="Staging.ActivateStage"/>.
    /// Rails World only.
    /// </summary>
    public void TryDecoupleIfEnabled()
    {
        if (_decoupleSucceeded || _decoupleAt is not double at)
            return;
        if (_physicsMode)
            return;

        var ut = CurrentUniversalTime;
        if (ut + 1e-12 < at)
            return;
        if (_world.Vessels.Count < 1)
            return;

        var result = _world.Decouple(0, _decoupleFraction, _decoupleSep);
        if (!result.Success)
        {
            Console.Error.WriteLine($"decouple: failed ({result.Reason})");
            return;
        }

        _decoupleSucceeded = true;
        if (_world.Vessels.Count > 0)
        {
            var inv = _world.Vessels[0].Inventory;
            if (inv is not null)
            {
                _inventory = inv;
                Mass = inv.TotalMass;
            }
        }

        Console.Error.WriteLine(
            string.Create(CultureInfo.InvariantCulture,
                $"decouple: ok newIndex={result.NewVesselIndex} vessels={_world.Vessels.Count} UT={ut:F3}"));
    }

    /// <summary>
    /// When primary dominant body id changes after a rails step, print once:
    /// <c>soi: UT=… body=A -&gt; body=B</c>.
    /// </summary>
    public void ReportSoiIfChanged()
    {
        if (_world.Vessels.Count == 0)
            return;
        var id = _world.Vessels[0].Vessel.DominantBodyId;
        if (_lastPrimaryBodyId is null)
        {
            _lastPrimaryBodyId = id;
            return;
        }

        if (id == _lastPrimaryBodyId)
            return;

        var from = _lastPrimaryBodyId.Value;
        _lastPrimaryBodyId = id;
        Console.Error.WriteLine(
            string.Create(CultureInfo.InvariantCulture,
                $"soi: UT={CurrentUniversalTime:F3} body={from} -> body={id}"));
    }

    /// <summary>Format SOI transition line (for tests / shared style).</summary>
    public static string FormatSoiTransition(double ut, int fromBodyId, int toBodyId) =>
        string.Create(CultureInfo.InvariantCulture, $"soi: UT={ut:F3} body={fromBodyId} -> body={toBodyId}");

    /// <summary>
    /// Write partial FLIGHTSTATE text (UT + VESSEL/ORBIT) via <see cref="World.ToFlightSaveText"/>.
    /// Creates parent directories as needed. Not a stock career save.
    /// </summary>
    public void SaveFlightState(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var full = Path.GetFullPath(path);
        var dir = Path.GetDirectoryName(full);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);

        // Sync world vessel from flight rails if we handed off physics → rails
        if (_physicsMode && _flight is { Mode: FlightMode.Rails, Rails: not null } && _world.Vessels.Count > 0)
        {
            _world.ReplaceVessel(0, _flight.Rails);
            _world.SetUniversalTime(_flight.UniversalTime);
        }

        File.WriteAllText(full, _world.ToFlightSaveText());
        Console.Error.WriteLine(
            string.Create(CultureInfo.InvariantCulture,
                $"save: {full} vessels={_world.Vessels.Count} UT={_world.UniversalTime:G17}"));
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

        foreach (var c in EnumerateContentCandidates("solar-system.cfg"))
        {
            if (File.Exists(c))
                return (c, File.ReadAllText(c));
        }

        throw new FileNotFoundException(
            "No bodies cfg found. Pass --bodies <path> or run from repo root.");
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
        EnumerateContentCandidates("solar-system.cfg");

    /// <summary>
    /// Content file candidates — walk-up from cwd and assembly base directory.
    /// </summary>
    public static IEnumerable<string> EnumerateContentCandidates(string fileName)
    {
        var cwd = Directory.GetCurrentDirectory();
        var baseDir = AppContext.BaseDirectory;

        yield return Path.Combine(cwd, "content", fileName);
        yield return Path.GetFullPath(Path.Combine(baseDir, "content", fileName));
        yield return Path.GetFullPath(Path.Combine(baseDir, "..", "..", "..", "..", "..", "content", fileName));
        yield return Path.GetFullPath(Path.Combine(baseDir, "..", "..", "..", "..", "content", fileName));

        var dir = new DirectoryInfo(cwd);
        while (dir is not null)
        {
            yield return Path.Combine(dir.FullName, "content", fileName);
            dir = dir.Parent;
        }
    }
}
