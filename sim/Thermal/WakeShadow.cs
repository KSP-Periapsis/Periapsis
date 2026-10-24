// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Thermal;

/// <summary>
/// Plan 576: a part that sits in the wake of a wider part ahead of it along the flow (a capsule and a science module behind a heat shield)
/// is not hit by the flow, whatever angle the stack flies at. The drag occlusion only covers the faces two attached parts touch; this
/// covers the rest of the shadow. Each part's silhouette seen along the flow is a disc of the same area (its windward cube area, before
/// occlusion); a part's exposed area is scaled by the share of its disc that lies behind the disc of a part further upstream (the largest
/// share over the upstream parts; no allocation, the factors go into the caller's array).
/// </summary>
public static class WakeShadow
{
    /// <summary>A part must be this much further upstream along the flow (m) to shade another.</summary>
    public const double UpstreamMargin = 0.05;

    /// <summary>
    /// Plan 578 [P]: the flow area (m^2) a part wholly in a wake still presents, at most its windward silhouette, scaled by the share of
    /// the part that is covered. The capsule reading's chute, wholly behind the pod, reached 907 K with the flow at 5,800 K: its skin
    /// balance (heat to its interior and to the sky) needs about 110 kW, a flow area of about 0.1 m^2 (its silhouette is 0.28 m^2); 0.13
    /// puts the run's chute skin on the reading's peak (914 K against 907 K).
    /// An absolute area, not a share: a share of the part (0.11 of its faces, or 0.35 of its silhouette) made plan 576's science
    /// module, which is wider and sits behind a heat shield, overheat again (0.60 to 0.70 of its limit against 0.23 to 0.35).
    /// Applies only to parts the flow could reach (not to a part in a closed bay or fairing).
    /// </summary>
    public const double LeakAreaSquareMetres = 0.13;

    /// <summary>The per-part numbers of one call, kept per thread (the arrays are reused, a call makes none once they are long enough).</summary>
    private sealed class Scratch
    {
        public Vec3[] Positions = Array.Empty<Vec3>();
        public double[] Along = Array.Empty<double>();
        public double[] Radius = Array.Empty<double>();
        public bool[] Counts = Array.Empty<bool>();

        public void Ensure(int n)
        {
            if (Positions.Length >= n)
                return;
            Positions = new Vec3[n];
            Along = new double[n];
            Radius = new double[n];
            Counts = new bool[n];
        }
    }

    [ThreadStatic]
    private static Scratch? _scratch;

    /// <summary>
    /// Plan 621 [P]: the share of its own silhouette a part other than a chute keeps in a wake (at most <see cref="LeakAreaSquareMetres"/>).
    /// The absolute leak gave a 0.6 m reaction wheel behind a shielded pod 0.13 m2, its whole silhouette, and it reached 0.80 of its skin limit.
    /// </summary>
    public const double OtherLeakShare = 0.05;

    /// <summary>
    /// Writes into <paramref name="factor"/>[k] the share of part k's exposed area that stays (1 = in the open, 0 = wholly in a wake).
    /// <paramref name="windward"/>[k] is its unoccluded area seen along the flow; <paramref name="eligible"/>[k] is false for a part with
    /// no cube (its factor is 1). Positions and <paramref name="flowDirection"/> (the vessel's motion through the air) share one frame.
    /// </summary>
    public static void Compute(IReadOnlyList<CraftAssemblyPart> parts, Vec3 flowDirection, double[] windward, bool[] eligible, double[] factor)
    {
        var n = parts.Count;
        var v = flowDirection.SqrMagnitude > 0 ? flowDirection.Normalized : Vec3.Zero;
        for (var k = 0; k < n; k++)
            factor[k] = 1.0;
        if (v.SqrMagnitude <= 0)
            return;
        // Plan 618: what a pair test reads of a part (its place, how far along the flow it is, its disc radius) is worked out once for each part, not once for each pair: the pair loop over
        // 600 parts is 360,000 tests, 6 ms on a stage press and again whenever the flow turns by a degree. The same numbers, the same order of arithmetic, so the same factors.
        var scratch = _scratch ??= new Scratch();
        scratch.Ensure(n);
        var positions = scratch.Positions;
        var along = scratch.Along;
        var radius = scratch.Radius;
        var counts = scratch.Counts;
        for (var k = 0; k < n; k++)
        {
            counts[k] = eligible[k] && windward[k] > 0;
            if (!counts[k])
                continue;
            var pk = parts[k].LocalPose.Position;
            positions[k] = pk;
            along[k] = Vec3.Dot(pk, v);
            radius[k] = System.Math.Sqrt(windward[k] / System.Math.PI);
        }
        for (var j = 0; j < n; j++)
        {
            if (!counts[j])
                continue;
            var pj = positions[j];
            var rj = radius[j];
            var aj = along[j];
            var cover = 0.0;
            for (var i = 0; i < n; i++)
            {
                if (i == j || !counts[i])
                    continue;
                var pi = positions[i];
                if (along[i] < aj + UpstreamMargin)
                    continue;
                var ri = radius[i];
                var d = pj - pi;
                var lateral = d - v * Vec3.Dot(d, v);
                var dist = lateral.Magnitude;
                double share;
                if (dist + rj <= ri)
                    share = 1.0;
                else if (dist >= ri + rj)
                    share = 0.0;
                else
                    share = (ri + rj - dist) / (2.0 * rj);
                if (share > cover)
                    cover = share;
                if (cover >= 1.0)
                    break;
            }
            factor[j] = 1.0 - System.Math.Min(cover, 1.0);
        }
    }
}
