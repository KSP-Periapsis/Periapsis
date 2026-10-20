// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using Periapsis.Sim.Vessel;

namespace Periapsis.Sim.Presentation;

/// <summary>How a burn-bar line is tinted (the head maps each to its colour).</summary>
public enum BurnBarTone
{
    /// <summary>The countdown or burn progress.</summary>
    Normal,

    /// <summary>"> STAGE": the stage flying the burn cannot supply the Δv.</summary>
    Staging,

    /// <summary>"SHORT 120 m/s": the node needs more Δv than the whole craft has.</summary>
    Short,
}

/// <summary>
/// Plan 385: one stage's band of the burn bar and the timer arc: the stage's number (its colour follows it, so it keeps its colour as the burn goes on and staging drops the ones before
/// it; <see cref="ShortfallStage"/> for the red band no stage can supply), its share of the burn's full Δv as a fraction, and its burn time from its own thrust, Isp and mass.
/// </summary>
public readonly record struct BurnBand(int Stage, double Fraction, double Seconds)
{
    /// <summary>The stage number of the shortfall band.</summary>
    public const int ShortfallStage = -1;

    /// <summary>True for the band of Δv that no stage can supply.</summary>
    public bool IsShortfall => Stage == ShortfallStage;
}

/// <summary>One band's place on the burn bar's strip or on the navball's timer arc: the stage and its span as fractions of the whole strip or arc (0 at its start end, 1 at the other).</summary>
public readonly record struct BurnBandSpan(int Stage, double From, double To);

/// <summary>
/// Plan 416: where each stage's band sits on the strip and on the arc, one rule for both. The bands come in burn order (<see cref="BurnBarModel.Bands"/>: the stage that fires next first). Both drain from
/// the end that is being burned, so that what disappears as the burn goes on is the share of the stage that is burning: the strip is anchored at its right end and the stage that fires next is
/// leftmost, the arc's fill is anchored at its bottom and the stage that fires next is at the top of the fill. (Plan 385 drew both anchored at the other end with the next stage there, so the end that
/// shrank showed the last stage's colour while the first stage was the one burning.)
/// </summary>
public static class BurnBandLayout
{
    /// <summary>
    /// The strip: each band's span from the left (0) to the right end (1), in burn order, the whole stack ending at 1 and as long as the bands' shares add up to (they add up to less than 1 once part of the burn is flown).
    /// </summary>
    public static IReadOnlyList<BurnBandSpan> Strip(IReadOnlyList<BurnBand> bands)
    {
        var list = new List<BurnBandSpan>(bands.Count);
        var total = 0.0;
        foreach (var band in bands)
            total += System.Math.Max(0.0, band.Fraction);
        total = System.Math.Min(1.0, total);
        var x = 1.0 - total;
        foreach (var band in bands)
        {
            var w = System.Math.Min(1.0 - x, System.Math.Max(0.0, band.Fraction));
            if (w <= 0.0)
                continue;
            list.Add(new BurnBandSpan(band.Stage, x, x + w));
            x += w;
        }
        return list;
    }

    /// <summary>
    /// The arc: the fill (<paramref name="fill"/>, 0 to 1 of the arc, measured from its bottom) shared out over the bands by their shares, the last stage's at the bottom and the stage that fires next
    /// at the top of the fill, which is the end that drains. Empty with no bands, no shares or no fill.
    /// </summary>
    public static IReadOnlyList<BurnBandSpan> Arc(IReadOnlyList<BurnBand> bands, double fill)
    {
        var list = new List<BurnBandSpan>(bands.Count);
        if (fill <= 0.0)
            return list;
        var total = 0.0;
        foreach (var band in bands)
            total += band.Fraction;
        if (total <= 1e-9)
            return list;
        var from = 0.0;
        for (var i = bands.Count - 1; i >= 0; i--)
        {
            var to = from + fill * bands[i].Fraction / total;
            list.Add(new BurnBandSpan(bands[i].Stage, from, to));
            from = to;
        }
        return list;
    }
}

/// <summary>One text line of the burn bar with its tone.</summary>
public readonly record struct BurnBarLine(string Text, BurnBarTone Tone);

