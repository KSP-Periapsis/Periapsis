// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;
using Periapsis.Data.Robotics;
using Periapsis.Sim.Config;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Frames;
using Periapsis.Sim.Math;
using Periapsis.Sim.Messages;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Robotics;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 447, robotics step 5: articulated dynamics. The pure joint equation (drive response, stall, hold, hard stop, no drift), the link's mass properties against brute-force sums, the load a field puts on a joint,
/// the overload latch, the save round trip of the joint state, and a flight session in which a swinging link turns the base the other way with the vessel's angular momentum conserved.
/// </summary>
public class ServoDynamics449Tests
{
    private const int P = DemoFreePlaySession.PrimaryVesselIndex;
    private const string Hinge = "demoHinge_2", Tank = "flightTank_3", PodId = "flightPod_1";
    private const double G = 9.80665;

    // ── The joint equation ────────────────────────────────────────────────────────────

    private static JointDrive Stiff(double spring, double damping, double max = 1e12) => new(spring, damping, max, 0.0);

    [Fact]
    public void A_critically_damped_joint_settles_on_a_step_command_with_no_overshoot()
    {
        const double j = 1.0, k = 100.0;
        var c = 2.0 * System.Math.Sqrt(k * j);
        double q = 0, v = 0, max = 0;
        for (var i = 0; i < 3000; i++)
        {
            var r = JointDynamics.Step(q, v, 1.0, j, 0.0, Stiff(k, c), -10, 10, 0.001);
            q = r.Coordinate;
            v = r.Rate;
            max = System.Math.Max(max, q);
        }
        Assert.True(max <= 1.0 + 1e-12, $"overshoot {max - 1.0}");
        Assert.Equal(1.0, q, 1e-6);
    }

    [Theory]
    [InlineData(0.1)]
    [InlineData(0.2)]
    [InlineData(0.5)]
    public void A_low_damper_overshoots_by_the_analytic_amount(double zeta)
    {
        const double j = 1.0, k = 100.0;
        var c = 2.0 * zeta * System.Math.Sqrt(k * j);
        double q = 0, v = 0, max = 0;
        for (var i = 0; i < 60000; i++)
        {
            var r = JointDynamics.Step(q, v, 1.0, j, 0.0, Stiff(k, c), -10, 10, 0.0001);
            q = r.Coordinate;
            v = r.Rate;
            max = System.Math.Max(max, q);
        }
        var analytic = System.Math.Exp(-System.Math.PI * zeta / System.Math.Sqrt(1.0 - zeta * zeta));
        Assert.Equal(analytic, max - 1.0, 1e-5);
    }

    [Theory]
    [InlineData(0.3)]
    [InlineData(1.0)]
    [InlineData(4.0)]
    public void One_big_step_equals_many_small_ones_so_the_drive_is_stable_at_any_stiffness(double zeta)
    {
        const double j = 3.0, k = 5e6;
        var c = 2.0 * zeta * System.Math.Sqrt(k * j);
        var one = JointDynamics.Step(0.2, 0.7, 0.1, j, -40.0, Stiff(k, c), -10, 10, 0.5);
        double q = 0.2, v = 0.7;
        for (var i = 0; i < 500; i++)
        {
            var r = JointDynamics.Step(q, v, 0.1, j, -40.0, Stiff(k, c), -10, 10, 0.001);
            q = r.Coordinate;
            v = r.Rate;
        }
        Assert.Equal(q, one.Coordinate, 1e-9);
        Assert.Equal(v, one.Rate, 1e-8);
    }

    [Fact]
    public void A_damped_joint_loses_energy_every_step_and_never_gains_it_at_any_step_size()
    {
        const double j = 2.0, k = 4e5;
        var c = 0.3 * 2.0 * System.Math.Sqrt(k * j);
        foreach (var dt in new[] { 0.001, 0.02, 0.4 })
        {
            double q = 0.5, v = 0.0;
            var energy = 0.5 * k * q * q;
            for (var i = 0; i < 2000; i++)
            {
                var r = JointDynamics.Step(q, v, 0.0, j, 0.0, Stiff(k, c), -10, 10, dt);
                q = r.Coordinate;
                v = r.Rate;
                var next = 0.5 * j * v * v + 0.5 * k * q * q;
                Assert.True(next <= energy * (1.0 + 1e-12), $"dt {dt} step {i}: {next} > {energy}");
                energy = next;
            }
        }
    }

