// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;
using Periapsis.Data.Robotics;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Periapsis.Sim.Robotics;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 432, robotics steps 2 and 4 without an install: the motion law, the moving side of a servo and the pose of what it carries, on hand-built parts.</summary>
public class ServoKinematics432Tests
{
    internal const string PartsText = """
        PART
        {
            name = demoHinge
            mass = 0.1
            node_stack_bottom = 0, -0.5, 0, 0, -1, 0, 1
            node_stack_top = 0, 0.5, 0, 0, 1, 0, 1
            node_attach = 0, -0.5, 0, 0, -1, 0, 1
            MODULE
            {
                name = ModuleRoboticServoHinge
                servoTransformName = TopJoint
                baseTransformName = BottomJoint
                servoAttachNodes = top
                servoSrfMeshNames = COL2
                traverseVelocityLimits = 1, 180
                hardMinMaxLimits = -90, 90
                softMinMaxAngles = -90, 90
                targetAngle = 0
                maxMotorOutput = 200
                efficiency = 0.75
                baseResourceConsumptionRate = 0.02
                referenceConsumptionVelocity = 180
                RESOURCE { name = ElectricCharge
                    rate = 1 }
                mainAxis = X
            }
            MODULE
            {
                name = ModuleResourceAutoShiftState
                affectedResourceName = ElectricCharge
                affectedModuleName = ModuleRoboticServoHinge
                resourceShutOffStartUpUsePercent = true
                resourceShutOffPercent = 0
                resourceStartUpPercent = 5
            }
        }
        PART
        {
            name = demoPiston
            mass = 0.2
            node_stack_bottom = 0, -0.5, 0, 0, -1, 0, 1
            node_stack_top = 0, 0.5, 0, 0, 1, 0, 1
            MODULE
            {
                name = ModuleRoboticServoPiston
                servoTransformName = TopJoint
                servoAttachNodes = top
                traverseVelocityLimits = 0.05, 2
                hardMinMaxLimits = 0, 1.6
                softMinMaxExtension = 0, 1.6
                maxMotorOutput = 100
                mainAxis = Y
            }
        }
        PART
        {
            name = demoTank
            mass = 1.0
            node_stack_bottom = 0, -1, 0, 0, -1, 0, 1
            node_stack_top = 0, 1, 0, 0, 1, 0, 1
        }
        """;

    private static (ServoCatalogue Catalogue, IReadOnlyDictionary<string, PartDefinition> Defs) Catalogue()
    {
        var parts = PartCatalogue.FromText(PartsText);
        var geometry = new Dictionary<string, RoboticJointGeometry>(StringComparer.Ordinal)
        {
            ["demoHinge"] = new RoboticJointGeometry
            {
                PartName = "demoHinge",
                Pivot = new RoboticVector(0, 0, 0),
                Axis = new RoboticVector(1, 0, 0),
                MovingBoxes = new[] { new RoboticBox(new RoboticVector(-0.3, 0, -0.3), new RoboticVector(0.3, 0.5, 0.3)) },
                BaseBoxes = new[] { new RoboticBox(new RoboticVector(-0.3, -0.5, -0.3), new RoboticVector(0.3, 0, 0.3)) },
            },
            ["demoPiston"] = new RoboticJointGeometry
            {
                PartName = "demoPiston",
                Pivot = new RoboticVector(0, 0, 0),
                Axis = new RoboticVector(0, 1, 0),
                MovingBoxes = new[] { new RoboticBox(new RoboticVector(-0.2, 0, -0.2), new RoboticVector(0.2, 0.5, 0.2)) },
                BaseBoxes = new[] { new RoboticBox(new RoboticVector(-0.3, -0.5, -0.3), new RoboticVector(0.3, 0, 0.3)) },
            },
        };
        return (new ServoCatalogue(parts.ByName, geometry), parts.ByName);
    }

    private static CraftAssemblyPart P(string id, string name, Vec3 at, double massKg, string? parent = null, params CraftAttachLink[] links) =>
        new(id, name, new Pose(at, Quat.Identity), massKg, ParentInstanceId: parent, AttachLinks: links.Length == 0 ? null : links);

    /// <summary>A tank, a hinge above it and a tip tank on the hinge's top node: the one-hinge craft of the roadmap's check 3.</summary>
    private static List<CraftAssemblyPart> OneHingeCraft() => new()
    {
        P("base", "demoTank", new Vec3(0, -1, 0), 1000, null, new CraftAttachLink("node_stack_top", "hinge", false)),
        P("hinge", "demoHinge", new Vec3(0, 0, 0), 100, "base", new CraftAttachLink("node_stack_bottom", "base", false), new CraftAttachLink("node_stack_top", "tip", false)),
        P("tip", "demoTank", new Vec3(0, 1, 0), 500, "hinge", new CraftAttachLink("node_stack_bottom", "hinge", false)),
        P("cap", "demoTank", new Vec3(0, 3, 0), 200, "tip", new CraftAttachLink("node_stack_bottom", "tip", false)),
    };

