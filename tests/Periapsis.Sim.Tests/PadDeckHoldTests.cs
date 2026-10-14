// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Presentation;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>
/// The pad deck has to keep holding the craft across a <b>long frame</b>.
/// <para>
/// While a craft is landed on the pad, <see cref="DemoFreePlaySession.Step"/> still runs the full
/// powered-physics path, so between one pin-to-pad and the next the craft free-falls ½·g·Δt². At
/// 60 Hz that is 1.4 mm. Unity clamps <c>Time.deltaTime</c> at 1/3 s, where it is 0.55 m — and the
/// deck test used to be a ±0.5 m window on radius alone. So a single hitched frame (loading a
/// craft's meshes is exactly that) fell the craft out of the window, handed it to the terrain
/// ~25 m below (<see cref="DemoFreePlaySession.StockPadHeightAbovePlateauMetres"/>), and left it
/// there forever, because the terrain radius can never re-enter a window around the deck.
/// </para>
/// <para>
/// That is what "the craft spawns 25 m under the launch pad" was. The picker route showed it
/// every time and the editor route almost never, purely because of where the mesh-loading hitch
/// lands relative to the first stepped frame — the margin was 0.55 m against 0.5 m.
/// </para>
/// </summary>
public class PadDeckHoldTests
{
    // Unity's Time.maximumDeltaTime, i.e. the longest Δt the host can hand the sim in one frame.
    private const double UnityMaxFrameSeconds = 1.0 / 3.0;

    // Slab height used by the KSC site relocation. Any value clear of the aft-clearance term will
    // do; this only has to put the deck plane well above the sampled terrain.
    private const double SlabHeightMetres = 20.0;

    private static DemoFreePlaySession OnRelocatedPad()
    {
        var session = TestCraftHelper.CreateSession(spawnOnPad: true, bodyId: 2);
        var pad = session.PadBodyFixedPosition;
        session.RelocatePad(pad.Normalized * (pad.Magnitude + SlabHeightMetres));
        session.RepinPrimaryToPad();
        return session;
    }

    private static double Radius(DemoFreePlaySession session)
    {
        Assert.True(session.TryGetPrimaryRelativeState(out var rel, out _));
        return rel.Position.Magnitude;
    }

    [Fact]
    public void OneMaximumLengthFrameKeepsTheCraftOnTheDeck()
    {
        var session = OnRelocatedPad();
        var deck = session.PadRestBodyFixedPosition.Magnitude;
        Assert.Equal(deck, Radius(session), 3);

        session.Step(UnityMaxFrameSeconds);

        var after = Radius(session);
        Assert.True(
            System.Math.Abs(after - deck) < 0.01,
            $"one {UnityMaxFrameSeconds:F3} s frame moved the craft to {after:F3} m, {after - deck:F3} m " +
            $"off the deck plane {deck:F3} m");
        Assert.True(session.IsRestingOnPad);
    }

    [Fact]
    public void ManyLongFramesDoNotAccumulateAnyDrop()
    {
        // The failure was permanent once triggered, so a run of long frames is the honest check:
        // one bad frame used to be enough to leave the craft on the terrain for good.
        var session = OnRelocatedPad();
        var deck = session.PadRestBodyFixedPosition.Magnitude;

        for (var i = 0; i < 30; i++)
            session.Step(UnityMaxFrameSeconds);

        var after = Radius(session);
        Assert.True(
            System.Math.Abs(after - deck) < 0.01,
            $"after 30 long frames the craft is at {after:F3} m, {after - deck:F3} m off the deck " +
            $"plane {deck:F3} m");
        Assert.True(session.IsRestingOnPad);
    }

    [Fact]
    public void ShortFramesAreUnaffected()
    {
        // Guards the fix from being a one-case patch: the 60 Hz path that always worked must not
        // have moved.
        var session = OnRelocatedPad();
        var deck = session.PadRestBodyFixedPosition.Magnitude;

        for (var i = 0; i < 120; i++)
            session.Step(1.0 / 60.0);

        Assert.Equal(deck, Radius(session), 3);
        Assert.True(session.IsRestingOnPad);
    }

