// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Linq;
using Periapsis.Data.Parts;
using Periapsis.Data.Tests;
using Periapsis.Sim.Aero;
using Periapsis.Sim.Config;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Resources;
using Periapsis.Sim.Vessel;
using SimWorld = Periapsis.Sim.World.World;
using Xunit;
using Xunit.Abstractions;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 092 Milestone 2: engine modes in flight. Expected thrusts are the authored <c>maxThrust</c> values of the
/// fixtures (85 and 130 kN for the afterburning turbojet layout; 105 and 180 kN for the combined-cycle layout), times
/// the jet scale the same <see cref="JetThrust"/> function gives; flight fixtures follow AGENTS.md (pad launch, a
/// physics config, fuel with real mass).
/// </summary>
public class EngineModesFlight092Tests
{
    private readonly ITestOutputHelper _out;
    public EngineModesFlight092Tests(ITestOutputHelper o) => _out = o;

    private const double Eps = 1e-6;

    private static readonly Dictionary<string, double> Densities = new()
    {
        ["LiquidFuel"] = 5.0,
        ["Oxidizer"] = 5.0,
        ["IntakeAir"] = 5.0,
    };

    // ── Thruster level ────────────────────────────────────────────────────────

    private const string JetPartsText = """
        PART
        {
            name = abJet
            mass = 2
            MODULE
            {
                name = ModuleEnginesFX
                engineID = Dry
                maxThrust = 85
                useVelCurve = True
                useAtmCurve = True
                PROPELLANT
                {
                    name = LiquidFuel
                    ratio = 1
                }
                PROPELLANT
                {
                    name = IntakeAir
                    ratio = 12
                    ignoreForIsp = True
                }
                atmosphereCurve
                {
                    key = 0 4000
                }
                velCurve
                {
                    key = 0 1
                    key = 1 1.5
                }
                atmCurve
                {
                    key = 0 0
                    key = 1 1
                }
            }
            MODULE
            {
                name = ModuleEnginesFX
                engineID = Wet
                maxThrust = 130
                useVelCurve = True
                useAtmCurve = True
                PROPELLANT
                {
                    name = LiquidFuel
                    ratio = 1
                }
                PROPELLANT
                {
                    name = IntakeAir
                    ratio = 12
                    ignoreForIsp = True
                }
                atmosphereCurve
                {
                    key = 0 3000
                }
                velCurve
                {
                    key = 0 1
                    key = 1 1.5
                }
                atmCurve
                {
                    key = 0 0
                    key = 1 1
                }
            }
            MODULE
            {
                name = MultiModeEngine
                primaryEngineID = Dry
                secondaryEngineID = Wet
                autoSwitchAvailable = False
            }
        }

        PART
        {
            name = combined
            mass = 2
            MODULE
            {
                name = ModuleEnginesFX
                engineID = AirBreathing
                maxThrust = 105
                useVelCurve = True
                useAtmCurve = True
                PROPELLANT
                {
                    name = LiquidFuel
                    ratio = 1
                }
                PROPELLANT
                {
                    name = IntakeAir
                    ratio = 15
                    ignoreForIsp = True
                }
                atmosphereCurve
                {
                    key = 0 3200
                }
                velCurve
                {
                    key = 0 1
                    key = 1 1.5
                }
                atmCurve
                {
                    key = 0 0
                    key = 1 1
                }
            }
            MODULE
            {
                name = ModuleEnginesFX
                engineID = ClosedCycle
                maxThrust = 180
                PROPELLANT
                {
                    name = LiquidFuel
                    ratio = 0.9
                }
                PROPELLANT
                {
                    name = Oxidizer
                    ratio = 1.1
                }
                atmosphereCurve
                {
                    key = 0 305
                    key = 1 275
                }
            }
            MODULE
            {
                name = MultiModeEngine
                primaryEngineID = AirBreathing
                secondaryEngineID = ClosedCycle
            }
        }
        """;

    private static CraftAssemblyPart[] One(string partName) => new[]
    {
        new CraftAssemblyPart("eng", partName, new Pose(Vec3.Zero, Quat.Identity), 1.0, Stage: 0),
    };

