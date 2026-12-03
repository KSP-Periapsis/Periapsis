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
}
