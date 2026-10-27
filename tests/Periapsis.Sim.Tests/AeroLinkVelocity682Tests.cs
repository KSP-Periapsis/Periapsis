// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;
using Periapsis.Data.Physics;
using Periapsis.Sim.Aero;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 682: the link velocity in the rotor-on-a-carrier blades, the control-surface authority and the body lift.</summary>
public sealed class AeroLinkVelocity682Tests
{
    private const string Cfg = """
        dragMultiplier = 1
        dragCubeMultiplier = 1
        angularDragMultiplier = 1
        liftMultiplier = 1
        liftDragMultiplier = 1
        bodyLiftMultiplier = 1
        partRBMassMin = 1
        DRAG_TIP { }
        DRAG_SURFACE { }
        DRAG_TAIL { }
        DRAG_MULTIPLIER { }
        DRAG_CD { }
        DRAG_CD_POWER { }
        DRAG_PSEUDOREYNOLDS { }
        LIFTING_SURFACE_CURVES
        {
            LIFTING_SURFACE
            {
                name = Default
                lift { key = 0 0 1 1
                       key = 1 1 1 1 }
                liftMach { key = 0 1 0 0 }
                drag { key = 0 0.1 0 0 }
                dragMach { key = 0 1 0 0 }
            }
        }
        """;

    private const double Density = 1.225;

    private static LiftingSurfaceEntry Entry() =>
        new("blade", 2.0, "Default", NormalAxis: 'Y', NormalSign: 1, ControlRangeDegrees: 15.0, ControlAreaFraction: 1.0, ActuatorSpeedDegreesPerSecond: 30.0, DisplaceVelocity: true);

    private static List<CraftAssemblyPart> Ring(int n) =>
        Enumerable.Range(0, n).Select(i =>
        {
            var a = 2.0 * System.Math.PI * i / n + 0.3;
            return new CraftAssemblyPart("b" + i, "blade", new Pose(new Vec3(2.0 * System.Math.Cos(a), 2.0 * System.Math.Sin(a), 0.0), Quat.Identity), 50.0);
        }).ToList();

    private static RotorAeroSet SetOf(IReadOnlyList<CraftAssemblyPart> blades, double omega) =>
        new(new[] { new RotorBladeSet("rotor", Vec3.Zero, Vec3.UnitZ, omega, 0.5, blades.Select(b => b.PartInstanceId).ToArray()) }, 0.0, RotorAeroSet.DefaultAzimuthSamples);

    private static VesselDragOcclusion Carried(IEnumerable<CraftAssemblyPart> parts, LinkMotion link) =>
        new VesselDragOcclusion(new Dictionary<string, double[]>(), new Dictionary<string, string>())
            with { PartLinks = parts.ToDictionary(p => p.PartInstanceId, _ => link) };

    [Theory]
    [InlineData(0.0)]
    [InlineData(25.0)]
    public void A_rotor_on_a_sliding_piston_flies_in_the_air_of_the_vessel_plus_the_slide(double omega)
    {
        var physics = PhysicsConfig.Parse(Cfg);
        var surfaces = new Dictionary<string, LiftingSurfaceEntry> { ["blade"] = Entry() };
        var blades = Ring(5);
        var v = new Vec3(0, 12, 4);
        var slide = new Vec3(3, -2, 6);
        var carried = RotorBladeAero.Sample(SetOf(blades, omega), blades, v, Density, physics, surfaces,
            Carried(blades, new LinkMotion(Vec3.Zero, Vec3.Zero, slide, 0.0)), Vec3.Zero);
        var moving = RotorBladeAero.Sample(SetOf(blades, omega), blades, v + slide, Density, physics, surfaces, null, Vec3.Zero);
        Assert.True((carried.Force - moving.Force).Magnitude < 1e-9 * System.Math.Max(1.0, moving.Force.Magnitude), $"{carried.Force} vs {moving.Force}");
        Assert.True((carried.Torque - moving.Torque).Magnitude < 1e-9 * System.Math.Max(1.0, moving.Torque.Magnitude));
        Assert.True(moving.Force.Magnitude > 0.0);
    }

    [Fact]
    public void A_rotor_on_a_hinge_that_does_not_move_is_what_it_was()
    {
        var physics = PhysicsConfig.Parse(Cfg);
        var surfaces = new Dictionary<string, LiftingSurfaceEntry> { ["blade"] = Entry() };
        var blades = Ring(5);
        var v = new Vec3(0, 12, 4);
        var plain = RotorBladeAero.Sample(SetOf(blades, 25.0), blades, v, Density, physics, surfaces, null, Vec3.Zero);
        var still = RotorBladeAero.Sample(SetOf(blades, 25.0), blades, v, Density, physics, surfaces,
            Carried(blades, new LinkMotion(Vec3.Zero, Vec3.Zero, Vec3.Zero, 0.0)), Vec3.Zero);
        Assert.True((plain.Force - still.Force).Magnitude < 1e-9 * plain.Force.Magnitude);
    }

    [Fact]
    public void A_control_surface_on_a_sliding_link_is_measured_in_the_air_of_the_link()
    {
        var physics = PhysicsConfig.Parse(Cfg);
        var entry = Entry();
        var parts = Ring(1);
        var surface = new ControlSurface(0, parts[0].PartInstanceId, entry, 15.0 * System.Math.PI / 180.0, 0.5);
        var v = new Vec3(0, 20, 3);
        var slide = new Vec3(0, 7, -2);
        var links = new Dictionary<string, LinkMotion> { [parts[0].PartInstanceId] = new LinkMotion(Vec3.Zero, Vec3.Zero, slide, 0.0) };
        var carried = ControlSurfaces.FullDeflectionResponse(surface, parts, v, 0.0, Density, physics, null, links);
        var moving = ControlSurfaces.FullDeflectionResponse(surface, parts, v + slide, 0.0, Density, physics);
        var none = ControlSurfaces.FullDeflectionResponse(surface, parts, v, 0.0, Density, physics, null, null);
        Assert.True((carried - moving).Magnitude < 1e-9 * System.Math.Max(1.0, moving.Magnitude), $"{carried} vs {moving}");
        Assert.True((none - ControlSurfaces.FullDeflectionResponse(surface, parts, v, 0.0, Density, physics)).Magnitude < 1e-12);
    }
}