    private static HashSet<string> Active() => new(StringComparer.Ordinal) { "eng" };

    private static Dictionary<string, bool> Secondary() => new(StringComparer.Ordinal) { ["eng"] = true };

    [Fact]
    public void Turbojet_dry_and_wet_give_their_authored_thrust_times_the_same_jet_scale()
    {
        var cat = PartCatalogue.FromText(JetPartsText).ByName;
        var dry = ActiveEngines.BuildThruster(One("abJet"), Active(), cat, Densities)!;
        var wet = ActiveEngines.BuildThruster(One("abJet"), Active(), cat, Densities, engineModes: Secondary())!;

        // Static at sea level: Mach 0, density ratio 1.
        var cond = new JetConditions(0.0, 1.0);
        var dryScale = JetThrust.Scale(dry.JetTerms, cond);
        var wetScale = JetThrust.Scale(wet.JetTerms, cond);

        Assert.Equal(85_000.0, dry.ThrustForceNewtons, 3);
        Assert.Equal(130_000.0, wet.ThrustForceNewtons, 3);
        Assert.Equal(85_000.0 * dryScale, dry.ThrustForceNewtons * dryScale, 3);
        Assert.Equal(130.0 / 85.0, (wet.ThrustForceNewtons * wetScale) / (dry.ThrustForceNewtons * dryScale), 6);
        // Both run the same curves, so the scale itself is the same at the same conditions.
        Assert.Equal(dryScale, wetScale, 9);
        // The afterburning mode burns more.
        Assert.True(wet.PropellantMassFlowKgPerSec > dry.PropellantMassFlowKgPerSec);
    }

    [Fact]
    public void An_engine_not_in_the_map_stays_primary_and_the_map_is_per_part()
    {
        var cat = PartCatalogue.FromText(JetPartsText).ByName;
        var other = new Dictionary<string, bool>(StringComparer.Ordinal) { ["somewhereElse"] = true };
        var t = ActiveEngines.BuildThruster(One("abJet"), Active(), cat, Densities, engineModes: other)!;
        Assert.Equal(85_000.0, t.ThrustForceNewtons, 3);
    }

    [Fact]
    public void Combined_cycle_secondary_pushes_with_zero_density_and_the_air_mode_does_not()
    {
        var cat = PartCatalogue.FromText(JetPartsText).ByName;
        const double radius = 600000;
        ResourceInventory Inv() => new(1000, new[]
        {
            ResourceTank.Create(ResourceDefinition.Create("LiquidFuel", 5.0), 400, 400),
            ResourceTank.Create(ResourceDefinition.Create("Oxidizer", 5.0), 400, 400),
            ResourceTank.Create(ResourceDefinition.Create("IntakeAir", 5.0), 100, 100),
        });

        double DeltaV(Dictionary<string, bool>? modes)
        {
            var inv = Inv();
            var groups = ActiveEngines.BuildThrusterGroups(One("combined"), Active(), cat, null, inv, Densities, engineModes: modes);
            var combined = ActiveEngines.BuildThruster(One("combined"), Active(), cat, Densities, engineModes: modes)!;
            var state = new PhysicsState(1, new Vec3(radius + 1e6, 0, 0), Vec3.Zero, 0, inv.TotalMassKg);
            var (after, _, _) = PoweredPhysics.Step(
                state, inv, mu: 0, deltaTime: 1.0, thruster: combined, firing: true,
                thrustDirectionOverride: Vec3.UnitX, thrusterGroups: groups);
            return after.Velocity.X;
        }

        Assert.True(System.Math.Abs(DeltaV(null)) < 1e-9);
        var dv = DeltaV(Secondary());
        Assert.True(dv > 0.01, $"closed-cycle mode gave dv {dv} in vacuum");
        // 180 kN authored thrust on the vessel's mass: dv over one second is F/m within the burn's mass loss.
        var mass = Inv().TotalMassKg;
        Assert.InRange(dv, 180_000.0 / mass * 0.99, 180_000.0 / mass * 1.05);
    }

    // ── Auto-switch rule ──────────────────────────────────────────────────────

