// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Content;
using Periapsis.Data.Parts;
using Periapsis.Data.Parts.Modules;
using Periapsis.Data.Tests;
using Periapsis.Sim.Config;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Periapsis.Sim.Presentation;
using Xunit.Abstractions;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 1447 (rest of F5 of plan 1387): <c>ModuleRCSEmissive</c>, <c>ModuleAdvancedLookAtConstraint</c>, the colour animator's own <c>animRate</c> and a deployable engine's clip-length run time.
/// </summary>
public class ModuleStateVisualsTests
{
    private readonly ITestOutputHelper _out;

    public ModuleStateVisualsTests(ITestOutputHelper output) => _out = output;

    private const string RcsPartText = """
        PART
        {
            name = test.rcsblock
            title = Test RCS block
            category = Utility
            mass = 0.1
            MODULE
            {
                name = ModuleRCSFX
                thrusterTransformName = thrustVector
                thrusterPower = 0.15
            }
            MODULE
            {
                name = ModuleRCSEmissive
                alphaCurve
                {
                    key = 0 0.0 0 0
                    key = 0.15 1.0 0 0
                }
            }
        }
        """;

    private const string LookPartText = """
        PART
        {
            name = test.lookengine
            title = Test look engine
            category = Engine
            mass = 1
            MODULE
            {
                name = ModuleAdvancedLookAtConstraint
                CONSTRAINLOOKFX
                {
                    targetName = Upper
                    rotatorsName = Lower
                }
                CONSTRAINLOOKFX
                {
                    targetName = Lower
                    rotatorsName = Upper
                }
            }
        }
        """;

    private const string AnimatorPartText = """
        PART
        {
            name = test.animator
            title = Test animator
            category = Utility
            mass = 0.1
            MODULE
            {
                name = ModuleSystemHeatColorAnimator
                moduleID = heat
                animRate = 0.5
                redCurve
                {
                    key = 0 0 1 1
                    key = 1 1 1 1
                }
            }
        }
        """;

    private const string PluralRenderersPartText = """
        PART
        {
            name = test.plural
            title = Test plural renderers
            category = Propulsion
            mass = 0.1
            MODULE
            {
                name = FXModuleThrottleEffects
                fxModuleNames = throttleColor
                dependOnThrottle = true
            }
            MODULE
            {
                name = ModuleColorChanger
                moduleID = throttleColor
                shaderProperty = _TintColor
                includedRenderers = EngineCoreGlow, EngineCoreGlow2
                excludedRenderers = ServiceBay
                redCurve
                {
                    key = 0 0
                    key = 1 1
                }
            }
        }
        """;

    /// <summary>
    /// Plan 1472: a colour changer's renderer filter under the plural keys (<c>includedRenderers</c>, a comma-separated list; 22 files of the modded copy, the ReStock+ Pug's among them) filters like the
    /// singular one. Unread, the Pug's throttle glow on <c>EngineCoreGlow</c> coloured every surface and turned its plain shroud into an additive black plane (invisible).
    /// </summary>
    [Fact]
    public void A_colour_changers_plural_renderer_keys_filter_like_the_singular_ones()
    {
        var part = PartCatalogue.FromText(PluralRenderersPartText).ByName["test_plural"];
        var spec = Assert.Single(PartGlowData.Parse(part));
        Assert.Equal("_TintColor", spec.Colour!.Property);
        Assert.Equal("EngineCoreGlow,EngineCoreGlow2", spec.Colour.IncludedRenderer);
        Assert.Equal("ServiceBay", spec.Colour.ExcludedRenderer);
    }

    private const string TransformListPartText = """
        PART
        {
            name = test.heatlist
            title = Test transform list
            category = Utility
            mass = 0.1
            MODULE
            {
                name = ModuleSystemHeatColorAnimator
                moduleID = wasteColor
                includedTransformList = WasteLights,WasteLightsGlow
                shaderProperty = _TintColor
                redCurve
                {
                    key = 0 0
                    key = 1 1
                }
            }
        }
        """;

