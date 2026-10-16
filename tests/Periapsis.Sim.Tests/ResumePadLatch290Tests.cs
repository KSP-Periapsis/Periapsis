// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Presentation;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 290: a craft saved on the pad deck resumes on the deck, not on the terrain under it.</summary>
public class ResumePadLatch290Tests
{
    private static double Radius(DemoFreePlaySession s)
    {
        Assert.True(s.TryGetPrimaryRelativeState(out var rel, out _));
        return rel.Position.Magnitude;
    }

    private static string SaveText(DemoFreePlaySession s)
    {
        s.PrepareWorldForSave();
        return s.World.ToFlightSaveText();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_pad_save_resumes_with_the_same_height_and_the_pad_latch(bool resumeSessionSpawnsOnPad)
    {
        var first = TestCraftHelper.CreateSession(spawnOnPad: true, bodyId: 2);
        for (var i = 0; i < 120; i++) first.Step(1.0 / 60);
        Assert.True(first.IsRestingOnPad);
        var before = Radius(first);
        var text = SaveText(first);

        var second = TestCraftHelper.CreateSession(spawnOnPad: resumeSessionSpawnsOnPad, bodyId: 2);
        FlightResume.Apply(second, text);
        for (var i = 0; i < 300; i++) second.Step(1.0 / 60);

        var after = Radius(second);
        Assert.True(System.Math.Abs(after - before) < 0.01, $"radius {before:F3} -> {after:F3}");
        Assert.True(second.IsLanded);
        Assert.True(second.IsRestingOnPad, "the pad latch was lost by the resume");
    }

    [Fact]
    public void A_raised_pad_save_resumes_on_the_deck_not_the_terrain_below()
    {
        // The deck 20 m above the terrain makes a settle onto the terrain contact a 20 m drop, as in the KSC site's raised pad.
        static DemoFreePlaySession Raised()
        {
            var s = TestCraftHelper.CreateSession(spawnOnPad: true, bodyId: 2);
            var pad = s.PadBodyFixedPosition;
            s.RelocatePad(pad.Normalized * (pad.Magnitude + 20.0));
            s.RepinPrimaryToPad();
            return s;
        }
        var first = Raised();
        for (var i = 0; i < 120; i++) first.Step(1.0 / 60);
        var before = Radius(first);
        var text = SaveText(first);

        var second = Raised();
        FlightResume.Apply(second, text);
        for (var i = 0; i < 300; i++) second.Step(1.0 / 60);

        Assert.True(System.Math.Abs(Radius(second) - before) < 0.01, $"radius {before:F3} -> {Radius(second):F3}");
        Assert.True(second.IsRestingOnPad);
    }

    [Fact]
    public void A_runway_save_resumes_with_the_same_height_and_no_pad_latch()
    {
        var first = TestCraftHelper.CreateSession(spawnOnPad: false, bodyId: 2, altitudeAboveSurface: 0);
        for (var i = 0; i < 120; i++) first.Step(1.0 / 60);
        var before = Radius(first);
        var text = SaveText(first);

        var second = TestCraftHelper.CreateSession(spawnOnPad: false, bodyId: 2, altitudeAboveSurface: 0);
        FlightResume.Apply(second, text);
        for (var i = 0; i < 300; i++) second.Step(1.0 / 60);

        Assert.False(second.IsRestingOnPad);
        Assert.True(System.Math.Abs(Radius(second) - before) < 0.05 || !first.IsLanded,
            $"radius {before:F3} -> {Radius(second):F3}");
    }
}
