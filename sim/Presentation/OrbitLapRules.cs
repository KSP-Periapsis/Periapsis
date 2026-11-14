// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using Periapsis.Sim.Math;
using Periapsis.Sim.Orbit;

namespace Periapsis.Sim.Presentation;

/// <summary>A path point under a map click: its time and its distance from the pointer in pixels.</summary>
public readonly record struct LapCandidate(double Ut, double Pixels);

/// <summary>
/// Plan 1655: the rules for a predicted path that goes round more than once. Which of several laps under a click is meant (the earliest still ahead), whether a later
/// lap is the same as the one before it (then it is not drawn again), and the brightness gradient along a long path (from the craft forward, so its direction reads).
/// </summary>
public static class OrbitLapRules
{
    /// <summary>Candidates this many pixels further from the pointer than the nearest one still count as under the click (laps drawn on top of each other).</summary>
    public const double OverlapPixels = 6.0;

    /// <summary>A later lap that stays within this many pixels of the lap before it all the way round is not drawn again.</summary>
    public const double DuplicateLapPixels = 3.0;

    /// <summary>The brightness at the far end of a long path (the craft's end is 1): each segment keeps its own colour, only darker further along.</summary>
    public const float GradientEndBrightness = 0.4f;

    /// <summary>
    /// The candidate a click means: of those within <paramref name="overlapPixels"/> of the nearest, the earliest that is still ahead of <paramref name="nowUt"/>; the nearest when none is
    /// ahead. -1 for an empty list.
    /// </summary>
    public static int ChooseLap(IReadOnlyList<LapCandidate> candidates, double nowUt, double overlapPixels = OverlapPixels)
    {
        if (candidates is null || candidates.Count == 0)
            return -1;
        var nearest = 0;
        for (var i = 1; i < candidates.Count; i++)
            if (candidates[i].Pixels < candidates[nearest].Pixels)
                nearest = i;
        var limit = candidates[nearest].Pixels + overlapPixels;
        var chosen = -1;
        for (var i = 0; i < candidates.Count; i++)
        {
            var c = candidates[i];
            if (c.Pixels > limit || c.Ut <= nowUt)
                continue;
            if (chosen < 0 || c.Ut < candidates[chosen].Ut)
                chosen = i;
        }
        return chosen >= 0 ? chosen : nearest;
    }

    /// <summary>
    /// The largest distance (metres) from a point of <paramref name="later"/> to the polyline <paramref name="earlier"/> (both relative to the same body). A local search follows the
    /// nearest edge along the later path, so a path that wanders off is measured as at least as far as it is (never hidden by mistake). Infinity when either has fewer than two points.
    /// </summary>
    public static double MaxDeviation(IReadOnlyList<ForwardOrbitPath.Point> later, IReadOnlyList<ForwardOrbitPath.Point> earlier, bool earlierLoop)
    {
        if (later is null || earlier is null || later.Count < 2 || earlier.Count < 2)
            return double.PositiveInfinity;
        var edges = earlierLoop ? earlier.Count : earlier.Count - 1;
        // The first point: a scan of every edge. After it, a window of edges either side of the last nearest one.
        var best = 0;
        var bestDistance = double.MaxValue;
        for (var e = 0; e < edges; e++)
        {
            var d = EdgeDistance(later[0].Relative, earlier, e);
            if (d < bestDistance)
            {
                bestDistance = d;
                best = e;
            }
        }
        var worst = bestDistance;
        const int window = 6;
        for (var i = 1; i < later.Count; i++)
        {
            var p = later[i].Relative;
            var localBest = best;
            var localDistance = double.MaxValue;
            for (var k = -window; k <= window; k++)
            {
                var e = best + k;
                if (earlierLoop)
                    e = ((e % edges) + edges) % edges;
                else if (e < 0 || e >= edges)
                    continue;
                var d = EdgeDistance(p, earlier, e);
                if (d < localDistance)
                {
                    localDistance = d;
                    localBest = e;
                }
            }
            best = localBest;
            if (localDistance > worst)
                worst = localDistance;
        }
        return worst;
    }

    private static double EdgeDistance(Vec3 p, IReadOnlyList<ForwardOrbitPath.Point> points, int edge)
    {
        var a = points[edge].Relative;
        var b = points[(edge + 1) % points.Count].Relative;
        var u = b - a;
        var uu = Vec3.Dot(u, u);
        var t = uu > 0.0 ? System.Math.Clamp(Vec3.Dot(p - a, u) / uu, 0.0, 1.0) : 0.0;
        return (p - (a + u * t)).Magnitude;
    }

    /// <summary>The metres one pixel spans at the camera's orbit distance (0 when the view is unknown: nothing then counts as a duplicate).</summary>
    public static double MetresPerPixel(double orbitMetres, double pixelsPerRadian) =>
        pixelsPerRadian > 0.0 && orbitMetres > 0.0 ? orbitMetres / pixelsPerRadian : 0.0;

    /// <summary>
    /// Gives the open lines of <paramref name="lines"/>[<paramref name="from"/>..<paramref name="to"/>) (one path, in the order travelled) a brightness from 1 at the first to
    /// <paramref name="endBrightness"/> at the last, by their share of the drawn points. A closed line (one whole orbit) stays at 1. Nothing changes when no line is open.
    /// </summary>
    public static void ApplyGradient(IReadOnlyList<OrbitLine> lines, int from, int to, float endBrightness = GradientEndBrightness)
    {
        var total = 0;
        for (var i = from; i < to; i++)
            if (!lines[i].Closed && lines[i].Count >= 2)
                total += lines[i].Count - 1;
        if (total <= 0)
            return;
        var done = 0;
        for (var i = from; i < to; i++)
        {
            var line = lines[i];
            if (line.Closed || line.Count < 2)
                continue;
            (line.FadeStart, line.FadeEnd) = SegmentFade(done, line.Count - 1, total, endBrightness);
            done += line.Count - 1;
        }
    }

    /// <summary>The brightness at the start and end of a line of <paramref name="edges"/> edges that follows <paramref name="edgesBefore"/> edges of a path of <paramref name="totalEdges"/>.</summary>
    public static (float Start, float End) SegmentFade(int edgesBefore, int edges, int totalEdges, float endBrightness = GradientEndBrightness)
    {
        if (totalEdges <= 0)
            return (1f, 1f);
        var drop = 1f - endBrightness;
        return (1f - drop * edgesBefore / totalEdges, 1f - drop * (edgesBefore + edges) / totalEdges);
    }

    /// <summary>The brightness of point <paramref name="index"/> of <paramref name="count"/> along a line that fades from <paramref name="start"/> to <paramref name="end"/>.</summary>
    public static float BrightnessAt(float start, float end, int index, int count) =>
        count < 2 ? start : start + (end - start) * index / (count - 1);
}