/// <summary>
/// Burn timing and the burn bar's text (plan 270; was in the Unity <c>FlightHud</c> and <c>ManoeuvreTool</c>): time to the node, the burn start (centred on the node),
/// the rocket-equation duration of a burn for a thrust, mass and Isp, and the burn bar's lines. The session's own estimate (per-stage, from the flight analysis) reaches the
/// bar through <see cref="FlightHudSnapshot"/>; this is the rule the head and the tests share for what is derived from it.
/// </summary>
public static class BurnInfo
{
    /// <summary>Standard gravity used for Isp, m/s² (the sim's own constant).</summary>
    public const double StandardGravity = Periapsis.Sim.Resources.SimpleThruster.StandardGravity;

    /// <summary>Seconds from <paramref name="ut"/> to the node (negative once passed).</summary>
    public static double TimeToNode(in ManoeuvreNode node, double ut) => node.UniversalTime - ut;

    /// <summary>Seconds from <paramref name="ut"/> to the burn's start, which is centred on the node: <c>t_node - duration / 2</c> (negative once it began).</summary>
    public static double TimeToBurnStart(in ManoeuvreNode node, double durationSeconds, double ut) =>
        BurnEstimate.BurnStartUniversalTime(node.UniversalTime, durationSeconds) - ut;

    /// <summary>
    /// Full-throttle burn time for a Δv by the rocket equation: <c>t = (m0 / mdot) (1 - exp(-dv / ve))</c> with <c>mdot = F / (Isp g0)</c> and <c>ve = Isp g0</c>.
    /// Zero for no Δv, thrust, mass or Isp.
    /// </summary>
    public static double RocketEquationDuration(double thrustNewtons, double massKg, double ispSeconds, double deltaVMetresPerSecond)
    {
        if (deltaVMetresPerSecond < 1e-12 || thrustNewtons <= 0.0 || massKg <= 0.0 || ispSeconds <= 0.0)
            return 0.0;
        var ve = ispSeconds * StandardGravity;
        var mdot = thrustNewtons / ve;
        return massKg / mdot * (1.0 - System.Math.Exp(-deltaVMetresPerSecond / ve));
    }

    /// <summary>Plan 321: how many seconds before the burn starts the navball's burn-timer arc begins to fill.</summary>
    public const double ArcApproachSeconds = 60.0;

    /// <summary>
    /// Plan 321: the navball burn-timer arc's fill, 0 to 1. Filling toward the burn: <c>1 - countdown / ArcApproachSeconds</c> (0 at a minute out, 1 at the burn start and while the
    /// start has been reached but the engines have not yet burned any Δv). Draining through it: the Δv still to fly over the burn's original Δv. Zero while the node's timing is unknown.
    /// </summary>
    /// <param name="burning">True while the burn is under way.</param>
    /// <param name="countdownSeconds">Seconds to the burn start, when known.</param>
    /// <param name="remainingDv">Δv still to fly during the burn, when known.</param>
    /// <param name="originalDv">The burn's Δv when it started, when known.</param>
    public static double TimerArcFraction(bool burning, double? countdownSeconds, double? remainingDv, double? originalDv)
    {
        if (burning && remainingDv.HasValue && originalDv is > 0.0)
            return System.Math.Clamp(remainingDv.Value / originalDv.Value, 0.0, 1.0);
        if (countdownSeconds is not { } countdown)
            return 0.0;
        return System.Math.Clamp(1.0 - countdown / ArcApproachSeconds, 0.0, 1.0);
    }

    /// <summary>The second line of a manoeuvre list row: "T-3m 05s  (12s)", "burn now  (12s)" once the start is reached, without the duration when it is unknown.</summary>
    public static string StartAndDurationText(double secondsToBurnStart, double? durationSeconds) =>
        (secondsToBurnStart > 0.0 ? "T-" + HudText.FormatSpan(secondsToBurnStart) : "burn now")
        + (durationSeconds.HasValue ? "  (" + HudText.FormatSpan(durationSeconds.Value) + ")" : "");
}

