// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Config;
using Periapsis.Data.Content;
using Periapsis.Data.Parts;
using Periapsis.Data.Parts.Modules;
using Periapsis.Data.Tests;
using Periapsis.Sim.Config;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Presentation;
using Xunit.Abstractions;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 1403 (F5 of plan 1387): the generic animation and colour state hook of the module layer. Registered modules add state drivers to a part (<c>PartGlowData.Parse</c>), the shared
/// <see cref="PartGlow"/> rule gives each driver's position, and a deployable engine's module holds the engine off until its animation has reached the wait position.
/// </summary>
public class ModuleAnimationStateTests
{
    private readonly ITestOutputHelper _out;

    public ModuleAnimationStateTests(ITestOutputHelper output) => _out = output;

    private const string EngineText = """
        PART
        {
            name = test.glowengine
            title = Test Glow Engine
            category = Engine
            mass = 1.5
            MODULE
            {
                name = ModuleEnginesFX
                maxThrust = 200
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
                name = FXModuleThrottleEffects
                fxModuleNames = heatColor
                responseSpeed = 1.0
                dependOnEngineState = True
                dependOnThrottle = True
            }
            MODULE
            {
                name = ModuleColorChanger
                moduleID = heatColor
                shaderProperty = _EmissiveColor
                excludedRenderer = EngineCore
                redCurve
                {
                    key = 0 0 1 1
                    key = 1 1 1 1
                }
                greenCurve
                {
                    key = 0 0 1 1
                    key = 1 0.5 0 0
                }
                blueCurve
                {
                    key = 0 0 0 0
                    key = 1 0 0 0
                }
            }
            MODULE
            {
                name = ModuleMultiStateEngine
                EngineAnimationName = ReverseThrust
                EngineIDAtTimeZero = Cruise
            }
        }
        """;

    private static PartDefinition Glow() => PartCatalogue.FromText(EngineText).ByName["test_glowengine"];

    [Fact]
    public void A_throttle_effects_module_adds_a_colour_driver_with_the_changers_curves()
    {
        var specs = PartGlowData.Parse(Glow());
        var colour = Assert.Single(specs, s => s.Colour is not null);
        Assert.Equal(GlowDriverKind.EngineThrottle, colour.Kind);
        Assert.Equal(1.0, colour.ResponseSpeed);
        Assert.Equal("_EmissiveColor", colour.Colour!.Property);
        Assert.Equal("EngineCore", colour.Colour.ExcludedRenderer);
        Assert.Null(colour.Colour.IncludedRenderer);
        Assert.Equal(0.0, colour.Colour.Green!.Evaluate(0.0), 6);
        Assert.Contains(specs, s => s.Kind == GlowDriverKind.EngineMode && s.ClipName == "ReverseThrust" && s.EngineName == "Cruise");
    }

    [Fact]
    public void The_colour_follows_the_throttle_and_stays_black_at_rest()
    {
        var glow = PartGlow.Create(Glow(), Array.Empty<Periapsis.Data.Model.ModelAnimation>());
        Assert.NotNull(glow);
        var channel = Assert.Single(glow!.Channels);
        Assert.NotNull(channel.Colour);
        var target = channel.Targets[0];
        glow.Step(0.1, new GlowInputs(false, 0.0, 0.0));
        Assert.Equal(0.0, channel.Position, 9);
        Assert.Equal(new GlowColor(0f, 0f, 0f), channel.ColorOf(target));
        // Held at a throttle long enough for the lag to settle (responseSpeed 1.0 is a time constant of 1/60 s).
        foreach (var throttle in new[] { 0.25, 0.5, 1.0 })
        {
            for (var i = 0; i < 60; i++)
                glow.Step(0.1, new GlowInputs(true, throttle, 0.0));
            var c = channel.ColorOf(target);
            _out.WriteLine($"throttle {throttle}: position {channel.Position:F4}, colour {c.R:F4} {c.G:F4} {c.B:F4}");
            Assert.Equal(throttle, channel.Position, 3);
            Assert.Equal((float)throttle, c.R, 2);
        }
    }

