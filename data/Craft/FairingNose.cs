// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;

namespace Periapsis.Data.Craft;

/// <summary>
/// The rounded nose that closes a fairing shell (plan 526). A shell built to its narrowest ring ends in a flat top; the original's fairing ends in a smooth tip. The nose is a cubic curve from the
/// last section to the axis: it leaves the last section along the last segment's direction (tangent-continuous with the shell below), arrives at the axis square to it (no point, no kink), and
/// rises <see cref="HeightFactor"/> times the last radius. Pure shape; the shell builder draws it, nothing else reads it.
/// </summary>
public static class FairingNose
{
    /// <summary>Rings in the nose.</summary>
    public const int Steps = 6;

    /// <summary>Nose height as a multiple of the last ring's radius.</summary>
    public const double HeightFactor = 1.0;

    /// <summary>
    /// The sections after <paramref name="last"/>, ending on the axis (radius 0). Empty when <paramref name="last"/> is already on the axis. <paramref name="previous"/> gives the shell's direction at
    /// <paramref name="last"/> (null: straight up).
    /// </summary>
    public static IReadOnlyList<FairingSection> Rings(FairingSection? previous, FairingSection last, int steps = Steps)
    {
        var r0 = last.Radius;
        if (r0 < 1e-4 || steps < 2)
            return Array.Empty<FairingSection>();
        var length = r0 * HeightFactor;
        // Unit direction of the shell's last segment in (height, radius); a segment that turns downward or outward is held to upward-and-not-widening.
        double dh = 1, dr = 0;
        if (previous is { } p)
        {
            var h = last.Height - p.Height;
            var r = last.Radius - p.Radius;
            var n = Math.Sqrt(h * h + r * r);
            if (n > 1e-9 && h > 0)
            {
                dh = h / n;
                dr = Math.Min(0.0, r / n);
                n = Math.Sqrt(dh * dh + dr * dr);
                dh /= n;
                dr /= n;
            }
        }
        // Bezier (height, radius): P0 last, P1 along the shell's direction, P2 above the axis end pulled in, P3 on the axis, arriving along -radius.
        var p0 = (H: last.Height, R: r0);
        var p3 = (H: last.Height + length, R: 0.0);
        var reach = length * 0.5;
        var p1 = (H: p0.H + dh * reach, R: Math.Max(0.0, p0.R + dr * reach));
        var p2 = (H: p3.H, R: r0 * 0.5);
        var result = new List<FairingSection>(steps);
        for (var i = 1; i <= steps; i++)
        {
            var t = (double)i / steps;
            var u = 1 - t;
            var h = u * u * u * p0.H + 3 * u * u * t * p1.H + 3 * u * t * t * p2.H + t * t * t * p3.H;
            var r = i == steps ? 0.0 : u * u * u * p0.R + 3 * u * u * t * p1.R + 3 * u * t * t * p2.R + t * t * t * p3.R;
            result.Add(new FairingSection(h, Math.Max(0.0, r)));
        }
        return result;
    }
}