    [Fact]
    public void WantSecondary_switches_below_the_low_threshold_and_back_above_the_high_one_with_hysteresis()
    {
        Assert.False(EngineModes.WantSecondary(false, 0.5, true, true));
        Assert.True(EngineModes.WantSecondary(false, 0.0, true, true));
        Assert.True(EngineModes.WantSecondary(false, EngineModes.AutoSwitchToSecondaryBelow - 0.001, true, true));
        Assert.False(EngineModes.WantSecondary(false, EngineModes.AutoSwitchToSecondaryBelow + 0.001, true, true));

        // Between the thresholds neither mode moves.
        var mid = (EngineModes.AutoSwitchToSecondaryBelow + EngineModes.AutoSwitchToPrimaryAbove) / 2;
        Assert.False(EngineModes.WantSecondary(false, mid, true, true));
        Assert.True(EngineModes.WantSecondary(true, mid, true, true));

        // Back to primary only once it recovers above the high threshold.
        Assert.True(EngineModes.WantSecondary(true, EngineModes.AutoSwitchToPrimaryAbove - 0.001, true, true));
        Assert.False(EngineModes.WantSecondary(true, EngineModes.AutoSwitchToPrimaryAbove + 0.001, true, true));
    }

    [Fact]
    public void WantSecondary_respects_starved_mixes_and_ignores_primaries_without_jet_terms()
    {
        // Primary starved while its scale is fine: go secondary. Not when the secondary cannot be fed either.
        Assert.True(EngineModes.WantSecondary(false, 0.9, primaryFed: false, secondaryFed: true));
        Assert.False(EngineModes.WantSecondary(false, 0.0, primaryFed: true, secondaryFed: false));
        // A recovered primary that is starved does not get chosen.
        Assert.True(EngineModes.WantSecondary(true, 0.9, primaryFed: false, secondaryFed: true));
        // No jet terms: never moves, either way round.
        Assert.False(EngineModes.WantSecondary(false, null, true, true));
        Assert.True(EngineModes.WantSecondary(true, null, true, true));
    }

    [Fact]
    public void IsAutoSwitchOn_defaults_on_unless_the_part_says_it_is_unavailable()
    {
        var available = new MultiModeSpec("A", "B", true);
        var unavailable = new MultiModeSpec("A", "B", false);
        Assert.True(EngineModes.IsAutoSwitchOn(available, null, "p"));
        Assert.False(EngineModes.IsAutoSwitchOn(available, new Dictionary<string, bool> { ["p"] = false }, "p"));
        Assert.True(EngineModes.IsAutoSwitchOn(available, new Dictionary<string, bool> { ["q"] = false }, "p"));
        Assert.False(EngineModes.IsAutoSwitchOn(unavailable, new Dictionary<string, bool> { ["p"] = true }, "p"));
    }

    // ── Craft file, world, saves ──────────────────────────────────────────────

    [Fact]
    public void Craft_file_modes_are_read_sparse_secondary_only_with_explicit_auto_switch()
    {
        var doc = Periapsis.Data.Craft.CraftDocument.Parse(CraftText(runningPrimary: "False", autoSwitch: "False"));
        CraftDeployStates.ReadEngineModes(doc, out var modes, out var auto);
        Assert.Equal(true, Assert.Single(modes).Value);
        Assert.Equal("test.rapier_2", Assert.Single(modes).Key);
        Assert.False(auto["test.rapier_2"]);

        var primary = Periapsis.Data.Craft.CraftDocument.Parse(CraftText(runningPrimary: "True", autoSwitch: "True"));
        CraftDeployStates.ReadEngineModes(primary, out var m2, out var a2);
        Assert.Empty(m2);
        Assert.True(a2["test.rapier_2"]);
    }