    [Fact]
    public void A_motor_below_the_load_cannot_hold_and_the_joint_drifts_at_the_analytic_rate_a_motor_above_it_sags_by_load_over_spring()
    {
        const double j = 100.0, k = 1e6;
        var c = 2.0 * System.Math.Sqrt(k * j);
        // Stall: the motor gives 500, the load pulls with 1000: a constant net 500 backwards, 5 rad/s^2.
        double q = 0, v = 0;
        double rateAt2 = 0;
        for (var i = 0; i < 150; i++)
        {
            var r = JointDynamics.Step(q, v, 0.0, j, -1000.0, Stiff(k, c, 500.0), -1e9, 1e9, 0.02);
            q = r.Coordinate;
            v = r.Rate;
            if (i == 99)
                rateAt2 = v;
        }
        Assert.Equal(-5.0, (v - rateAt2) / 1.0, 1e-6);

        // Hold: the motor can give 5000: the joint settles at the sag load / spring and stays.
        q = 0;
        v = 0;
        for (var i = 0; i < 400; i++)
        {
            var r = JointDynamics.Step(q, v, 0.0, j, -1000.0, Stiff(k, c, 5000.0), -1e9, 1e9, 0.02);
            q = r.Coordinate;
            v = r.Rate;
        }
        Assert.Equal(-1000.0 / k, q, 1e-9);
        Assert.Equal(0.0, v, 1e-9);
    }

    [Fact]
    public void A_hard_limit_is_an_inelastic_stop_that_hands_the_link_momentum_to_the_base()
    {
        const double j = 7.0;
        var drive = Stiff(0.0, 0.0);
        var r = JointDynamics.Step(0.49, 2.0, 0.0, j, 0.0, drive, -1.0, 0.5, 0.02);
        Assert.Equal(0.5, r.Coordinate, 1e-12);
        Assert.Equal(0.0, r.Rate, 1e-12);
        // The link lost j * 2 of momentum to the stop; the base takes the opposite (the vessel's conservation, below).
        Assert.Equal(-j * 2.0, r.StopImpulse, 1e-9);
        // Backing away from the stop is free.
        var away = JointDynamics.Step(0.5, -1.0, 0.0, j, 0.0, drive, -1.0, 0.5, 0.02);
        Assert.Equal(0.0, away.StopImpulse, 1e-12);
        Assert.Equal(0.48, away.Coordinate, 1e-12);
    }

    [Fact]
    public void The_drive_of_an_install_servo_is_its_multipliers_times_the_documented_bases_and_the_motor_limit_follows_the_torque_share()
    {
        var spec = HingeSpec();
        var drive = JointDynamics.DriveOf(spec, new RoboticSettings());
        Assert.Equal(spec.SpringMultiplier!.Value * JointConstants.SpringBase, drive.Spring, 1e-9);
        Assert.Equal(spec.DampingMultiplier!.Value * JointConstants.DampingBase, drive.Damping, 1e-9);
        Assert.Equal(spec.MaxMotorOutput * JointConstants.MotorForceScale, drive.MaxForce, 1e-9);
        var half = JointDynamics.DriveOf(spec, new RoboticSettings { TorqueLimit = 0.5, Spring = 50.0 });
        Assert.Equal(0.5 * drive.MaxForce, half.MaxForce, 1e-9);
        Assert.Equal(50.0 * JointConstants.SpringBase, half.Spring, 1e-9);
        Assert.Equal(spec.TraverseMax * System.Math.PI / 180.0, drive.RateLimit, 1e-12);
    }

    // ── Mass properties, loads, reactions ─────────────────────────────────────────────

    private static Vec3 Point(Random random) => new(random.NextDouble() * 6 - 3, random.NextDouble() * 6 - 3, random.NextDouble() * 6 - 3);

