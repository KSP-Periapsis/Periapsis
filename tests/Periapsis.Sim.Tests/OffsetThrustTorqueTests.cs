// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.IO;
using System.Linq;
using Periapsis.Data.Parts;
using Periapsis.Data.Physics;
using Periapsis.Data.Scene;
using Periapsis.Sim.Config;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Resources;
using Xunit;
using Xunit.Abstractions;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 1656: thrust whose line misses the centre of mass turns the craft. The owner's craft: the high-efficiency atomic
/// engine (no gimbal) under three small liquid-fuel fuselages, the two side ones on radial decouplers with fuel lines into
/// the centre one, one side tank at 82 % and the other empty, a probe core with no reaction wheel on top. Fired in vacuum
/// with assist off and no input, the craft must turn at r x F / I from its live centre of mass; with both side tanks at the
/// same level it must not turn.
/// </summary>
[Trait("Tier", "Install")]
public class OffsetThrustTorqueTests
{
    private readonly ITestOutputHelper _out;

    public OffsetThrustTorqueTests(ITestOutputHelper output) => _out = output;

    private static string Craft(double leftFuel, double rightFuel)
    {
        static string Res(double lf) =>
            $" RESOURCE\n {{\n  name = LiquidFuel\n  amount = {lf.ToString(System.Globalization.CultureInfo.InvariantCulture)}\n  maxAmount = 400\n  flowState = True\n }}\n";
        static string Part(string id, string pos, string links, int stage, string extra = "") =>
            $"PART\n{{\n part = {id}\n pos = {pos}\n rot = 0,0,0,1\n istg = {stage}\n{links}{extra}}}\n";
        static string Line(string id, string pos, string parent, int target) =>
            $"PART\n{{\n part = {id}\n pos = {pos}\n rot = 0,0,0,1\n istg = -1\n srfN = srfAttach,{parent}\n PARTDATA\n {{\n  tgt = {target}\n }}\n}}\n";
        var text = "ship = Offset Thrust\nversion = 1.12.5\ntype = VAB\n";
        text += Part("probeCoreSphere_v2_1", "0,1.1,0", " link = MK1Fuselage_2\n", -1);
        text += Part("MK1Fuselage_2", "0,0,0", " link = radialDecoupler_3\n link = radialDecoupler_4\n link = nuclearEngine_7\n", 1, Res(400));
        // The engine is the first stage (the highest number fires first), the decouplers the next.
        text += Part("radialDecoupler_3", "0.7,0,0", " link = MK1Fuselage_5\n", 0);
        text += Part("radialDecoupler_4", "-0.7,0,0", " link = MK1Fuselage_6\n", 0);
        text += Part("MK1Fuselage_5", "1.35,0,0", " link = fuelLine_8\n", 1, Res(leftFuel));
        text += Part("MK1Fuselage_6", "-1.35,0,0", " link = fuelLine_9\n", 1, Res(rightFuel));
        text += Part("nuclearEngine_7", "0,-2.34133,0", "", 1);
        text += Line("fuelLine_8", "1.0,0.5,0", "MK1Fuselage_5", 2) + Line("fuelLine_9", "-1.0,0.5,0", "MK1Fuselage_6", 2);
        return text;
    }