    [Fact]
    public void Modes_survive_a_flight_save_round_trip_and_a_split_keeps_each_piece_its_own()
    {
        var bodies = new List<Periapsis.Sim.Bodies.BodyRecord>
        {
            new(1, 3.5316e14, 1e18, null, 6.957e8),
            new(5, 3.2e12, 1e11, 1, 6.371e6),
        };
        var el = new Periapsis.Sim.Orbit.OrbitalElements(250000, 0.0, 0.0, 0.0, 0.0, 0.0, 1000.0, 5);
        var parts = new List<CraftAssemblyPart>
        {
            new("pod_1", "test.pod", new Pose(Vec3.Zero, Quat.Identity), 0.8, Stage: 0),
            new("eng_a", "combined", new Pose(new Vec3(0, -1, 0), Quat.Identity), 2.0, Stage: 0),
            new("eng_b", "combined", new Pose(new Vec3(0, -2, 0), Quat.Identity), 2.0, Stage: 0),
        };
        var inv = new ResourceInventory(1.0, new[] { new ResourceTank(new ResourceDefinition("LiquidFuel", 0.005), 100, 100) });
        var positions = bodies.ToDictionary(b => b.Id, _ => Vec3.Zero);
        var world = new SimWorld(bodies, positions, 1000.0);
        world.AddVessel(new RailsVessel(5, el, 1000.0, "Plane"), inv, new[] { "test.pod", "combined", "combined" }, "ORBITING", parts, Quat.Identity, onRails: true);
        world.SetEngineModes(0, new Dictionary<string, bool> { ["eng_a"] = true });
        world.SetEngineAutoSwitch(0, new Dictionary<string, bool> { ["eng_a"] = false, ["eng_b"] = true });

        var loaded = SimWorld.FromFlightSave(world.ToFlightSaveText(), bodies);
        var v = loaded.Vessels[0];
        Assert.True(v.EngineModes!["eng_a"]);
        Assert.False(v.EngineModes.ContainsKey("eng_b"));
        Assert.False(v.EngineAutoSwitch!["eng_a"]);
        Assert.True(v.EngineAutoSwitch["eng_b"]);

        // Clear: null round-trips as absent.
        world.SetEngineModes(0, null);
        world.SetEngineAutoSwitch(0, null);
        var cleared = SimWorld.FromFlightSave(world.ToFlightSaveText(), bodies).Vessels[0];
        Assert.Null(cleared.EngineModes);
        Assert.Null(cleared.EngineAutoSwitch);
    }

    // ── Session ───────────────────────────────────────────────────────────────

    private const string SessionPartsText = """
        PART
        {
            name = test.pod
            title = Test Pod
            category = Pods
            mass = 0.8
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
            name = test.rapier
            title = Test Combined Engine
            category = Engine
            mass = 1.5
            MODULE
            {
                name = ModuleEnginesFX
                engineID = AirBreathing
                maxThrust = 105
                useAtmCurve = True
                PROPELLANT
                {
                    name = LiquidFuel
                    ratio = 1
                }
                atmosphereCurve
                {
                    key = 0 3200
                }
                atmCurve
                {
                    key = 0 0
                    key = 1 0
                }
            }
            MODULE
            {
                name = ModuleEnginesFX
                engineID = ClosedCycle
                maxThrust = 180
                PROPELLANT
                {
                    name = LiquidFuel
                    ratio = 0.9
                }
                PROPELLANT
                {
                    name = Oxidizer
                    ratio = 1.1
                }
                atmosphereCurve
                {
                    key = 0 305
                    key = 1 275
                }
            }
            MODULE
            {
                name = MultiModeEngine
                primaryEngineID = AirBreathing
                secondaryEngineID = ClosedCycle
            }
            RESOURCE
            {
                name = LiquidFuel
                amount = 800
                maxAmount = 800
                flowMode = ALL_VESSEL
            }
            RESOURCE
            {
                name = Oxidizer
                amount = 800
                maxAmount = 800
                flowMode = ALL_VESSEL
            }
        }
        """;

    // Stock densities, t per unit: 5 kg per unit, so 800 units is 4 t.
    private const string StockResourcesText = """
        RESOURCE_DEFINITION
        {
            name = LiquidFuel
            density = 0.005
        }
        RESOURCE_DEFINITION
        {
            name = Oxidizer
            density = 0.005
        }
        RESOURCE_DEFINITION
        {
            name = ElectricCharge
            density = 0
        }
        """;

