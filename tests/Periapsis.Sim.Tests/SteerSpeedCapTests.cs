// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;
using Periapsis.Sim.Curves;
using Periapsis.Sim.Math;
using Periapsis.Sim.Physics;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 1744: a wheel's <c>steeringMaxAngleCurve</c> (a fraction of <c>steeringRange</c> against ground speed) is parsed from
/// <c>ModuleWheelSteering</c> and caps the steering limit. Without the curve the limit is the old one, unchanged.
/// </summary>
public class SteerSpeedCapTests
{
    private const double Eps = 1e-9;

    private const string WheelText = """
        PART
        {
            name = test.steerWheel
            title = Test Steer Wheel
            category = Wheel
            mass = 0.05
            MODULE
            {
                name = ModuleWheelBase
                wheelType = MOTORIZED
                radius = 0.5
                wheelTransformName = Wheel
            }
            MODULE
            {
                name = ModuleWheelSuspension
                springRatio = 28
                damperRatio = 2.0
                suspensionDistance = 0.2
                maximumLoad = 10.0
            }
            MODULE
            {
                name = ModuleWheelSteering
                steeringRange = 25
                steeringCurve
                {
                    key = 0 20
                    key = 100 20
                }
                steeringMaxAngleCurve
                {
                    key = 0 1 0 0
                    key = 7.5 0.33 0 0
                    key = 20 0.12 0 0
                    key = 100 0.01 0 0
                }
            }
        }

        PART
        {
            name = test.plainWheel
            title = Test Plain Wheel
            category = Wheel
            mass = 0.05
            MODULE
            {
                name = ModuleWheelBase
                wheelType = MOTORIZED
                radius = 0.5
                wheelTransformName = Wheel
            }
            MODULE
            {
                name = ModuleWheelSuspension
                springRatio = 28
                damperRatio = 2.0
                suspensionDistance = 0.2
                maximumLoad = 10.0
            }
            MODULE
            {
                name = ModuleWheelSteering
                steeringRange = 25
                steeringCurve
                {
                    key = 0 20
                    key = 100 20
                }
            }
        }
        """;

    private static WheelSpec Spec(string name)
    {
        var catalogue = PartCatalogue.FromText(WheelText);
        Assert.True(catalogue.TryGet(name, out var part));
        Assert.True(WheelPartData.TryParseWheel(part!, out var spec));
        return spec;
    }

    [Fact]
    public void Steering_max_angle_curve_is_parsed_when_present()
    {
        var spec = Spec("test_steerWheel");
        Assert.NotNull(spec.SteeringMaxAngleCurve);
        Assert.Equal(4, spec.SteeringMaxAngleCurve!.Count);
        Assert.Equal(0.33, spec.SteeringMaxAngleCurve[1].Value, 9);
    }

    [Fact]
    public void Steering_max_angle_curve_is_absent_on_a_wheel_without_it()
    {
        Assert.Null(Spec("test_plainWheel").SteeringMaxAngleCurve);
    }

    [Fact]
    public void Speed_cap_limits_the_steer_to_the_curve_fraction_of_steering_range_at_speed()
    {
        var spec = Spec("test_steerWheel");
        var contact = ContactElement.FromSpec("w", spec, new Vec3(0, -0.2, 1.4), new Vec3(0, -1, 0), new Vec3(0, 0, 1), 500);
        var rangeRad = 25.0 * System.Math.PI / 180.0;
        var curve = new HermiteCurve(spec.SteeringMaxAngleCurve!);

        // At rest the curve is 1, so the limit is the steering range (20 degrees from steeringCurve, the smaller of the two).
        Assert.True(System.Math.Abs(contact.SteerLimitRadians(0.0) - 20.0 * System.Math.PI / 180.0) < Eps);

        // At 10 m/s the curve is a fraction of the range, so the limit is well below the 20 degrees steeringCurve gives.
        var at10 = contact.SteerLimitRadians(10.0);
        Assert.True(System.Math.Abs(at10 - rangeRad * System.Math.Clamp(curve.Evaluate(10.0), 0.0, 1.0)) < Eps);
        Assert.True(at10 < 9.0 * System.Math.PI / 180.0, $"limit at 10 m/s was {at10 * 180 / System.Math.PI} degrees");
        Assert.True(at10 > 0.0);

        // The limit never rises with speed past the curve's end.
        Assert.True(contact.SteerLimitRadians(40.0) <= contact.SteerLimitRadians(10.0) + Eps);
    }

    [Fact]
    public void A_wheel_without_the_curve_keeps_its_old_steer_limit_at_every_speed()
    {
        var spec = Spec("test_plainWheel");
        var contact = ContactElement.FromSpec("p", spec, new Vec3(0, -0.2, 1.4), new Vec3(0, -1, 0), new Vec3(0, 0, 1), 500);
        var twenty = 20.0 * System.Math.PI / 180.0;
        Assert.True(System.Math.Abs(contact.SteerLimitRadians(10.0) - twenty) < Eps);
        Assert.True(System.Math.Abs(contact.SteerLimitRadians(30.0) - twenty) < Eps);
    }
}
