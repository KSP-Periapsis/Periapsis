using Periapsis.Sim.Math;
using Periapsis.Sim.Physics;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>RCS translation is a force, not a torque (plan 023c).</summary>
public sealed class RcsTranslationTests
{
    private static FlightControls.RcsThruster Block(double thrust = 1000) =>
        new(Vec3.Zero, thrust, 240, "MonoPropellant");

    [Fact]
    public void Plus_X_command_accelerates_along_body_right()
    {
        var controls = new FlightControls(
            Throttle: 0, Attitude: Quat.Identity, TranslateRight: 1);
        var result = FlightControls.TranslationForce(
            controls, new[] { Block(), Block() }, rcsEnabled: true, Quat.Identity);

        Assert.Equal(2000, result.BodyForce.X, 6);
        Assert.Equal(0, result.BodyForce.Y, 6);
        Assert.Equal(0, result.BodyForce.Z, 6);
        Assert.Equal(result.BodyForce.X, result.WorldForce.X, 6);
        Assert.True(result.MassFlowKgPerSec > 0);
        Assert.Equal("MonoPropellant", result.ResourceName);
    }

    [Fact]
    public void Rcs_off_is_zero_force_and_no_drain()
    {
        var controls = new FlightControls(
            Throttle: 0, Attitude: Quat.Identity, TranslateRight: 1);
        var result = FlightControls.TranslationForce(
            controls, new[] { Block() }, rcsEnabled: false, Quat.Identity);

        Assert.Equal(0, result.WorldForce.Magnitude, 12);
        Assert.Equal(0, result.MassFlowKgPerSec, 12);
        Assert.Null(result.ResourceName);
    }

    [Fact]
    public void Empty_command_is_zero()
    {
        var controls = new FlightControls(Throttle: 0, Attitude: Quat.Identity);
        var result = FlightControls.TranslationForce(
            controls, new[] { Block() }, rcsEnabled: true, Quat.Identity);

        Assert.Equal(0, result.WorldForce.Magnitude, 12);
        Assert.Equal(0, result.MassFlowKgPerSec, 12);
    }

    [Fact]
    public void World_force_follows_orientation()
    {
        // 90° about +Y takes body +X onto world −Z.
        var attitude = Quat.FromAxisAngle(Vec3.UnitY, System.Math.PI / 2);
        var controls = new FlightControls(
            Throttle: 0, Attitude: attitude, TranslateRight: 1);
        var result = FlightControls.TranslationForce(
            controls, new[] { Block() }, rcsEnabled: true, attitude);

        Assert.Equal(1000, result.BodyForce.X, 6);
        Assert.True(result.WorldForce.Z < -900, $"world force {result.WorldForce} should lie along −Z");
        Assert.Equal(0, result.WorldForce.X, 6);
    }
}
