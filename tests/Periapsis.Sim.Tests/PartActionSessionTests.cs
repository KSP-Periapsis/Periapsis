// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.IO;
using System.Linq;
using Periapsis.Data.Content;
using Periapsis.Data.Parts;
using Periapsis.Sim.Config;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Resources;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 072b/c through the session: part actions on a small synthetic craft (not stock) with a crewed
/// pod, docking port, decoupler, tank, engine, landing leg and a deployable solar panel.
/// </summary>
public class PartActionSessionTests
{
    private const string BodyText = """
        BODY
        {
            id = 2
            name = Earth
            mu = 3.5316e12
            radius = 600000
            soi = 84159286
            parent = 0
            rotPeriod = 21600
        }
        """;

    private const string Parts = """
        PART
        {
            name = test.pod
            title = Test Pod
            category = Pods
            mass = 0.8
            CrewCapacity = 1
        }
        PART
        {
            name = test.dockingPort
            title = Test Port
            category = Coupling
            mass = 0.05
        }
        PART
        {
            name = test.decoupler
            title = Test Decoupler
            category = Coupling
            mass = 0.05
            MODULE
            {
                name = ModuleDecouple
                ejectionForce = 10
            }
        }
        PART
        {
            name = test.tank
            title = Test Tank
            category = FuelTank
            mass = 0.1
            RESOURCE
            {
                name = LiquidFuel
                amount = 100
                maxAmount = 100
            }
        }
        PART
        {
            name = test.engine
            title = Test Engine
            category = Engine
            mass = 0.1
            MODULE
            {
                name = demo.engine
                resource = LiquidFuel
                isp = 250
                massFlow = 0.059
            }
        }
        PART
        {
            name = test.leg
            title = Test Leg
            category = Ground
            mass = 0.05
            MODULE
            {
                name = ModuleWheelBase
                wheelType = LEG
                radius = 0.1
            }
            MODULE
            {
                name = ModuleWheelSuspension
                suspensionDistance = 0.3
            }
            MODULE
            {
                name = ModuleWheelDeployment
            }
        }
        PART
        {
            name = test.gear
            title = Test Retractable Gear
            category = Ground
            mass = 0.05
            MODULE
            {
                name = ModuleWheelBase
                wheelType = FREE
                radius = 0.2
            }
            MODULE
            {
                name = ModuleWheelSuspension
                suspensionDistance = 0.2
            }
            MODULE
            {
                name = ModuleWheelDeployment
            }
        }
        PART
        {
            name = test.panel
            title = Test Panel
            category = Electrical
            mass = 0.02
            MODULE
            {
                name = ModuleDeployableSolarPanel
                animationName = deploy
                retractable = false
                chargeRate = 1.0
            }
        }
        PART
        {
            name = test.radiator
            title = Test Radiator
            category = Thermal
            mass = 0.05
            MODULE
            {
                name = ModuleDeployableRadiator
                animationName = deploy
                pivotName = pivot
                trackingSpeed = 0.1
            }
        }
        """;

    private const string Craft = """
        ship = Action Test
        version = periapsis-test
        type = VAB
        description = Synthetic craft (not stock), for plan 072b/c.

        PART
        {
            part = test.pod_1
            pos = 0,0,0
            rot = 0,0,0,1
            link = test.dockingPort_2
            link = test.decoupler_3
            link = test.panel_7
            link = test.radiator_9
        }
        PART
        {
            part = test.dockingPort_2
            pos = 0,1,0
            rot = 0,0,0,1
        }
        PART
        {
            part = test.decoupler_3
            pos = 0,-1,0
            rot = 0,0,0,1
            link = test.tank_4
        }
        PART
        {
            part = test.tank_4
            pos = 0,-2,0
            rot = 0,0,0,1
            link = test.engine_5
            link = test.leg_6
            link = test.gear_8
        }
        PART
        {
            part = test.engine_5
            pos = 0,-3,0
            rot = 0,0,0,1
        }
        PART
        {
            part = test.leg_6
            pos = 0.6,-2,0
            rot = 0,0,0,1
        }
        PART
        {
            part = test.gear_8
            pos = -0.6,-2,0
            rot = 0,0,0,1
        }
        PART
        {
            part = test.panel_7
            pos = 0.6,0,0
            rot = 0,0,0,1
        }
        PART
        {
            part = test.radiator_9
            pos = -0.6,0,0
            rot = 0,0,0,1
        }
        """;

