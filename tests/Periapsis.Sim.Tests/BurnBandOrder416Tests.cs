// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Craft;
using Periapsis.Sim.Presentation;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 414, item 3: the stage bands of the burn bar's strip and the navball's timer arc in burn order, the stage that fires next first (the strip's left, the top of the arc's fill), and
/// both drained from that end. The picture the owner saw (plan 385's harness, a 500 m/s node on the Kerbal X: stage 7's 99 m/s then stage 6's 198 m/s mid-burn): the strip anchored at its
/// left with the next stage first, the arc's fill anchored at its bottom with the next stage there, so what shrank was the end that showed the last stage's colour.
/// </summary>
public sealed class BurnBandOrder414Tests
{
    private static void Near(double expected, double actual, double tolerance = 1e-9) =>
        Assert.True(System.Math.Abs(expected - actual) <= tolerance, $"expected {expected}, got {actual}");

    private static BurnBand[] TwoStages(double firstFraction, double laterFraction) =>
        new[] { new BurnBand(7, firstFraction, 10.0), new BurnBand(6, laterFraction, 8.0) };

    [Fact]
    public void The_strip_puts_the_next_stage_first_and_ends_at_the_right_end_whatever_is_left_to_burn()
    {
        // Before the burn: 300 and 200 of 500 m/s, the whole strip.
        var whole = BurnBandLayout.Strip(TwoStages(0.6, 0.4));
        Assert.Equal(new[] { 7, 6 }, whole.Select(b => b.Stage).ToArray());
        Near(0.0, whole[0].From);
        Near(0.6, whole[0].To);
        Near(0.6, whole[1].From);
        Near(1.0, whole[1].To);

        // Mid-burn: 99 m/s of the first stage and 198 m/s of the second are left, of the original 500 (0.198 and 0.396).
        var burning = BurnBandLayout.Strip(TwoStages(0.198, 0.396));
        Assert.Equal(new[] { 7, 6 }, burning.Select(b => b.Stage).ToArray());
        Near(1.0, burning[^1].To);                       // anchored at the right end
        Near(1.0 - 0.594, burning[0].From);              // the left end has moved in by what was flown
        Near(0.198, burning[0].To - burning[0].From);    // the first stage's share is its own
        Near(burning[0].To, burning[1].From);            // nothing between them
        Assert.True(burning[0].From < burning[1].From, "the stage that fires next is leftmost");

        // The first stage's share is the end that is eaten: the later stage's span does not move as the first's shrinks.
        var later = BurnBandLayout.Strip(TwoStages(0.1, 0.396));
        Near(burning[1].From, later[1].From);
        Near(burning[1].To, later[1].To);
        Assert.True(later[0].From > burning[0].From, "the left end moved right as the first stage burned");

        // A shortfall band is last in burn order, so rightmost.
        var withShort = BurnBandLayout.Strip(new[] { new BurnBand(7, 0.5, 10.0), new BurnBand(6, 0.3, 8.0), new BurnBand(BurnBand.ShortfallStage, 0.2, 0.0) });
        Assert.True(withShort[2].Stage == BurnBand.ShortfallStage && withShort[2].To > 0.999);
        Assert.True(withShort[0].From < withShort[1].From && withShort[1].From < withShort[2].From);
    }

    [Fact]
    public void The_arc_fill_has_the_next_stage_at_its_top_and_drains_from_there()
    {
        // The fill at 0.8 of the arc (a few seconds before the start): shared out by the shares 0.6 and 0.4.
        var before = BurnBandLayout.Arc(TwoStages(0.6, 0.4), 0.8);
        Assert.Equal(new[] { 6, 7 }, before.Select(b => b.Stage).ToArray()); // bottom first: the later stage, then the stage that fires next
        Near(0.0, before[0].From);
        Near(0.8 * 0.4, before[0].To);
        Near(0.8 * 0.4, before[1].From);
        Near(0.8, before[1].To);                                              // the top of the fill is the next stage's

        // Burning: the fill is what is left of the burn; its top is still the next stage's, and the later stage's span does not move.
        var burning = BurnBandLayout.Arc(TwoStages(0.198, 0.396), 0.594);
        var top = burning.Last();
        Assert.Equal(7, top.Stage);
        Near(0.594, top.To);
        Near(0.396, burning[0].To - burning[0].From);
        var later = BurnBandLayout.Arc(TwoStages(0.1, 0.396), 0.496);
        Near(burning[0].From, later[0].From);
        Near(burning[0].To, later[0].To);
        Assert.Equal(7, later.Last().Stage);
        Assert.True(later.Last().To < top.To, "the top of the fill came down as the first stage burned");

        // No fill, no shares, no bands: nothing drawn.
        Assert.Empty(BurnBandLayout.Arc(TwoStages(0.6, 0.4), 0.0));
        Assert.Empty(BurnBandLayout.Arc(Array.Empty<BurnBand>(), 1.0));
        Assert.Empty(BurnBandLayout.Strip(Array.Empty<BurnBand>()));
    }

    [Fact]
    public void The_model_lists_the_bands_in_burn_order_for_both_to_lay_out()
    {
        // The two-stage analysis of plan 385 (stage 2 fires first, then stage 1): the model's bands are in that order, and the layout turns them into the strip and the arc.
        var analysis = new FlightStageAnalysis.FlightAnalysisResult(new[]
        {
            new FlightStageAnalysis.FlightStageRow(2, 1000.0, 0.0, 10_000.0, 50.0, 3000.0),
            new FlightStageAnalysis.FlightStageRow(1, 800.0, 0.0, 4_000.0, 20.0, 3500.0),
        }, 1800.0);
        var shares = FlightStageAnalysis.BurnStageShares(analysis, 1500.0, out var shortfall);
        var model = new BurnBarModel();
        model.Update(new FlightHudSnapshot
        {
            ManoeuvreNodeRemainingDeltaV = 1500.0, CraftTotalDeltaV = 1800.0, BurnActiveStageDeltaV = 1000.0,
            BurnStageShares = shares, BurnShortfallDeltaV = shortfall, BurnCountdownSeconds = 30.0, BurnDurationSeconds = 83.3,
        });
        Assert.Equal(new[] { 2, 1 }, model.Bands.Select(b => b.Stage).ToArray());
        var strip = BurnBandLayout.Strip(model.Bands);
        Assert.Equal(2, strip[0].Stage);
        Near(2.0 / 3.0, strip[0].To - strip[0].From, 1e-9);
        var arc = BurnBandLayout.Arc(model.Bands, 1.0);
        Assert.Equal(2, arc.Last().Stage);
        Near(1.0, arc.Last().To);
    }
}
