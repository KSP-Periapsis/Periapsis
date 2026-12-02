// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Math;
using Xunit.Abstractions;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 2148: the fully upgraded launch pad's own collider (the "Launch Pad" node's mesh collider, <c>collider_pad</c>: the deck, the flame trench and the pad's sloped
/// and walled sides) is read from the install and is in the collision world, so a craft or a person meets the pad's sides. Hand values: the deck is 0.1208 m below
/// the pad marker (plan 294); the pad block's sides stand between the deck and the ground, which is about 4.9 m below it.
/// </summary>
[Trait("Tier", "Install")]
public class PadSideCollisionTests
{
    private readonly ITestOutputHelper _out;

    public PadSideCollisionTests(ITestOutputHelper output) => _out = output;

    [InstallFact]
    public void PadCollider_IsInTheWorld_DeckUnderMarker_AndSidesAreHitFromOutside()
    {
        if (FacilityCollisionWorld263Tests.BuildRealWorld() is not { } built)
            return;
        var (world, _, frame) = built;
        Vec3 Map(double x, double y, double z) { var p = frame.LocalToBodyFixed((x, y, z)); return new Vec3(p.X, p.Y, p.Z); }
        Vec3 Dir(double x, double y, double z) { var p = frame.LocalDirectionToBodyFixed((x, y, z)); return new Vec3(p.X, p.Y, p.Z); }
        const string padShape = "col_Launch Pad";
        Assert.Contains(world.Shapes, s => s.Name == padShape && !s.IsGround);

        // Down onto the deck from 10 m above the marker.
        var origin = Map(447.36, 29.70 + 10.0, 0.0);
        Assert.True(world.TryRaycast(origin, Dir(0, -1, 0), 40.0, out var deck), "a ray down onto the pad deck must hit");
        Assert.Equal(padShape, world.Shapes[deck.ShapeIndex].Name);
        FacilityCollisionWorld263Tests.Near(10.0 + 0.1208, deck.Distance, 0.4, "deck distance below the ray start");

        // Level rays 2.5 m below the deck, from every 15 degrees, 200 m out, toward the marker: they pass through the pad block's sides.
        var hits = 0;
        var tried = 0;
        for (var deg = 0; deg < 360; deg += 15)
        {
            var a = deg * System.Math.PI / 180.0;
            double cx = System.Math.Cos(a), cz = System.Math.Sin(a);
            var from = Map(447.36 + cx * 200.0, 29.70 - 2.5, cz * 200.0);
            tried++;
            if (!world.TryRaycast(from, Dir(-cx, 0, -cz), 400.0, out var h) || world.Shapes[h.ShapeIndex].Name != padShape)
                continue;
            hits++;
            var rel = h.Point - Map(447.36, 29.70, 0.0);
            Assert.True(rel.Magnitude < 90.0, $"side hit at bearing {deg} is {rel.Magnitude:F1} m from the marker");
        }
        _out.WriteLine($"pad sides hit from outside at {hits} of {tried} bearings");
        Assert.True(hits >= tried / 2, $"the pad's sides were hit at only {hits} of {tried} bearings");
    }
}