    private static RoboticServoSpec HingeSpec() => Catalogue().Defs["demoHinge"].Robotics!.Servo!;

    [Fact]
    public void A_hinge_carries_what_hangs_on_its_top_node_and_nothing_on_its_bottom()
    {
        var (cat, _) = Catalogue();
        var parts = OneHingeCraft();
        var rig = ServoRig.Build(parts, cat);
        Assert.True(rig.TryGet("hinge", out var link));
        Assert.False(link.Locked);
        Assert.Equal(new[] { 2, 3 }, link.Moving.OrderBy(i => i).ToArray());
    }

    [Fact]
    public void The_pose_of_a_child_subtree_after_a_hinge_turns_90_degrees_is_the_hand_computed_one()
    {
        var (cat, _) = Catalogue();
        var parts = OneHingeCraft();
        var rig = ServoRig.Build(parts, cat);
        var from = new Dictionary<string, double> { ["hinge"] = 0.0 };
        var to = new Dictionary<string, double> { ["hinge"] = 90.0 };
        var posed = rig.Repose(parts, cat, from, to);

        // About +X through the origin by +90 degrees: (0, y, 0) goes to (0, 0, y), and the part's own +Y goes to +Z.
        Assert.Equal(0.0, posed[2].LocalPose.Position.X, 1e-12);
        Assert.Equal(0.0, posed[2].LocalPose.Position.Y, 1e-12);
        Assert.Equal(1.0, posed[2].LocalPose.Position.Z, 1e-12);
        Assert.Equal(3.0, posed[3].LocalPose.Position.Z, 1e-12);
        Assert.Equal(0.0, posed[3].LocalPose.Position.Y, 1e-12);
        var up = posed[2].LocalPose.Rotation.Rotate(Vec3.UnitY);
        Assert.Equal(0.0, up.Y, 1e-12);
        Assert.Equal(1.0, up.Z, 1e-12);
        // The fixed side and the servo itself do not move.
        Assert.Equal(parts[0].LocalPose, posed[0].LocalPose);
        Assert.Equal(parts[1].LocalPose, posed[1].LocalPose);
        // The same list order and the same lineage, so pose-blind caches stay valid.
        Assert.Equal(parts.Select(p => p.PartInstanceId), posed.Select(p => p.PartInstanceId));
        Assert.Same(PartListLineage.RootOf(parts), PartListLineage.RootOf(posed));
        // Turning back restores the original poses to rounding.
        var back = rig.Repose(posed, cat, to, from);
        for (var i = 0; i < parts.Count; i++)
        {
            Assert.True((back[i].LocalPose.Position - parts[i].LocalPose.Position).Magnitude < 1e-12);
            Assert.True((back[i].LocalPose.Rotation.Rotate(Vec3.UnitY) - parts[i].LocalPose.Rotation.Rotate(Vec3.UnitY)).Magnitude < 1e-12);
            Assert.True((back[i].LocalPose.Rotation.Rotate(Vec3.UnitZ) - parts[i].LocalPose.Rotation.Rotate(Vec3.UnitZ)).Magnitude < 1e-12);
        }
    }

    [Fact]
    public void The_centre_of_mass_and_inertia_of_the_posed_craft_equal_a_brute_force_construction()
    {
        var (cat, _) = Catalogue();
        var parts = OneHingeCraft();
        var rig = ServoRig.Build(parts, cat);
        var posed = rig.Repose(parts, cat, new Dictionary<string, double> { ["hinge"] = 0.0 }, new Dictionary<string, double> { ["hinge"] = 90.0 });
        // Independent construction: the tip tank (500 kg) at (0,0,1) and the cap (200 kg) at (0,0,3), the rest where they were.
        var brute = new[]
        {
            (new Vec3(0, -1, 0), 1000.0), (new Vec3(0, 0, 0), 100.0), (new Vec3(0, 0, 1), 500.0), (new Vec3(0, 0, 3), 200.0),
        };
        var expected = brute.Aggregate(Vec3.Zero, (sum, p) => sum + p.Item1 * p.Item2) / 1800.0;
        var com = posed.Aggregate(Vec3.Zero, (sum, p) => sum + p.MassPoint * (p.MassKg ?? 0)) / 1800.0;
        Assert.True((com - expected).Magnitude < 1e-9, $"{com} vs {expected}");
        // The inertia about it, the point-mass sum, against the same brute construction; the straight craft is the other answer, so the test measures the pose.
        var inertiaExpected = brute.Sum(p => p.Item2 * (p.Item1 - expected).SqrMagnitude);
        Assert.Equal(inertiaExpected, Periapsis.Sim.Physics.MomentOfInertia.Compute(posed, expected), 6);
        var straightCom = parts.Aggregate(Vec3.Zero, (sum, p) => sum + p.MassPoint * (p.MassKg ?? 0)) / 1800.0;
        Assert.True((straightCom - com).Magnitude > 0.1);
    }