    /// <summary>
    /// Plan 1530: SystemHeat's colour animator names its filter <c>includedTransformList</c>. Unread, the colour filtered nothing and the Near Future nuclear fuel containers' hull became an
    /// additive black surface (drawn pure black in the catalogue).
    /// </summary>
    [Fact]
    public void A_heat_colour_animators_included_transform_list_filters_the_surfaces_it_colours()
    {
        var part = PartCatalogue.FromText(TransformListPartText).ByName["test_heatlist"];
        var spec = Assert.Single(PartGlowData.Parse(part));
        Assert.Equal("WasteLights,WasteLightsGlow", spec.Colour!.IncludedRenderer);
    }

    [Fact]
    public void Rcs_emissive_drives_the_nozzle_meshes_from_the_blocks_thrust_scalar_with_the_alpha_as_a_grey()
    {
        var part = PartCatalogue.FromText(RcsPartText).ByName["test_rcsblock"];
        var specs = PartGlowData.Parse(part);
        // Plan 1452: one driver per nozzle (the first nozzle's scalar is the one this test feeds through the part-wide id below, so it checks the first spec's wiring).
        Assert.Equal(ModuleScalarIds.RcsNozzleCap, specs.Count);
        for (var n = 0; n < specs.Count; n++)
        {
            Assert.Equal(ModuleScalarIds.RcsNozzle(n), specs[n].ScalarId);
            Assert.Equal(n, specs[n].Colour!.NodeIndex);
        }
        var spec = specs[0];
        Assert.Equal(GlowDriverKind.Scalar, spec.Kind);
        Assert.Equal("_EmissiveColor", spec.Colour!.Property);
        Assert.Equal("thrustVector", spec.Colour.IncludedRenderer);
        Assert.True(spec.Colour.IncludeDescendants);
        Assert.Same(spec.Colour.Red, spec.Colour.Green);

        var glow = PartGlow.Create(part, Array.Empty<Periapsis.Data.Model.ModelAnimation>())!;
        Assert.Equal(ModuleScalarIds.RcsNozzleCap, glow.Channels.Count);
        var channel = glow.Channels[0];
        var other = glow.Channels[1];
        glow.Step(0.02, new GlowInputs(false, 0.0, 0.0));
        Assert.Equal(0.0, channel.ColorOf(channel.Targets[0]).R, 6);
        glow.Step(0.02, new GlowInputs(false, 0.0, 0.0, Scalars: new Dictionary<string, double> { [ModuleScalarIds.RcsNozzle(0)] = 0.15 }));
        Assert.Equal(0.15, channel.Position, 9);
        Assert.Equal(0.0, other.Position, 9); // plan 1452: the other nozzle did not fire
        var full = channel.ColorOf(channel.Targets[0]);
        Assert.Equal(1.0f, full.R, 4);
        Assert.Equal(full.R, full.G, 6);
        Assert.Equal(full.R, full.B, 6);
        glow.Step(0.02, new GlowInputs(false, 0.0, 0.0, Scalars: new Dictionary<string, double> { [ModuleScalarIds.RcsNozzle(0)] = 0.075 }));
        var half = channel.ColorOf(channel.Targets[0]).R;
        Assert.InRange(half, 0.2f, 0.8f);
        _out.WriteLine($"thrust 0.075 -> {half:F3}, 0.15 -> {full.R:F3}");
    }

    private const string ColourChangerPartText = """
        PART
        {
            name = test.cabin
            title = Test cabin
            category = Pods
            mass = 1
            MODULE
            {
                name = ModuleAdvancedColorChanger
                moduleID = windowEmissive
                shaderProperty = _EmissiveColor
                animRate = 0.8
                defaultActionGroup = Light
                redCurve
                {
                    key = 0 0 0 3
                    key = 1 1
                }
            }
        }
        """;

