// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;
using Periapsis.Data.Robotics;
using Periapsis.Sim.Config;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Frames;
using Periapsis.Sim.Math;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Robotics;
using Periapsis.Sim.World;
using SimWorld = Periapsis.Sim.World.World;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 432, robotics step 4: a hinge moves in a flight session at its speed, poses what it carries, draws charge, holds when locked or out of power, and its state rides through a save, a split and the snapshot.</summary>
public class ServoFlight432Tests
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
            name = flightPod
            title = Pod
            category = Pods
            mass = 0.5
            node_stack_top = 0, 0.5, 0, 0, 1, 0, 1
            node_stack_bottom = 0, -0.5, 0, 0, -1, 0, 1
            RESOURCE
            {
                name = ElectricCharge
                amount = 100
                maxAmount = 100
                flowMode = ALL_VESSEL
            }
        }
        PART
        {
            name = flightTank
            title = Tank
            category = Propulsion
            mass = 1.0
            node_stack_top = 0, 1, 0, 0, 1, 0, 1
            node_stack_bottom = 0, -1, 0, 0, -1, 0, 1
        }
        """;

    private const string Craft = """
        ship = Armed
        version = periapsis-test
        type = VAB

        PART
        {
            part = flightPod_1
            pos = 0,-1,0
            rot = 0,0,0,1
            link = demoHinge_2
        }
        PART
        {
            part = demoHinge_2
            pos = 0,0,0
            rot = 0,0,0,1
            link = flightTank_3
        }
        PART
        {
            part = flightTank_3
            pos = 0,1.5,0
            rot = 0,0,0,1
        }
        """;

    internal const int P = DemoFreePlaySession.PrimaryVesselIndex;
    internal const string Hinge = "demoHinge_2", Tank = "flightTank_3", PodId = "flightPod_1";

    private static IReadOnlyDictionary<string, RoboticJointGeometry> Geometry() => new Dictionary<string, RoboticJointGeometry>(StringComparer.Ordinal)
    {
        ["demoHinge"] = new RoboticJointGeometry
        {
            PartName = "demoHinge",
            Pivot = new RoboticVector(0, 0, 0),
            Axis = new RoboticVector(1, 0, 0),
            MovingBoxes = new[] { new RoboticBox(new RoboticVector(-0.3, 0, -0.3), new RoboticVector(0.3, 0.5, 0.3)) },
            BaseBoxes = new[] { new RoboticBox(new RoboticVector(-0.3, -0.5, -0.3), new RoboticVector(0.3, 0, 0.3)) },
        },
    };

    internal static DemoFreePlaySession CreateSession(string craft = Craft, bool withGeometry = true, double heightMetres = 1.5)
    {
        var catalogue = PartCatalogue.FromText(Parts + ServoKinematics432Tests.PartsText);
        var densities = CraftResourceBuilder.DensityMap(ResourceDefinitionConfig.ParseAll(TestCraftHelper.TestResourcesText));
        var dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "periapsis-432-" + Guid.NewGuid().ToString("N"));
        System.IO.Directory.CreateDirectory(dir);
        var craftPath = System.IO.Path.Combine(dir, "armed.craft");
        System.IO.File.WriteAllText(craftPath, craft);
        var s = DemoFreePlaySession.Create(
            bodyId: 2, altitudeAboveSurface: DemoFreePlaySession.DefaultAltitudeMetres, bodiesConfigText: BodyText, spawnOnPad: false, elevationSampler: null,
            externalCraftPath: craftPath, externalPartCatalogue: catalogue, externalResourceDensities: densities,
            physicsConfig: DemoFreePlayRotationTests.MinimalPhysics());
        if (withGeometry)
            s.RoboticGeometryByPartName = Geometry();
        var position = new Vec3(600_000.0 + heightMetres, 0, 0);
        s.SetPrimaryPhysics(new PhysicsState(2, position, BodyFixedFrame.SurfaceVelocity(position, 21600), s.UniversalTime, s.PrimaryInventory?.TotalMassKg ?? 800));
        s.SetPrimaryAttitude(Quat.FromAxisAngle(Vec3.UnitY, System.Math.PI / 2));
        return s;
    }

    private static void Run(DemoFreePlaySession s, double seconds)
    {
        for (var i = 0; i < (int)System.Math.Round(seconds / 0.02); i++)
            s.Step(0.02);
    }

    private static CraftAssemblyPart PartOf(DemoFreePlaySession s, string id) => s.World.Vessels[P].AssemblyParts!.First(p => p.PartInstanceId == id);

    [Fact]
    public void A_hinge_swings_what_it_carries_at_its_speed_and_stops_on_the_target()
    {
        var s = CreateSession();
        var before = PartOf(s, Tank).LocalPose;
        Assert.Null(s.ChangeServoSettings(P, Hinge, r => r with { Target = 90.0, Speed = 30.0 }));
        Run(s, 1.5);
        var info = s.GetServoInfo(P, Hinge)!.Value;
        Assert.True(info.Moving);
        Assert.Equal(45.0, info.Coordinate, 0.01);
        // Half way: the tank, 1.5 m up the stack from the hinge, has swung 45 degrees about +X: (0, 1.5 cos, 1.5 sin) from the hinge.
        var tankPose = PartOf(s, Tank).LocalPose;
        var offset = tankPose.Position - PartOf(s, Hinge).LocalPose.Position;
        Assert.Equal(1.5 * System.Math.Cos(System.Math.PI / 4), offset.Y, 0.01);
        Assert.Equal(1.5 * System.Math.Sin(System.Math.PI / 4), offset.Z, 0.01);
        Run(s, 2.0);
        info = s.GetServoInfo(P, Hinge)!.Value;
        Assert.False(info.Moving);
        Assert.Equal(90.0, info.Coordinate, 1e-6);
        offset = PartOf(s, Tank).LocalPose.Position - PartOf(s, Hinge).LocalPose.Position;
        Assert.Equal(0.0, offset.Y, 1e-6);
        Assert.Equal(1.5, offset.Z, 1e-6);
        Assert.True((before.Position - PartOf(s, Tank).LocalPose.Position).Magnitude > 1.0);
        // The pod below the hinge did not move.
        Assert.Equal(-1.0, PartOf(s, PodId).LocalPose.Position.Y, 1e-9);
    }

    [Fact]
    public void The_vessels_mass_properties_follow_the_pose_and_the_fixed_side_stays_where_it_is_in_the_world()
    {
        // In the air (20 km up, no ground to rest on), so only the shift decides where the fixed side is.
        var s = CreateSession(heightMetres: 20_000);
        var still = CreateSession(heightMetres: 20_000);
        var comBefore = s.DescribeMassProperties();
        Assert.Null(s.ChangeServoSettings(P, Hinge, r => r with { Target = 90.0, Speed = 180.0 }));
        Run(s, 1.0);
        Run(still, 1.0);
        Assert.NotEqual(comBefore, s.DescribeMassProperties());
        // The pod is the fixed side: against a twin that never moved the hinge it is where it would have been (the vessel is shifted by the centre-of-mass move; a pod that
        // jumped with the centre of mass would be 0.4 m off here).
        Assert.True((PodWorldPosition(s) - PodWorldPosition(still)).Magnitude < 0.05, $"{PodWorldPosition(s)} vs {PodWorldPosition(still)}");
    }

    internal static DemoFreePlaySession ProbeSession() => CreateSession();

    internal static Vec3 ProbePod(DemoFreePlaySession s) => PodWorldPosition(s);

    private static Vec3 PodWorldPosition(DemoFreePlaySession s)
    {
        var parts = s.World.Vessels[P].AssemblyParts!;
        var com = parts.Aggregate(Vec3.Zero, (sum, p) => sum + p.MassPoint * (p.MassKg ?? 0)) / parts.Sum(p => p.MassKg ?? 0);
        var pod = parts.First(p => p.PartInstanceId == PodId).LocalPose.Position;
        var attitude = s.EffectiveAttitude;
        return s.PrimaryPhysics!.Value.Position + attitude.Rotate(CraftAssembly.AssemblyToBodyPosition(pod - com));
    }

    [Fact]
    public void A_moving_servo_draws_the_config_rate_from_the_pool_and_a_held_one_draws_nothing()
    {
        var s = CreateSession();
        Run(s, 0.2);
        var start = s.EcState.Ec;
        Assert.Null(s.ChangeServoSettings(P, Hinge, r => r with { Target = 90.0, Speed = 30.0 }));
        Run(s, 3.0);
        var spent = start - s.EcState.Ec;
        // 30 deg/s against the reference 180: 1/0.75 * (30/180) + 0.02 EC/s for 3 s.
        var expected = (1.0 / 0.75 * (30.0 / 180.0) + 0.02) * 3.0;
        Assert.Equal(expected, spent, 0.05);
        var afterMove = s.EcState.Ec;
        Run(s, 2.0);
        Assert.Equal(afterMove, s.EcState.Ec, 1e-6);
    }

    [Fact]
    public void A_locked_servo_holds_and_unlocking_lets_it_go_on_from_where_it_stood()
    {
        var s = CreateSession();
        Assert.Null(s.ChangeServoSettings(P, Hinge, r => r with { Target = 90.0, Speed = 30.0 }));
        Run(s, 1.0);
        Assert.Null(s.ExecuteAction(P, Hinge, DemoFreePlaySession.ActionServoToggleLock));
        var held = s.GetServoInfo(P, Hinge)!.Value.Coordinate;
        Assert.Equal(30.0, held, 0.05);
        Run(s, 2.0);
        Assert.Equal(held, s.GetServoInfo(P, Hinge)!.Value.Coordinate, 1e-9);
        Assert.Null(s.ExecuteAction(P, Hinge, DemoFreePlaySession.ActionServoToggleLock));
        Run(s, 1.0);
        Assert.Equal(held + 30.0, s.GetServoInfo(P, Hinge)!.Value.Coordinate, 0.05);
        // The motor off holds too.
        Assert.Null(s.ExecuteAction(P, Hinge, DemoFreePlaySession.ActionServoToggleMotor));
        var c = s.GetServoInfo(P, Hinge)!.Value.Coordinate;
        Run(s, 1.0);
        Assert.Equal(c, s.GetServoInfo(P, Hinge)!.Value.Coordinate, 1e-9);
    }

    [Fact]
    public void An_empty_pool_stops_the_servo_and_it_goes_on_once_the_pool_is_back_above_5_percent()
    {
        var s = CreateSession();
        Assert.Null(s.ChangeServoSettings(P, Hinge, r => r with { Target = 90.0, Speed = 30.0 }));
        s.SetPooledEc(0.0);
        Run(s, 0.2);
        Run(s, 1.0);
        var info = s.GetServoInfo(P, Hinge)!.Value;
        Assert.True(info.PowerCut);
        Assert.False(info.Moving);
        Assert.True(info.Coordinate < 1.0);
        s.SetPooledEc(4.0); // 4 % of 100: still below the start-up level
        Run(s, 0.2);
        Assert.True(s.GetServoInfo(P, Hinge)!.Value.PowerCut);
        s.SetPooledEc(60.0);
        Run(s, 1.0);
        Assert.False(s.GetServoInfo(P, Hinge)!.Value.PowerCut);
        Assert.True(s.GetServoInfo(P, Hinge)!.Value.Coordinate > 10.0);
    }

    [Fact]
    public void The_drag_cube_position_and_the_snapshot_joint_follow_the_coordinate()
    {
        var s = CreateSession();
        Assert.Null(s.ChangeServoSettings(P, Hinge, r => r with { Target = 90.0, Speed = 180.0 }));
        Run(s, 0.7);
        var frame = s.CaptureFrame(null, P);
        var part = frame.Vessels[P].Parts!.First(p => p.PartInstanceId == Hinge);
        Assert.NotNull(part.ServoJoint);
        // A third of the way: the joint node is turned by (coordinate) degrees about the hinge axis (+X in the part frame).
        var turned = part.ServoJoint!.Value.Rotation.Rotate(Vec3.UnitY);
        var coordinate = s.GetServoInfo(P, Hinge)!.Value.Coordinate;
        Assert.Equal(System.Math.Cos(coordinate * System.Math.PI / 180.0), turned.Y, 1e-3);
        Assert.Equal(System.Math.Sin(coordinate * System.Math.PI / 180.0), turned.Z, 1e-3);
        // Parts that are not servos have no joint.
        Assert.Null(frame.Vessels[P].Parts!.First(p => p.PartInstanceId == Tank).ServoJoint);
    }

    [Fact]
    public void The_state_goes_through_a_save_a_load_and_a_split_with_the_part()
    {
        var s = CreateSession();
        Assert.Null(s.ChangeServoSettings(P, Hinge, r => r with { Target = 70.0, Speed = 45.0, Locked = false }));
        Run(s, 0.6);
        var coordinate = s.GetServoInfo(P, Hinge)!.Value.Coordinate;
        var text = s.World.ToFlightSaveText();
        Assert.Contains("PERIAPSIS_ROBOTICS", text);
        var loaded = SimWorld.FromFlightSave(text, s.World.Bodies);
        var state = loaded.Vessels[0].ServoStates![Hinge];
        Assert.Equal(coordinate, state.Coordinate, 1e-9);
        Assert.Equal(70.0, state.Settings.Target!.Value, 1e-9);
        // The poses stood at the coordinate when saved: the loaded part list is the same list of poses.
        var savedTank = s.World.Vessels[P].AssemblyParts!.First(p => p.PartInstanceId == Tank).LocalPose;
        var loadedTank = loaded.Vessels[0].AssemblyParts!.First(p => p.PartInstanceId == Tank).LocalPose;
        Assert.True((savedTank.Position - loadedTank.Position).Magnitude < 1e-9);

        // Split the pod off: the record goes with the hinge (the piece that holds the hinge keeps it, the other has none).
        var debris = s.World.DecouplerSplit(P, new[] { Hinge });
        Assert.Equal(1, debris);
        var withHinge = s.World.Vessels.Where(v => v.AssemblyParts!.Any(p => p.PartInstanceId == Hinge)).ToList();
        Assert.Single(withHinge);
        Assert.True(withHinge[0].ServoStates!.ContainsKey(Hinge));
        Assert.All(s.World.Vessels.Where(v => v.AssemblyParts!.All(p => p.PartInstanceId != Hinge)), v => Assert.Null(v.ServoStates));
    }

    [Fact]
    public void Group_actions_move_the_target_and_without_joint_geometry_nothing_moves()
    {
        var s = CreateSession();
        var cat = s.ServoParts;
        Assert.True(cat.HasServos);
        Assert.Null(s.ExecuteAction(P, Hinge, DemoFreePlaySession.ActionServoIncrement));
        var info = s.GetServoInfo(P, Hinge)!.Value;
        Assert.True(info.Target > 0);
        Run(s, 5.0);
        Assert.Equal(info.Target, s.GetServoInfo(P, Hinge)!.Value.Coordinate, 0.05);
        // The part window lists the servo's actions and its info line.
        var actions = s.GetAvailableActions(P, Hinge).Select(a => a.ActionId).ToList();
        Assert.Contains(DemoFreePlaySession.ActionServoMoveToTarget, actions);
        Assert.Contains(DemoFreePlaySession.ActionServoToggleLock, actions);
        Assert.StartsWith("Servo: ", DemoFreePlaySession.ServoLineText(s.GetServoInfo(P, Hinge)!.Value));

        var bare = CreateSession(withGeometry: false);
        Assert.False(bare.ServoParts.HasServos);
        Assert.Null(bare.GetServoInfo(P, Hinge));
        Assert.Equal("not a servo", bare.ChangeServoSettings(P, Hinge, r => r with { Target = 90 }));
    }

    [Fact]
    public void An_action_group_runs_the_servo_actions_assigned_to_it()
    {
        var s = CreateSession();
        var catalogue = s.ServoParts.Definitions["demoHinge"];
        var increment = ActionCatalogue.For(catalogue).First(a => a.Kind == PartActionKind.ServoIncrement);
        var assignments = ActionCatalogue.Set(null, increment, ActionGroupFlags.Custom01);
        s.World.SetActionAssignments(P, new Dictionary<string, ActionAssignments> { [Hinge] = assignments });
        Assert.Equal(0.0, s.GetServoInfo(P, Hinge)!.Value.Target, 1e-12);
        var result = s.TriggerActionGroup(ActionGroupFlags.Custom01);
        Assert.Equal(1, result.Ran);
        var step = ServoMotion.IncrementStep(s.ServoParts.TryGet("demoHinge", out var part) ? part.Spec : throw new InvalidOperationException(), new RoboticSettings());
        Assert.Equal(step, s.GetServoInfo(P, Hinge)!.Value.Target, 1e-9);
        // The group's key moves the joint: a second press moves the target again and the servo follows it.
        s.TriggerActionGroup(ActionGroupFlags.Custom01);
        Run(s, 3.0);
        Assert.Equal(2 * step, s.GetServoInfo(P, Hinge)!.Value.Coordinate, 0.05);
    }

    [Fact]
    public void A_craft_with_a_saved_servo_setting_launches_with_it_and_its_joint_at_the_target()
    {
        var craft = Craft.Replace("link = flightTank_3\n}", "link = flightTank_3\nMODULE\n{\nname = ModuleRoboticServoHinge\ntargetAngle = 0\ntraverseVelocity = 90\nservoIsLocked = True\n}\n}");
        Assert.NotEqual(Craft, craft);
        var s = CreateSession(craft);
        var info = s.GetServoInfo(P, Hinge)!.Value;
        Assert.True(info.Locked);
        Assert.Equal(0.0, info.Coordinate, 1e-12);
        Assert.Equal(90.0, s.World.Vessels[P].ServoStates![Hinge].Settings.Speed!.Value);
    }
}
