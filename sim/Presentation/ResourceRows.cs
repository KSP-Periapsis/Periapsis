// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using System.Text;

namespace Periapsis.Sim.Presentation;

/// <summary>
/// Resource row text and rate rules (plan 267, moved from the Unity <c>ResourcesTool</c>), shared by both heads: amount and mass
/// formatting, the rate text, and the rule that decides when a rate is worth showing. Numbers use the invariant culture.
/// </summary>
public static class ResourceRows
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// <summary>Rates below this many units per second are not shown (rounding noise). [H] our choice.</summary>
    public const double MinShownRate = 1e-4;

    /// <summary>"SOLID FUEL" from "SolidFuel": upper case, a space before each inner capital.</summary>
    public static string Caption(string name)
    {
        var sb = new StringBuilder(name.Length + 4);
        for (var i = 0; i < name.Length; i++)
        {
            if (i > 0 && char.IsUpper(name[i]) && !char.IsUpper(name[i - 1]))
                sb.Append(' ');
            sb.Append(char.ToUpperInvariant(name[i]));
        }
        return sb.ToString();
    }

    /// <summary>"12.5 / 40.0": amount over capacity, one decimal.</summary>
    public static string FormatAmount(double amount, double capacity) =>
        amount.ToString("F1", Inv) + " / " + capacity.ToString("F1", Inv);

    /// <summary>"2.31 t" from 1000 kg up, else "850 kg".</summary>
    public static string FormatMass(double kg) =>
        kg >= 1000.0 ? (kg / 1000.0).ToString("F2", Inv) + " t" : kg.ToString("F0", Inv) + " kg";

    /// <summary>The magnitude of a rate: two decimals below 10, one from there up.</summary>
    public static string FormatRate(double perSecond) =>
        perSecond.ToString(perSecond < 10 ? "F2" : "F1", Inv);

    /// <summary>
    /// The rate line for a drain (units per second, positive = draining): "-1.23/s" (draining), "+0.50/s" (gaining), or "" when it is
    /// unknown, below <see cref="MinShownRate"/> or would read as zero at the shown precision.
    /// </summary>
    public static string RateText(double? drainPerSecond)
    {
        if (drainPerSecond is not double drain)
            return "";
        var shown = FormatRate(System.Math.Abs(drain));
        if (System.Math.Abs(drain) > MinShownRate && double.Parse(shown, Inv) > 0)
            return (drain < 0 ? "+" : "-") + shown + "/s";
        return "";
    }

    /// <summary>Plan 369: the caption of the jet-air row.</summary>
    public const string JetAirCaption = "JET AIR";

    /// <summary>Plan 369: "12% of rated", "12% of rated, 1 flamed out", or "flamed out" when every lit jet is.</summary>
    public static string JetAirText(JetAirInfo info) =>
        info.AllFlamedOut ? "flamed out"
        : System.Math.Round(info.LowestFraction * 100.0, System.MidpointRounding.ToEven).ToString("0", Inv) + "% of rated"
          + (info.FlamedOutCount > 0 ? ", " + info.FlamedOutCount.ToString(Inv) + " flamed out" : "");

    /// <summary>
    /// Plan 1521: the length of the averaging window of a shown rate, in universal (sim) seconds. A flight steps in fixed ticks (30 or 10 Hz)
    /// while frames come at another rate, so the amount changes in some frames and not in others; a per-frame difference made the rate
    /// jump between 0 (shown as nothing), 1x and 2x of the true value. Over a second every tick pattern averages out. [H] owner's choice.
    /// </summary>
    public const double RateWindowSeconds = 1.0;

    /// <summary>Plan 1521: a rate is not shown before the samples span this many universal seconds (a single tick of 10 Hz is 0.1 s).</summary>
    public const double MinRateSpanSeconds = 0.25;

    /// <summary>
    /// Keeps the recent amounts of one row (a window of <see cref="RateWindowSeconds"/> of universal time) so its drain is the average change
    /// over that window, not the change since the last refresh. Cheap per frame: one sample added, old ones skipped by index.
    /// </summary>
    public sealed class RateTracker
    {
        private readonly System.Collections.Generic.List<(double Ut, double Amount)> _samples = new();
        private int _head;
        private bool _lastThisStage;
        private int _lastStageIndex;
        private double _lastCapacity;
        private double? _rate;

        /// <summary>
        /// The drain (units per second, positive = draining). EC on the whole vessel comes from the sim's net rate (exact; zero while
        /// steady); anything else the average change of the shown amount per game second over the last <see cref="RateWindowSeconds"/>
        /// (so it holds under time warp); null until the samples span <see cref="MinRateSpanSeconds"/>. The window restarts when the
        /// scope, the stage or the capacity changes (a staging), so a stage change shows promptly, and when time goes backwards.
        /// </summary>
        public double? Update(ResourceRow row, bool thisStage, ResourceSummary summary, double universalTime)
        {
            if (row.IsElectricCharge && !thisStage)
                return summary.EcSteady ? 0.0 : -summary.EcNetRate;

            var amount = thisStage ? row.StageAmount : row.WholeAmount;
            var capacity = thisStage ? row.StageCapacity : row.WholeCapacity;
            var last = _samples.Count > _head ? _samples[_samples.Count - 1].Ut : double.NaN;
            if (_lastThisStage != thisStage || _lastStageIndex != summary.ThisStage || System.Math.Abs(_lastCapacity - capacity) > 1e-9
                || (_samples.Count > _head && universalTime < last))
                Reset();
            _lastThisStage = thisStage;
            _lastStageIndex = summary.ThisStage;
            _lastCapacity = capacity;

            if (_samples.Count == _head || universalTime > _samples[_samples.Count - 1].Ut)
            {
                _samples.Add((universalTime, amount));
                // Drop what is older than the window, but keep one sample at or before its start.
                while (_samples.Count - _head >= 2 && _samples[_head + 1].Ut <= universalTime - RateWindowSeconds)
                    _head++;
                if (_head > 64 && _head * 2 > _samples.Count)
                {
                    _samples.RemoveRange(0, _head);
                    _head = 0;
                }
                var first = _samples[_head];
                var span = universalTime - first.Ut;
                _rate = span >= MinRateSpanSeconds ? (first.Amount - amount) / span : null;
            }
            return _rate; // time did not advance (paused): the last average stands
        }

        private void Reset()
        {
            _samples.Clear();
            _head = 0;
            _rate = null;
        }
    }
}