    [Fact]
    public void SpawningFromThePickerAfterRelocationSurvivesALongFrame()
    {
        // The route the bug was reported on, end to end: the KSC site relocates the pad while the
        // hub is up, the player then picks a craft (so no RepinPrimaryToPad rescues the placement),
        // and the very next frame is the long one caused by loading that craft's meshes.
        var catalogue = Periapsis.Data.Parts.PartCatalogue.FromText(TestCraftHelper.TestPartsText);
        var densities = Periapsis.Sim.Craft.CraftResourceBuilder.DensityMap(
            Periapsis.Sim.Config.ResourceDefinitionConfig.ParseAll(TestCraftHelper.TestResourcesText));

        var dir = System.IO.Path.Combine(
            System.IO.Path.GetTempPath(), "periapsis-paddeck-" + System.Guid.NewGuid().ToString("N"));
        System.IO.Directory.CreateDirectory(dir);
        var craftPath = System.IO.Path.Combine(dir, "test-craft.craft");
        System.IO.File.WriteAllText(craftPath, TestCraftHelper.TestCraftText);

        var session = TestCraftHelper.CreateSession(spawnOnPad: true, bodyId: 2);
        var pad = session.PadBodyFixedPosition;
        session.RelocatePad(pad.Normalized * (pad.Magnitude + SlabHeightMetres));

        Assert.True(session.TrySpawnCraftOnPad(craftPath, catalogue, densities));
        var deck = session.PadRestBodyFixedPosition.Magnitude;
        Assert.Equal(deck, Radius(session), 3);

        session.Step(UnityMaxFrameSeconds);

        var after = Radius(session);
        Assert.True(
            System.Math.Abs(after - deck) < 0.01,
            $"picker-spawned craft dropped to {after:F3} m, {after - deck:F3} m off the deck plane " +
            $"{deck:F3} m — this is the reported bug");
    }

    [Fact]
    public void LiftOffStillLeavesTheDeck()
    {
        // The hold must not become a trap: full throttle has to clear the deck and stop reporting
        // the craft as resting on the pad.
        var session = OnRelocatedPad();
        var deck = session.PadRestBodyFixedPosition.Magnitude;

        session.SetControls(session.CurrentControls with { Throttle = 1 });
        session.Step(8.0);

        Assert.True(
            Radius(session) > deck + 1.0,
            $"full throttle left the craft at {Radius(session):F3} m, deck plane {deck:F3} m");
        Assert.False(session.IsRestingOnPad);
        Assert.False(session.IsLanded);
    }

    [Fact]
    public void ComingBackDownOntoThePadLandsOnTheDeck()
    {
        // Consequence of the fix worth pinning: inside the pad footprint the surface a craft can
        // rest on IS the deck plane, so a hop straight up off the pad comes back down onto the
        // deck. Before, contact was the dirt inside the slab and the craft was pinned ~25 m under
        // its own launch pad.
        var session = OnRelocatedPad();
        var deck = session.PadRestBodyFixedPosition.Magnitude;

        session.SetControls(session.CurrentControls with { Throttle = 1 });
        session.Step(8.0);
        Assert.False(session.IsLanded);

        session.SetControls(session.CurrentControls with { Throttle = 0 });
        for (var i = 0; i < 2000 && !session.IsLanded && !session.IsCrashed; i++)
            session.Step(0.1);

        Assert.True(session.IsLanded || session.IsCrashed);
        var after = Radius(session);
        Assert.True(
            System.Math.Abs(after - deck) < 1.0,
            $"came down at {after:F3} m instead of the deck plane {deck:F3} m " +
            $"({after - deck:F3} m off)");
    }
}
