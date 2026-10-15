// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Texture;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Presentation;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Hand-value cases for the rules plan 267 moved out of the Unity HUD: the stage icon cell table, the warp label, the stage delta-v
/// text, the fuel bar row, and the resource row text and rate rules. Per-stage delta-v itself already lives in
/// <c>FlightStageAnalysis</c> (tests in <c>EditorStageAnalysisTests</c>), so it is not a new rule here.
/// </summary>
public class StageUiRulesTests
{
    [Fact]
    public void Cell_table_covers_every_icon_kind()
    {
        foreach (var kind in Enum.GetValues<StageIconKind>())
            Assert.True(StageIconCells.TryGetCell((int)kind, out _, out _), kind + " has no atlas cell");
        Assert.Equal(Enum.GetValues<StageIconKind>().Length, StageIconCells.KindCodes.Count());
    }

    [Fact]
    public void Cell_table_by_hand()
    {
        Assert.True(StageIconCells.TryGetCell((int)StageIconKind.LiquidEngine, out var c, out var r));
        Assert.Equal((1, 0), (c, r));
        Assert.True(StageIconCells.TryGetCell((int)StageIconKind.Parachute, out c, out r));
        Assert.Equal((7, 0), (c, r));
        Assert.True(StageIconCells.TryGetCell((int)StageIconKind.DecouplerRadial, out c, out r));
        Assert.Equal((5, 0), (c, r));
        Assert.False(StageIconCells.TryGetCell(3, out _, out _));
        Assert.Equal(64, StageIconCells.CellSize(512));
    }

    [Fact]
    public void Warp_label_by_hand()
    {
        Assert.Equal("warp 1x", HudText.WarpLabel(1));
        Assert.Equal("warp 5x", HudText.WarpLabel(5));
        Assert.Equal("warp 10x rails", HudText.WarpLabel(10));
        Assert.Equal("warp 1000x rails", HudText.WarpLabel(1000));
    }

    [Fact]
    public void Stage_delta_v_text_by_hand()
    {
        Assert.Equal("1724 m/s", HudText.FormatStageDeltaV(1723.77));
        Assert.Equal("0 m/s", HudText.FormatStageDeltaV(0));
        Assert.Equal("9999 m/s", HudText.FormatStageDeltaV(9999.4));
        Assert.Equal("12.3 km/s", HudText.FormatStageDeltaV(12345));
    }

    private static StageStackRow Row(int stage, int burning = 0, int activated = 0, bool next = false) =>
        new() { Stage = stage, BurningEngineCount = burning, ActivatedEngineCount = activated, IsNextStageToFire = next };

    [Fact]
    public void Fuel_bar_row_prefers_burning_then_lit_then_next()
    {
        Assert.Equal(-1, StageStack.FuelBarRowIndex(null));
        Assert.Equal(-1, StageStack.FuelBarRowIndex(new[] { Row(2), Row(1) }));
        Assert.Equal(1, StageStack.FuelBarRowIndex(new[] { Row(2, next: true), Row(1, burning: 1, activated: 1) }));
        Assert.Equal(2, StageStack.FuelBarRowIndex(new[] { Row(3, next: true), Row(2), Row(1, activated: 1) }));
        Assert.Equal(0, StageStack.FuelBarRowIndex(new[] { Row(3, next: true), Row(2) }));
    }

    [Fact]
    public void Resource_caption_by_hand()
    {
        Assert.Equal("SOLID FUEL", ResourceRows.Caption("SolidFuel"));
        Assert.Equal("LIQUID FUEL", ResourceRows.Caption("LiquidFuel"));
        Assert.Equal("OXIDIZER", ResourceRows.Caption("Oxidizer"));
        Assert.Equal("ELECTRIC CHARGE", ResourceRows.Caption("ElectricCharge"));
    }

    [Fact]
    public void Resource_amount_and_mass_text_by_hand()
    {
        Assert.Equal("12.5 / 40.0", ResourceRows.FormatAmount(12.5, 40));
        Assert.Equal("850 kg", ResourceRows.FormatMass(850));
        Assert.Equal("2.31 t", ResourceRows.FormatMass(2310));
    }

    [Fact]
    public void Resource_rate_text_by_hand()
    {
        Assert.Equal("-1.23/s", ResourceRows.RateText(1.234));
        Assert.Equal("+0.50/s", ResourceRows.RateText(-0.5));
        Assert.Equal("-12.3/s", ResourceRows.RateText(12.34));
        Assert.Equal("", ResourceRows.RateText(null));
        Assert.Equal("", ResourceRows.RateText(0.00005)); // under the noise floor
        Assert.Equal("", ResourceRows.RateText(0.004)); // would read "0.00"
    }

    [Fact]
    public void Rate_tracker_reads_the_change_per_game_second()
    {
        var row = new ResourceRow("LiquidFuel", 100, 200, 0, 0.5, 100, 200, 0, 0.5, false);
        var later = new ResourceRow("LiquidFuel", 90, 200, 0, 0.45, 90, 200, 0, 0.45, false);
        var summary = new ResourceSummary(new[] { row }, 0, null, null, true);
        var tracker = new ResourceRows.RateTracker();
        Assert.Null(tracker.Update(row, false, summary, 10.0));
        var drain = tracker.Update(later, false, summary, 12.0);
        Assert.NotNull(drain);
        Assert.Equal(5.0, drain!.Value, 9); // 10 units over 2 s
    }
}