/// <summary>
/// The burn bar's model (plan 270; the Unity <c>FlightHud.UpdateBurnBar</c> rule): visible while a node is selected; three bands as fractions of the node's Δv (the active
/// stage's share, what later stages must supply, and the shortfall against the whole craft); and its lines (short and staging cues, then the countdown and burn time, or
/// the burn's progress). It keeps the split of the bands fixed during a burn (taken when the burn starts and again when a stage fires or the node grows), because the
/// remaining Δv is integrated from thrust while the stage's Δv comes from the rocket equation, so the two never fall by exactly the same amount.
/// </summary>
public sealed class BurnBarModel
{
    private bool _splitFrozen;
    private double _laterDv, _shortDv, _prevActiveDv, _prevRemainingDv;
    private readonly List<BurnBarLine> _lines = new();

    /// <summary>True while a node is selected (the bar is drawn).</summary>
    public bool Visible { get; private set; }

    /// <summary>True while the burn is under way (the bands then cover the Δv still to fly).</summary>
    public bool Burning { get; private set; }

    /// <summary>Active stage's share of the node's Δv, 0 to 1 (the bottom band).</summary>
    public double ActiveFraction { get; private set; }

    /// <summary>What later stages must supply, as a fraction (the band above the active one).</summary>
    public double LaterFraction { get; private set; }

    /// <summary>The shortfall against the whole craft, as a fraction (the top band).</summary>
    public double ShortFraction { get; private set; }

    /// <summary>Plan 321: the burn-timer arc's fill (<see cref="BurnInfo.TimerArcFraction"/>), or null with no node selected (the arc is hidden).</summary>
    public double? TimerArcFraction { get; private set; }

    private readonly List<BurnBand> _bands = new();

    /// <summary>
    /// Plan 385: the bands in firing order, one per stage that flies part of the burn (then the shortfall), as fractions of the burn's full Δv (the node's, or the burn's original while it
    /// is under way, when they cover only the Δv still to fly). Empty with no node or no analysis. Each stage's burn time is from that stage's own thrust, Isp and mass.
    /// </summary>
    public IReadOnlyList<BurnBand> Bands => _bands;

    /// <summary>The text lines, top to bottom: the short cue, the staging cue, then the countdown or progress.</summary>
    public IReadOnlyList<BurnBarLine> Lines => _lines;

    /// <summary>The lines joined with newlines (for a head that shows plain text).</summary>
    public string Text
    {
        get
        {
            var parts = new string[_lines.Count];
            for (var i = 0; i < parts.Length; i++)
                parts[i] = _lines[i].Text;
            return string.Join("\n", parts);
        }
    }