    private const string ScalarPartText = """
        PART
        {
            name = test_scalarpart
            MODULE
            {
                name = ModuleSystemHeatColorAnimator
                moduleID = heat
                shaderProperty = _EmissiveColor
                redCurve
                {
                    key = 0 0
                    key = 1 1
                }
                greenCurve
                {
                    key = 0 0
                    key = 1 0
                }
                blueCurve
                {
                    key = 0 0
                    key = 1 0
                }
            }
            MODULE
            {
                name = ModuleSystemHeatColorAnimator
                moduleID = waste
                shaderProperty = _TintColor
                redCurve
                {
                    key = 0 1
                    key = 1 0
                }
                greenCurve
                {
                    key = 0 0
                    key = 1 0
                }
                blueCurve
                {
                    key = 0 0
                    key = 1 0
                }
            }
        }
        """;

    [Fact]
    public void A_colour_animator_follows_its_own_scalar_by_module_id_and_not_the_parts_heat_ratio()
    {
        var part = PartCatalogue.FromText(ScalarPartText).ByName["test_scalarpart"];
        var specs = PartGlowData.Parse(part);
        Assert.All(specs, s => Assert.Equal(GlowDriverKind.Scalar, s.Kind));
        Assert.Equal(new[] { "heat", "waste" }, specs.Select(s => s.ScalarId).ToArray());
        var glow = PartGlow.Create(part, Array.Empty<Periapsis.Data.Model.ModelAnimation>());
        Assert.NotNull(glow);
        Assert.Equal(2, glow!.Channels.Count);
        var heat = glow.Channels[0];
        var waste = glow.Channels[1];
        // a hot part ratio alone changes nothing: the position is the scalar
        glow.Step(0.1, new GlowInputs(false, 0.0, 5.0));
        Assert.Equal(0.0, heat.Position, 9);
        var scalars = new Dictionary<string, double> { ["heat"] = 0.4, ["waste"] = 1.0 };
        glow.Step(0.1, new GlowInputs(false, 0.0, 0.0, Scalars: scalars));
        Assert.Equal(0.4, heat.Position, 9); // unlagged: the sim already moved it at the radiator's rate
        Assert.Equal(1.0, waste.Position, 9);
        Assert.Equal(0.4 * 0.4 * (3.0 - 2.0 * 0.4), heat.ColorOf(heat.Targets[0]).R, 3); // the curves' keys have no tangents: the position goes through a smooth step
        Assert.Equal(0.0f, waste.ColorOf(waste.Targets[0]).R, 3);
        scalars["heat"] = 7.0; // out of range: clamped
        glow.Step(0.1, new GlowInputs(false, 0.0, 0.0, Scalars: scalars));
        Assert.Equal(1.0, heat.Position, 9);
    }

    [Fact]
    public void A_multi_state_clip_is_at_its_start_in_the_time_zero_mode_and_at_its_end_in_the_other()
    {
        Assert.Equal(0.0, ModeTarget(secondary: false, timeZeroMode: 0));
        Assert.Equal(1.0, ModeTarget(secondary: true, timeZeroMode: 0));
        Assert.Equal(1.0, ModeTarget(secondary: false, timeZeroMode: 1));
        Assert.Equal(0.0, ModeTarget(secondary: true, timeZeroMode: 1));
    }

    private static double ModeTarget(bool secondary, int timeZeroMode)
    {
        // Reads the rule through a part whose animation exists: a clip named like the driver's, moving a transform.
        var clip = new Periapsis.Data.Model.AnimationClip("ReverseThrust", new[]
        {
            new Periapsis.Data.Model.AnimationCurve("nozzle", "m_LocalPosition.x", new[] { new Periapsis.Data.Model.AnimationKeyframe(0f, 0f, 0f, 0f, 0), new Periapsis.Data.Model.AnimationKeyframe(1f, 1f, 0f, 0f, 0) }, Periapsis.Data.Model.AnimationCurveKind.Transform),
        });
        var text = EngineText.Replace("EngineIDAtTimeZero = Cruise", "EngineIDAtTimeZero = " + (timeZeroMode == 0 ? "Cruise" : "Reverse"))
            + "\n" + """
            PART
            {
                name = test.multi
                title = Multi
                category = Engine
                mass = 1
                MODULE
                {
                    name = MultiModeEngine
                    primaryEngineID = Cruise
                    secondaryEngineID = Reverse
                }
                MODULE
                {
                    name = ModuleEnginesFX
                    engineID = Cruise
                    maxThrust = 10
                    PROPELLANT
                    {
                        name = LiquidFuel
                        ratio = 1
                    }
                    atmosphereCurve
                    {
                        key = 0 300
                    }
                }
                MODULE
                {
                    name = ModuleEnginesFX
                    engineID = Reverse
                    maxThrust = 10
                    PROPELLANT
                    {
                        name = LiquidFuel
                        ratio = 1
                    }
                    atmosphereCurve
                    {
                        key = 0 300
                    }
                }
                MODULE
                {
                    name = ModuleMultiStateEngine
                    EngineAnimationName = ReverseThrust
                    EngineIDAtTimeZero = TZ
                }
            }
            """.Replace("TZ", timeZeroMode == 0 ? "Cruise" : "Reverse");
        var def = PartCatalogue.FromText(text).ByName["test_multi"];
        var glow = PartGlow.Create(def, new[] { new Periapsis.Data.Model.ModelAnimation(new[] { clip }, string.Empty) });
        var motion = Assert.Single(glow!.Motions);
        glow.Step(100.0, new GlowInputs(false, 0.0, 0.0, SecondaryMode: secondary));
        return System.Math.Round(motion.Position, 3);
    }

