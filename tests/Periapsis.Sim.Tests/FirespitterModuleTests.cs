// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;
using Periapsis.Data.Parts.Modules;
using Periapsis.Mod.Firespitter;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Resources;
using Xunit.Abstractions;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 1484: the Firespitter modules (<see cref="FirespitterModules"/>): the engine's mapping to a stock engine with its rotor model, the rotor's wind-up and thrust, the propeller spinner, the alternator and the wheel.
/// The expected numbers are the biplane engine's and the biplane gear's configs (the keys below are copied from the shipped files) worked out by hand from the published rules, not read back from the code.
/// </summary>
public class FirespitterModuleTests
{
    private readonly ITestOutputHelper _out;

    public FirespitterModuleTests(ITestOutputHelper output) => _out = output;

    private const double G0 = 9.80665;

    private const string BiplaneEnginePart = """
        PART
        {
            name = test.biplane_engine
            title = Biplane Engine
            category = Engine
            mass = 0.2
            MODULE
            {
                name = FSengine
                thrustTransformName = thrustTransform
                maxThrust = 25
                powerProduction = 40
                engineBrake = 15
                powerDrain = 10
                velocityLimit = 0,1;300,0.8;450,0
                fuelConsumption = 0,0.0001;1,0.025
                atmosphericThrust = 0,0;0.9,1;1,1
                resources = LiquidFuel,0.066;IntakeAir,1
            }
            MODULE
            {
                name = FSplanePropellerSpinner
                duplicatedBlades = True
                propellerName = PropTurner
                rotationSpeed = -1000
                spinUpTime = 12.0
                useRotorDiscSwap = 1
                rotorDiscFadeInStart = 0.5
                rotorDiscSpeed = 30
                rotorDiscName = blur
            }
            MODULE
            {
                name = FSalternator
                resourceName = ElectricCharge
                chargeRate = 0.01
            }
        }
        """;

    private const string BiplaneGearPart = """
        PART
        {
            name = test.biplane_gear
            title = Biplane gear
            category = Utility
            mass = 0.1
            MODULE
            {
                name = FSwheel
                wheelColliderName = wheelCollider
                wheelMeshName = Wheel
                rotationAdjustment = 2.0
                hasMotor = False
                brakeTorque = 15
                maxSpeed = 30
                motorTorque = 2
            }
            MODULE
            {
                name = FSwheelAlignment
            }
        }
        """;

    private static PartDefinition Part(string text, string name) => PartCatalogue.FromText(text).ByName[name];

    [Fact]
    public void The_firespitter_modules_are_registered_and_leave_the_unsupported_report()
    {
        foreach (var name in new[] { "FSengine", "FSplanePropellerSpinner", "FSalternator", "FSwheel", "FSwheelAlignment" })
            Assert.True(ModuleBehaviourRegistry.TryGet(name, out _), name);
        var catalogue = PartCatalogue.FromText(BiplaneEnginePart + "\n" + BiplaneGearPart);
        Assert.Empty(catalogue.Modules.UnsupportedOf(catalogue.ByName["test_biplane_engine"]));
        Assert.Empty(catalogue.Modules.UnsupportedOf(catalogue.ByName["test_biplane_gear"]));
    }

    [Fact]
    public void An_engine_is_a_stock_engine_with_the_published_thrust_fuel_flow_and_curves()
    {
        var def = Part(BiplaneEnginePart, "test_biplane_engine");
        Assert.True(DemoEngineModule.TryParseStockEngine(def, out var spec));
        Assert.NotNull(spec);
        Assert.Equal(25.0, spec!.MaxThrustKiloNewtons, 9);
        Assert.Equal("thrustTransform", spec.ThrustVectorTransformName);

        // The mass propellant first, the air flagged the way the stock jets flag it.
        Assert.Equal("LiquidFuel", spec.Propellants[0].Name);
        Assert.Equal(0.066, spec.Propellants[0].Ratio, 9);
        Assert.Equal("IntakeAir", spec.Propellants[1].Name);
        Assert.True(spec.Propellants[1].IgnoreForIsp);

        // Fuel at full throttle: 0.025 * 25 * 0.066 = 0.04125 units a second (published), which is thrust / (Isp * g0) over the 0.005 t density.
        var unitsPerSecond = spec.MaxThrustKiloNewtons / (spec.VacuumIspSeconds * G0) / 0.005;
        _out.WriteLine($"Isp {spec.VacuumIspSeconds:F1} s, fuel flow {unitsPerSecond:F5} units/s");
        Assert.Equal(0.025 * 25.0 * 0.066, unitsPerSecond, 6);
        Assert.Equal(spec.VacuumIspSeconds, spec.SeaLevelIspSeconds, 9);

        // velocityLimit is in m/s (0,1;300,0.8;450,0): the curve's Mach axis is those over 340.
        Assert.True(spec.UseVelCurve && spec.UseAtmCurve);
        Assert.Equal(1.0, spec.VelCurve!.Evaluate(0.0), 9);
        Assert.Equal(0.8, spec.VelCurve.Evaluate(300.0 / 340.0), 9);
        Assert.Equal(0.0, spec.VelCurve.Evaluate(450.0 / 340.0), 9);
        // atmosphericThrust is in kg/m3 (0,0;0.9,1;1,1): the curve's axis is the density over 1.225.
        Assert.Equal(1.0, spec.AtmCurve!.Evaluate(0.9 / 1.225), 9);
        Assert.Equal(0.0, spec.AtmCurve.Evaluate(0.0), 9);
    }