    [Fact]
    public void The_resource_scanner_module_is_a_scanner_with_the_keys_of_the_patch()
    {
        var part = PartCatalogue.FromText("""
            PART
            {
                name = test.surveyor
                title = Test surveyor
                category = Science
                mass = 1
                MODULE
                {
                    name = ModuleSCANresourceScanner
                    sensorType = 128
                    fov = 3
                    min_alt = 15000
                    max_alt = 7500000
                    best_alt = 500000
                    scanName = Resource Scan
                    RESOURCE
                    {
                        name = ElectricCharge
                        rate = 0.5
                    }
                }
            }
            """).ByName["test_surveyor"];
        var (module, spec) = Assert.Single(Periapsis.Data.Parts.Modules.ScannerSpecs.Of(part));
        Assert.Equal("ModuleSCANresourceScanner", module);
        Assert.Equal(128, spec.TypeBits);
        Assert.Equal(0.5, spec.EcRate, 9);
    }

    [Fact]
    public void The_advanced_colour_changer_is_written_as_the_stock_cabin_light_changer()
    {
        var part = PartCatalogue.FromText(ColourChangerPartText).ByName["test_cabin"];
        var spec = ColorChangerSpec.TryRead(part);
        Assert.NotNull(spec);
        Assert.Equal(0.8, spec!.AnimRate, 9);
        Assert.True(spec.ColourAt(1.0).R > 0.99f);
        Assert.Equal(0.0f, spec.ColourAt(0.0).R, 4);
        var actions = Periapsis.Sim.Craft.ActionCatalogue.For(part);
        Assert.Contains(actions, a => a.Kind == Periapsis.Sim.Craft.PartActionKind.Light);
    }

    [Fact]
    public void A_look_at_module_gives_one_constraint_per_node_and_leaves_the_unsupported_report()
    {
        var catalogue = PartCatalogue.FromText(LookPartText);
        var part = catalogue.ByName["test_lookengine"];
        var specs = ModuleBehaviourRegistry.LookConstraintsOf(part);
        Assert.Equal(new[] { new LookConstraintSpec("Lower", "Upper"), new LookConstraintSpec("Upper", "Lower") }, specs.ToArray());
        Assert.True(ModuleBehaviourRegistry.TryGet("ModuleAdvancedLookAtConstraint", out _));
        Assert.True(ModuleBehaviourRegistry.TryGet("ModuleRCSEmissive", out _));
    }

    [Fact]
    public void The_look_rotation_points_z_at_the_target_and_keeps_y_near_up()
    {
        Assert.True(LookAtRules.TryLookRotation(new Vec3(0, 0, 3), new Vec3(0, 1, 0), out var x, out var y, out var z));
        Assert.Equal(1.0, z.Z, 9);
        Assert.Equal(1.0, y.Y, 9);
        Assert.Equal(1.0, Vec3.Dot(Vec3.Cross(x, y), z), 9); // a proper rotation
        Assert.True(LookAtRules.TryLookRotation(new Vec3(2, 1, -1), new Vec3(0.3, 1, 0), out x, out y, out z));
        Assert.Equal(0.0, Vec3.Dot(x, y), 9);
        Assert.Equal(0.0, Vec3.Dot(y, z), 9);
        Assert.Equal(0.0, Vec3.Dot(x, z), 9);
        Assert.Equal(1.0, x.Magnitude, 9);
        Assert.True(Vec3.Dot(z, new Vec3(2, 1, -1).Normalized) > 0.999999);
        Assert.True(Vec3.Dot(y, new Vec3(0.3, 1, 0).Normalized) > 0.6);
        // forward parallel to up still gives a rotation; a zero direction gives none
        Assert.True(LookAtRules.TryLookRotation(new Vec3(0, 2, 0), new Vec3(0, 1, 0), out _, out _, out var zUp));
        Assert.Equal(1.0, zUp.Y, 9);
        Assert.False(LookAtRules.TryLookRotation(Vec3.Zero, new Vec3(0, 1, 0), out _, out _, out _));
    }