    /// <summary>Recomputes the bands and lines from one HUD snapshot.</summary>
    public void Update(in FlightHudSnapshot snapshot)
    {
        _lines.Clear();
        _bands.Clear();
        Visible = snapshot.ManoeuvreNodeRemainingDeltaV.HasValue;
        if (!Visible)
        {
            Burning = false;
            ActiveFraction = LaterFraction = ShortFraction = 0.0;
            TimerArcFraction = null;
            return;
        }

        var nodeDv = snapshot.ManoeuvreNodeRemainingDeltaV!.Value;
        var activeDv = snapshot.BurnActiveStageDeltaV;
        var totalDv = snapshot.CraftTotalDeltaV;

        // 100 % is the node's full Δv; during a burn the bands cover only the Δv still to fly, so the bar shrinks as the burn progresses.
        var scaleDv = nodeDv;
        var fullDv = nodeDv;
        var burning = snapshot.BurnActive && snapshot.BurnRemainingDeltaV.HasValue
            && snapshot.BurnOriginalDeltaV.HasValue && snapshot.BurnOriginalDeltaV > 0;
        Burning = burning;
        TimerArcFraction = BurnInfo.TimerArcFraction(burning, snapshot.BurnCountdownSeconds, snapshot.BurnRemainingDeltaV, snapshot.BurnOriginalDeltaV);
        if (!burning)
            _splitFrozen = false;
        else
        {
            scaleDv = snapshot.BurnRemainingDeltaV!.Value;
            fullDv = snapshot.BurnOriginalDeltaV!.Value;
        }

        double active, later, shortage;
        if (totalDv <= 0)
        {
            // No analysis or no activated engines: an empty bar, not a red one (that would disagree with the hidden SHORT line).
            active = later = shortage = 0.0;
        }
        else if (burning && fullDv > 0)
        {
            if (!_splitFrozen || activeDv > _prevActiveDv + 1.0 || scaleDv > _prevRemainingDv + 0.5)
            {
                var laterDv = System.Math.Max(0, scaleDv - activeDv);
                _shortDv = System.Math.Min(laterDv, System.Math.Max(0, scaleDv - totalDv));
                _laterDv = laterDv;
                _splitFrozen = true;
            }
            _prevActiveDv = activeDv;
            _prevRemainingDv = scaleDv;

            var blue = System.Math.Min(activeDv, System.Math.Max(0, scaleDv - _laterDv));
            var amber = System.Math.Min(scaleDv - blue, _laterDv - _shortDv);
            var red = System.Math.Max(0, scaleDv - blue - amber);
            active = System.Math.Min(1, blue / fullDv);
            later = System.Math.Max(0, amber / fullDv);
            shortage = System.Math.Max(0, red / fullDv);
        }
        else
        {
            active = fullDv > 0 ? System.Math.Min(1, System.Math.Min(scaleDv, activeDv) / fullDv) : 0.0;
            later = fullDv > 0 ? System.Math.Max(0, (System.Math.Min(scaleDv, totalDv) - System.Math.Min(scaleDv, activeDv)) / fullDv) : 0.0;
            shortage = fullDv > 0 ? System.Math.Max(0, (scaleDv - totalDv) / fullDv) : 0.0;
        }
        ActiveFraction = active;
        LaterFraction = later;
        ShortFraction = shortage;
        if (fullDv > 0 && totalDv > 0 && snapshot.BurnStageShares is { Count: > 0 } shares)
        {
            foreach (var share in shares)
                _bands.Add(new BurnBand(share.Stage, share.DeltaVMetresPerSecond / fullDv, share.Seconds));
            if (snapshot.BurnShortfallDeltaV > 1e-9)
                _bands.Add(new BurnBand(BurnBand.ShortfallStage, snapshot.BurnShortfallDeltaV / fullDv, 0.0));
        }

        // The countdown or the progress.
        var inv = CultureInfo.InvariantCulture;
        string[] main;
        if (burning)
        {
            // The estimate is recomputed from the node's remaining Δv, so while burning the duration is the burn time still to go.
            var dvText = string.Format(inv, "{0:F0} / {1:F0} m/s", snapshot.BurnRemainingDeltaV!.Value, snapshot.BurnOriginalDeltaV!.Value);
            main = snapshot.BurnDurationSeconds.HasValue
                ? new[] { "BURN " + HudText.FormatDuration(snapshot.BurnDurationSeconds.Value), dvText }
                : new[] { dvText };
        }
        else if (snapshot.BurnDurationSeconds.HasValue && snapshot.BurnCountdownSeconds.HasValue)
        {
            var countdown = snapshot.BurnCountdownSeconds.Value;
            var duration = "(" + HudText.FormatDuration(snapshot.BurnDurationSeconds.Value) + ")";
            main = countdown > 0
                ? new[] { "T-" + HudText.FormatDuration(countdown), duration }
                : new[] { "BURN", duration };
        }
        else
        {
            main = new[] { string.Format(inv, "{0:F0} m/s", nodeDv) };
        }

        // The cues above it: the stage flying the burn cannot supply it, and a node bigger than the whole craft.
        if (totalDv > 0 && nodeDv > totalDv)
            _lines.Add(new BurnBarLine(string.Format(inv, "SHORT {0:0} m/s", nodeDv - totalDv), BurnBarTone.Short));
        if (snapshot.BurnStagingRequired)
            _lines.Add(new BurnBarLine("> STAGE", BurnBarTone.Staging));
        foreach (var line in main)
            _lines.Add(new BurnBarLine(line, BurnBarTone.Normal));
    }
}