    private static DemoFreePlaySession Session(double leftFuel, double rightFuel)
    {
        var root = Periapsis.Data.Tests.KspCorpus.InstallRootRequired;
        var dir = Path.Combine(TestTemp.Root, "periapsis-offset-thrust-" + System.Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var craftPath = Path.Combine(dir, "offset.craft");
        File.WriteAllText(craftPath, Craft(leftFuel, rightFuel));
        var gameData = Path.Combine(root, "GameData");
        var (catalogue, _) = InstallCache.PartCatalogueFrom(gameData);
        // An orbit, out of the air: the only moment on the craft is the thrust's.
        return DemoFreePlaySession.Create(
            bodyId: StockBodyConfigGenerator.GetBodyId("Kerbin"),
            altitudeAboveSurface: 150_000,
            bodiesConfigText: InstallCache.StockBodiesText(Path.Combine(root, "KSP_x64_Data")),
            externalCraftPath: craftPath,
            externalPartCatalogue: catalogue,
            externalResourceDensities: ResourceDefinitionConfig.DensitiesKgPerUnitFromDirectory(gameData),
            physicsConfig: PhysicsConfig.ParseFile(Path.Combine(root, "Physics.cfg")),
            dragCubes: DragCubeSet.ParseFile(Path.Combine(root, "PartDatabase.cfg")));
    }

    /// <summary>Fire for <paramref name="seconds"/> and return (measured, expected) angular acceleration in rad/s².</summary>
    private (double Measured, double Expected) Fire(double leftFuel, double rightFuel, double seconds = 0.5)
    {
        var s = Session(leftFuel, rightFuel);
        s.StabilityAssistEnabled = false;
        s.SetControls(s.CurrentControls with { Throttle = 1.0, StageRequested = true });
        const double dt = 1.0 / 30.0;

        // Two ticks to stage, light the engine and engage the attitude dynamics; measure from there.
        s.Step(dt);
        s.SetControls(s.CurrentControls with { Throttle = 1.0, StageRequested = false });
        s.Step(dt);
        Assert.True(s.AttitudeDynamicsActive, "attitude dynamics never engaged: the torque would be measured on the kinematic integrator");
        var w0 = s.AngularVelocity;

        // Expected from the live centre of mass, the engine's place and the vacuum thrust.
        var parts = s.World.Vessels[DemoFreePlaySession.PrimaryVesselIndex].AssemblyParts!;
        var com = Vec3.Zero;
        var mass = 0.0;
        foreach (var p in parts)
        {
            var m = (p.MassKg ?? 0) + p.CrewMassKg;
            com += p.LocalPose.Position * m;
            mass += m;
        }
        com /= mass;
        var body = DemoFreePlaySession.ToBodyFrameAboutCom(parts, com);
        var engine = body.First(p => p.PartInstanceId.StartsWith("nuclearEngine", System.StringComparison.Ordinal)).LocalPose.Position;
        var inertia = s.MomentOfInertiaAboutCom;
        var thrust = 60_000.0;
        var expected = Vec3.Cross(engine, s.ThrustAxisBody * thrust).Magnitude / inertia;

        var steps = (int)System.Math.Round(seconds / dt);
        for (var i = 0; i < steps; i++)
            s.Step(dt);
        Assert.True(s.AttitudeDynamicsActive);
        Assert.NotEmpty(s.BurningEnginePartIds);
        var measured = (s.AngularVelocity - w0).Magnitude / (steps * dt);
        _out.WriteLine($"fuel {leftFuel}/{rightFuel}: CoM off-axis arm {Vec3.Cross(engine, s.ThrustAxisBody).Magnitude:F4} m, I {inertia:F0} kg m^2, " +
                       $"mass {parts.Sum(p => (p.MassKg ?? 0) + p.CrewMassKg):F0} kg, measured {measured:F5} rad/s^2, expected {expected:F5} rad/s^2");
        return (measured, expected);
    }

    [InstallFact]
    public void An_engine_whose_thrust_misses_the_centre_of_mass_turns_the_craft()
    {
        var (measured, expected) = Fire(leftFuel: 328, rightFuel: 0);
        Assert.True(expected > 0.1, $"the fixture's expected angular acceleration {expected} is too small to test");
        Assert.True(System.Math.Abs(measured - expected) < 0.10 * expected,
            $"measured {measured:F5} rad/s^2 against r x F / I = {expected:F5} rad/s^2");
    }

    [InstallFact]
    public void Even_side_tanks_put_the_thrust_through_the_centre_of_mass_and_give_no_turn()
    {
        var (measured, expected) = Fire(leftFuel: 164, rightFuel: 164);
        Assert.True(expected < 1e-3, $"symmetric craft expected {expected}");
        Assert.True(measured < 1e-3, $"symmetric craft turned at {measured:F5} rad/s^2");
    }

    [Fact]
    public void Centre_of_thrust_weights_groups_by_thrust_and_shares_it_between_engines()
    {
        var mix = new[] { new PropellantMixEntry("LiquidFuel", 1.0) };
        var big = new ActiveEngines.ThrusterGroup(new SimpleThruster(mix, 300, 3000.0 / (300 * SimpleThruster.StandardGravity)), new HashSet<int>(), new[] { 0, 1 });
        var small = new ActiveEngines.ThrusterGroup(new SimpleThruster(mix, 300, 1000.0 / (300 * SimpleThruster.StandardGravity)), new HashSet<int>(), new[] { 2 });
        CraftAssemblyPart P(string id, double x) => new(id, "e", new Pose(new Vec3(x, 0, 0), Quat.Identity), MassKg: 1);
        var parts = new[] { P("a", 1), P("b", 3), P("c", -4) };
        var c = PoweredPhysics.CentreOfThrustBody(new[] { big, small }, parts);
        Assert.NotNull(c);
        // big: 3000 N over x = 1 and 3 (mean 2); small: 1000 N at -4. (3000 * 2 - 4000) / 4000 = 0.5.
        Assert.True(System.Math.Abs(c!.Value.X - 0.5) < 1e-9, $"centre of thrust {c.Value.X}");
        Assert.Null(PoweredPhysics.CentreOfThrustBody(null, parts));
    }
}
