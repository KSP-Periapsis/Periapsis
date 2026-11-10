// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;


namespace Periapsis.Sim.Career;

/// <summary>What a recovery pays (plan 415): the parts' and the resources' refund, the share that applied and the total.</summary>
/// <param name="Fraction">The share of the value paid at that distance (<see cref="FundsTuning.RecoveryFraction"/>, <c>[H]</c>).</param>
/// <param name="PartsRefund">The dry value of the parts (launch clamps not counted) times the share and the rewards multiplier.</param>
/// <param name="ResourcesRefund">The value of what the tanks still hold, likewise.</param>
public readonly record struct RecoveryValue(double Fraction, double PartsRefund, double ResourcesRefund)
{
    /// <summary>What is paid.</summary>
    public double Total => PartsRefund + ResourcesRefund;
}

/// <summary>The recovery of a vessel's value (plan 415, career step 02).</summary>
public static class RecoveryRules
{
    /// <summary>Half the circumference of a body of <paramref name="radiusMetres"/>: the distance the table's scale is in.</summary>
    public static double HalfCircumference(double radiusMetres) => System.Math.PI * radiusMetres;

    /// <summary>The distance over the surface between two body-fixed points of a body of radius <paramref name="radiusMetres"/> (an arc, not the chord).</summary>
    public static double SurfaceDistance(Math.Vec3 a, Math.Vec3 b, double radiusMetres)
    {
        if (a.Magnitude <= 0.0 || b.Magnitude <= 0.0)
            return 0.0;
        var cos = System.Math.Clamp(Math.Vec3.Dot(a.Normalized, b.Normalized), -1.0, 1.0);
        return System.Math.Acos(cos) * radiusMetres;
    }

    /// <summary>The payout for a vessel costing <paramref name="cost"/>, recovered <paramref name="distanceMetres"/> from the space centre on a body of radius <paramref name="radiusMetres"/>; <paramref name="gainMultiplier"/> is the difficulty's funds rewards.</summary>
    public static RecoveryValue Value(CraftCost cost, double distanceMetres, double radiusMetres, double gainMultiplier, double maximumFactor = 1.0, double minimumFactor = 1.0)
    {
        var fraction = FundsTuning.RecoveryFraction(distanceMetres, HalfCircumference(radiusMetres), maximumFactor, minimumFactor);
        var partsBase = System.Math.Max(0.0, cost.Dry - System.Math.Min(cost.ClampValue, cost.Dry));
        return new RecoveryValue(fraction, partsBase * fraction * gainMultiplier, cost.Resources * fraction * gainMultiplier);
    }
}

/// <summary>One recovered science result and what the ledger paid for it (plan 406's own amount).</summary>
public sealed record RecoveredScienceLine(string Title, double Points, string Where = "")
{
    /// <summary>The title with the situation and biome after it ("Crew Report — Flying low over Shores"), as the window shows it.</summary>
    public string Caption => Where.Length > 0 ? Title + " — " + Where : Title;

    /// <summary>Plan 1040: the situation in words with the biome (or the body when it has none): "Flying low over Shores", "Landed at Shores", "In space low over Kerbin".</summary>
    public static string WhereWords(Periapsis.Sim.Science.ScienceSituation situation, string biomeKey, string bodyName)
    {
        var place = biomeKey.Length > 0 ? Periapsis.Sim.Presentation.ScienceArchiveModel.BiomeWords(biomeKey) : bodyName;
        var words = Periapsis.Sim.Science.ScienceSituationNames.Words(situation);
        var first = char.ToUpperInvariant(words[0]) + words.Substring(1);
        var key = situation is Periapsis.Sim.Science.ScienceSituation.Landed or Periapsis.Sim.Science.ScienceSituation.Splashed ? (biomeKey.Length > 0 ? "#PERI_rr_at" : "#PERI_rr_on") : "#PERI_rr_over";
        return Periapsis.Data.Localization.OwnText.Get(key, first, place);
    }
}

/// <summary>One person's recovery: the experience the flight added and the level before and after.</summary>
public sealed record RecoveredCrewLine(string Name, string Role, double PointsGained, double PointsTotal, int LevelBefore, int LevelAfter)
{
    /// <summary>True when the level rose.</summary>
    public bool LevelledUp => LevelAfter > LevelBefore;
}

/// <summary>
/// The recovery summary a window draws after any recovery (plan 415): funds (parts, resources, the distance share) in a career game, the science each result brought, and the crew's experience.
/// A science game has no funds lines; <see cref="Funds"/> is null there.
/// </summary>
public sealed record RecoverySummary(
    string VesselName,
    RecoveryFundsLines? Funds,
    IReadOnlyList<RecoveredScienceLine> Science,
    IReadOnlyList<RecoveredCrewLine> Crew,
    bool ExperienceShown,
    bool ScienceShown)
{
    /// <summary>The science points of every result.</summary>
    public double ScienceTotal => Science.Sum(s => s.Points);

    /// <summary>The summary as plain lines (the harness compares the screen against these).</summary>
    public IReadOnlyList<string> Lines()
    {
        var inv = CultureInfo.InvariantCulture;
        static string T(string key, params string[] args) => Periapsis.Data.Localization.OwnText.Get(key, args);
        var lines = new List<string> { T("#PERI_rec_mission_summary", VesselName) };
        if (Funds is { } f)
        {
            lines.Add(T("#PERI_rec_l_parts", f.PartsRefund.ToString("N0", inv)));
            lines.Add(T("#PERI_rec_l_resources", f.ResourcesRefund.ToString("N0", inv)));
            lines.Add(T("#PERI_rec_distance") + ": " + T("#PERI_rec_distance_value", (f.DistanceMetres / 1000.0).ToString("N1", inv), (f.Fraction * 100.0).ToString("0.#", inv)));
            lines.Add(T("#PERI_rec_l_total", f.Total.ToString("N0", inv)));
        }
        if (ScienceShown)
        {
            foreach (var s in Science)
                lines.Add(T("#PERI_rec_l_sci", s.Caption, s.Points.ToString("0.##", inv)));
            lines.Add(T("#PERI_rec_l_sci_total", ScienceTotal.ToString("0.##", inv)));
        }
        foreach (var c in Crew)
        {
            var text = c.Name + " (" + c.Role + ")";
            if (ExperienceShown)
                text += ": " + (c.LevelledUp
                    ? T("#PERI_rec_xp_up", c.PointsGained.ToString("0.##", inv), c.LevelBefore.ToString(inv), c.LevelAfter.ToString(inv))
                    : T("#PERI_rec_xp", c.PointsGained.ToString("0.##", inv), c.LevelAfter.ToString(inv)));
            else
                text = T("#PERI_rec_crew_back", text);
            lines.Add(text);
        }
        return lines;
    }
}

/// <summary>The funds half of a <see cref="RecoverySummary"/>.</summary>
/// <param name="DistanceMetres">From the space centre, over the surface.</param>
public sealed record RecoveryFundsLines(double DistanceMetres, double Fraction, double PartsRefund, double ResourcesRefund)
{
    /// <summary>What was paid.</summary>
    public double Total => PartsRefund + ResourcesRefund;
}
