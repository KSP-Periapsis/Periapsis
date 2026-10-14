// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;
using Periapsis.Sim.Aero;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Xunit.Abstractions;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 176: a control surface's response is the antisymmetric part of its torque (half of the torque at +range minus
/// the torque at -range). The deflection drag is even in the deflection and must not decide a surface's axes: a fin
/// above the centre of mass used to join pitch through that drag alone and then yawed and rolled the craft on a pitch
/// command.
/// </summary>
public class ControlSurfaces176Tests
{
    private readonly ITestOutputHelper _output;

    public ControlSurfaces176Tests(ITestOutputHelper output) => _output = output;

    private static ControlSurfaceAuthority MeasureAll(
        IReadOnlyList<CraftAssemblyPart> parts, IReadOnlyDictionary<string, LiftingSurfaceEntry> entries,
        out IReadOnlyList<ControlSurface> surfaces)
    {
        surfaces = ControlSurfaces.Find(parts, entries);
        return ControlSurfaces.Measure(
            surfaces, parts, Quat.Identity, ControlSurfaces112M2Tests.PositiveAoaVelocity(150, 0), 0.3, 1.2,
            DragCubeSamplerTests.Fixture());
    }

    [Fact]
    public void A_raised_rudder_takes_part_in_yaw_and_not_in_pitch()
    {
        // Normal along X, on the centreline 1.5 m above the CoM and 4 m behind it, flow along +Z. Its lift is a side force
        // (yaw, and roll through the height); only the even deflection drag, along -Z at height 1.5, makes a pitch moment.
        var parts = new List<CraftAssemblyPart> { ControlSurfaces112M2Tests.Part("rudder_1", "rudder", new Vec3(0, 1.5, -4)) };
        var entries = new Dictionary<string, LiftingSurfaceEntry>
        {
            ["rudder"] = ControlSurfaces112M2Tests.Elevon(area: 1.0, axis: 'X'),
        };
        var authority = MeasureAll(parts, entries, out _);
        _output.WriteLine($"response {authority.Responses[0]} signs {authority.Signs[0]}");

        Assert.Equal(0.0, authority.Signs[0].X);
        Assert.NotEqual(0.0, authority.Signs[0].Y);
    }

    [Fact]
    public void An_elevator_behind_the_centre_of_mass_keeps_pitch_sign_minus_one()
    {
        var (parts, entries) = ControlSurfaces112M2Tests.Tail();
        var authority = MeasureAll(parts, entries, out _);
        Assert.Equal(-1.0, authority.Signs[0].X);
        Assert.Equal(-1.0, authority.Signs[1].X);
    }

    [Fact]
    public void The_response_is_odd_in_the_deflection()
    {
        var (tailParts, tailEntries) = ControlSurfaces112M2Tests.Tail();
        var parts = new List<CraftAssemblyPart>(tailParts)
        {
            ControlSurfaces112M2Tests.Part("rudderHigh_1", "rudderHigh", new Vec3(0, 1.5, -4)),
        };
        var entries = new Dictionary<string, LiftingSurfaceEntry>(tailEntries)
        {
            ["rudderHigh"] = ControlSurfaces112M2Tests.Elevon(area: 1.0, axis: 'X'),
        };
        var physics = DragCubeSamplerTests.Fixture();
        var velocity = ControlSurfaces112M2Tests.PositiveAoaVelocity(150, 3);
        var surfaces = ControlSurfaces.Find(parts, entries);
        Assert.Equal(4, surfaces.Count);

        foreach (var surface in surfaces)
        {
            var curves = physics.LiftingSurfaceCurves[surface.Entry.CurveSetName];
            var part = parts[surface.PartIndex];
            var plus = VesselAeroSampler.SampleLiftingSurface(
                part, surface.Entry, curves, Quat.Identity, velocity, velocity.Magnitude, 0.3, 1.2, physics, surface.RangeRadians);
            var minus = VesselAeroSampler.SampleLiftingSurface(
                part, surface.Entry, curves, Quat.Identity, velocity, velocity.Magnitude, 0.3, 1.2, physics, -surface.RangeRadians);
            var swapped = 0.5 * (minus.Torque - plus.Torque); // the response of a surface that deflects the other way
            var actual = ControlSurfaces.FullDeflectionResponse(surface, parts, velocity, 0.3, 1.2, physics);
            _output.WriteLine($"{surface.PartInstanceId}: response {actual}, minus-range version {swapped}");
            Assert.True(actual.SqrMagnitude > 1.0);
            Assert.Equal(-swapped.X, actual.X, 6);
            Assert.Equal(-swapped.Y, actual.Y, 6);
            Assert.Equal(-swapped.Z, actual.Z, 6);
        }
    }
}