    [Fact]
    public void The_closed_form_momentum_basis_inertia_and_reaction_equal_brute_force_sums_over_the_parts()
    {
        var random = new Random(447);
        for (var trial = 0; trial < 20; trial++)
        {
            var points = Enumerable.Range(0, 9).Select(_ => (Mass: 10 + random.NextDouble() * 500, Position: Point(random))).ToList();
            var pivot = Point(random);
            var axis = Point(random).Normalized;
            var vesselCom = Point(random);
            var link = LinkMass.Of(points.Select(p => (p.Mass, p.Position)), pivot);

            var mass = points.Sum(p => p.Mass);
            Assert.Equal(mass, link.Mass, 1e-9);

            // Turn: v = a x (r - pivot).
            var inertia = points.Sum(p => p.Mass * Vec3.Cross(axis, p.Position - pivot).SqrMagnitude);
            Assert.Equal(inertia, link.AxisInertia(axis), 1e-8);
            var basis = points.Aggregate(Vec3.Zero, (sum, p) => sum + Vec3.Cross(p.Position - vesselCom, Vec3.Cross(axis, p.Position - pivot)) * p.Mass);
            Close(basis, link.MomentumBasis(axis, vesselCom, linear: false), 1e-8);

            // Slide: v = a.
            var slide = points.Aggregate(Vec3.Zero, (sum, p) => sum + Vec3.Cross(p.Position - vesselCom, axis) * p.Mass);
            Close(slide, link.MomentumBasis(axis, vesselCom, linear: true), 1e-8);
            Assert.Equal(mass, link.CoordinateInertia(axis, linear: true), 1e-9);

            // The reaction the joint carries: force and torque about the pivot of the links' accelerations (a field f, an angular acceleration, a rate).
            var f = Point(random);
            var rate = random.NextDouble() * 2 - 1;
            var accel = random.NextDouble() * 4 - 2;
            var force = Vec3.Zero;
            var torque = Vec3.Zero;
            foreach (var p in points)
            {
                var y = p.Position - pivot;
                var a = f + Vec3.Cross(axis, y) * accel + Vec3.Cross(axis, Vec3.Cross(axis, y)) * (rate * rate);
                force += a * p.Mass;
                torque += Vec3.Cross(y, a) * p.Mass;
            }
            Close(force, link.ReactionForce(axis, linear: false, f, rate, accel), 1e-7);
            Close(torque, link.ReactionTorque(axis, linear: false, f, rate, accel), 1e-6);

            // The load along the coordinate: minus the field's moment about the axis.
            var moment = points.Sum(p => Vec3.Dot(axis, Vec3.Cross(p.Position - pivot, f)) * p.Mass);
            Assert.Equal(-moment, link.CoordinateLoad(axis, linear: false, f), 1e-7);
        }
    }

    private static void Close(Vec3 expected, Vec3 actual, double relative)
    {
        var scale = System.Math.Max(1.0, expected.Magnitude);
        Assert.True((expected - actual).Magnitude <= relative * scale, $"{expected} vs {actual}");
    }

    private static RoboticServoSpec HingeSpec() => new()
    {
        ModuleName = "ModuleRoboticServoHinge",
        Kind = RoboticKind.Hinge,
        TraverseMin = 1,
        TraverseMax = 180,
        HardMin = -90,
        HardMax = 90,
        SoftMin = -90,
        SoftMax = 90,
        Target = 0,
        MaxMotorOutput = 200,
        SpringMultiplier = 100,
        DampingMultiplier = 20,
    };

    private static ServoDynamicsContext HeldArm(double massKg, double armMetres, Vec3 field, double forceLimit = 0, double torqueLimit = 0, bool locked = true) =>
        new(HingeSpec(), LinkMass.Of(new[] { (massKg, new Vec3(0.5 + armMetres, 0, 0)) }, new Vec3(0.5, 0, 0)), Vec3.UnitZ, field, Vec3.Zero, 0.0, null, null, locked, forceLimit, torqueLimit);