    [Fact]
    public void The_rotor_model_reads_its_rates_as_shares_of_the_maximum_rpm()
    {
        Assert.True(DemoEngineModule.TryParseStockEngine(Part(BiplaneEnginePart, "test_biplane_engine"), out var spec));
        var rotor = spec!.Rpm;
        Assert.NotNull(rotor);
        Assert.Equal(40.0 / 600.0, rotor!.RisePerSecond, 9);   // powerProduction 40, the default maxRPM 600
        Assert.Equal(15.0 / 600.0, rotor.BrakePerSecond, 9);
        Assert.Equal(10.0 / 600.0, rotor.DrainPerSecond, 9);
        Assert.Equal(0.5, rotor.ThrottleCurve!.Evaluate(0.5), 9); // the default throttleThrust is 0,0;1,1; the published thrust is throttle times this curve, so the throttle squared
    }

    [Fact]
    public void A_rotor_winds_up_in_fifteen_seconds_and_runs_down_with_the_brake_and_the_throttle()
    {
        Assert.True(DemoEngineModule.TryParseStockEngine(Part(BiplaneEnginePart, "test_biplane_engine"), out var spec));
        var r = spec!.Rpm!;
        var rpm = 0.0;
        for (var i = 0; i < 100; i++)
            rpm = EngineRotor.NextRpm(rpm, true, 1.0, 0.0, r.RisePerSecond, r.BrakePerSecond, r.DrainPerSecond, 0.1);
        Assert.Equal(40.0 / 600.0 * 10.0, rpm, 9); // 10 s: two thirds
        for (var i = 0; i < 100; i++)
            rpm = EngineRotor.NextRpm(rpm, true, 1.0, 0.0, r.RisePerSecond, r.BrakePerSecond, r.DrainPerSecond, 0.1);
        Assert.Equal(1.0, rpm, 9); // clamped at full after 15 s

        // Switched off at full throttle: (15 + 10) / 600 a second, 24 s from full to stopped.
        var afterTen = EngineRotor.NextRpm(1.0, false, 0.0, 1.0, r.RisePerSecond, r.BrakePerSecond, r.DrainPerSecond, 10.0);
        Assert.Equal(1.0 - 25.0 / 600.0 * 10.0, afterTen, 9);
        Assert.Equal(0.0, EngineRotor.NextRpm(0.1, false, 0.0, 0.0, r.RisePerSecond, r.BrakePerSecond, r.DrainPerSecond, 60.0), 9);

        // Starved of half its fuel the rotor rises half as fast.
        Assert.Equal(0.5 * r.RisePerSecond * 6.0, EngineRotor.NextRpm(0.0, true, 0.5, 0.0, r.RisePerSecond, r.BrakePerSecond, r.DrainPerSecond, 6.0), 9);
    }

    [Fact]
    public void Thrust_is_the_throttle_times_its_curve_times_the_rotor_share()
    {
        Assert.True(DemoEngineModule.TryParseStockEngine(Part(BiplaneEnginePart, "test_biplane_engine"), out var spec));
        var curve = spec!.Rpm!.ThrottleCurve;
        Assert.Equal(0.0, EngineRotor.ThrustShare(1.0, 0.0, curve), 9);
        Assert.Equal(1.0, EngineRotor.ThrustShare(1.0, 1.0, curve), 9);
        Assert.Equal(0.5 * 0.5 * 0.4, EngineRotor.ThrustShare(0.4, 0.5, curve), 9);
        Assert.Equal(0.0, EngineRotor.ThrustShare(0.0, 1.0, curve), 9); // throttle up with a cold rotor gives nothing
        Assert.Equal(0.7, EngineRotor.ThrustShare(1.0, 0.7, null), 9);  // no curve: the throttle itself
    }

