// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;
using Periapsis.Sim.Math;
using Periapsis.Sim.Orbit;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.World;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 1943: an item let go of a craft (<c>World.AddDroppedPart</c>, <c>DemoFreePlaySession.SpawnDroppedPart</c>) starts at the given point with the source's
/// velocity, falls under gravity, comes to rest on the ground under it, and is never made below the ground it starts over.
/// </summary>
public sealed class DroppedItemTests
{
    private const string ItemPart = "demo.probeCore";

    private const string RotatingBodies = """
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

    // Small enough that the one-step overshoot stays well inside the tolerances below.
    private const double Step = 0.05;

    private static (DemoFreePlaySession Session, string SourcePart, StateVector Craft, double Radius) OnPad()
    {
        // A turning body (a day of 21600 s, as Kerbin): the pad craft then moves with the ground, so a drop has sideways speed and its orbit is storable.
        var session = TestCraftHelper.CreateSession(spawnOnPad: true, bodyId: 2, bodiesConfigText: RotatingBodies);
        // The item is looked up in the tech catalogue (as in the game); the test craft's catalogue holds its part.
        session.TechParts = PartCatalogue.FromText(TestCraftHelper.TestPartsText);
        Assert.True(session.TryGetPrimaryRelativeState(out var craft, out var body));
        var source = session.World.Vessels[0].AssemblyParts![0].PartInstanceId;
        return (session, source, craft, body.EquatorialRadius!.Value);
    }

    private static int IndexOf(DemoFreePlaySession session, string partId)
    {
        for (var i = 0; i < session.World.Vessels.Count; i++)
            if (session.World.Vessels[i].AssemblyParts?.Any(p => p.PartInstanceId == partId) == true)
                return i;
        return -1;
    }

    [Fact]
    public void The_item_starts_at_the_given_point_with_the_source_velocity()
    {
        var (session, source, craft, _) = OnPad();
        var world = session.World;
        // Two items from the same point, one with a 30 m offset in the source's frame: their separation is that offset (neither is lifted, as no rest radius is given).
        world.AddDroppedPart(0, source, Vec3.Zero, "item-a", ItemPart, "item-a-id", 2.0, VesselTypes.Probe, null, null, craft);
        var a = world.LastDroppedItemState!.Value;
        world.AddDroppedPart(0, source, new Vec3(0.0, 0.0, 30.0), "item-b", ItemPart, "item-b-id", 2.0, VesselTypes.Probe, null, null, craft);
        var b = world.LastDroppedItemState!.Value;

        var separation = (b.Position - a.Position).Magnitude;
        Assert.True(System.Math.Abs(separation - 30.0) < 0.01, $"items {separation:F3} m apart, expected 30 m");
        Assert.True(craft.Velocity.Magnitude > 100.0, $"the pad craft moves with the ground ({craft.Velocity.Magnitude:F1} m/s)");
        Assert.True(System.Math.Abs(b.Velocity.Magnitude - craft.Velocity.Magnitude) < 1e-6,
            $"item speed {b.Velocity.Magnitude:F6} m/s, source {craft.Velocity.Magnitude:F6} m/s");
    }

    [Fact]
    public void The_offset_of_an_item_let_go_of_the_controlled_vessel_is_in_its_effective_attitude_when_it_has_turned()
    {
        // A person who turns on the spot (the D key) turns the session's attitude; the World's record of it keeps the old facing until a coast settles it. A mod's offset
        // (KIS's placement beside the person) is in the facing the head shows, so an item put down after a turn stood on the other side of the person (a mirror, 172 degrees).
        var (session, source, _, _) = OnPad();
        var before = session.EffectiveAttitude;
        session.SetPrimaryAttitude((Quat.FromAxisAngle(Vec3.UnitY, System.Math.PI * 0.6) * before).Normalized);
        Assert.True(System.Math.Abs(Vec3.Dot(before.Rotate(Vec3.UnitZ), session.EffectiveAttitude.Rotate(Vec3.UnitZ))) < 0.99, "the test turned nothing");
        // Two items, one with a 30 m offset: their separation is that offset in the effective attitude (the centre of mass cancels).
        Assert.NotNull(session.SpawnDroppedPart("item-a", ItemPart, 0, source, Vec3.Zero));
        var a = session.World.LastDroppedItemState!.Value.Position;
        var offset = new Vec3(0.0, 0.0, 30.0);
        Assert.NotNull(session.SpawnDroppedPart("item-b", ItemPart, 0, source, offset));
        var b = session.World.LastDroppedItemState!.Value.Position;
        var expected = session.EffectiveAttitude.Rotate(Periapsis.Sim.Craft.CraftAssembly.AssemblyToBodyPosition(offset));
        // Sideways only: an item below the ground is lifted to the rest radius (straight up), which says nothing of the turn.
        var up = (session.World.LastDroppedItemState!.Value.Position).Normalized;
        Vec3 Sideways(Vec3 v) => v - up * Vec3.Dot(v, up);
        var miss = (Sideways(b - a) - Sideways(expected)).Magnitude;
        Assert.True(Sideways(expected).Magnitude > 5.0, "the offset has no sideways part to read");
        Assert.True(miss < 0.01, $"the item stands {miss:F2} m (sideways) from where the turned vessel's offset puts it");
    }

    [Fact]
    public void The_item_falls_under_gravity_from_its_point()
    {
        var (session, source, _, radius) = OnPad();
        var id = session.SpawnDroppedPart("item", ItemPart, 0, source, new Vec3(0.0, 0.0, 30.0));
        var index = IndexOf(session, id!);
        Assert.True(session.TryGetPrimaryRelativeState(out _, out var body));
        var g = body.Mu / (radius * radius);

        var start = session.VesselAboveGround(index)!.Value.AboveGroundMetres;
        var elapsed = 0.0;
        while (elapsed < 0.5)
        {
            session.Step(Step);
            elapsed += Step;
        }
        var read = session.VesselAboveGround(index)!.Value;
        Assert.True(read.Unpacked, "a 30 m drop is near enough to be held in the bubble");
        var fallen = start - read.AboveGroundMetres;
        var expected = 0.5 * g * elapsed * elapsed;
        Assert.True(System.Math.Abs(fallen - expected) < 0.2 * expected,
            $"fell {fallen:F3} m in {elapsed:F2} s, free fall gives {expected:F3} m");
    }

    [Fact]
    public void The_item_comes_to_rest_on_the_flat_ground_under_it()
    {
        var (session, source, _, _) = OnPad();
        var id = session.SpawnDroppedPart("item", ItemPart, 0, source, new Vec3(0.0, 0.0, 2.0));
        var index = IndexOf(session, id!);

        for (var t = 0.0; t < 30.0; t += Step)
            session.Step(Step);

        // Landed (no longer held by the bubble), at rest, on the ground: its centre sits at the item's own clearance above it (the part's extents in the
        // test catalogue are a sphere of several metres, so the clearance is not a few centimetres here).
        var read = session.VesselAboveGround(index)!.Value;
        Assert.False(read.Unpacked, "the item lands and is no longer held in the bubble");
        Assert.True(read.AboveGroundMetres > -0.01, $"the item sank {read.AboveGroundMetres:F3} m into the ground");
        Assert.True(read.AboveGroundMetres < 7.0, $"the item hangs {read.AboveGroundMetres:F3} m above the ground");
        Assert.True(read.SpeedMetresPerSecond < 0.1, $"the item is still moving at {read.SpeedMetresPerSecond:F3} m/s");
    }

    [Fact]
    public void An_item_that_starts_inside_the_ground_is_lifted_to_the_rest_radius()
    {
        var (session, source, craft, _) = OnPad();
        // Above the craft's own point (the drawn ground under it stands about 1 m up), so the lift is to a radius the point is below.
        const double clearance = 20.0;
        // The ground under the craft: its radius less the height its point stands above the drawn ground.
        var ground = craft.Position.Magnitude - session.VesselAboveGround(0)!.Value.AboveGroundMetres;
        // The rest radius the caller gives: that ground plus twenty metres, so the item must be lifted to it.
        session.World.AddDroppedPart(0, source, Vec3.Zero, "item", ItemPart, "lifted-item", 2.0, VesselTypes.Probe, null,
            (_, _) => ground + clearance, craft);
        var state = session.World.LastDroppedItemState!.Value;

        var above = state.Position.Magnitude - ground;
        Assert.True(System.Math.Abs(above - clearance) < 0.01, $"lifted to {above:F3} m above the ground, expected {clearance} m");
    }
}