    [Fact]
    public void A_held_link_of_mass_m_at_arm_r_under_gravity_needs_the_torque_m_g_r_and_reports_it()
    {
        // The ground pushes up, so the specific force is +g up; the link's weight pulls the joint with m g r.
        var field = new Vec3(0, G, 0);
        var ctx = HeldArm(250.0, 1.5, field);
        var result = ServoDynamicsStep.Advance(new ServoState(new RoboticSettings { Locked = true }, 0.0), ctx, 0.02);
        Assert.Equal(250.0 * G * 1.5, result.Torque, 1e-9);
        Assert.Equal(250.0 * G, result.Force, 1e-9);
        Assert.Equal(-250.0 * G * 1.5, ctx.Link.CoordinateLoad(Vec3.UnitZ, false, field), 1e-9);

        // A powered servo holds it by sagging: the drive spring carries the load at load / spring, and the torque reported is the same.
        var unlocked = HeldArm(250.0, 1.5, field, locked: false);
        var state = new ServoState(new RoboticSettings(), 0.0);
        for (var i = 0; i < 600; i++)
            state = ServoDynamicsStep.Advance(state, unlocked, 0.02).State;
        var sag = -250.0 * G * 1.5 / (HingeSpec().SpringMultiplier!.Value * JointConstants.SpringBase) * 180.0 / System.Math.PI;
        Assert.Equal(sag, state.Coordinate, 1e-9);
        Assert.Equal(0.0, state.Rate, 1e-9);
        var settled = ServoDynamicsStep.Advance(state, unlocked, 0.02);
        Assert.Equal(250.0 * G * 1.5, settled.Torque, 1e-6);
    }

    [Fact]
    public void A_load_over_the_limit_raises_the_overload_once_holds_the_joint_and_is_released_when_the_load_falls()
    {
        var field = new Vec3(0, 40 * G, 0);
        // 250 kg at 1.5 m under 40 g: 147 kN m against a limit of 100 kN m.
        var ctx = HeldArm(250.0, 1.5, field, forceLimit: 0, torqueLimit: 100_000.0, locked: false);
        var state = new ServoState(new RoboticSettings { Target = 30.0 }, 0.0);
        var first = ServoDynamicsStep.Advance(state, ctx, 0.02);
        Assert.True(first.Ratio > 1.0);
        Assert.True(first.NewOverload);
        Assert.True(first.State.Overloaded);

        var events = 0;
        var held = first.State;
        for (var i = 0; i < 200; i++)
        {
            var next = ServoDynamicsStep.Advance(held, ctx, 0.02);
            if (next.NewOverload)
                events++;
            // The joint holds while it is overloaded: no more motion.
            Assert.Equal(held.Coordinate, next.State.Coordinate, 1e-12);
            held = next.State;
        }
        Assert.Equal(0, events);

        var calm = HeldArm(250.0, 1.5, new Vec3(0, G, 0), torqueLimit: 100_000.0, locked: false);
        var released = ServoDynamicsStep.Advance(held, calm, 0.02);
        Assert.True(released.Released);
        Assert.False(released.State.Overloaded);
        // The same condition again raises it again.
        var again = ServoDynamicsStep.Advance(released.State, ctx, 0.02);
        Assert.True(again.NewOverload);
    }

    [Fact]
    public void A_locked_servo_is_a_rigid_link_with_no_equation_and_keeps_its_coordinate_to_the_last_digit()
    {
        var state = new ServoState(new RoboticSettings { Locked = true }, 37.123456789012345);
        var ctx = HeldArm(250.0, 1.5, new Vec3(0, G, 0));
        var after = ServoDynamicsStep.Advance(state, ctx, 0.02);
        Assert.Equal(state.Coordinate, after.State.Coordinate);
        Assert.Equal(state.Command, after.State.Command);
        Assert.Equal(0.0, after.State.Rate);
        Assert.Equal(state, after.State);
    }

    [Fact]
    public void A_save_and_resume_in_the_middle_of_a_swing_matches_the_run_that_was_not_interrupted_bit_for_bit()
    {
        var spec = HingeSpec();
        var ctx = new ServoDynamicsContext(spec, LinkMass.Of(new[] { (400.0, new Vec3(0.5, 2.0, 0)) }, new Vec3(0.5, 0, 0)), Vec3.UnitZ, new Vec3(0, 0, 0), Vec3.Zero, 0.0, null, null, false, 0, 0);
        var start = new ServoState(new RoboticSettings { Target = 80.0, Speed = 20.0 }, 0.0);

        var straight = start;
        for (var i = 0; i < 300; i++)
            straight = ServoDynamicsStep.Advance(straight, ctx, 0.02).State;

        var resumed = start;
        for (var i = 0; i < 150; i++)
            resumed = ServoDynamicsStep.Advance(resumed, ctx, 0.02).State;
        Assert.True(System.Math.Abs(resumed.Rate) > 1.0, "the swing is under way at the save");
        var node = RoboticModuleCodec.WriteStates(new Dictionary<string, ServoState> { ["h"] = resumed })!;
        var back = RoboticModuleCodec.ReadStates(node)!["h"];
        Assert.Equal(resumed, back);
        for (var i = 150; i < 300; i++)
            back = ServoDynamicsStep.Advance(back, ctx, 0.02).State;
        Assert.Equal(straight, back);
    }

