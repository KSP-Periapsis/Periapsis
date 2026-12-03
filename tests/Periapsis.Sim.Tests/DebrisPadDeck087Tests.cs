// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using Periapsis.Sim.Frames;
using Periapsis.Sim.Math;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Presentation;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 087: a piece that leaves the primary over the launch pad rests on the pad deck, not on the
/// terrain <see cref="DemoFreePlaySession.StockPadHeightAbovePlateauMetres"/> below it. The fixture has
/// no elevation sampler, so the terrain contact radius is the body radius and the deck sits exactly
/// the stock pad height above it: the gap the assertions depend on.
/// </summary>
public class DebrisPadDeck087Tests
{
    private const double Tolerance = 0.05;

    /// <summary>
    /// Drop a bare piece (no parts, so no clearance) <paramref name="eastMetres"/> east of the pad
    /// centre, 3 m above the deck plane, and step until it is held. Returns the held body-fixed radius
    /// and the deck and terrain radii.
    /// </summary>
    private static (double HeldRadius, double Deck, double Terrain) DropPiece(double eastMetres)
    {
        var session = TestCraftHelper.CreateSession(spawnOnPad: true);
        Assert.True(session.TryPrimaryPhys(out var primary, out var body));
        var terrain = body.EquatorialRadius!.Value;
        var padFixed = session.PadBodyFixedPosition;
        var deck = padFixed.Magnitude;
        // The fixture must have a real gap between deck and terrain, or this proves nothing.
        Assert.True(deck - terrain > 1.0, $"deck {deck - terrain:F2} m above terrain");

        var up = padFixed.Normalized;
        var east = Vec3.Cross(Vec3.UnitZ, up).Normalized;
        var dropFixed = (padFixed + east * eastMetres).Normalized * (deck + 3.0);
        var position = BodyFixedFrame.ToInertial(dropFixed, body.RotationAngleAt(session.UniversalTime));
        // A purely radial state has no orbit plane (ToRails throws), so give it a 0.5 m/s sideways drift,
        // about 0.4 m over the fall.
        var velocity = BodyFixedFrame.SurfaceVelocity(position, body.RotationPeriod)
            + BodyFixedFrame.ToInertial(east * 0.5, body.RotationAngleAt(session.UniversalTime));
        var piece = new PhysicsState(body.Id, position, velocity, session.UniversalTime, 1000.0);
        session.World.AddVessel(piece.ToRails(body.Mu, "Dropped piece"));
        var index = session.VesselCount - 1;
        Assert.True(index > 0);

        for (var i = 0; i < 400 && session.World.Vessels[index].LandedBodyFixed is null; i++)
            session.Step(0.02);

        var held = session.World.Vessels[index].LandedBodyFixed;
        Assert.True(held.HasValue, "piece was never held on a surface");
        return (held!.Value.Magnitude, deck, terrain);
    }

    [Fact]
    public void Piece_inside_the_footprint_rests_on_the_deck()
    {
        var (held, deck, terrain) = DropPiece(eastMetres: 5.0);
        Assert.True(System.Math.Abs(held - deck) < Tolerance,
            $"held {held - terrain:F2} m above terrain, deck is {deck - terrain:F2} m");
    }

    [Fact]
    public void Piece_outside_the_footprint_rests_on_the_terrain()
    {
        var (held, deck, terrain) = DropPiece(eastMetres: DemoFreePlaySession.PadDeckFootprintRadiusMetres + 5.0);
        Assert.True(System.Math.Abs(held - terrain) < Tolerance,
            $"held {held - terrain:F2} m above terrain, deck is {deck - terrain:F2} m");
    }

    /// <summary>
    /// Plan 1951: a vessel on the pad stands on the deck, so its height above the surface it rests on
    /// (the radar's reading) is lower than its height above the terrain under the deck by the deck's own height.
    /// The harness read the terrain only and reported the deck's height as altitude (5.9 m at the stock pad).
    /// </summary>
    [Fact]
    public void Vessel_on_the_pad_reads_its_height_above_the_deck_not_the_terrain()
    {
        var session = TestCraftHelper.CreateSession(spawnOnPad: true);
        Assert.True(session.TryPrimaryPhys(out _, out var body));
        var terrain = body.EquatorialRadius!.Value;
        var deck = session.PadBodyFixedPosition.Magnitude;
        Assert.True(deck - terrain > 1.0, $"deck {deck - terrain:F2} m above terrain");

        var aboveGround = session.VesselAboveGround(DemoFreePlaySession.PrimaryVesselIndex)!.Value.AboveGroundMetres;
        var aboveSurface = session.VesselAboveSurface(DemoFreePlaySession.PrimaryVesselIndex)!.Value.AboveSurfaceMetres;
        Assert.True(System.Math.Abs((aboveGround - aboveSurface) - (deck - terrain)) < Tolerance,
            $"above terrain {aboveGround:F3} m, above deck {aboveSurface:F3} m, deck {deck - terrain:F3} m");
    }
}