    private static string CraftText(string? runningPrimary = null, string? autoSwitch = null)
    {
        var module = runningPrimary is null && autoSwitch is null
            ? ""
            : $@"
    MODULE
    {{
        name = MultiModeEngine
        {(runningPrimary is null ? "" : "runningPrimary = " + runningPrimary)}
        {(autoSwitch is null ? "" : "autoSwitch = " + autoSwitch)}
    }}";
        return $@"ship = Mode Test
version = periapsis-test
type = VAB

PART
{{
    part = test.pod_1
    pos = 0,0,0
    rot = 0,0,0,1
    link = test.rapier_2
}}
PART
{{
    part = test.rapier_2
    pos = 0,-2,0
    rot = 0,0,0,1
    link = test.pod_1{module}
}}
";
    }

    private const string DecouplerCraftText = """
        ship = Split Test
        version = periapsis-test
        type = VAB

        PART
        {
            part = test.pod_1
            pos = 0,0,0
            rot = 0,0,0,1
            link = test.decoupler_2
        }
        PART
        {
            part = test.decoupler_2
            pos = 0,-1,0
            rot = 0,0,0,1
            link = test.rapier_3
        }
        PART
        {
            part = test.rapier_3
            pos = 0,-2,0
            rot = 0,0,0,1
            MODULE
            {
                name = MultiModeEngine
                runningPrimary = False
                autoSwitch = True
            }
        }
        """;

    private const int P = DemoFreePlaySession.PrimaryVesselIndex;
    private const string Eng = "test.rapier_2";