    // ── A flight session ──────────────────────────────────────────────────────────────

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

    private const string FlightParts = """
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

    private static DemoFreePlaySession CreateSession(double heightMetres = 20_000, bool articulated = true, string hingeExtra = "", string craft = Craft)
    {
        var hingeText = ServoKinematics432Tests.PartsText.Replace("name = demoHinge\n", "name = demoHinge\n" + hingeExtra);
        Assert.Equal(hingeExtra.Length > 0, hingeText != ServoKinematics432Tests.PartsText);
        var catalogue = PartCatalogue.FromText(FlightParts + hingeText);
        var densities = CraftResourceBuilder.DensityMap(ResourceDefinitionConfig.ParseAll(TestCraftHelper.TestResourcesText));
        var dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "periapsis-447-" + Guid.NewGuid().ToString("N"));
        System.IO.Directory.CreateDirectory(dir);
        var craftPath = System.IO.Path.Combine(dir, "armed.craft");
        System.IO.File.WriteAllText(craftPath, craft);
        var s = DemoFreePlaySession.Create(
            bodyId: 2, altitudeAboveSurface: DemoFreePlaySession.DefaultAltitudeMetres, bodiesConfigText: BodyText, spawnOnPad: false, elevationSampler: null,
            externalCraftPath: craftPath, externalPartCatalogue: catalogue, externalResourceDensities: densities,
            physicsConfig: DemoFreePlayRotationTests.MinimalPhysics());
        s.RoboticGeometryByPartName = Geometry();
        s.ArticulatedServos = articulated;
        s.StabilityAssistEnabled = false;
        var position = new Vec3(600_000.0 + heightMetres, 0, 0);
        s.SetPrimaryPhysics(new PhysicsState(2, position, BodyFixedFrame.SurfaceVelocity(position, 21600), s.UniversalTime, s.PrimaryInventory?.TotalMassKg ?? 800));
        s.SetPrimaryAttitude(Quat.FromAxisAngle(Vec3.UnitY, System.Math.PI / 2));
        return s;
    }

    private static CraftAssemblyPart PartOf(DemoFreePlaySession s, string id) => s.World.Vessels[P].AssemblyParts!.First(p => p.PartInstanceId == id);

    /// <summary>The vessel's angular momentum in the inertial frame, built here from the parts and the joint rate alone: scalar inertia times the body's angular velocity plus the links' motion about the centre of mass.</summary>
    private static (Vec3 L, Vec3 H) AngularMomentum(DemoFreePlaySession s)
    {
        var parts = s.World.Vessels[P].AssemblyParts!;
        var mass = parts.Sum(p => p.MassKg ?? 0);
        var com = parts.Aggregate(Vec3.Zero, (sum, p) => sum + p.MassPoint * (p.MassKg ?? 0)) / mass;
        var inertia = parts.Sum(p => (p.MassKg ?? 0) * (p.MassPoint - com).SqrMagnitude);
        var hinge = PartOf(s, Hinge).LocalPose;
        var axis = hinge.Rotation.Rotate(Vec3.UnitX).Normalized;
        var rate = s.GetServoInfo(P, Hinge)!.Value.Rate * System.Math.PI / 180.0;
        var carried = new[] { Tank };
        var h = Vec3.Zero;
        foreach (var p in parts.Where(p => carried.Contains(p.PartInstanceId)))
            h += Vec3.Cross(p.MassPoint - com, Vec3.Cross(axis, p.MassPoint - hinge.Position) * rate) * (p.MassKg ?? 0);
        var hBody = CraftAssembly.AssemblyAxialToBody(h);
        var lBody = s.AngularVelocity * inertia + hBody;
        return (s.EffectiveAttitude.Rotate(lBody), hBody);
    }

    [Theory]
    [InlineData(0.0, 0.0, 0.0)]
    [InlineData(0.15, 0.1, 0.2)]
    public void A_swinging_link_turns_the_base_the_other_way_and_the_vessels_angular_momentum_is_conserved_over_600_steps(double wx, double wy, double wz)
    {
        var s = CreateSession();
        s.SetPrimaryAngularVelocity(new Vec3(wx, wy, wz));
        Assert.Null(s.ChangeServoSettings(P, Hinge, r => r with { Target = 90.0, Speed = 30.0 }));
        var (l0, _) = AngularMomentum(s);
        var scale = l0.Magnitude;
        var drift = 0.0;
        var swing = 0.0;
        var fromRest = wx == 0.0 && wy == 0.0 && wz == 0.0;
        for (var i = 0; i < 600; i++)
        {
            s.Step(0.02);
            var (l, h) = AngularMomentum(s);
            swing = System.Math.Max(swing, h.Magnitude);
            scale = System.Math.Max(scale, System.Math.Max(l.Magnitude, h.Magnitude));
            drift = System.Math.Max(drift, (l - l0).Magnitude);
            // From rest the base turns against the link's motion: its angular velocity points opposite to the links' momentum while the link speeds up.
            if (i == 100 && fromRest)
                Assert.True(Vec3.Dot(s.AngularVelocity, h) < 0, "the base turns the other way");
        }
        Assert.True(swing > 1.0, "the swing carried momentum");
        // The base's angular velocity is solved so the inertial angular momentum is what it was, through the attitude integrator's own rotation: rounding only.
        Assert.True(drift / scale < 1e-9, $"drift {drift} of {scale} = {drift / scale}; omega {s.AngularVelocity}; coordinate {s.GetServoInfo(P, Hinge)!.Value.Coordinate}");
        Assert.True(s.GetServoInfo(P, Hinge)!.Value.Coordinate > 5.0);
    }

    [Fact]
    public void A_joint_that_overshoots_into_its_hard_stop_stops_dead_and_the_base_is_pushed_by_the_stop_with_the_momentum_kept()
    {
        var s = CreateSession();
        // No damper at all and a fast command: the drive rings about the 90 degree limit and the overshoot meets the stop.
        Assert.Null(s.ChangeServoSettings(P, Hinge, r => r with { Target = 90.0, Speed = 180.0, Damping = 0.0 }));
        var (l0, _) = AngularMomentum(s);
        var scale = 0.0;
        var drift = 0.0;
        var stops = 0;
        for (var i = 0; i < 600; i++)
        {
            var before = s.GetServoInfo(P, Hinge)!.Value;
            var omegaBefore = s.AngularVelocity;
            s.Step(0.02);
            var info = s.GetServoInfo(P, Hinge)!.Value;
            Assert.True(info.Coordinate <= 90.0 + 1e-9, $"past the stop: {info.Coordinate}");
            if (before.Rate > 1.0 && System.Math.Abs(info.Rate) < 1e-9 && info.Coordinate > 90.0 - 1e-6)
            {
                stops++;
                // The base was pushed: its angular velocity moved the other way from the link's lost motion.
                Assert.True((s.AngularVelocity - omegaBefore).Magnitude > 1e-4, "the stop pushed the base");
            }
            var (l, h) = AngularMomentum(s);
            scale = System.Math.Max(scale, System.Math.Max(l.Magnitude, h.Magnitude));
            drift = System.Math.Max(drift, (l - l0).Magnitude);
        }
        Assert.True(stops > 0, "the joint met its hard stop");
        Assert.True(drift / scale < 1e-9, $"drift {drift} of {scale}");
    }

    [Fact]
    public void A_craft_whose_joints_are_locked_flies_exactly_as_the_rigid_craft_does_with_the_dynamics_on_or_off()
    {
        var rigid = CreateSession(articulated: false);
        var dynamic = CreateSession(articulated: true);
        foreach (var s in new[] { rigid, dynamic })
            Assert.Null(s.ChangeServoSettings(P, Hinge, r => r with { Locked = true, Target = 60.0 }));
        for (var i = 0; i < 200; i++)
        {
            rigid.Step(0.02);
            dynamic.Step(0.02);
        }
        Assert.Equal(PartOf(rigid, Tank).LocalPose, PartOf(dynamic, Tank).LocalPose);
        Assert.Equal(rigid.PrimaryPhysics!.Value.Position, dynamic.PrimaryPhysics!.Value.Position);
        Assert.Equal(rigid.EffectiveAttitude, dynamic.EffectiveAttitude);
        Assert.Equal(rigid.AngularVelocity, dynamic.AngularVelocity);
    }

    [Fact]
    public void An_overloaded_joint_posts_one_warning_counts_once_holds_and_the_load_events_name_it()
    {
        // A part limit small enough that a 5 g field is over it: breakingTorque 0.01 times the install's joint factor 50, in kN m.
        var s = CreateSession(hingeExtra: "            breakingForce = 0.01\n            breakingTorque = 0.01\n");
        s.ServoLoadFieldAssembly = new Vec3(0, 5 * G, 0);
        Assert.Null(s.ChangeServoSettings(P, Hinge, r => r with { Target = 60.0, Speed = 20.0 }));
        for (var i = 0; i < 50; i++)
            s.Step(0.02);
        Assert.Equal(1, s.JointOverloadCount);
        Assert.Contains(s.Messages.NewestFirst(), m => m.Title.Contains("overloaded", StringComparison.Ordinal) && m.Severity == MessageSeverity.Warning);
        Assert.Equal(1, s.Messages.NewestFirst().Count(m => m.Title.Contains("overloaded", StringComparison.Ordinal)));
        var info = s.GetServoInfo(P, Hinge)!.Value;
        Assert.True(info.Overloaded);
        Assert.True(info.LoadRatio > 1.0);
        Assert.Contains(s.LastJointLoadEvents, e => e.PartId == Hinge && e.IsOverload);
        Assert.Contains("OVERLOADED", DemoFreePlaySession.ServoLineText(info), StringComparison.Ordinal);
        // The joint holds where it was stopped, however long the load lasts.
        var held = info.Coordinate;
        for (var i = 0; i < 100; i++)
            s.Step(0.02);
        Assert.Equal(held, s.GetServoInfo(P, Hinge)!.Value.Coordinate, 1e-12);
        Assert.Equal(1, s.JointOverloadCount);
    }

    [Fact]
    public void A_joint_that_follows_its_command_through_the_drive_arrives_where_the_kinematic_servo_does()
    {
        var kinematic = CreateSession(articulated: false);
        var dynamic = CreateSession(articulated: true);
        foreach (var s in new[] { kinematic, dynamic })
            Assert.Null(s.ChangeServoSettings(P, Hinge, r => r with { Target = 70.0, Speed = 30.0 }));
        for (var i = 0; i < 250; i++)
        {
            kinematic.Step(0.02);
            dynamic.Step(0.02);
        }
        // 5 s at 30 deg/s covers the 70 degrees in 2.33 s; the drive's lag is a fraction of a second, so both have settled.
        Assert.Equal(70.0, kinematic.GetServoInfo(P, Hinge)!.Value.Coordinate, 1e-6);
        Assert.Equal(70.0, dynamic.GetServoInfo(P, Hinge)!.Value.Coordinate, 0.01);
        Assert.False(dynamic.GetServoInfo(P, Hinge)!.Value.Moving);
    }

    [Fact]
    public void A_chain_of_three_hinges_swinging_together_stays_finite_and_inside_its_limits()
    {
        var craft = """
            ship = Chain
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
                link = demoHinge_4
            }
            PART
            {
                part = demoHinge_4
                pos = 0,3,0
                rot = 0,0,0,1
                link = flightTank_5
            }
            PART
            {
                part = flightTank_5
                pos = 0,4.5,0
                rot = 0,0,0,1
                link = demoHinge_6
            }
            PART
            {
                part = demoHinge_6
                pos = 0,6,0
                rot = 0,0,0,1
                link = flightTank_7
            }
            PART
            {
                part = flightTank_7
                pos = 0,7.5,0
                rot = 0,0,0,1
            }
            """;
        var s = CreateSession(craft: craft);
        foreach (var id in new[] { "demoHinge_2", "demoHinge_4", "demoHinge_6" })
            Assert.Null(s.ChangeServoSettings(P, id, r => r with { Target = 80.0, Speed = 90.0 }));
        var worstRate = 0.0;
        for (var i = 0; i < 1000; i++)
        {
            s.Step(0.02);
            worstRate = System.Math.Max(worstRate, s.AngularVelocity.Magnitude);
            foreach (var id in new[] { "demoHinge_2", "demoHinge_4", "demoHinge_6" })
            {
                var c = s.GetServoInfo(P, id)!.Value.Coordinate;
                Assert.True(double.IsFinite(c) && c >= -90.0 - 1e-9 && c <= 90.0 + 1e-9, $"hinge {id} at {c}");
            }
        }
        Assert.True(double.IsFinite(worstRate) && worstRate < 10.0, $"angular velocity peaked at {worstRate}");
        foreach (var id in new[] { "demoHinge_2", "demoHinge_4", "demoHinge_6" })
            Assert.Equal(80.0, s.GetServoInfo(P, id)!.Value.Coordinate, 0.5);
    }

    private const string WeakJoint = "            breakingForce = 0.01\n            breakingTorque = 0.01\n";

    [Fact]
    public void Plan503_an_overloaded_joint_comes_apart_and_the_link_it_carried_is_its_own_vessel()
    {
        var s = CreateSession(hingeExtra: WeakJoint);
        s.JointsBreak = true;
        s.ServoLoadFieldAssembly = new Vec3(0, 5 * G, 0);
        Assert.Null(s.ChangeServoSettings(P, Hinge, r => r with { Target = 60.0, Speed = 20.0 }));
        var before = s.World.Vessels.Count;
        for (var i = 0; i < 50; i++)
            s.Step(0.02);
        Assert.Equal(before + 1, s.World.Vessels.Count);
        Assert.Equal(1, s.JointBreakCount);
        Assert.Equal(1, s.JointOverloadCount);
        Assert.DoesNotContain(s.World.Vessels[P].AssemblyParts!, p => p.PartInstanceId == Tank);
        Assert.Contains(s.World.Vessels[P].AssemblyParts!, p => p.PartInstanceId == Hinge);
        Assert.Contains(s.World.Vessels[s.World.Vessels.Count - 1].AssemblyParts!, p => p.PartInstanceId == Tank);
        Assert.Equal(1, s.Messages.NewestFirst().Count(m => m.Title.Contains("broke off", StringComparison.Ordinal)));
        // The load now has nothing to carry: no second break however long the step goes on.
        for (var i = 0; i < 50; i++)
            s.Step(0.02);
        Assert.Equal(1, s.JointBreakCount);
        Assert.Equal(before + 1, s.World.Vessels.Count);
    }

    [Fact]
    public void Plan503_a_joint_under_its_limit_never_breaks_and_with_breaking_off_an_overload_only_holds()
    {
        var strong = CreateSession();
        strong.JointsBreak = true;
        strong.ServoLoadFieldAssembly = new Vec3(0, 5 * G, 0);
        Assert.Null(strong.ChangeServoSettings(P, Hinge, r => r with { Target = 60.0, Speed = 20.0 }));
        var count = strong.World.Vessels.Count;
        for (var i = 0; i < 100; i++)
            strong.Step(0.02);
        Assert.Equal(count, strong.World.Vessels.Count);
        Assert.Equal(0, strong.JointBreakCount);

        var off = CreateSession(hingeExtra: WeakJoint);
        off.JointsBreak = false;
        off.ServoLoadFieldAssembly = new Vec3(0, 5 * G, 0);
        Assert.Null(off.ChangeServoSettings(P, Hinge, r => r with { Target = 60.0, Speed = 20.0 }));
        count = off.World.Vessels.Count;
        for (var i = 0; i < 100; i++)
            off.Step(0.02);
        Assert.Equal(count, off.World.Vessels.Count);
        Assert.Equal(1, off.JointOverloadCount);
        Assert.Equal(0, off.JointBreakCount);
    }
}