    private const int P = DemoFreePlaySession.PrimaryVesselIndex;
    private const string Pod = "test.pod_1", Port = "test.dockingPort_2", Dec = "test.decoupler_3",
        Tank = "test.tank_4", Engine = "test.engine_5", Leg = "test.leg_6", Panel = "test.panel_7", Gear = "test.gear_8",
        Radiator = "test.radiator_9";

    private static DemoFreePlaySession CreateSession() => CreateSession(Parts);

    /// <summary>The fixture with a battery in the pod, so the session runs its electrical step.</summary>
    private static string PartsWithBattery() => Parts.Replace(
        """
            CrewCapacity = 1
        }
        """,
        """
            CrewCapacity = 1
            RESOURCE
            {
                name = ElectricCharge
                amount = 100
                maxAmount = 100
            }
        }
        """);

    private static DemoFreePlaySession CreateSession(string partsText)
    {
        var catalogue = PartCatalogue.FromText(partsText);
        var densities = CraftResourceBuilder.DensityMap(ResourceDefinitionConfig.ParseAll(TestCraftHelper.TestResourcesText));
        var dir = Path.Combine(Path.GetTempPath(), "periapsis-072-" + System.Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var craftPath = Path.Combine(dir, "action.craft");
        File.WriteAllText(craftPath, Craft);
        return DemoFreePlaySession.Create(
            bodyId: 2,
            altitudeAboveSurface: DemoFreePlaySession.DefaultAltitudeMetres,
            bodiesConfigText: BodyText,
            spawnOnPad: false,
            elevationSampler: null,
            externalCraftPath: craftPath,
            externalPartCatalogue: catalogue,
            externalResourceDensities: densities,
            physicsConfig: DemoFreePlayRotationTests.MinimalPhysics());
    }

    private static DeployPhase Phase(DemoFreePlaySession s, string id) =>
        s.DeployStateOf(s.World.Vessels[P], id).Phase;

    private static void Run(DemoFreePlaySession s, double seconds)
    {
        for (var i = 0; i < (int)System.Math.Round(seconds / 0.02); i++)
            s.Step(0.02);
    }

    [Fact]
    public void Fixture_HasTheExpectedTree()
    {
        var s = CreateSession();
        var parts = s.World.Vessels[P].AssemblyParts!;
        Assert.Equal(9, parts.Count);
        Assert.Equal(Tank, parts.Single(p => p.PartInstanceId == Engine).ParentInstanceId);
        Assert.Equal(Pod, parts.Single(p => p.PartInstanceId == Dec).ParentInstanceId);
    }

    [Fact]
    public void Defaults_LegRetracted_GearExtended_PanelRetracted()
    {
        // Owner's decision (2026-10-06): with no saved state, legs start up and wheeled gear down.
        var s = CreateSession();
        Assert.Equal(DeployPhase.Retracted, Phase(s, Leg));
        Assert.Equal(DeployPhase.Extended, Phase(s, Gear));
        Assert.Equal(DeployPhase.Retracted, Phase(s, Panel));
    }

    [Fact]
    public void ToggleGear_WithNoPart_LowersAllWhileAnyIsUp_ThenRaisesAll()
    {
        var s = CreateSession();
        // The leg starts up and the gear down: the first press lowers everything.
        Assert.Null(s.ExecuteAction(P, "", DemoFreePlaySession.ActionToggleGear));
        Assert.Equal(DeployPhase.Extending, Phase(s, Leg));
        Assert.Equal(DeployPhase.Extended, Phase(s, Gear));
        // All down (or going down): the second press raises everything.
        Assert.Null(s.ExecuteAction(P, "", DemoFreePlaySession.ActionToggleGear));
        Assert.Equal(DeployPhase.Retracting, Phase(s, Leg));
        Assert.Equal(DeployPhase.Retracting, Phase(s, Gear));
    }

    [Fact]
    public void DeployLeg_OnAFreshLeg_StartsExtending_RetractLegReverses()
    {
        var s = CreateSession();
        Assert.Null(s.ExecuteAction(P, Leg, DemoFreePlaySession.ActionDeployLeg));
        Assert.Equal(DeployPhase.Extending, Phase(s, Leg));
        Assert.Null(s.ExecuteAction(P, Leg, DemoFreePlaySession.ActionRetractLeg));
        Assert.Equal(DeployPhase.Retracting, Phase(s, Leg));
    }

    [Fact]
    public void DeployActions_RefuseTheWrongKindOfPart()
    {
        var s = CreateSession();
        Assert.NotNull(s.ExecuteAction(P, Tank, DemoFreePlaySession.ActionDeployPanel));
        Assert.NotNull(s.ExecuteAction(P, Panel, DemoFreePlaySession.ActionDeployLeg));
        Assert.NotNull(s.ExecuteAction(P, Tank, DemoFreePlaySession.ActionParachuteDeploy));
        // This panel has no stow state, so it cannot be retracted.
        Assert.NotNull(s.ExecuteAction(P, Panel, DemoFreePlaySession.ActionRetractPanel));
    }

    [Fact]
    public void Panels_GetOneToggle_AndAStaticPanelGetsNone()
    {
        var s = CreateSession();
        var ids = s.GetAvailableActions(P, Panel).Select(a => a.ActionId).ToArray();
        Assert.Equal(new[] { DemoFreePlaySession.ActionDeployPanel }, ids);
        Assert.Null(s.ExecuteAction(P, Panel, DemoFreePlaySession.ActionDeployPanel));
        // No stow state: once deploying there is nothing to press.
        Assert.Empty(s.GetAvailableActions(P, Panel));

        var legIds = s.GetAvailableActions(P, Leg).Select(a => a.ActionId).ToArray();
        Assert.Equal(new[] { DemoFreePlaySession.ActionDeployLeg }, legIds);
        var gear = Assert.Single(s.GetAvailableActions(P, Gear));
        Assert.Equal("Retract gear", gear.Label);

        var fixedPanel = PartCatalogue.FromText("""
            PART
            {
                name = test.fixedPanel
                title = Fixed Panel
                category = Electrical
                mass = 0.01
                MODULE
                {
                    name = ModuleDeployableSolarPanel
                    chargeRate = 1.0
                }
            }
            """).Parts;
        var byName = Periapsis.Data.Parts.SolarPanelData.BuildByPartName(fixedPanel);
        Assert.False(Assert.Single(byName.Values).IsDeployable);

        var retractable = SolarPanelData.BuildByPartName(PartCatalogue.FromText("""
            PART
            {
                name = test.foldingPanel
                title = Folding Panel
                category = Electrical
                mass = 0.01
                MODULE
                {
                    name = ModuleDeployableSolarPanel
                    animationName = deploy
                    chargeRate = 1.0
                }
            }
            """).Parts);
        var folding = Assert.Single(retractable.Values);
        Assert.True(folding.IsDeployable);
        Assert.True(folding.IsRetractable);
    }

    [Fact]
    public void Radiator_StartsRetracted_AndTogglesLikeAnAntenna()
    {
        // Plan 074: radiators get deploy state so their clip can be shown.
        var s = CreateSession();
        Assert.Equal(DeployPhase.Retracted, Phase(s, Radiator));
        var ids = s.GetAvailableActions(P, Radiator).Select(a => a.ActionId).ToArray();
        Assert.Equal(new[] { DemoFreePlaySession.ActionDeployRadiator }, ids);
        Assert.Null(s.ExecuteAction(P, Radiator, DemoFreePlaySession.ActionDeployRadiator));
        Assert.Equal(DeployPhase.Extending, Phase(s, Radiator));
        Run(s, 6.0);
        Assert.Equal(DeployPhase.Extended, Phase(s, Radiator));
        Assert.Null(s.ExecuteAction(P, Radiator, DemoFreePlaySession.ActionRetractRadiator));
        Assert.Equal(DeployPhase.Retracting, Phase(s, Radiator));
        Assert.NotNull(s.ExecuteAction(P, Panel, DemoFreePlaySession.ActionDeployRadiator));
    }

    [Fact]
    public void DeployInProgress_AddsThePartAnimationRateReason_UntilItEnds()
    {
        // Plan 1543: an antenna or panel clip is drawn from each tick, so the high physics rate holds while it moves.
        var s = CreateSession();
        s.SetPhysicsRates(30.0, 10.0);
        s.StepFrame(0.02, 1.0);
        Assert.False(s.PhysicsRateReasons.HasFlag(PhysicsRateReason.PartAnimation));
        Assert.Null(s.ExecuteAction(P, Panel, DemoFreePlaySession.ActionDeployPanel));
        for (var i = 0; i < 100; i++)
            s.StepFrame(0.02, 1.0);
        Assert.Equal(DeployPhase.Extending, Phase(s, Panel));
        Assert.True(s.PhysicsRateReasons.HasFlag(PhysicsRateReason.PartAnimation));
        for (var i = 0; i < 400; i++)
            s.StepFrame(0.02, 1.0);
        Assert.Equal(DeployPhase.Extended, Phase(s, Panel));
        Assert.False(s.PhysicsRateReasons.HasFlag(PhysicsRateReason.PartAnimation));
    }

    [Fact]
    public void DeployPanel_ExtendsOverTheTransitionTime()
    {
        var s = CreateSession();
        Assert.Null(s.ExecuteAction(P, Panel, DemoFreePlaySession.ActionDeployPanel));
        Assert.Equal(DeployPhase.Extending, Phase(s, Panel));
        Run(s, 6.0);
        Assert.Equal(DeployPhase.Extended, Phase(s, Panel));
    }

    [Fact]
    public void Shutdown_stops_thrust_and_effects_and_activate_relights_the_engine()
    {
        // Plan 370: a running engine offers Shutdown (not "already active"); the activated set is the one state thrust and the burning set read.
        var s = CreateSession();
        Assert.Null(s.ExecuteAction(P, Engine, DemoFreePlaySession.ActionActivatePart));
        var full = s.ThrustForceNewtons;
        Assert.True(full > 0);
        var running = s.GetAvailableActions(P, Engine);
        Assert.Contains(running, a => a.ActionId == DemoFreePlaySession.ActionShutdownEngine && a.Enabled);
        Assert.DoesNotContain(running, a => a.ActionId == DemoFreePlaySession.ActionActivatePart);

        Assert.Null(s.ExecuteAction(P, Engine, DemoFreePlaySession.ActionShutdownEngine));
        Assert.Equal(0.0, s.ThrustForceNewtons, 9);
        Assert.False(s.GetPartInfo(P, Engine)!.Value.Engine!.Value.IsActive);
        var off = s.GetAvailableActions(P, Engine);
        Assert.Contains(off, a => a.ActionId == DemoFreePlaySession.ActionActivatePart && a.Enabled);
        Assert.DoesNotContain(off, a => a.ActionId == DemoFreePlaySession.ActionShutdownEngine);
        Assert.NotNull(s.ExecuteAction(P, Engine, DemoFreePlaySession.ActionShutdownEngine));

        Assert.Null(s.ExecuteAction(P, Engine, DemoFreePlaySession.ActionActivatePart));
        Assert.Equal(full, s.ThrustForceNewtons, 6);
    }

    [Fact]
    public void ThrustLimit_ScalesThrust_HalfAndZero()
    {
        var s = CreateSession();
        Assert.Null(s.ExecuteAction(P, Engine, DemoFreePlaySession.ActionActivatePart));
        var full = s.ThrustForceNewtons;
        Assert.True(full > 0);

        Assert.Null(s.ExecuteAction(P, Engine, DemoFreePlaySession.ActionThrustLimit, 0.5));
        Assert.Equal(full * 0.5, s.ThrustForceNewtons, 6);
        Assert.Equal(0.5, s.GetThrustLimit(P, Engine), 12);

        Assert.Null(s.ExecuteAction(P, Engine, DemoFreePlaySession.ActionThrustLimit, 0.0));
        Assert.Equal(0.0, s.ThrustForceNewtons, 9);
    }

    /// <summary>Burn the activated engine at full throttle for one second; return (Δv, fuel used).</summary>
    private static (double DeltaV, double FuelUsed) BurnOneSecond(DemoFreePlaySession s)
    {
        s.UnlimitedPropellant = false;
        double Fuel() => s.PrimaryInventory!.Tanks.Where(t => t.Definition.Name == "LiquidFuel").Sum(t => t.Amount);
        var v0 = s.BuildFlightHudSnapshot()!.Value.OrbitalSpeedMetresPerSecond;
        var f0 = Fuel();
        for (var i = 0; i < 50; i++)
        {
            s.SetControls(new FlightControls(Throttle: 1, Attitude: s.EffectiveAttitude));
            s.Step(0.02);
        }
        return (System.Math.Abs(s.BuildFlightHudSnapshot()!.Value.OrbitalSpeedMetresPerSecond - v0), f0 - Fuel());
    }

    [Fact]
    public void Burning_DrainsPropellant()
    {
        // Plan 077 review: in the live game engines thrust while every tank stays full.
        var s = CreateSession();
        Assert.Null(s.ExecuteAction(P, Engine, DemoFreePlaySession.ActionActivatePart));
        var (dv, used) = BurnOneSecond(s);
        Assert.True(dv > 0.01, "engine should accelerate the craft, dv=" + dv);
        Assert.True(used > 1e-6, "a burning engine must use propellant, used=" + used);
    }

    [Fact]
    public void Burning_DrainsPropellant_WhenTheCraftHasElectricCharge()
    {
        // Plan 077 review: the electrical step stepped the world's pre-step inventory and returned
        // it, refilling every tank the engines had just drained. Only craft with EC run that step.
        var s = CreateSession(PartsWithBattery());
        Assert.True(s.PrimaryInventory!.Tanks.Any(t => t.Definition.Name == "ElectricCharge"),
            "fixture should carry EC");
        Assert.Null(s.ExecuteAction(P, Engine, DemoFreePlaySession.ActionActivatePart));
        var (dv, used) = BurnOneSecond(s);
        Assert.True(dv > 0.01, "engine should accelerate the craft, dv=" + dv);
        Assert.True(used > 1e-6, "a burning engine must use propellant, used=" + used);
    }

    [Fact]
    public void ThrustLimit_HalvesTheAccelerationAndFuelUseOfARealBurn()
    {
        // Plan 077 review: the limiter scaled the reported thrust (and TWR) but the physics flew
        // the per-section thruster groups, which were built without the limits.
        var full = CreateSession();
        Assert.Null(full.ExecuteAction(P, Engine, DemoFreePlaySession.ActionActivatePart));
        var (dvFull, usedFull) = BurnOneSecond(full);

        var half = CreateSession();
        Assert.Null(half.ExecuteAction(P, Engine, DemoFreePlaySession.ActionActivatePart));
        Assert.Null(half.ExecuteAction(P, Engine, DemoFreePlaySession.ActionThrustLimit, 0.5));
        var (dvHalf, usedHalf) = BurnOneSecond(half);

        // Half the thrust on (nearly) the same mass: about half the dv; half the mass flow exactly.
        Assert.InRange(dvHalf / dvFull, 0.45, 0.55);
        Assert.Equal(usedFull * 0.5, usedHalf, 6);
    }

    [Fact]
    public void ThrustLimit_HalvesMassFlow()
    {
        var parts = CreateSession().World.Vessels[P].AssemblyParts!;
        var catalogue = PartCatalogue.FromText(Parts).Parts.ToDictionary(p => p.JoinKey);
        var active = new System.Collections.Generic.HashSet<string> { Engine };
        var full = ActiveEngines.BuildThruster(parts, active, catalogue)!;
        var half = ActiveEngines.BuildThruster(parts, active, catalogue,
            thrustLimits: new System.Collections.Generic.Dictionary<string, double> { [Engine] = 0.5 })!;
        Assert.Equal(full.ThrustForceNewtons * 0.5, half.ThrustForceNewtons, 6);
        Assert.Equal(full.PropellantMassFlowKgPerSec * 0.5, half.PropellantMassFlowKgPerSec, 9);
    }

    [Fact]
    public void ActivatePart_LeavesTheStageCounterAlone()
    {
        var s = CreateSession();
        var stage = s.PrimaryInventory!.CurrentStage;
        Assert.Null(s.ExecuteAction(P, Engine, DemoFreePlaySession.ActionActivatePart));
        Assert.Equal(stage, s.PrimaryInventory!.CurrentStage);
        Assert.Contains(Engine, s.World.Vessels[P].ActivatedPartIds!);
    }

    [Fact]
    public void DecoupleHere_Splits_AndPerPartStateFollowsItsPiece()
    {
        var s = CreateSession();
        Assert.Null(s.ExecuteAction(P, Engine, DemoFreePlaySession.ActionThrustLimit, 0.5));
        Assert.Null(s.ExecuteAction(P, Panel, DemoFreePlaySession.ActionDeployPanel));
        Assert.Null(s.ExecuteAction(P, Dec, DemoFreePlaySession.ActionDecoupleHere));

        Assert.Equal(2, s.VesselCount);
        var primary = s.World.Vessels[P];
        var debris = s.World.Vessels[1];
        Assert.Contains(primary.AssemblyParts!, p => p.PartInstanceId == Panel);
        Assert.Contains(debris.AssemblyParts!, p => p.PartInstanceId == Engine);
        Assert.True(primary.DeployStates!.ContainsKey(Panel));
        Assert.Null(primary.ThrustLimits);
        Assert.Equal(0.5, debris.ThrustLimits![Engine], 12);
    }

    [Fact]
    public void UndockHere_OnAnUndockedPort_IsRefused()
    {
        var s = CreateSession();
        var undock = s.GetAvailableActions(P, Port).Single(a => a.ActionId == DemoFreePlaySession.ActionUndockHere);
        Assert.False(undock.Enabled);
        Assert.NotNull(s.ExecuteAction(P, Port, DemoFreePlaySession.ActionUndockHere));
        Assert.Equal(1, s.VesselCount);
    }

    [Fact]
    public void GoEva_NeedsTheCrewMemberInThatPart()
    {
        var s = CreateSession();
        var name = s.World.Vessels[P].Crew![Pod].Single();
        Assert.NotNull(s.ExecuteAction(P, Tank, DemoFreePlaySession.ActionGoEvaPrefix + name));
        Assert.Equal(1, s.VesselCount);
        Assert.Null(s.ExecuteAction(P, Pod, DemoFreePlaySession.ActionGoEvaPrefix + name));
        Assert.Equal(2, s.VesselCount);
    }

    [Fact]
    public void Dock_ParentsTheCapturedPortUnderTheHostPort_SoUndockCanCutIt()
    {
        // Two port-on-a-pod craft facing each other along +Y, 0.5 m apart.
        CraftAssemblyPart P_(string id, string name, double y, string? parent, Quat rot) =>
            new(id, name, new Pose(new Vec3(0, y, 0), rot), 100, ParentInstanceId: parent);
        var up = Quat.Identity;
        var down = Quat.FromAxisAngle(Vec3.UnitZ, System.Math.PI);
        var host = new[] { P_("a.pod", "test.pod", 0, null, up), P_("a.port", "test.dockingPort", 1, "a.pod", up) };
        var target = new[] { P_("b.pod", "test.pod", 0, null, down), P_("b.port", "test.dockingPort", -1, "b.pod", down) };

        // Equal part masses, so each CoM is the mean position.
        var hostCom = new Vec3(0, 0.5, 0);
        var targetCom = new Vec3(0, -0.5, 0);
        // World: host CoM at origin; target placed so its port sits 0.5 m beyond the host port.
        var hostPortWorld = CraftAssembly.AssemblyToBodyPosition(new Vec3(0, 1, 0) - hostCom);
        var targetPortArm = CraftAssembly.AssemblyToBodyPosition(new Vec3(0, -1, 0) - targetCom);
        var outDir = hostPortWorld.Normalized;
        var targetWorld = hostPortWorld + outDir * 0.5 - targetPortArm;

        var merged = DockingMagnet.MergeTargetIntoHost(host, Quat.Identity, Vec3.Zero, target, Quat.Identity, targetWorld)!;
        Assert.Equal(4, merged.Count);
        var byId = merged.ToDictionary(p => p.PartInstanceId);
        Assert.Equal("a.port", byId["b.port"].ParentInstanceId);
        Assert.Equal("b.port", byId["b.pod"].ParentInstanceId);
    }
}
