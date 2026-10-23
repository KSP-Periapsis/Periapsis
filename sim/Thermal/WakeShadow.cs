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
        for (var j = 0; j < n; j++)
        {
            if (!eligible[j] || windward[j] <= 0)
                continue;
            var pj = parts[j].LocalPose.Position;
            var rj = System.Math.Sqrt(windward[j] / System.Math.PI);
            var aj = Vec3.Dot(pj, v);
            var cover = 0.0;
            for (var i = 0; i < n; i++)
            {
                if (i == j || !eligible[i] || windward[i] <= 0)
                    continue;
                var pi = parts[i].LocalPose.Position;
                if (Vec3.Dot(pi, v) < aj + UpstreamMargin)
                    continue;
                var ri = System.Math.Sqrt(windward[i] / System.Math.PI);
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
