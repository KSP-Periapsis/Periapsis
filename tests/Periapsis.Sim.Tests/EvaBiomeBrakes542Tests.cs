// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Collision;
using Periapsis.Sim.Frames;
using Periapsis.Sim.Math;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Presentation;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 542: a person standing on or beside a space-centre building reads that building's mini-biome (EVA crew included), and the
/// craft's brake latch and stability assist stay as set through going outside and boarding again.
/// </summary>
public class EvaBiomeBrakes542Tests
{
    private static void Run(DemoFreePlaySession session, double seconds)
    {
        for (var i = 0; i < (int)System.Math.Round(seconds / 0.02); i++)
            session.Step(0.02);
    }

    private static (Vec3 U, Vec3 V) Perpendiculars(Vec3 up)
    {
        var seed = System.Math.Abs(up.X) < 0.9 ? Vec3.UnitX : Vec3.UnitY;
        var u = Vec3.Cross(up, seed).Normalized;
        return (u, Vec3.Cross(up, u));
    }

    [Theory]
    [InlineData("Hangar")]
    [InlineData("Runway")]
    [InlineData("LaunchPad")]
    [InlineData("VehicleAssemblyBuilding")]
    public void A_person_standing_on_a_facility_slab_reads_that_facility(string facility)
    {
        var session = EvaSessionTests.CreatePodOnTheGround();
        var name = session.PrimaryCrew.Values.Single().Single();
        Assert.Null(session.GoEva(name));
        Run(session, 1.0);
        Assert.True(session.EvaOnGround);
        Assert.True(session.TryPrimaryPhys(out var phys, out var body));
        var pos = BodyFixedFrame.FromInertial(phys.Position, body.RotationAngleAt(session.UniversalTime));
        var up = pos.Normalized;
        var (u, v) = Perpendiculars(up);
        // A ground slab whose top is the ground the person stands on.
        var topRadius = pos.Magnitude - EvaMotion.RadiusMetres;
        var world = new FacilityCollisionWorld();
        world.AddBox("slab", true, 1, facility, up * (topRadius - 0.5), u, v, up, new Vec3(200, 200, 0.5));
        var probe = new FacilityContactProbe(world);

        var result = probe.Measure(session, 1.0 / 60.0);
        FacilityContactProbe.Report(session, result);

        Assert.Null(result.SkipReason);
        Assert.Equal(new[] { facility }, result.TouchedFacilities);
        Assert.Equal(facility, session.TouchedFacility());
        Assert.True(session.BiomeOfVessel(DemoFreePlaySession.PrimaryVesselIndex)?.IsFacility);
    }

    [Fact]
    public void A_person_beside_the_slabs_reads_no_facility()
    {
        var session = EvaSessionTests.CreatePodOnTheGround();
        var name = session.PrimaryCrew.Values.Single().Single();
        Assert.Null(session.GoEva(name));
        Run(session, 1.0);
        Assert.True(session.TryPrimaryPhys(out var phys, out var body));
        var pos = BodyFixedFrame.FromInertial(phys.Position, body.RotationAngleAt(session.UniversalTime));
        var up = pos.Normalized;
        var (u, v) = Perpendiculars(up);
        var world = new FacilityCollisionWorld();
        world.AddBox("slab", true, 1, "Hangar", up * (pos.Magnitude - EvaMotion.RadiusMetres - 0.5) + u * 500, u, v, up, new Vec3(20, 20, 0.5));
        var result = new FacilityContactProbe(world).Measure(session, 1.0 / 60.0);
        Assert.Empty(result.TouchedFacilities);
    }

    [Fact]
    public void The_brake_latch_and_assist_stay_as_set_through_going_outside_and_boarding()
    {
        var session = EvaSessionTests.CreatePodOnTheGround();
        var name = session.PrimaryCrew.Values.Single().Single();
        session.BrakeLatched = true;
        session.StabilityAssistEnabled = false;
        Assert.Null(session.GoEva(name));
        Run(session, 1.0);
        Assert.False(session.BrakeLatched, "the person has no brake of their own to show as on");
        session.BrakeLatched = true; // a B tap while outside
        Run(session, 0.5);

        Assert.Null(session.Board());
        Assert.Equal(Periapsis.Sim.World.VesselKind.Craft, session.PrimaryKind);
        Assert.True(session.BrakeLatched);
        Assert.True(session.BrakesApplied);
        Assert.False(session.StabilityAssistEnabled);
    }

    [Fact]
    public void Control_going_to_a_different_craft_does_not_take_the_first_crafts_switches()
    {
        var session = EvaSessionTests.CreatePodOnTheGround();
        var name = session.PrimaryCrew.Values.Single().Single();
        session.BrakeLatched = true;
        session.StabilityAssistEnabled = false;
        Assert.Null(session.GoEva(name));
        Run(session, 0.5);
        session.StabilityAssistEnabled = true; // what the person's own session holds
        // A second craft (a copy of the first's record) that control goes to from the person.
        var other = session.World.Vessels.First(v => v.Kind == Periapsis.Sim.World.VesselKind.Craft);
        session.World.AddVessel(other with { Crew = null });
        var otherIndex = session.World.Vessels.Count - 1;
        Assert.Null(session.SwitchControlTo(otherIndex));
        Assert.Equal(Periapsis.Sim.World.VesselKind.Craft, session.PrimaryKind);
        Assert.False(session.BrakeLatched, "the first craft's brake latch went onto another craft");
        Assert.True(session.StabilityAssistEnabled, "the first craft's assist setting went onto another craft");
    }

    [Fact]
    public void A_craft_with_the_brake_off_comes_back_with_it_off()
    {
        var session = EvaSessionTests.CreatePodOnTheGround();
        var name = session.PrimaryCrew.Values.Single().Single();
        session.BrakeLatched = false;
        Assert.Null(session.GoEva(name));
        Run(session, 1.0);
        session.BrakeLatched = true;
        Assert.Null(session.Board());
        Assert.False(session.BrakeLatched);
    }
}
