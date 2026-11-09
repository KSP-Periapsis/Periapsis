// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Globalization;

namespace Periapsis.Data.Science;

/// <summary>Plan 1596: the rules that read the world around the vessel (anomalies, seismic pods, a held rock).</summary>
public static partial class ScienceModuleRules
{
    /// <summary>Rule prefix: <c>near-anomaly:250;A=B,C=D</c>: the subject is the surface anomaly within that many metres (its name is the biome key; the aliases rename it), and none in range refuses.</summary>
    public const string NearAnomalyPrefix = "near-anomaly:";

    /// <summary>Rule prefix: <c>seismic-hammer:0.4</c> or <c>seismic-pod:0.2</c>: the run is scaled by the score the pods and hammers on the ground around it give (<see cref="SeismicScore"/>); the number is the lone base score.</summary>
    public const string SeismicHammerPrefix = "seismic-hammer:", SeismicPodPrefix = "seismic-pod:";

    /// <summary>Rule prefix: <c>chord-scan:4,8,14,20,26,40</c>: two units of the module on a craft that holds an asteroid scan through it; the result scales with the distance between them against the width of the rock's size class.</summary>
    public const string ChordScanPrefix = "chord-scan:";

    /// <summary>The seismic settings (the mod's code defaults, equal to its settings file): near and far pod bands, thresholds and the angle band, in metres and degrees.</summary>
    public const double NearPodMin = 10, NearPodMax = 2500, NearPodThreshold = 500, FarPodMin = 2500, FarPodMax = 15000, FarPodThreshold = 4000, PodMinAngle = 20, PodAngleThreshold = 90;

    private static string? After(string? rule, string prefix) => rule is not null && rule.StartsWith(prefix, StringComparison.Ordinal) ? rule.Substring(prefix.Length) : null;

    /// <summary>The range and the renames of a <see cref="NearAnomalyPrefix"/> rule, or false.</summary>
    public static bool TryNearAnomaly(string? rule, out double rangeMetres, out IReadOnlyDictionary<string, string> aliases)
    {
        rangeMetres = 0.0;
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        aliases = map;
        if (After(rule, NearAnomalyPrefix) is not { } text)
            return false;
        var parts = text.Split(';');
        if (!double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out rangeMetres) || rangeMetres <= 0.0)
            return false;
        if (parts.Length > 1)
            foreach (var pair in parts[1].Split(','))
                if (pair.Split('=') is { Length: 2 } kv)
                    map[kv[0]] = kv[1];
        return true;
    }

    /// <summary>The biome key of an anomaly named <paramref name="name"/>: an alias, else the name with a zero-padded trailing number counted from 1 (<c>Monolith00</c> is <c>Monolith1</c>), spaces removed.</summary>
    public static string AnomalyKey(string name, IReadOnlyDictionary<string, string> aliases)
    {
        if (aliases.TryGetValue(name, out var renamed))
            return renamed.Replace(" ", "");
        var end = name.Length;
        while (end > 0 && char.IsDigit(name[end - 1]))
            end--;
        if (end < name.Length - 1 && name[end] == '0' && int.TryParse(name.AsSpan(end), NumberStyles.None, CultureInfo.InvariantCulture, out var n))
            return name.Substring(0, end) + (n + 1).ToString(CultureInfo.InvariantCulture);
        return name.Replace(" ", "");
    }

    /// <summary>True for a rule whose situation the module decides itself (the experiment's own situation mask is not asked).</summary>
    public static bool SetsOwnSituation(string? rule) => After(rule, NearAnomalyPrefix) is not null || After(rule, ChordScanPrefix) is not null;

    /// <summary>The lone base score of a seismic rule and whether it is the hammer's, or false.</summary>
    public static bool TrySeismic(string? rule, out bool hammer, out double baseScore)
    {
        hammer = After(rule, SeismicHammerPrefix) is not null;
        baseScore = 0.0;
        var text = After(rule, SeismicHammerPrefix) ?? After(rule, SeismicPodPrefix);
        return text is not null && double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out baseScore);
    }

    /// <summary>The widths per size class of a <see cref="ChordScanPrefix"/> rule (the last one answers every larger class), or null.</summary>
    public static double[]? ChordWidths(string? rule)
    {
        if (After(rule, ChordScanPrefix) is not { } text)
            return null;
        var list = new List<double>();
        foreach (var t in text.Split(','))
            if (double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out var w) && w > 0.0)
                list.Add(w);
        return list.Count > 0 ? list.ToArray() : null;
    }

    /// <summary>The share of a full chord scan: the chord against the width of the size class (0 to 1).</summary>
    public static double ChordShare(double chordMetres, int sizeClass, double[] widths)
    {
        if (chordMetres <= 0.0)
            return 0.0;
        var width = widths[System.Math.Clamp(sizeClass, 0, widths.Length - 1)];
        return System.Math.Min(1.0, chordMetres / width);
    }

    private static double AngleDelta(double a, double b)
    {
        var f = a - b;
        while (f < -180.0)
            f += 360.0;
        while (f > 180.0)
            f -= 360.0;
        return System.Math.Abs(f);
    }

    private static double AngleScore(double delta) =>
        delta < PodMinAngle ? 0.0 : delta < PodAngleThreshold ? (delta - PodMinAngle) / (PodAngleThreshold - PodMinAngle) * 0.05 : 0.05;

    /// <summary>
    /// <b>[P]</b> The hammer's score (0 to 1) from the pods on the ground within 15 km: <c>(distance metres, bearing degrees)</c> each. Base + up to 0.2 for the pod count (0.1 each) + the best near pod
    /// (10 m to 2.5 km: up to 0.15 for its distance, reached at 500 m, and up to 0.05 for its bearing differing 20 to 90 degrees from the far pod's) + the same for the best far pod (2.5 to 15 km, full at 4 km);
    /// five pods with two of them beyond 10 m give 1. Source: the mod's published <c>DMSeismometerValues.updateScore</c>, read as text on 2026-11-09.
    /// </summary>
    public static double SeismicScore(double baseScore, IReadOnlyList<(double Distance, double Bearing)> pods)
    {
        if (pods.Count == 0)
            return baseScore;
        var beyond = 0;
        foreach (var p in pods)
            if (p.Distance > 10.0)
                beyond++;
        if (pods.Count >= 5 && beyond >= 2)
            return 1.0;
        var countScore = System.Math.Min(0.2, 0.1 * pods.Count);
        double nearScore = 0.0, farScore = 0.0;
        double? nearAngle = null, farAngle = null;
        foreach (var (distance, bearing) in pods)
        {
            if (distance < NearPodMax)
            {
                var total = 0.0;
                if (distance >= NearPodMin)
                {
                    var d = distance < NearPodThreshold ? (distance - NearPodMin) / (NearPodThreshold - NearPodMin) * 0.15 : 0.15;
                    total = d + (farAngle is null ? 0.05 : AngleScore(AngleDelta(bearing, farAngle.Value)));
                }
                if (total > nearScore)
                {
                    nearScore = total;
                    nearAngle = bearing;
                }
            }
            else
            {
                var d = distance < FarPodThreshold ? (distance - FarPodMin) / (FarPodThreshold - FarPodMin) * 0.15 : 0.15;
                var total = d + (nearAngle is null ? 0.05 : AngleScore(AngleDelta(bearing, nearAngle.Value)));
                if (total > farScore)
                {
                    farScore = total;
                    farAngle = bearing;
                }
            }
        }
        return System.Math.Clamp(baseScore + countScore + nearScore + farScore, 0.0, 1.0);
    }
}
