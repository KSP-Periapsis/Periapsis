// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Periapsis.Sim.Presentation;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Reproduces the launchpad craft picker's spawn sequence: the Space Center relocates the session
/// pad to the top of its launch-pad slab while the hub is being built, and only afterwards does the
/// player pick a craft, so <see cref="DemoFreePlaySession.TrySpawnCraftOnPad"/> runs against an
/// already-relocated pad with no <see cref="DemoFreePlaySession.RepinPrimaryToPad"/> after it.
/// <para>
/// The editor route never exercised that ordering: it spawns during session creation at the stock
/// pad point and is then rescued by the relocation's own repin. So a positioning fault in
/// <c>TrySpawnCraftOnPad</c> is invisible from the editor and shows up only from the picker.
/// </para>
/// </summary>
public class PadRespawnPositionTests
{
    // Slab top: 20 m above the body's surface, well clear of any aft-clearance value.
    private const double SlabHeightMetres = 20.0;

    private static (DemoFreePlaySession Session, string CraftPath, PartCatalogue Catalogue,
        System.Collections.Generic.IReadOnlyDictionary<string, double> Densities) Setup()
    {
        var session = TestCraftHelper.CreateSession(spawnOnPad: true, bodyId: 2);

        var catalogue = PartCatalogue.FromText(TestCraftHelper.TestPartsText);
        var densities = CraftResourceBuilder.DensityMap(
            Periapsis.Sim.Config.ResourceDefinitionConfig.ParseAll(TestCraftHelper.TestResourcesText));

        var dir = System.IO.Path.Combine(
            System.IO.Path.GetTempPath(), "periapsis-padrespawn-" + System.Guid.NewGuid().ToString("N"));
        System.IO.Directory.CreateDirectory(dir);
        var craftPath = System.IO.Path.Combine(dir, "test-craft.craft");
        System.IO.File.WriteAllText(craftPath, TestCraftHelper.TestCraftText);

        return (session, craftPath, catalogue, densities);
    }

    /// <summary>Move the pad out to surface + slab height, the way the KSC site does.</summary>
    private static Vec3 RelocateToSlabTop(DemoFreePlaySession session)
    {
        var pad = session.PadBodyFixedPosition;
        var slabTop = pad.Normalized * (pad.Magnitude + SlabHeightMetres);
        session.RelocatePad(slabTop);
        return slabTop;
    }

    [Fact]
    public void SpawnAfterPadRelocationPutsFlightStateOnTheRelocatedPad()
    {
        var (session, craftPath, catalogue, densities) = Setup();
        var slabTop = RelocateToSlabTop(session);

        Assert.True(session.TrySpawnCraftOnPad(craftPath, catalogue, densities));

        var expected = slabTop.Magnitude + session.AftClearance;
        Assert.True(session.TryGetPrimaryRelativeState(out var rel, out _));

        // Within a metre: the flight state must sit on the relocated pad, not the original one.
        Assert.True(
            System.Math.Abs(rel.Position.Magnitude - expected) < 1.0,
            $"flight radius {rel.Position.Magnitude:F3} != expected {expected:F3} " +
            $"(pad {slabTop.Magnitude:F3} + aft {session.AftClearance:F3})");
    }

    // The picker path never repins, so the world vessel — which is what the renderer draws — has to
    // be correct on its own. If it lags the flight state the craft renders at the wrong height while
    // the physics is fine, which reads as "the craft spawned under the pad".
    [Fact]
    public void SpawnAfterPadRelocationAgreesBetweenWorldVesselAndFlightState()
    {
        var (session, craftPath, catalogue, densities) = Setup();
        var slabTop = RelocateToSlabTop(session);

        Assert.True(session.TrySpawnCraftOnPad(craftPath, catalogue, densities));
        Assert.True(session.TryGetPrimaryRelativeState(out var rel, out var body));

        var world = session.World;
        var worldVessel = world.Vessels[DemoFreePlaySession.PrimaryVesselIndex].Vessel;
        var worldRadius = worldVessel.RelativeState(body.Mu).Position.Magnitude;

        Assert.True(
            System.Math.Abs(worldRadius - rel.Position.Magnitude) < 1.0,
            $"world vessel radius {worldRadius:F3} disagrees with flight radius " +
            $"{rel.Position.Magnitude:F3} — the renderer and the physics would disagree by " +
            $"{System.Math.Abs(worldRadius - rel.Position.Magnitude):F3} m");

        Assert.True(
            System.Math.Abs(worldRadius - (slabTop.Magnitude + session.AftClearance)) < 1.0,
            $"world vessel radius {worldRadius:F3} is not on the relocated pad " +
            $"{slabTop.Magnitude + session.AftClearance:F3}");
    }

