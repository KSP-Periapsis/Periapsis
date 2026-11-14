// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.IO;
using Periapsis.Data.Geometry;
using Periapsis.Data.Parts;
using Periapsis.Sim.Aero;
using Periapsis.Sim.Config;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Presentation;
using Xunit;
using Xunit.Abstractions;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 281: the sim flies the craft as built. A craft with a part on one side shows it: the craft file's numbers are the game's left-handed ones, and
/// the sim once read them right-handed, so a part drawn on the craft's right acted from its left.
/// <para>
/// "Right" is fixed independently of the sim: the craft file's +X is the side the editor draws a part on to the pilot's right (the Unity root and the
/// Godot part poses draw the file's numbers as built, <c>docs/23</c>), and the pilot's right in the sim's right-handed frame is <c>nose x up</c>
/// (plan 278, <c>TurnDirection278Tests</c>). Each expectation below is physics stated against that right, never another number the sim made:
/// <list type="bullet">
/// <item>an engine on the right pushes the right side forward: the nose turns to the left;</item>
/// <item>a heavy tank on the right puts the centre of mass on the right, so a centred engine pushes from the left of it: the nose turns to the right;</item>
/// <item>an RCS block on the right that must yaw the craft to the right does it by pushing backward.</item>
/// </list>
/// </para>
/// </summary>
public class AsymmetricCraft281Tests
{
    private readonly ITestOutputHelper _out;

    public AsymmetricCraft281Tests(ITestOutputHelper output) => _out = output;

    // No gimbal, no reaction wheels, no RCS: the only torque is the engine's own off-centre thrust.
    private const string PartsText = """
        PART
        {
            name = test.pod
            title = Test Pod
            category = Pods
            mass = 0.8
        }

        PART
        {
            name = test.tank
            title = Test Heavy Tank
            category = Propulsion
            mass = 5
        }

        PART
        {
            name = test.engine
            title = Test Engine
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
            RESOURCE
            {
                name = LiquidFuel
                amount = 200000
                maxAmount = 200000
                flowMode = ALL_VESSEL
                stage = 0
            }
        }
        """;

    // The pod and a heavy tank 1.5 m to the craft's right (file +X).
    private const string TankRightCraft = """
        ship = Tank Right
        version = periapsis-test
        type = VAB

        PART
        {
            part = test.pod_1
            pos = 0,0,0
            rot = 0,0,0,1
            link = test.tank_2
        }

        PART
        {
            part = test.tank_2
            pos = 1.5,-1,0
            rot = 0,0,0,1
            link = test.pod_1
        }
        """;

    // The pod and a centred engine turned 30 degrees about the file's Z axis: the file's rotation turns the engine's +Y (its thrust axis) toward file -X,
    // which is the craft's left.
    private const string EngineTiltedCraft = """
        ship = Engine Tilted
        version = periapsis-test
        type = VAB

        PART
        {
            part = test.pod_1
            pos = 0,0,0
            rot = 0,0,0,1
            link = test.engine_2
        }

        PART
        {
            part = test.engine_2
            pos = 0,-2,0
            rot = 0,0,0.258819045,0.965925826
            istg = 0
            link = test.pod_1
        }
        """;