    [Fact]
    public void A_traverse_of_90_degrees_at_30_deg_per_s_takes_3_seconds_clamped_at_the_soft_limit()
    {
        var spec = HingeSpec();
        var settings = new RoboticSettings { Target = 90.0, Speed = 30.0 };
        var state = new ServoState(settings, 0.0);
        var t = 0.0;
        var steps = 0;
        while (true)
        {
            var r = ServoMotion.Step(spec, state, 0.01, null, null);
            if (!r.Moving)
                break;
            t += 0.01;
            steps++;
            state = state with { Coordinate = r.Coordinate };
            Assert.True(steps < 1000);
        }
        Assert.Equal(3.0, t, 1e-9);
        Assert.Equal(90.0, state.Coordinate, 1e-9);
        // A target past the soft limit is clamped to it; narrowing the soft limits clamps the target again.
        Assert.Equal(90.0, ServoMotion.EffectiveTarget(spec, new RoboticSettings { Target = 500 }), 1e-12);
        Assert.Equal(40.0, ServoMotion.EffectiveTarget(spec, new RoboticSettings { Target = 80, SoftMax = 40 }), 1e-12);
        // No overshoot at a coarse step: 7 degrees of travel left, a step that could move 30.
        var last = ServoMotion.Step(spec, new ServoState(settings, 83.0), 1.0, null, null);
        Assert.Equal(90.0, last.Coordinate, 1e-12);
        Assert.Equal(7.0, last.Speed, 1e-12);
    }

    [Fact]
    public void A_locked_servo_a_servo_with_its_motor_off_and_one_without_power_hold_their_coordinate()
    {
        var spec = HingeSpec();
        var rule = Catalogue().Defs["demoHinge"].Robotics!.AutoShift;
        var moving = new RoboticSettings { Target = 90.0, Speed = 30.0 };
        Assert.True(ServoMotion.Step(spec, new ServoState(moving, 0), 0.1, 1.0, rule).Moving);
        Assert.False(ServoMotion.Step(spec, new ServoState(moving with { Locked = true }, 0), 0.1, 1.0, rule).Moving);
        Assert.False(ServoMotion.Step(spec, new ServoState(moving with { MotorOn = false }, 0), 0.1, 1.0, rule).Moving);

        // The pool runs dry: cut. It stays cut until the pool is back at 5 %, then moves again.
        var dry = ServoMotion.Step(spec, new ServoState(moving, 10), 0.1, 0.0, rule);
        Assert.True(dry.PowerCut);
        Assert.False(dry.Moving);
        var stillCut = ServoMotion.Step(spec, new ServoState(moving, 10, PowerCut: true), 0.1, 0.04, rule);
        Assert.True(stillCut.PowerCut);
        Assert.False(stillCut.Moving);
        var back = ServoMotion.Step(spec, new ServoState(moving, 10, PowerCut: true), 0.1, 0.05, rule);
        Assert.False(back.PowerCut);
        Assert.True(back.Moving);
        // A craft with no charge storage is not judged.
        Assert.True(ServoMotion.Step(spec, new ServoState(moving, 0), 0.1, null, rule).Moving);
    }

    [Fact]
    public void A_moving_servo_draws_the_config_rate_for_its_speed_and_a_held_one_draws_nothing()
    {
        var spec = HingeSpec();
        // 180 deg/s at the reference speed: 1 EC/s over the efficiency 0.75, plus the base 0.02.
        Assert.Equal(1.0 / 0.75 + 0.02, ServoMotion.ElectricChargeRate(spec, 180.0), 1e-9);
        Assert.Equal(0.5 / 0.75 + 0.02, ServoMotion.ElectricChargeRate(spec, 90.0), 1e-9);
        Assert.Equal(0.0, ServoMotion.ElectricChargeRate(spec, 0.0), 1e-12);
    }

    [Fact]
    public void An_inverted_servo_goes_to_the_mirror_of_its_target_inside_its_travel()
    {
        var spec = HingeSpec();
        Assert.Equal(-30.0, ServoMotion.EffectiveTarget(spec, new RoboticSettings { Target = 30, Inverted = true }), 1e-12);
        Assert.Equal(50.0, ServoMotion.EffectiveTarget(spec, new RoboticSettings { Target = 30, SoftMin = 10, SoftMax = 70, Inverted = true }), 1e-12);
    }

