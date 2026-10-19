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

    /// <summary>Keeps the last amount of one row so its drain can be worked out from the change since the last refresh.</summary>
    public sealed class RateTracker
    {
        private double? _lastUt;
        private double _lastAmount;
        private bool _lastThisStage;

        /// <summary>
        /// The drain (units per second, positive = draining). EC on the whole vessel comes from the sim's net rate (exact; zero while
        /// steady); anything else from the change in the shown amount per game second, so it holds under time warp; null on the first call.
        /// </summary>
        public double? Update(ResourceRow row, bool thisStage, ResourceSummary summary, double universalTime)
        {
            var amount = thisStage ? row.StageAmount : row.WholeAmount;
            double? drain = null;
            if (row.IsElectricCharge && !thisStage)
                drain = summary.EcSteady ? 0.0 : -summary.EcNetRate;
            else if (_lastUt.HasValue && _lastThisStage == thisStage && universalTime > _lastUt.Value)
                drain = (_lastAmount - amount) / (universalTime - _lastUt.Value);
            _lastUt = universalTime;
            _lastAmount = amount;
            _lastThisStage = thisStage;
            return drain;
        }
    }
}