    private static DemoFreePlaySession Session(string craftText)
    {
        var catalogue = PartCatalogue.FromText(PartsText);
        var densities = CraftResourceBuilder.DensityMap(ResourceDefinitionConfig.ParseAll(TestCraftHelper.TestResourcesText));
        var dir = Path.Combine(TestTemp.Root, "periapsis-asym281-" + System.Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var craftPath = Path.Combine(dir, "asym.craft");
        File.WriteAllText(craftPath, craftText);
        var session = DemoFreePlaySession.Create(
            bodyId: 2,
            altitudeAboveSurface: 200_000,
            bodiesConfigText: TestCraftHelper.TestBodiesText,
            spawnOnPad: false,
            elevationSampler: null,
            externalCraftPath: craftPath,
            externalPartCatalogue: catalogue,
            externalResourceDensities: densities,
            physicsConfig: DragCubeSamplerTests.Fixture());
        session.StabilityAssistEnabled = false;
        return session;
    }

    /// <summary>The craft's nose and its physical right (<c>nose x up</c>) in the inertial frame.</summary>
    private static (Vec3 Nose, Vec3 Right) Axes(DemoFreePlaySession session)
    {
        var attitude = session.ControlAttitude;
        var nose = attitude.Rotate(Vec3.UnitZ).Normalized;
        var up = attitude.Rotate(Vec3.UnitY).Normalized;
        return (nose, Vec3.Cross(nose, up).Normalized);
    }

    /// <summary>The velocity change along the craft's physical right over a burn at full throttle (negative: toward its left).</summary>
    private double VelocityTowardRight(string craftText, int steps = 40)
    {
        var session = Session(craftText);
        var (nose0, right0) = Axes(session);
        Assert.True(session.TryGetPrimaryRelativeState(out var before, out _));
        for (var i = 0; i < steps; i++)
        {
            session.SetControls(session.CurrentControls with { Throttle = 1.0, StageRequested = i == 0 });
            session.Step(0.05);
        }
        Assert.True(session.IsThrusting, "the engine must be burning, or the test measures nothing");
        Assert.True(session.TryGetPrimaryRelativeState(out var after, out _));
        var delta = after.Velocity - before.Velocity;
        _out.WriteLine($"velocity change {delta.Magnitude:F2} m/s: {Vec3.Dot(delta, nose0):F2} along the nose, {Vec3.Dot(delta, right0):F2} toward the right");
        return Vec3.Dot(delta, right0);
    }

    [Fact]
    public void An_engine_tilted_toward_the_left_pushes_the_craft_toward_its_left()
    {
        // Plan 1656: the tilted line misses the centre of mass, so the craft now turns hard while it burns and over two seconds the push
        // swings round (2.68 m/s toward the right after 40 ticks). Measure the first three ticks, while the nose has barely moved.
        var toRight = VelocityTowardRight(EngineTiltedCraft, steps: 3);
        Assert.True(toRight < -1.0, $"an engine whose axis is turned toward the craft's left must push it left; it moved {toRight:F2} m/s toward the right");
    }

    [Fact]
    public void The_centre_of_mass_of_a_craft_with_a_heavy_tank_on_the_right_is_on_the_right()
    {
        var catalogue = PartCatalogue.FromText(PartsText);
        var assembly = CraftAssembly.Build(Periapsis.Data.Craft.CraftDocument.Parse(TankRightCraft), catalogue);
        // The craft's right in the body frame is nose x up with nose +Z and up +Y: the body's -X.
        var bodyCom = CraftAssembly.AssemblyToBodyPosition(assembly.CentreOfMass);
        var nose = Vec3.UnitZ;
        var up = Vec3.UnitY;
        var right = Vec3.Cross(nose, up);
        var along = Vec3.Dot(bodyCom, right);
        _out.WriteLine($"centre of mass {along:F4} m toward the right of the stack axis");
        Assert.True(along > 0.5, $"the centre of mass must sit on the right of the axis; it is {along:F4} m toward the right");
    }

    [Fact]
    public void An_rcs_block_on_the_right_yaws_the_craft_right_by_pushing_backward()
    {
        // A block on the craft's right (file +X, 1.5 m, level with the CoM) with a nozzle each way along the nose. Plan 376: a nozzle fires only the way it
        // pushes, so of the pair exactly the one whose push turns the craft right fires, and the sign shows in the net force.
        var entries = new System.Collections.Generic.Dictionary<string, RcsData.RcsEntry>
        {
            ["test.rcs"] = new RcsData.RcsEntry("test.rcs", 1000.0, "MonoPropellant", 240.0, Directions: new[] { new Vec3d(0, 0, 1), new Vec3d(0, 0, -1) }),
        };
        var parts = new[]
        {
            new CraftAssemblyPart("test.rcs_1", "test.rcs", new Pose(new Vec3(1.5, 0, 0), Quat.Identity), 50.0),
        };
        var thrusters = DemoFreePlaySession.BuildRcsThrusters(parts, Vec3.Zero, entries);
        Assert.Equal(2, thrusters.Count);
        var controls = new FlightControls(0, Quat.Identity, YawRate: 1.0);
        var result = FlightControls.ControlTorque(
            controls, new AttitudeState(Quat.Identity, Vec3.Zero), 1e5, default, thrusters, rcsEnabled: true);
        var bodyForceZ = result.ResidualTranslationForce.Z;
        _out.WriteLine($"rcs block on the right, yaw right: net force along the nose {bodyForceZ:F3} N, torque {result.RcsTorque}");
        // The torque about the roof axis is a right turn: negative about +Y (plan 278). Whatever the force sign, the torque must be that demanded.
        Assert.True(result.RcsTorque.Y < 0, $"a right yaw demands torque about -Y; got {result.RcsTorque.Y:F3}");
        Assert.True(bodyForceZ < 0, $"a block on the right that yaws the craft right must push backward; its net force along the nose is {bodyForceZ:F3} N");
    }

    [Fact]
    public void A_wing_on_the_right_that_lifts_upward_rolls_the_right_side_up()
    {
        // A lifting surface 2 m out on the craft's right (file +X), flow from below the surface so the lift is along the craft's up (+Y in the body frame). Lift at
        // the right wing raises the right side: the roll torque about the nose (+Z) must be negative (a right-handed turn about +Z takes the left, +X, side up).
        var parts = new System.Collections.Generic.List<CraftAssemblyPart>
        {
            new("wing_1", "basicFin", CraftAssembly.AssemblyToBodyPose(new Pose(new Vec3(2, 0, 0), Quat.Identity)), null),
        };
        var wings = new System.Collections.Generic.Dictionary<string, LiftingSurfaceEntry> { ["basicFin"] = new LiftingSurfaceEntry("basicFin", 0.5, "Default") };
        var velocity = 200.0 * new Vec3(0, -System.Math.Sin(5 * System.Math.PI / 180), -System.Math.Cos(5 * System.Math.PI / 180));
        var result = VesselAeroSampler.Sample(
            Quat.Identity, velocity, 0.3, 1.0, parts, new System.Collections.Generic.Dictionary<string, PartDragCubes>(), DragCubeSamplerTests.Fixture(),
            liftingSurfacesByPartName: wings);
        var up = Vec3.UnitY;
        var lift = Vec3.Dot(result.LiftForce, up);
        _out.WriteLine($"wing on the right: lift along up {lift:F1} N, roll torque about the nose {result.LiftTorque.Z:F1} N.m");
        Assert.True(System.Math.Abs(lift) > 1.0, "the wing must lift");
        // Whatever way the lift points, a wing on the right pushing up raises the right side and one pushing down lowers it: torque about +Z is positive for
        // a lift upward at a left-hand-side wing and negative at a right-hand one.
        Assert.True(lift * result.LiftTorque.Z < 0, $"lift {lift:F1} N along up at a wing on the right must roll about -Z (right side up); torque Z is {result.LiftTorque.Z:F1}");
    }
}
