// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Config;
using Periapsis.Data.Parts;
using Periapsis.Data.Parts.Modules;
using Periapsis.Data.Tests;
using Periapsis.Mod.SCANsat;
using Periapsis.Mod.WBI;
using Periapsis.Sim.Config;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Presentation;
using Xunit.Abstractions;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 1464: <c>WBIHoverController</c>, <c>WBIPropSpinner</c>, <c>AnimatedIntake</c> and <c>SCANresourceDisplay</c> (mods/WBI, mods/AnimatedIntakes, mods/SCANsat; plan 1525 split plan 1464's one file by mod), and the census of the modded copy.
/// </summary>
public class AeronauticsModuleTests
{
    private readonly ITestOutputHelper _out;

    public AeronauticsModuleTests(ITestOutputHelper output) => _out = output;

    private const string SpinnerPartText = """
        PART
        {
            name = test.fan
            title = Test fan
            category = Engine
            mass = 1
            MODULE
            {
                name = WBIPropSpinner
                rotorTransformName = LowerFan
                standardBladesName = Blade001, Blade002
                rotorRPM = -10
                blurredRotorFactor = 4.0
                rotorSpoolTime = 3.0
                rotorRotationAxis = 0,1,0
                blurredRotorName = LowerSpinner
                blurredRotorRPM = -6
                minThrustRotorBlur = 30
            }
            MODULE
            {
                name = AnimatedIntake
                CloseAnimationName = CloseIntake
            }
        }
        """;

    [Fact]
    public void The_four_modules_are_registered_and_leave_the_unsupported_report()
    {
        foreach (var name in new[] { "WBIHoverController", "WBIPropSpinner", "AnimatedIntake", "SCANresourceDisplay" })
            Assert.True(ModuleBehaviourRegistry.TryGet(name, out _), name);
        var catalogue = PartCatalogue.FromText(SpinnerPartText);
        Assert.Empty(catalogue.Modules.UnsupportedOf(catalogue.ByName["test_fan"]));
    }

    [Fact]
    public void A_prop_spinner_reads_its_rotor_blades_axis_and_rates_from_the_config()
    {
        var part = PartCatalogue.FromText(SpinnerPartText).ByName["test_fan"];
        var spec = Assert.Single(ModuleBehaviourRegistry.PropSpinsOf(part));
        Assert.Equal("LowerFan", spec.Rotor);
        Assert.Equal(new[] { "Blade001", "Blade002" }, spec.Blades.ToArray());
        Assert.Equal("LowerSpinner", spec.Blurred);
        Assert.Equal((0.0, 1.0, 0.0), (spec.AxisX, spec.AxisY, spec.AxisZ));
        Assert.Equal(-10.0, spec.RotorRpm, 9);
        Assert.Equal(-6.0, spec.BlurredRpm, 9);
        Assert.Equal(4.0, spec.BlurFactor, 9);
        Assert.Equal(3.0, spec.SpoolSeconds, 9);
        Assert.Equal(0.3, spec.MinThrustBlur, 9); // the config gives a percent
    }

    [Fact]
    public void A_rotor_spools_up_blurs_at_thrust_and_spools_down_when_the_engine_stops()
    {
        var spec = Assert.Single(ModuleBehaviourRegistry.PropSpinsOf(PartCatalogue.FromText(SpinnerPartText).ByName["test_fan"]));
        var state = new PropSpinRules.State(0.0, false, 0.0, 0.0);
        // running at idle thrust: the spool eases toward 1 and the rotor turns at spool * rpm * 60 degrees a second
        state = PropSpinRules.Next(spec, state, running: true, thrust: 0.1, deltaSeconds: 0.5);
        Assert.False(state.IsBlurred);
        Assert.Equal(0.5 / 3.0, state.Spool, 9);
        Assert.Equal((-10.0 * 60.0 * 0.5 * (0.5 / 3.0)) % 360.0, state.Angle, 9);
        // at 30 percent thrust or more the disc is shown, the spool is full, the rotor turns 4 times faster, the disc at its own rate
        var before = state;
        state = PropSpinRules.Next(spec, state, running: true, thrust: 0.3, deltaSeconds: 0.1);
        Assert.True(state.IsBlurred);
        Assert.Equal(1.0, state.Spool, 9);
        Assert.Equal((before.Angle + -10.0 * 60.0 * 0.1 * 4.0) % 360.0, state.Angle, 9);
        Assert.Equal((-6.0 * 60.0 * 0.1) % 360.0, state.BlurredAngle, 9);
        // a stopped engine shows the blades again and the rotor slows to a halt
        state = PropSpinRules.Next(spec, state, running: false, thrust: 0.0, deltaSeconds: 0.1);
        Assert.False(state.IsBlurred);
        Assert.True(state.Spool < 1.0 && state.Spool > 0.9);
        for (var i = 0; i < 400; i++)
            state = PropSpinRules.Next(spec, state, running: false, thrust: 0.0, deltaSeconds: 0.1);
        Assert.Equal(0.0, state.Spool, 9);
        var rested = state.Angle;
        state = PropSpinRules.Next(spec, state, running: false, thrust: 0.0, deltaSeconds: 0.1);
        Assert.Equal(rested, state.Angle, 9);
    }

    [Fact]
    public void The_hover_hold_asks_for_full_thrust_below_the_target_and_none_at_or_above_it()
    {
        Assert.Equal(1.0, HoverControllerDefinition.Throttle(-2.0, 0.0), 9);
        Assert.Equal(1.0, HoverControllerDefinition.Throttle(2.9, 3.0), 9);
        Assert.Equal(0.0, HoverControllerDefinition.Throttle(3.0, 3.0), 9);
        Assert.Equal(0.0, HoverControllerDefinition.Throttle(8.0, 3.0), 9);
    }

    private sealed class Context : IModuleStepContext
    {
        public bool On { get; init; }
        public double? Target { get; init; }
        public double DeltaTime => 0.0;
        public string PartInstanceId => "p";
        public double Amount(string resource) => 0.0;
        public double Capacity(string resource) => 0.0;
        public double PoolCharge => 0.0;
        public bool Flag(string flag) => On && flag == HoverControllerDefinition.FlagHover;
        public double? RuntimeValue(string key) => Target;
        public ScanReadout? Scan { get; init; }
    }

    private static IModuleBehaviour HoverBehaviour(double increment)
    {
        var node = new ConfigNode("MODULE");
        node.Add(new ConfigPair("name", "WBIHoverController"));
        node.Add(new ConfigPair("verticalSpeedIncrements", increment.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        return new HoverControllerDefinition().Create(node)!;
    }

    [Fact]
    public void The_hover_actions_step_the_target_by_the_configured_increment_and_toggle_resets_it()
    {
        var hover = HoverBehaviour(2.5);
        var up = Assert.Single(hover.InvokeRuntime(HoverControllerDefinition.ActionUp, new Context { On = true, Target = 1.0 }));
        Assert.Equal((HoverControllerDefinition.KeyVerticalSpeed, 3.5), (up.Key, up.Value));
        Assert.Equal(-1.5, Assert.Single(hover.InvokeRuntime(HoverControllerDefinition.ActionDown, new Context { On = true, Target = 1.0 })).Value, 9);
        Assert.Equal(0.0, Assert.Single(hover.InvokeRuntime(HoverControllerDefinition.ActionToggle, new Context { On = false, Target = 4.0 })).Value, 9);
        Assert.Equal(0.0, Assert.Single(hover.InvokeRuntime(HoverControllerDefinition.ActionKill, new Context { On = true, Target = 4.0 })).Value, 9);
        Assert.Empty(hover.InvokeRuntime(HoverControllerDefinition.ActionKill, new Context { On = false, Target = 4.0 }));
        var toggled = Assert.Single(hover.Invoke(HoverControllerDefinition.ActionToggle, new Context { On = false }));
        Assert.True(toggled.Value);
        var field = hover.Fields(new Context { On = true, Target = 2.0 });
        Assert.Equal("On", field[0].Value);
        Assert.Equal("+2 m/s", field[1].Value);
    }

    [Fact]
    public void The_resource_display_reads_too_high_no_data_a_percent_or_a_band_by_the_scan_that_covers_the_spot()
    {
        double Abundance(string resource) => resource == "Ore" ? 0.1234 : 0.0;
        ScanReadout Readout(double altitude, bool landed, bool hi, bool lo) =>
            new("Kerbin", altitude, true, _ => 0.0) { Landed = landed, CoveredHere = bits => bits == ScanTypes.ResourceHiRes ? hi : lo, AbundanceHere = Abundance };
        Assert.Equal("No data", ScanResourceDisplayDefinition.Reading(null, "Ore", 500000.0));
        Assert.Equal("Too high", ScanResourceDisplayDefinition.Reading(Readout(600000.0, false, true, true), "Ore", 500000.0));
        Assert.Equal("12.34 %", ScanResourceDisplayDefinition.Reading(Readout(100000.0, false, true, true), "Ore", 500000.0));
        Assert.Equal("10-15%", ScanResourceDisplayDefinition.Reading(Readout(100000.0, false, false, true), "Ore", 500000.0));
        Assert.Equal("0%", ScanResourceDisplayDefinition.Reading(Readout(100000.0, false, false, true), "Water", 500000.0));
        Assert.Equal("No data", ScanResourceDisplayDefinition.Reading(Readout(100000.0, false, false, false), "Ore", 500000.0));
        // landed there is no altitude limit
        Assert.Equal("12.34 %", ScanResourceDisplayDefinition.Reading(Readout(5.0, true, true, true), "Ore", 0.0));
    }

    [Fact]
    public void The_display_takes_its_altitude_limit_from_the_scanner_of_the_same_resource_else_the_scan_module()
    {
        var text = """
            PART
            {
                name = test.display
                title = Display
                category = Utility
                mass = 1
                MODULE
                {
                    name = SCANsat
                    sensorType = 256
                    max_alt = 250000
                }
                MODULE
                {
                    name = SCANresourceDisplay
                    ResourceName = Ore
                }
                MODULE
                {
                    name = ModuleResourceScanner
                    ScannerType = 0
                    ResourceName = Water
                    MaxAbundanceAltitude = 1000
                }
                MODULE
                {
                    name = SCANresourceDisplay
                    ResourceName = Water
                }
            }
            """;
        var part = PartCatalogue.FromText(text).ByName["test_display"];
        var rows = ModuleBehaviourRegistry.BehavioursOf(part);
        Assert.Equal(2, rows.Count(b => b.ModuleName == "SCANresourceDisplay"));
        ScanReadout At(double altitude) => new("Mun", altitude, true, _ => 0.0) { CoveredHere = _ => true, AbundanceHere = _ => 0.5 };
        var fields = rows.Where(b => b.ModuleName == "SCANresourceDisplay").Select(b => b.Fields(new Context { Scan = At(100000.0) })[0]).ToList();
        Assert.Equal("50.00 %", fields.Single(f => f.Name == "Abundance:Ore").Value);   // 250 km limit of the scan module
        Assert.Equal("Too high", fields.Single(f => f.Name == "Abundance:Water").Value); // 1 km limit of its own scanner
        Assert.Equal("Ore [Surface]", fields[0].Label);
    }

    // ---- the hold in a real session -------------------------------------------------------------------------------------------------

    private const string HoverPartsText = """
        PART
        {
            name = test.pod
            title = Test Pod
            category = Pods
            mass = 0.8
        }

        PART
        {
            name = test.fan
            title = Test lift fan
            category = Engine
            mass = 0.5
            MODULE
            {
                name = ModuleEnginesFX
                maxThrust = 60
                PROPELLANT
                {
                    name = LiquidFuel
                    ratio = 0.9
                }
                atmosphereCurve
                {
                    key = 0 300
                }
            }
            MODULE
            {
                name = WBIHoverController
                verticalSpeedIncrements = 1.0
            }
            RESOURCE
            {
                name = LiquidFuel
                amount = 400000
                maxAmount = 400000
                flowMode = ALL_VESSEL
                stage = 0
            }
        }
        """;

    private const string HoverCraftText = """
        ship = Hover Test
        version = periapsis-test
        type = VAB

        PART
        {
            part = test.pod_1
            pos = 0,0,0
            rot = 0,0,0,1
            link = test.fan_2
        }

        PART
        {
            part = test.fan_2
            pos = 0,-2,0
            rot = 0,0,0,1
            link = test.pod_1
        }
        """;

    private static (DemoFreePlaySession Session, string FanId) HoverSession()
    {
        var catalogue = PartCatalogue.FromText(HoverPartsText);
        var densities = CraftResourceBuilder.DensityMap(ResourceDefinitionConfig.ParseAll(TestCraftHelper.TestResourcesText));
        var dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "periapsis-hover-" + System.Guid.NewGuid().ToString("N"));
        System.IO.Directory.CreateDirectory(dir);
        var craftPath = System.IO.Path.Combine(dir, "hover.craft");
        System.IO.File.WriteAllText(craftPath, HoverCraftText);
        var session = DemoFreePlaySession.Create(bodyId: 2, altitudeAboveSurface: 0, bodiesConfigText: TestCraftHelper.TestBodiesText, spawnOnPad: true, elevationSampler: null,
            externalCraftPath: craftPath, externalPartCatalogue: catalogue, externalResourceDensities: densities, physicsConfig: DragCubeSamplerTests.Fixture());
        var fan = session.CaptureFrame().Vessels[DemoFreePlaySession.PrimaryVesselIndex].Parts!.First(p => p.PartName.Contains("fan"));
        return (session, fan.PartInstanceId!);
    }

    private static double Climb(DemoFreePlaySession session) => session.BuildFlightHudSnapshot()!.Value.VerticalSpeedMetresPerSecond;

    [Fact]
    public void A_part_holding_hover_climbs_to_its_target_rate_with_the_main_throttle_at_zero_and_stays_on_the_ground_without_it()
    {
        // The engine is the lone thrust source (60 kN on 1.3 t: a thrust to weight ratio over 4 on this body), the main throttle never moves.
        var (idle, _) = HoverSession();
        idle.SetControls(idle.CurrentControls with { Throttle = 0.0 });
        for (var i = 0; i < 100; i++)
            idle.Step(0.05);
        Assert.True(System.Math.Abs(Climb(idle)) < 0.5, "no hover and no throttle: the craft stays down");

        var (session, fan) = HoverSession();
        session.SetControls(session.CurrentControls with { Throttle = 0.0 });
        Assert.Null(session.InvokeModuleAction(DemoFreePlaySession.PrimaryVesselIndex, fan, "WBIHoverController", HoverControllerDefinition.ActionToggle));
        Assert.Equal(0.0, session.HoverTargetOf(fan));
        for (var i = 0; i < 4; i++)
            Assert.Null(session.InvokeModuleAction(DemoFreePlaySession.PrimaryVesselIndex, fan, "WBIHoverController", HoverControllerDefinition.ActionUp));
        Assert.Equal(4.0, session.HoverTargetOf(fan));
        var samples = new List<double>();
        for (var i = 0; i < 300; i++)
        {
            session.Step(0.05);
            if (i >= 200)
                samples.Add(Climb(session));
        }
        var mean = samples.Average();
        _out.WriteLine($"hover target 4 m/s: climb rate over the last 5 s mean {mean:F2}, min {samples.Min():F2}, max {samples.Max():F2}");
        Assert.InRange(mean, 3.0, 5.0);
        Assert.InRange(samples.Max(), 0.0, 8.0);

        // kill vertical speed: the target goes to 0 and the climb stops, then switching hover off drops the engine
        Assert.Null(session.InvokeModuleAction(DemoFreePlaySession.PrimaryVesselIndex, fan, "WBIHoverController", HoverControllerDefinition.ActionKill));
        Assert.Equal(0.0, session.HoverTargetOf(fan));
        Assert.Null(session.InvokeModuleAction(DemoFreePlaySession.PrimaryVesselIndex, fan, "WBIHoverController", HoverControllerDefinition.ActionToggle));
        Assert.Null(session.HoverTargetOf(fan));
        for (var i = 0; i < 40; i++)
            session.Step(0.05);
        Assert.True(Climb(session) < -1.0, "with hover off and no throttle the craft falls back");
    }

    // ---- the modded copy ------------------------------------------------------------------------------------------------------------

    /// <summary>Census on the modded copy (plan 1452 left 33 of 928 parts with an unsupported module, 15 module names).</summary>
    [InstallFact]
    [Trait("Tier", "Install")]
    public void The_four_modules_leave_the_unsupported_report_on_the_modded_install()
    {
        var real = KspCorpus.RealInstallRoot;
        if (real == null || !Directory.Exists(Path.Combine(real, "GameData", "NearFutureAeronautics")))
            return;
        var catalogue = PartCatalogue.FromDatabase(Periapsis.Data.Content.ConfigDatabase.ForInstall(real)).Catalogue;
        var names = catalogue.Modules.Unsupported.Select(u => u.Name).ToHashSet();
        foreach (var name in new[] { "WBIHoverController", "WBIPropSpinner", "AnimatedIntake", "SCANresourceDisplay" })
            Assert.DoesNotContain(name, names);
        var partsUnsupported = catalogue.Modules.Unsupported.SelectMany(u => u.Parts).Distinct().Count();
        var spinners = catalogue.Parts.Count(p => ModuleBehaviourRegistry.PropSpinsOf(p).Count > 0);
        var displays = catalogue.Parts.Count(p => ModuleBehaviourRegistry.BehavioursOf(p).Any(b => b.ModuleName == "SCANresourceDisplay"));
        var hovers = catalogue.Parts.Count(p => ModuleBehaviourRegistry.BehavioursOf(p).Any(b => b.ModuleName == "WBIHoverController"));
        _out.WriteLine($"parts with an unsupported module: {partsUnsupported} now (33 before), of {catalogue.Parts.Count}; unsupported module names {names.Count} now (15 before): {string.Join(", ", names)}; parts with a rotor spinner {spinners}, a resource display {displays}, a hover controller {hovers}");
        Assert.True(spinners >= 5 && displays >= 5 && hovers >= 5);
    }
}