    [Fact]
    public void The_engine_deploy_rule_runs_linearly_both_ways_and_holds_below_the_wait_position()
    {
        var p = 0.0;
        for (var i = 0; i < 20; i++)
            p = ModuleEngineDeploy.Step(p, true, 0.1);
        Assert.Equal(0.5, p, 9);
        Assert.True(ModuleEngineDeploy.Holds(p, 0.55));
        p = ModuleEngineDeploy.Step(p, true, 0.25);
        Assert.False(ModuleEngineDeploy.Holds(p, 0.55));
        Assert.Equal(1.0, ModuleEngineDeploy.Step(0.95, true, 10.0));
        Assert.Equal(0.0, ModuleEngineDeploy.Step(0.05, false, 10.0));
    }

    private const string DeployEnginePartsText = """
        PART
        {
            name = test.pod
            title = Test Pod
            category = Pods
            mass = 0.8
        }

        PART
        {
            name = test.engine
            title = Test Deployable Engine
            category = Engine
            mass = 1.5
            MODULE
            {
                name = ModuleEnginesFX
                maxThrust = 10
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
                name = ModuleDeployableEngine
                EngineAnimationName = ShroudOpen
                WaitForAnimation = 0.55
            }
            RESOURCE
            {
                name = LiquidFuel
                amount = 4000
                maxAmount = 4000
                flowMode = ALL_VESSEL
                stage = 0
            }
        }
        """;