    [Fact]
    public void A_colour_animator_moves_linearly_at_its_own_anim_rate_and_without_one_follows_the_scalar_at_once()
    {
        var part = PartCatalogue.FromText(AnimatorPartText).ByName["test_animator"];
        var spec = Assert.Single(PartGlowData.Parse(part));
        Assert.Equal(0.5, spec.AnimRate, 9);
        var glow = PartGlow.Create(part, Array.Empty<Periapsis.Data.Model.ModelAnimation>())!;
        var channel = Assert.Single(glow.Channels);
        var scalars = new Dictionary<string, double> { ["heat"] = 1.0 };
        for (var i = 0; i < 10; i++)
            glow.Step(0.1, new GlowInputs(false, 0.0, 0.0, Scalars: scalars));
        Assert.Equal(0.5, channel.Position, 9); // one second at 0.5 per second
        for (var i = 0; i < 10; i++)
            glow.Step(0.1, new GlowInputs(false, 0.0, 0.0, Scalars: scalars));
        Assert.Equal(1.0, channel.Position, 9);
        scalars["heat"] = 0.0;
        glow.Step(0.4, new GlowInputs(false, 0.0, 0.0, Scalars: scalars));
        Assert.Equal(0.8, channel.Position, 9);
        glow.Step(10.0, new GlowInputs(false, 0.0, 0.0, Scalars: scalars));
        Assert.Equal(0.0, channel.Position, 9);
        Assert.Equal(0.7, PartGlow.MoveLinear(0.5, 1.0, 0.1, 2.0), 9);
        Assert.Equal(1.0, PartGlow.MoveLinear(0.9, 1.0, 1.0, 2.0), 9);
    }