    // Direct comparison of the two routes. Whatever radius the editor route ends up at after its
    // repin, the picker route must reach the same one.
    [Fact]
    public void PickerRouteMatchesEditorRouteAfterRepin()
    {
        // Editor route: spawned during Create at the stock pad, then relocated and repinned.
        var editor = TestCraftHelper.CreateSession(spawnOnPad: true, bodyId: 2);
        var editorSlabTop = RelocateToSlabTop(editor);
        editor.RepinPrimaryToPad();
        Assert.True(editor.TryGetPrimaryRelativeState(out var editorRel, out _));

        // Picker route: relocate first, then spawn. No repin.
        var (picker, craftPath, catalogue, densities) = Setup();
        var pickerSlabTop = RelocateToSlabTop(picker);
        Assert.True(picker.TrySpawnCraftOnPad(craftPath, catalogue, densities));
        Assert.True(picker.TryGetPrimaryRelativeState(out var pickerRel, out _));

        Assert.Equal(editorSlabTop.Magnitude, pickerSlabTop.Magnitude, 6);
        Assert.True(
            System.Math.Abs(editorRel.Position.Magnitude - pickerRel.Position.Magnitude) < 1.0,
            $"picker route radius {pickerRel.Position.Magnitude:F3} != editor route radius " +
            $"{editorRel.Position.Magnitude:F3} — difference " +
            $"{System.Math.Abs(editorRel.Position.Magnitude - pickerRel.Position.Magnitude):F3} m");
    }

    [Fact]
    public void RespawningTwiceFromThePickerIsStable()
    {
        // The picker can be used repeatedly in one session; the second spawn must land in the same
        // place as the first rather than drifting (it clears the vessel list and re-adds).
        var (session, craftPath, catalogue, densities) = Setup();
        RelocateToSlabTop(session);

        Assert.True(session.TrySpawnCraftOnPad(craftPath, catalogue, densities));
        Assert.True(session.TryGetPrimaryRelativeState(out var first, out _));

        Assert.True(session.TrySpawnCraftOnPad(craftPath, catalogue, densities));
        Assert.True(session.TryGetPrimaryRelativeState(out var second, out _));

        Assert.True(
            System.Math.Abs(first.Position.Magnitude - second.Position.Magnitude) < 1e-6,
            $"second spawn radius {second.Position.Magnitude:F6} drifted from first " +
            $"{first.Position.Magnitude:F6}");
    }

    // Guards the tests above from being vacuous: if the fixture craft had zero aft clearance, every
    // assertion here would hold trivially without the correction ever being exercised.
    [Fact]
    public void FixtureAftClearanceIsNonZeroSoTheOtherTestsMeanSomething()
    {
        var (session, craftPath, catalogue, densities) = Setup();
        RelocateToSlabTop(session);
        Assert.True(session.TrySpawnCraftOnPad(craftPath, catalogue, densities));

        Assert.True(
            session.AftClearance > 0.0,
            $"fixture AftClearance is {session.AftClearance} — the pad-offset assertions in this " +
            "class are not actually testing the correction");
    }

    // PadRestBodyFixedPosition is what the presentation layer places a landed craft at. It existed
    // as four copies of the same expression, and the presentation copy was the one missing the
    // aft-clearance term — so the renderer pinned the craft to the bare pad radius and drew it
    // sunk into the pad by its entire aft clearance (2.18 m on a pod/tank/LV-T45 stack). Pin it.
    [Fact]
    public void PadRestPositionIsThePadPlusAftClearance()
    {
        var (session, craftPath, catalogue, densities) = Setup();
        var slabTop = RelocateToSlabTop(session);
        Assert.True(session.TrySpawnCraftOnPad(craftPath, catalogue, densities));

        Assert.True(session.AftClearance > 0.0);
        Assert.Equal(
            slabTop.Magnitude + session.AftClearance,
            session.PadRestBodyFixedPosition.Magnitude,
            6);

        // And it is the position the spawned craft actually occupies.
        Assert.True(session.TryGetPrimaryRelativeState(out var rel, out _));
        Assert.True(
            System.Math.Abs(rel.Position.Magnitude - session.PadRestBodyFixedPosition.Magnitude) < 1e-6,
            $"craft at {rel.Position.Magnitude:F6} but PadRestBodyFixedPosition is " +
            $"{session.PadRestBodyFixedPosition.Magnitude:F6}");
    }

    [Fact]
    public void PadRestPositionEqualsThePadPointWhenThereIsNoAftClearance()
    {
        // Probe fallback: no craft, so no geometry and no aft clearance. TestCraftHelper always
        // loads a real craft, so build the fallback session directly (same approach as
        // FlightHudSnapshotTests).
        var catalogue = PartCatalogue.FromText(TestCraftHelper.TestPartsText);
        var densities = CraftResourceBuilder.DensityMap(
            Periapsis.Sim.Config.ResourceDefinitionConfig.ParseAll(TestCraftHelper.TestResourcesText));

        var probeFallback = DemoFreePlaySession.Create(
            bodyId: 2,
            altitudeAboveSurface: 200_000,
            bodiesConfigText: TestCraftHelper.TestBodiesText,
            spawnOnPad: false,
            elevationSampler: null,
            externalCraftPath: null,
            externalPartCatalogue: catalogue,
            externalResourceDensities: densities,
            suppressProbeFallback: false);

        Assert.Equal(0.0, probeFallback.AftClearance);
        Assert.Equal(
            probeFallback.PadBodyFixedPosition.Magnitude,
            probeFallback.PadRestBodyFixedPosition.Magnitude,
            9);
    }
}