    /// <summary>A deployable engine refuses to fire until its shroud animation reaches the wait position (0.55 of 4 s = 2.2 s), then fires; its position goes into the snapshot.</summary>
    [Fact]
    public void A_deployable_engine_is_held_off_until_its_animation_reaches_the_wait_position_and_then_fires()
    {
        var catalogue = PartCatalogue.FromText(DeployEnginePartsText);
        var densities = CraftResourceBuilder.DensityMap(ResourceDefinitionConfig.ParseAll(TestCraftHelper.TestResourcesText));
        var dir = Path.Combine(Path.GetTempPath(), "periapsis-1403-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var craftPath = Path.Combine(dir, "deploy-engine.craft");
        File.WriteAllText(craftPath, GimbalEndToEndTests.GimballedCraftText);
        var session = DemoFreePlaySession.Create(
            bodyId: 2, altitudeAboveSurface: 0, bodiesConfigText: TestCraftHelper.TestBodiesText, spawnOnPad: true, elevationSampler: null,
            externalCraftPath: craftPath, externalPartCatalogue: catalogue, externalResourceDensities: densities, physicsConfig: DragCubeSamplerTests.Fixture());

        // The fixture's engine is active from the start: a running engine is open (the state of a loaded flight), so it fires at once.
        session.SetControls(session.CurrentControls with { Throttle = 1.0 });
        session.Step(0.05);
        var vessel = DemoFreePlaySession.PrimaryVesselIndex;
        var id = Assert.Single(session.World.Vessels[vessel].ActivatedPartIds!);
        Assert.Equal(1.0, session.ModuleStates[id], 9);
        Assert.Empty(session.EnginesHeldByAnimation);
        Assert.True(session.AppliedThrustNewtons > 1000.0);

        // Shut it down: the shroud closes in 4 s and the engine is off.
        Assert.Null(session.ExecuteAction(vessel, id, DemoFreePlaySession.ActionShutdownEngine));
        for (var i = 0; i < 90; i++)
            session.Step(0.05);
        Assert.Equal(0.0, session.ModuleStates[id], 9);
        Assert.Equal(0.0, session.AppliedThrustNewtons, 6);

        // Light it again: it is held until the shroud animation has reached 0.55.
        Assert.Null(session.ExecuteAction(vessel, id, DemoFreePlaySession.ActionActivatePart));
        session.SetControls(session.CurrentControls with { Throttle = 1.0 });
        session.Step(0.05);
        Assert.Equal(id, Assert.Single(session.EnginesHeldByAnimation));
        Assert.Empty(session.BurningEnginePartIds);
        Assert.Equal(0.0, session.AppliedThrustNewtons, 6);
        var early = session.CaptureFrame().Vessels[DemoFreePlaySession.PrimaryVesselIndex].Parts!.Single(p => p.PartInstanceId == id);
        _out.WriteLine($"t 0.05 s: held, burning {session.BurningEnginePartIds.Count}, thrust {session.AppliedThrustNewtons:F1} N, snapshot state {early.ModuleState:F3}");
        Assert.InRange(early.ModuleState, 0.001, 0.05);

        for (var i = 0; i < 38; i++)
            session.Step(0.05);   // 1.95 s: position 0.4875, still held
        Assert.Equal(id, Assert.Single(session.EnginesHeldByAnimation));
        Assert.Equal(0.0, session.AppliedThrustNewtons, 6);
        _out.WriteLine($"t 1.95 s: held, state {session.ModuleStates[id]:F3}, thrust {session.AppliedThrustNewtons:F1} N");

        for (var i = 0; i < 12; i++)
            session.Step(0.05);   // 2.55 s: past 0.55
        _out.WriteLine($"t 2.55 s: held {session.EnginesHeldByAnimation.Count}, state {session.ModuleStates[id]:F3}, burning {session.BurningEnginePartIds.Count}, thrust {session.AppliedThrustNewtons:F1} N");
        Assert.Empty(session.EnginesHeldByAnimation);
        session.Step(0.05);
        _out.WriteLine($"next step: thrust {session.AppliedThrustNewtons:F1} N, activated {string.Join(",", session.World.Vessels[vessel].ActivatedPartIds ?? new HashSet<string>())}, throttle {session.CurrentControls.Throttle}, landed {session.IsLanded}");
        Assert.Contains(id, session.BurningEnginePartIds);
        Assert.True(session.AppliedThrustNewtons > 1000.0);
    }

    /// <summary>Census on the modded copy: the registered state modules leave the unsupported report, and the glow drivers of the Near Future engines exist (count printed).</summary>
    [InstallFact]
    [Trait("Tier", "Install")]
    public void The_registered_animation_modules_leave_the_unsupported_report()
    {
        var real = KspCorpus.RealInstallRoot;
        if (real == null || !Directory.Exists(Path.Combine(real, "GameData", "NearFutureAeronautics")))
            return;
        var catalogue = PartCatalogue.FromDatabase(ConfigDatabase.ForInstall(real)).Catalogue;
        var names = catalogue.Modules.Unsupported.Select(u => u.Name).ToHashSet();
        foreach (var registered in new[] { "FXModuleThrottleEffects", "ModuleDeployableEngine", "ModuleMultiStateEngine", "ModuleSystemHeatColorAnimator" })
            Assert.DoesNotContain(registered, names);
        var withDrivers = catalogue.Parts.Count(p => ModuleBehaviourRegistry.GlowDriversOf(p).Count > 0);
        var colourDrivers = catalogue.Parts.Sum(p => ModuleBehaviourRegistry.GlowDriversOf(p).Count(d => d.Colour is not null));
        var holds = catalogue.Parts.Where(p => ModuleBehaviourRegistry.EngineHoldOf(p) is not null).Select(p => p.Name + "=" + ModuleBehaviourRegistry.EngineHoldOf(p)).ToList();
        var partsUnsupported = catalogue.Modules.Unsupported.SelectMany(u => u.Parts).Distinct().Count();
        var mine = new HashSet<string> { "FXModuleThrottleEffects", "ModuleDeployableEngine", "ModuleMultiStateEngine", "ModuleSystemHeatColorAnimator" };
        var regained = catalogue.Parts.Count(p => ModuleSupport.ModuleNamesOf(p).Any(mine.Contains) && catalogue.Modules.UnsupportedOf(p).Count == 0);
        _out.WriteLine($"parts with an unsupported module: {partsUnsupported} now, {partsUnsupported + regained} before ({regained} regained); unsupported module names {names.Count} now, {names.Count + 4} before; parts with registry drivers {withDrivers}; colour drivers {colourDrivers}; holds: {string.Join(", ", holds)}");
        Assert.Equal(2, holds.Count);
    }
}