    private static DemoFreePlaySession Session(string craftText)
    {
        var catalogue = PartCatalogue.FromText(SessionPartsText);
        var densities = CraftResourceBuilder.DensityMap(ResourceDefinitionConfig.ParseAll(StockResourcesText));
        var dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "periapsis-092-" + System.Guid.NewGuid().ToString("N"));
        System.IO.Directory.CreateDirectory(dir);
        var craftPath = System.IO.Path.Combine(dir, "modes.craft");
        System.IO.File.WriteAllText(craftPath, craftText);
        // A pad launch, not an orbital fixture: an orbital coast is handed to rails, which runs no powered step
        // (so no auto-switch and no burn). The physics config is what AttitudeDynamicsActive needs (AGENTS.md).
        return DemoFreePlaySession.Create(
            bodyId: 2,
            altitudeAboveSurface: 0,
            bodiesConfigText: TestCraftHelper.TestBodiesText,
            spawnOnPad: true,
            elevationSampler: null,
            externalCraftPath: craftPath,
            externalPartCatalogue: catalogue,
            externalResourceDensities: densities,
            physicsConfig: DragCubeSamplerTests.Fixture());
    }

    private static double Oxidizer(DemoFreePlaySession s) =>
        s.PrimaryInventory!.Tanks.Where(t => t.Definition.Name == "Oxidizer").Sum(t => t.Amount);

    private static void Burn(DemoFreePlaySession s, int steps)
    {
        s.UnlimitedPropellant = false;
        s.SetControls(s.CurrentControls with { Throttle = 1.0 });
        for (var i = 0; i < steps; i++)
            s.Step(0.02);
    }

    [Fact]
    public void Launch_starts_primary_when_the_craft_says_nothing()
    {
        var s = Session(CraftText());
        Assert.False(s.IsEngineSecondaryMode(P, Eng));
        Assert.Null(s.World.Vessels[P].EngineModes);
    }

    [Fact]
    public void Launch_reads_runningPrimary_false_and_autoSwitch_from_the_craft()
    {
        var s = Session(CraftText(runningPrimary: "False", autoSwitch: "False"));
        Assert.True(s.IsEngineSecondaryMode(P, Eng));
        Assert.False(s.World.Vessels[P].EngineAutoSwitch![Eng]);
        // Secondary thrust is the authored closed-cycle figure: 180 kN.
        Assert.Equal(180_000.0, s.ThrustForceNewtons, 3);
    }

    [Fact]
    public void Air_mode_with_no_thrust_auto_switches_to_the_rocket_mode_and_burns_oxidizer()
    {
        var s = Session(CraftText());
        Assert.Equal(105_000.0, s.ThrustForceNewtons, 3);
        var ox0 = Oxidizer(s);

        Burn(s, 10);

        Assert.True(s.IsEngineSecondaryMode(P, Eng), "the dead air mode never handed over");
        Assert.Equal(180_000.0, s.ThrustForceNewtons, 3);
        Assert.True(Oxidizer(s) < ox0 - 1e-6, $"oxidizer {ox0} -> {Oxidizer(s)}: the rocket mode burned nothing");
    }

    [Fact]
    public void With_auto_switch_off_the_dead_air_mode_stays_and_burns_no_oxidizer()
    {
        var s = Session(CraftText());
        Assert.Null(s.ExecuteAction(P, Eng, DemoFreePlaySession.ActionToggleEngineAutoSwitch));
        Assert.False(s.World.Vessels[P].EngineAutoSwitch![Eng]);
        var ox0 = Oxidizer(s);

        Burn(s, 10);

        Assert.False(s.IsEngineSecondaryMode(P, Eng));
        Assert.Equal(ox0, Oxidizer(s), 9);
    }

    [Fact]
    public void Mode_toggle_action_switches_both_ways_relabels_and_rebuilds_thrust_but_not_the_throttle()
    {
        var s = Session(CraftText());
        Assert.Null(s.ExecuteAction(P, Eng, DemoFreePlaySession.ActionToggleEngineAutoSwitch));
        s.SetControls(s.CurrentControls with { Throttle = 0.6 });

        string Label() => s.GetAvailableActions(P, Eng).Single(a => a.ActionId == DemoFreePlaySession.ActionToggleEngineMode).Label;
        Assert.Equal("Mode: AirBreathing", Label());
        Assert.Equal(105_000.0, s.ThrustForceNewtons, 3);

        Assert.Null(s.ExecuteAction(P, Eng, DemoFreePlaySession.ActionToggleEngineMode));
        Assert.True(s.IsEngineSecondaryMode(P, Eng));
        Assert.Equal("Mode: ClosedCycle", Label());
        Assert.Equal(180_000.0, s.ThrustForceNewtons, 3);
        Assert.Equal(0.6, s.CurrentControls.Throttle, 12);

        Assert.Null(s.ExecuteAction(P, Eng, DemoFreePlaySession.ActionToggleEngineMode));
        Assert.False(s.IsEngineSecondaryMode(P, Eng));
        Assert.Null(s.World.Vessels[P].EngineModes);   // sparse: primary is not stored
        Assert.Equal(105_000.0, s.ThrustForceNewtons, 3);
    }

    [Fact]
    public void Mode_actions_are_offered_on_multi_mode_parts_only()
    {
        var s = Session(CraftText());
        var actions = s.GetAvailableActions(P, Eng).Select(a => a.ActionId).ToList();
        Assert.Contains(DemoFreePlaySession.ActionToggleEngineMode, actions);
        Assert.Contains(DemoFreePlaySession.ActionToggleEngineAutoSwitch, actions);
        Assert.DoesNotContain(DemoFreePlaySession.ActionToggleEngineMode,
            s.GetAvailableActions(P, "test.pod_1").Select(a => a.ActionId));
        Assert.NotNull(s.ExecuteAction(P, "test.pod_1", DemoFreePlaySession.ActionToggleEngineMode));
    }

    [Fact]
    public void Decoupling_keeps_the_mode_with_the_piece_that_carries_the_engine()
    {
        var s = Session(DecouplerCraftText);
        Assert.True(s.IsEngineSecondaryMode(P, "test.rapier_3"));

        Assert.Null(s.ExecuteAction(P, "test.decoupler_2", DemoFreePlaySession.ActionDecoupleHere));

        Assert.Equal(2, s.VesselCount);
        var primary = s.World.Vessels[P];
        var debris = s.World.Vessels[1];
        Assert.Contains(debris.AssemblyParts!, p => p.PartInstanceId == "test.rapier_3");
        Assert.Null(primary.EngineModes);
        Assert.True(debris.EngineModes!["test.rapier_3"]);
        Assert.True(debris.EngineAutoSwitch!["test.rapier_3"]);
        Assert.Null(primary.EngineAutoSwitch);
    }
}