    [Fact]
    public void The_deploy_run_takes_the_clips_length_when_it_is_known()
    {
        Assert.Equal(0.5, ModuleEngineDeploy.Step(0.0, true, 1.0, 2.0), 9);
        Assert.Equal(0.1, ModuleEngineDeploy.Step(0.0, true, 1.0, 10.0), 9);
        Assert.Equal(0.25, ModuleEngineDeploy.Step(0.0, true, 1.0), 9); // the default 4 s
        Assert.Equal(0.25, ModuleEngineDeploy.Step(0.0, true, 1.0, 0.0), 9); // a clip of no length falls back to the default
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

    /// <summary>A 10 s clip: after the engine is relit it is still held at 5 s (position 0.5) and fires after 5.5 s, where the 4 s default would have fired at 2.2 s.</summary>
    [Fact]
    public void A_deployable_engine_waits_for_its_clips_own_length()
    {
        var catalogue = PartCatalogue.FromText(DeployEnginePartsText);
        var densities = CraftResourceBuilder.DensityMap(ResourceDefinitionConfig.ParseAll(TestCraftHelper.TestResourcesText));
        var dir = Path.Combine(Path.GetTempPath(), "periapsis-1447-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var craftPath = Path.Combine(dir, "deploy-engine.craft");
        File.WriteAllText(craftPath, GimbalEndToEndTests.GimballedCraftText);
        var session = DemoFreePlaySession.Create(
            bodyId: 2, altitudeAboveSurface: 0, bodiesConfigText: TestCraftHelper.TestBodiesText, spawnOnPad: true, elevationSampler: null,
            externalCraftPath: craftPath, externalPartCatalogue: catalogue, externalResourceDensities: densities, physicsConfig: DragCubeSamplerTests.Fixture());
        session.ClipLengthSeconds = (_, clip) => clip == "ShroudOpen" ? 10.0 : null;

        session.SetControls(session.CurrentControls with { Throttle = 1.0 });
        session.Step(0.05);
        var vessel = DemoFreePlaySession.PrimaryVesselIndex;
        var id = Assert.Single(session.World.Vessels[vessel].ActivatedPartIds!);
        Assert.Equal(1.0, session.ModuleStates[id], 9);

        Assert.Null(session.ExecuteAction(vessel, id, DemoFreePlaySession.ActionShutdownEngine));
        for (var i = 0; i < 220; i++)
            session.Step(0.05);   // 11 s: closed
        Assert.Equal(0.0, session.ModuleStates[id], 9);

        Assert.Null(session.ExecuteAction(vessel, id, DemoFreePlaySession.ActionActivatePart));
        session.SetControls(session.CurrentControls with { Throttle = 1.0 });
        for (var i = 0; i < 100; i++)
            session.Step(0.05);   // 5 s: position 0.5, below 0.55, the 4 s default would have fired long ago
        Assert.Equal(id, Assert.Single(session.EnginesHeldByAnimation));
        Assert.Equal(0.0, session.AppliedThrustNewtons, 6);
        Assert.InRange(session.ModuleStates[id], 0.45, 0.52);
        for (var i = 0; i < 20; i++)
            session.Step(0.05);   // 6 s: past 5.5 s
        Assert.Empty(session.EnginesHeldByAnimation);
        _out.WriteLine($"6 s after relight: state {session.ModuleStates[id]:F3}, thrust {session.AppliedThrustNewtons:F1} N");
    }

    [Fact]
    public void An_rcs_blocks_thrust_fraction_is_a_module_scalar_of_its_part()
    {
        // The scalar is the largest duty of the part's nozzles: the session rule, from the thruster list and the duty arrays.
        var thrusters = new[]
        {
            new Periapsis.Sim.Physics.FlightControls.RcsThruster(Vec3.Zero, 1.0, 250.0, "MonoPropellant", PartInstanceId: "a"),
            new Periapsis.Sim.Physics.FlightControls.RcsThruster(Vec3.Zero, 1.0, 250.0, "MonoPropellant", PartInstanceId: "a"),
            new Periapsis.Sim.Physics.FlightControls.RcsThruster(Vec3.Zero, 1.0, 250.0, "MonoPropellant", PartInstanceId: "b"),
        };
        var duty = RcsPuffRules.CombineDuty(new[] { 0.2, 0.7, 0.0 }, new[] { 0.0, 0.1, 0.4 }, thrusters.Length);
        var largest = new Dictionary<string, double>();
        for (var i = 0; i < thrusters.Length; i++)
            largest[thrusters[i].PartInstanceId!] = largest.TryGetValue(thrusters[i].PartInstanceId!, out var d) ? System.Math.Max(d, duty[i]) : duty[i];
        Assert.Equal(0.7, largest["a"], 9);
        Assert.Equal(0.4, largest["b"], 9);
    }

    /// <summary>Census on the modded copy: the two modules leave the unsupported report; counts printed with their denominators.</summary>
    [InstallFact]
    [Trait("Tier", "Install")]
    public void The_new_modules_leave_the_unsupported_report_on_the_modded_install()
    {
        var real = KspCorpus.RealInstallRoot;
        if (real == null || !Directory.Exists(Path.Combine(real, "GameData", "NearFuturePropulsion")))
            return;
        var catalogue = PartCatalogue.FromDatabase(ConfigDatabase.ForInstall(real)).Catalogue;
        var names = catalogue.Modules.Unsupported.Select(u => u.Name).ToHashSet();
        Assert.DoesNotContain("ModuleRCSEmissive", names);
        Assert.DoesNotContain("ModuleAdvancedLookAtConstraint", names);
        var look = catalogue.Parts.Count(p => ModuleBehaviourRegistry.LookConstraintsOf(p).Count > 0);
        var rcs = catalogue.Parts.Count(p => ModuleBehaviourRegistry.GlowDriversOf(p).Any(d => d.ScalarId is { } id && id.StartsWith(ModuleScalarIds.RcsThrust, StringComparison.Ordinal)));
        var partsUnsupported = catalogue.Modules.Unsupported.SelectMany(u => u.Parts).Distinct().Count();
        var mine = new HashSet<string> { "ModuleRCSEmissive", "ModuleAdvancedLookAtConstraint" };
        var regained = catalogue.Parts.Count(p => ModuleSupport.ModuleNamesOf(p).Any(mine.Contains) && catalogue.Modules.UnsupportedOf(p).Count == 0);
        _out.WriteLine($"parts with an unsupported module: {partsUnsupported} now, {partsUnsupported + regained} before, of {catalogue.Parts.Count} ({regained} regained); unsupported module names {names.Count} now, {names.Count + 2} before; parts with look constraints {look}; parts with an RCS emissive driver {rcs}");
        Assert.True(look >= 11);
        Assert.True(rcs >= 7);
    }
}