    [Fact]
    public void Increment_and_decrement_move_the_target_by_the_step_inside_the_soft_limits()
    {
        var spec = HingeSpec();
        var s = new RoboticSettings { Target = 0, Increment = 20 };
        var up = ServoMotion.Nudge(spec, s, +1);
        Assert.Equal(20.0, up.Target!.Value, 1e-12);
        Assert.Equal(-20.0, ServoMotion.Nudge(spec, s, -1).Target!.Value, 1e-12);
        Assert.Equal(90.0, ServoMotion.Nudge(spec, new RoboticSettings { Target = 80, Increment = 20 }, +1).Target!.Value, 1e-12);
    }

    [Fact]
    public void A_strut_across_the_joint_locks_it_and_the_servo_does_not_pose_anything()
    {
        var (cat, _) = Catalogue();
        var parts = OneHingeCraft();
        parts[3] = parts[3] with { StrutTargetInstanceId = "base" };
        var rig = ServoRig.Build(parts, cat);
        Assert.True(rig.TryGet("hinge", out var link));
        Assert.True(link.Locked);
        var posed = rig.Repose(parts, cat, new Dictionary<string, double> { ["hinge"] = 0.0 }, new Dictionary<string, double> { ["hinge"] = 90.0 });
        Assert.Same(parts, posed);
    }

    [Fact]
    public void A_piston_slides_what_it_carries_along_its_axis_and_a_servo_on_a_link_composes()
    {
        var (cat, _) = Catalogue();
        // base tank, hinge, piston on the hinge's top, tip tank on the piston's top.
        var parts = new List<CraftAssemblyPart>
        {
            P("base", "demoTank", new Vec3(0, -1, 0), 1000, null, new CraftAttachLink("node_stack_top", "hinge", false)),
            P("hinge", "demoHinge", new Vec3(0, 0, 0), 100, "base", new CraftAttachLink("node_stack_top", "piston", false)),
            P("piston", "demoPiston", new Vec3(0, 1, 0), 200, "hinge", new CraftAttachLink("node_stack_top", "tip", false)),
            P("tip", "demoTank", new Vec3(0, 2.5, 0), 500, "piston"),
        };
        var rig = ServoRig.Build(parts, cat);
        Assert.Equal(2, rig.Links.Count);
        // The hinge carries the piston and the tip; the piston carries the tip. The hinge (more parts) is applied first.
        Assert.Equal("hinge", rig.Links[0].ServoId);
        Assert.Equal(new[] { 3 }, rig.Links[1].Moving.ToArray());

        var from = new Dictionary<string, double> { ["hinge"] = 0.0, ["piston"] = 0.0 };
        var to = new Dictionary<string, double> { ["hinge"] = 90.0, ["piston"] = 1.0 };
        var posed = rig.Repose(parts, cat, from, to);
        // The hinge turns the piston to lie along +Z at z=1 and the tip to (0,0,2.5); then the piston slides the tip 1 m along its (turned) axis: +Z.
        Assert.True((posed[2].LocalPose.Position - new Vec3(0, 0, 1)).Magnitude < 1e-12);
        Assert.True((posed[3].LocalPose.Position - new Vec3(0, 0, 3.5)).Magnitude < 1e-12);
    }

    [Fact]
    public void A_surface_part_on_the_moving_mesh_is_carried_and_one_on_the_base_mesh_is_not()
    {
        var (cat, _) = Catalogue();
        var parts = new List<CraftAssemblyPart>
        {
            P("hinge", "demoHinge", new Vec3(0, 0, 0), 100),
            P("onTop", "demoTank", new Vec3(0.4, 0.3, 0), 10, "hinge", new CraftAttachLink("node_attach", "hinge", true)),
            P("onBase", "demoTank", new Vec3(0.4, -0.3, 0), 10, "hinge", new CraftAttachLink("node_attach", "hinge", true)),
        };
        var rig = ServoRig.Build(parts, cat);
        Assert.True(rig.TryGet("hinge", out var link));
        Assert.Equal(new[] { 1 }, link.Moving.ToArray());
    }

    [Fact]
    public void The_travel_fraction_is_the_drag_cube_label_position()
    {
        var spec = HingeSpec();
        Assert.Equal(0.5, ServoMotion.TravelFraction(spec, 0.0), 1e-12);
        Assert.Equal(0.0, ServoMotion.TravelFraction(spec, -90.0), 1e-12);
        Assert.Equal(1.0, ServoMotion.TravelFraction(spec, 90.0), 1e-12);
    }
}
