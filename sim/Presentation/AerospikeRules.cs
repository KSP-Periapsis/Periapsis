// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using SysMath = System.Math;

namespace Periapsis.Sim.Presentation;

/// <summary>
/// The plume's silhouette for a plug-nozzle (aerospike) engine, in units of the ring radius: ratios of the drawn radius to the ring radius at the waist, in the
/// column behind it and at the tail, and the waist's distance from the ring lip in metres (plan 377).
/// </summary>
public readonly record struct AerospikeShape(double WaistMetres, double WaistRatio, double ColumnRatio, double TailRatio);

/// <summary>
/// The look of an aerospike's exhaust (plan 377, project choices, <c>[H]</c> throughout; nothing is read from the install except the model's shape):
/// it leaves the ring at the full ring width, hugs the spike, bows in to a waist about one engine diameter behind the lip, then runs on as a long, nearly
/// constant-width column. The ambient pressure sets how tight the waist is (the altitude compensation of a plug nozzle): at sea level the air squeezes the
/// plume to a narrow column; in thin air it relaxes, so the waist is shallower and the column wider. The Godot plume shader evaluates the same silhouette as
/// <see cref="RadiusFactor"/>.
/// </summary>
public static class AerospikeRules
{
    /// <summary>Plume length relative to <see cref="ExhaustRules.LengthFromThrust"/>: the column is long next to a bell plume.</summary>
    public const double LengthScale = 1.6;

    /// <summary>Which parts of the ring plume are the spike: a spike narrower than this fraction of the ring is a plug nozzle's.</summary>
    public const double MinRingOverSpike = 2.5;

    /// <summary>The look at an ambient pressure: 0 at sea level (and above), 1 in vacuum, smooth, steep in the thin air where the plume changes most.</summary>
    public static double Relaxation(double ambientPressureAtm) => 1.0 - SysMath.Sqrt(SysMath.Clamp(ambientPressureAtm, 0.0, 1.0));

    /// <summary>The silhouette at an ambient pressure for a ring of the given radius (metres).</summary>
    public static AerospikeShape ShapeAt(double ambientPressureAtm, double ringRadiusMetres)
    {
        var r = Relaxation(ambientPressureAtm);
        return new AerospikeShape(
            WaistMetres: 2.0 * ringRadiusMetres * Lerp(0.85, 1.15, r),
            WaistRatio: Lerp(0.28, 0.72, r),
            ColumnRatio: Lerp(0.30, 0.92, r),
            TailRatio: Lerp(0.27, 1.12, r));
    }

    /// <summary>
    /// The drawn radius over the ring radius at <paramref name="metres"/> along the plume from the ring lip, for a plume of <paramref name="lengthMetres"/>:
    /// 1 at the lip, eased down to <see cref="AerospikeShape.WaistRatio"/> at the waist, then to the column ratio quickly and on to the tail ratio linearly.
    /// </summary>
    public static double RadiusFactor(AerospikeShape shape, double lengthMetres, double metres)
    {
        var s = SysMath.Clamp(metres, 0.0, SysMath.Max(lengthMetres, 1e-6));
        var waist = SysMath.Min(shape.WaistMetres, 0.8 * lengthMetres);
        if (waist <= 1e-6 || s <= waist)
        {
            var u = waist <= 1e-6 ? 1.0 : s / waist;
            var e = u * u * (3.0 - 2.0 * u);
            return 1.0 + (shape.WaistRatio - 1.0) * e;
        }
        var g = (s - waist) / SysMath.Max(lengthMetres - waist, 1e-6);
        return shape.WaistRatio + (shape.ColumnRatio - shape.WaistRatio) * (1.0 - SysMath.Exp(-6.0 * g)) + (shape.TailRatio - shape.ColumnRatio) * g;
    }

    /// <summary>The ring plume's length for the thrust the engine makes now, metres.</summary>
    public static double LengthMetres(double thrustNewtons, double ambientPressureAtm) =>
        LengthScale * ExhaustRules.LengthFromThrust(thrustNewtons, ambientPressureAtm);

    /// <summary>Core and sheath colours: a white-hot core in a red-orange sheath.</summary>
    public static ((double R, double G, double B) Core, (double R, double G, double B) Edge) Colours() =>
        ((1.0, 0.96, 0.86), (1.0, 0.36, 0.09));

    /// <summary>
    /// Whether the model around one nozzle is a plug nozzle, and its measures: a spike narrowing to a point below the thrust transform, inside a ring housing
    /// at least <see cref="MinRingOverSpike"/> times as wide just above it (the toroidal engine's thrust transform sits at the base of the spike, the ring's
    /// lip a little above).
    /// </summary>
    /// <param name="vertices">Each model vertex as (metres below the thrust transform along the exhaust axis, metres from the axis) that belong to this nozzle.</param>
    /// <param name="ringRadiusMetres">The ring's outer radius.</param>
    /// <param name="lipAboveMetres">How far above the thrust transform the ring's lowest wide part is (the plume starts there), metres.</param>
    /// <param name="spikeTipMetres">How far below the thrust transform the spike ends.</param>
    public static bool TryMeasure(IReadOnlyList<(double Below, double Lateral)> vertices, out double ringRadiusMetres, out double lipAboveMetres, out double spikeTipMetres)
    {
        ringRadiusMetres = 0.0;
        lipAboveMetres = 0.0;
        spikeTipMetres = 0.0;
        double spikeBase = 0.0, tip = 0.0, tipLateral = double.MaxValue;
        foreach (var (below, lateral) in vertices)
        {
            if (below <= 0.0)
                continue;
            spikeBase = SysMath.Max(spikeBase, lateral);
            if (below > tip)
            {
                tip = below;
                tipLateral = lateral;
            }
        }
        // A spike: some geometry under the thrust transform, ending narrower than half the width of its base.
        if (tip < 0.15 || spikeBase < 0.02 || tipLateral > 0.5 * spikeBase)
            return false;
        double ring = 0.0;
        foreach (var (below, lateral) in vertices)
        {
            if (below <= 0.02 && below >= -0.8)
                ring = SysMath.Max(ring, lateral);
        }
        if (ring < MinRingOverSpike * spikeBase || ring < 0.15)
            return false;
        // The lip: the lowest vertex that is nearly as wide as the ring.
        var lip = double.MaxValue;
        foreach (var (below, lateral) in vertices)
        {
            if (below <= 0.02 && below >= -0.8 && lateral >= 0.9 * ring)
                lip = SysMath.Min(lip, -below);
        }
        ringRadiusMetres = ring;
        lipAboveMetres = SysMath.Max(0.0, lip);
        spikeTipMetres = tip;
        return true;
    }

    private static double Lerp(double a, double b, double t) => a + (b - a) * SysMath.Clamp(t, 0.0, 1.0);
}