    [Fact]
    public void An_engine_with_a_charge_row_burns_charge_at_the_published_rate()
    {
        const string electric = """
            PART
            {
                name = test.electric
                category = Engine
                mass = 0.2
                MODULE
                {
                    name = FSengine
                    maxThrust = 20
                    fuelConsumption = 0, 0.0001, 0, 0;   0.7, 0.04, 0.1, 0.1;   1, 0.1, 0.3, 0
                    resources = ElectricCharge,1
                }
            }
            """;
        Assert.True(DemoEngineModule.TryParseStockEngine(Part(electric, "test_electric"), out var spec));
        Assert.Equal("ElectricCharge", spec!.Propellants[0].Name);
        Assert.Equal(0.1 * 20.0 * 1.0, spec.EcRateAtFull!.Value, 9); // the curve's value at 1 (0.1) times maxThrust times the ratio
    }

    [Fact]
    public void The_propeller_spinner_reads_the_rotor_from_the_part_and_its_speed_from_the_engine()
    {
        var def = Part(BiplaneEnginePart, "test_biplane_engine");
        var spec = Assert.Single(ModuleBehaviourRegistry.PropSpinsOf(def));
        Assert.True(spec.FollowsEngineRotor);
        Assert.True(spec.DuplicatedBlades);
        Assert.Equal("PropTurner", spec.Rotor);
        Assert.Equal("blur", spec.Blurred);
        Assert.Equal((0.0, 0.0, 1.0), (spec.AxisX, spec.AxisY, spec.AxisZ)); // the module turns about the mesh's forward axis
        Assert.Equal(60.0, spec.RotorRpm, 9);    // the engine's maxRPM 600 (rotationSpeed -1000 is replaced), a tenth of it in the rule's units
        Assert.Equal(3.0, spec.BlurredRpm, 9);
        Assert.Equal(0.5, spec.MinThrustBlur, 9);
        Assert.Equal(12.0, spec.SpoolSeconds, 9);
    }

    [Fact]
    public void The_spinner_turns_with_the_rpm_and_swaps_to_the_blur_above_the_fade_in_share()
    {
        var spec = Assert.Single(ModuleBehaviourRegistry.PropSpinsOf(Part(BiplaneEnginePart, "test_biplane_engine")));
        var state = new PropSpinRules.State(0.0, false, 0.0, 0.0);

        // No rpm, not running: stands still.
        state = PropSpinRules.Next(spec, state, false, 0.0, 0.1, 0.0);
        Assert.Equal(0.0, state.Angle, 9);

        // A fifth of the rpm: 600 rpm * 6 degrees * 0.2 * 0.1 s = 72 degrees, blades shown.
        state = PropSpinRules.Next(spec, state, true, 0.0, 0.1, 0.2);
        Assert.False(state.IsBlurred);
        Assert.Equal(72.0, state.Angle, 6);

        // Above the fade-in share: the blur copies show and the rotor turns at rotorDiscSpeed * (1 + 5 * rpm) degrees a second: 30 * 6 = 180 a second.
        var before = state.Angle;
        state = PropSpinRules.Next(spec, state, true, 0.0, 0.1, 1.0);
        Assert.True(state.IsBlurred);
        Assert.Equal((before + 18.0) % 360.0, state.Angle, 6);

        // Without the engine's own rpm the rotor spools toward running over spinUpTime (12 s).
        var plain = new PropSpinRules.State(0.0, false, 0.0, 0.0);
        plain = PropSpinRules.Next(spec, plain, true, 0.0, 1.2, null);
        Assert.Equal(0.1, plain.Spool, 9);
    }

    [Fact]
    public void A_separate_disc_turns_while_the_rotor_stands_still()
    {
        const string text = """
            PART
            {
                name = test.prop
                category = Engine
                MODULE
                {
                    name = FSplanePropellerSpinner
                    propellerName = propeller
                    rotationSpeed = -320
                    useRotorDiscSwap = 1
                    rotorDiscSpeed = -30
                    rotorDiscName = rotorDisc
                    blade1 = bladeA
                    blade2 = bladeB
                }
            }
            """;
        var spec = Assert.Single(ModuleBehaviourRegistry.PropSpinsOf(Part(text, "test_prop")));
        Assert.False(spec.DuplicatedBlades);
        Assert.Equal(new[] { "bladeA", "bladeB" }, spec.Blades.ToArray());
        Assert.Equal(-32.0, spec.RotorRpm, 9);  // no FSengine on the part: its own rotationSpeed
        var state = PropSpinRules.Next(spec, new PropSpinRules.State(0.0, false, 0.0, 0.0), true, 0.0, 0.1, 0.9);
        Assert.True(state.IsBlurred);
        Assert.Equal(0.0, state.Angle, 9);
        Assert.Equal(360.0 - 18.0, (state.BlurredAngle + 360.0) % 360.0, 6); // -30 * 6 * 0.1 = -18 degrees
    }

    [Fact]
    public void An_alternator_makes_its_charge_rate_per_step_at_fifty_steps_a_second()
    {
        var def = Part(BiplaneEnginePart, "test_biplane_engine");
        var entry = AlternatorData.BuildByPartName(new[] { def })["test_biplane_engine"];
        Assert.Equal(0.01 * 50.0, entry.EcRatePerSecond, 9);
    }

    [Fact]
    public void A_wheel_is_a_free_wheel_with_brakes_that_rolls_about_its_meshs_z_at_the_adjusted_rate()
    {
        var def = Part(BiplaneGearPart, "test_biplane_gear");
        Assert.True(WheelPartData.TryParseWheel(def, out var wheel));
        Assert.Equal(WheelKind.Free, wheel.Kind);
        Assert.Equal("Wheel", wheel.WheelName);
        Assert.True(wheel.HasBrakes);
        Assert.False(wheel.Deployable);       // animationName is not in the config: the module's default clip name is not a clip
        Assert.True(wheel.SpinAboutZ);
        Assert.Equal(2.0 / 6.0, wheel.SpinScale, 9); // rotationAdjustment 2 against the six degrees a true RPM is
        Assert.Equal("wheelCollider", wheel.ModelColliderName);
        Assert.False(wheel.HasMotor);
    }

    [Fact]
    public void A_wheel_with_a_motor_and_a_retract_clip_is_motorised_and_deployable()
    {
        var text = BiplaneGearPart.Replace("hasMotor = False", "hasMotor = True").Replace("rotationAdjustment = 2.0", "rotationAdjustment = 2.0\n animationName = Retract");
        var def = Part(text, "test_biplane_gear");
        Assert.True(WheelPartData.TryParseWheel(def, out var wheel));
        Assert.Equal(WheelKind.Motorized, wheel.Kind);
        Assert.True(wheel.HasMotor);
        Assert.Equal(30.0, wheel.WheelSpeedMax, 9);
        Assert.Equal(2.0, new Periapsis.Sim.Curves.HermiteCurve(wheel.TorqueCurve!).Evaluate(0.0), 9);
        Assert.True(wheel.Deployable);
        var anim = DeployAnimationData.BuildByPartName(new[] { def });
        Assert.Equal("Retract", anim["test_biplane_gear"].ClipName);
    }

    [Fact]
    public void The_wheel_pose_turns_the_mesh_about_z_by_the_scaled_roll()
    {
        var def = Part(BiplaneGearPart, "test_biplane_gear");
        Assert.True(WheelPartData.TryParseWheel(def, out var wheel));
        var pose = Periapsis.Sim.Presentation.PartPoseRules.Wheel(wheel, 0.0, 3.0, 0.0);
        var axis = pose.SpinRotation.Rotate(Periapsis.Sim.Math.Vec3.UnitX);
        // A turn about Z leaves Z alone and takes X to (cos, sin, 0) of the scaled angle.
        Assert.Equal(System.Math.Cos(1.0), axis.X, 9);
        Assert.Equal(System.Math.Sin(1.0), axis.Y, 9);
        Assert.Equal(0.0, axis.Z, 9);
    }

    [Fact]
    public void A_wheel_collider_chunk_gives_the_radius_and_the_travel_scaled_by_the_part()
    {
        var payload = new byte[FirespitterWheelGeometry.PayloadBytes];
        BitConverter.GetBytes(0.1f).CopyTo(payload, 0);    // mass
        BitConverter.GetBytes(0.2f).CopyTo(payload, 4);    // radius
        BitConverter.GetBytes(0.05f).CopyTo(payload, 8);   // suspension distance
        var geometry = FirespitterWheelGeometry.Decode(payload, 2.0);
        Assert.NotNull(geometry);
        Assert.Equal(0.4, geometry!.Radius, 6);
        Assert.Equal(0.1, geometry.SuspensionDistance, 6);
        BitConverter.GetBytes(float.NaN).CopyTo(payload, 4);
        Assert.Null(FirespitterWheelGeometry.Decode(payload, 1.0));
    }

    [Fact]
    public void A_curve_string_reads_spaces_and_tangents()
    {
        var keys = FsCurve.Parse("0, 0.0001, 0, 0;   0.7, 0.04, 0.1, 0.1;   1, 0.1, 0.3, 0", "0,0");
        Assert.Equal(3, keys.Count);
        Assert.Equal(0.1, FsCurve.Evaluate(keys, 1.0), 9);
        Assert.Equal(0.04, FsCurve.Evaluate(keys, 0.7), 9);
        Assert.Equal(0.3, keys[2].InTangent);
        Assert.Equal(2, FsCurve.Parse(null, "0,0;1,1").Count);
    }
}
