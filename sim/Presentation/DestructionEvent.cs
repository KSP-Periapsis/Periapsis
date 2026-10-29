// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;
using Periapsis.Sim.Math;
using SysMath = System.Math;

namespace Periapsis.Sim.Presentation;

/// <summary>
/// Plan 480: something the ground (or its own heat) destroyed, for the head to show as a fireball and a boom: a whole piece of debris, parts torn off a piece, a crashed craft or an overheated
/// part. The place is body-fixed (metres from the body's centre, turning with it) so a head can hang the effect on the body and it stays where the wreck fell.
/// </summary>
/// <param name="BodyId">The body the thing was over.</param>
/// <param name="BodyFixedPosition">Where it was, body-fixed metres from the centre.</param>
/// <param name="MassKg">The destroyed parts' mass (dry and their share of the propellant), kg.</param>
/// <param name="FuelKg">The propellant the destroyed parts held, kg (inside <paramref name="MassKg"/>).</param>
/// <param name="ReachMetres">How far the destroyed thing reached from its middle, metres (its size).</param>
/// <param name="Primary">True for the controlled vessel (its crash sound is the flight sound's own, so the head draws the fire only).</param>
public readonly record struct DestructionEvent(int BodyId, Vec3 BodyFixedPosition, double MassKg, double FuelKg, double ReachMetres, bool Primary);

/// <summary>
/// Plan 480: how big an explosion is and how many are drawn. All of it is a project choice (the original's numbers are not in the data): the fireball's radius and the boom's level follow the
/// cube root of an energy proxy, the mass plus <see cref="FuelEnergyWeight"/> times the fuel left, with the part's size as a floor; a frame's destructions are merged to at most
/// <see cref="MaxEffectsPerFrame"/> so a big crash is one big fireball, not forty.
/// </summary>
public static class ExplosionRules
{
    /// <summary>How much more a kilogram of propellant counts than a kilogram of metal. Project choice.</summary>
    public const double FuelEnergyWeight = 3.0;

    /// <summary>The energy proxy, kg, that gives a scale of 1 (a medium tank with a little fuel left). Project choice.</summary>
    public const double UnitEnergyKg = 400.0;

    /// <summary>The smallest and largest scale. Project choice.</summary>
    public const double MinScale = 0.35, MaxScale = 5.0;

    /// <summary>The fireball's radius at scale 1, metres. Project choice.</summary>
    public const double UnitRadiusMetres = 3.5;

    /// <summary>Destructions closer together than this, metres, in one frame are one explosion.</summary>
    public const double MergeRadiusMetres = 40.0;

    /// <summary>The most explosions drawn from one frame's destructions.</summary>
    public const int MaxEffectsPerFrame = 4;

    /// <summary>Plan 729 <c>[H]</c>: a crash records one destruction per destroyed part (at most <see cref="DemoFreePlaySession.MaxCrashExplosions"/>), so the head merges only destructions this close (metres).</summary>
    public const double CrashMergeRadiusMetres = 4.0;

    /// <summary>Plan 729 <c>[H]</c>: the most explosions drawn from one frame's destructions (the plan's 8): several parts of a crashed craft are several fireballs, a whole stage of forty is not forty.</summary>
    public const int CrashMaxEffectsPerFrame = 8;

    /// <summary>The scale at and above which the large boom clip is used instead of a debris one.</summary>
    public const double LargeBoomScale = 1.2;

    /// <summary>The energy proxy of a destruction, kg.</summary>
    public static double EnergyKg(double massKg, double fuelKg) => SysMath.Max(massKg, 0.0) + FuelEnergyWeight * SysMath.Max(fuelKg, 0.0);

    /// <summary>The explosion's scale from its mass, fuel and size: the cube root of the energy over <see cref="UnitEnergyKg"/>, never under a size floor (a big light part still makes a fair fireball).</summary>
    public static double Scale(double massKg, double fuelKg, double reachMetres)
    {
        var fromEnergy = SysMath.Cbrt(EnergyKg(massKg, fuelKg) / UnitEnergyKg);
        var fromSize = SysMath.Max(reachMetres, 0.0) * 0.12;
        return SysMath.Clamp(SysMath.Max(fromEnergy, fromSize), MinScale, MaxScale);
    }

    /// <summary>The fireball's radius, metres.</summary>
    public static double RadiusMetres(double scale) => UnitRadiusMetres * scale;

    /// <summary>How long the fireball lasts, seconds: bigger ones burn longer.</summary>
    public static double DurationSeconds(double scale) => 0.8 + 0.5 * scale;

    /// <summary>The boom's volume, 0..1, before the effects slider.</summary>
    public static double BoomVolume(double scale) => SysMath.Clamp(0.3 + 0.18 * scale, 0.3, 1.0);

    /// <summary>The boom's pitch: bigger is deeper.</summary>
    public static double BoomPitch(double scale) => SysMath.Clamp(1.3 - 0.15 * scale, 0.7, 1.25);

    /// <summary>The install's clip for a boom of this scale: the large one from <see cref="LargeBoomScale"/> up, else one of the two debris ones by <paramref name="variant"/>.</summary>
    public static string BoomClip(double scale, int variant) =>
        scale >= LargeBoomScale ? "Squad/Sounds/sound_explosion_large" : (variant & 1) == 0 ? "Squad/Sounds/sound_explosion_debris1" : "Squad/Sounds/sound_explosion_debris2";

    /// <summary>
    /// A frame's destructions, merged: those over the same body within <see cref="MergeRadiusMetres"/> of one another join (mass, fuel and reach add, the place is the mass-weighted middle; a
    /// merged group is primary only when all of it is), then, while more than <paramref name="cap"/> remain, the two nearest join. The input order does not matter to the result's total mass.
    /// </summary>
    public static List<DestructionEvent> Merge(IReadOnlyList<DestructionEvent> events, int cap = MaxEffectsPerFrame, double mergeRadiusMetres = MergeRadiusMetres)
    {
        var groups = new List<DestructionEvent>();
        foreach (var e in events)
        {
            var joined = false;
            for (var i = 0; i < groups.Count && !joined; i++)
            {
                if (groups[i].BodyId == e.BodyId && (groups[i].BodyFixedPosition - e.BodyFixedPosition).Magnitude <= mergeRadiusMetres)
                {
                    groups[i] = Join(groups[i], e);
                    joined = true;
                }
            }
            if (!joined)
                groups.Add(e);
        }
        while (groups.Count > SysMath.Max(cap, 1))
        {
            // Join the closest pair (over one body when there is one; the nearest pair overall otherwise).
            int bi = 0, bj = 1;
            var best = double.MaxValue;
            for (var i = 0; i < groups.Count; i++)
                for (var j = i + 1; j < groups.Count; j++)
                {
                    var d = groups[i].BodyId == groups[j].BodyId ? (groups[i].BodyFixedPosition - groups[j].BodyFixedPosition).Magnitude : double.MaxValue / 2.0;
                    if (d < best)
                    {
                        best = d;
                        bi = i;
                        bj = j;
                    }
                }
            groups[bi] = Join(groups[bi], groups[bj]);
            groups.RemoveAt(bj);
        }
        return groups;
    }

    private static DestructionEvent Join(DestructionEvent a, DestructionEvent b)
    {
        var total = a.MassKg + b.MassKg;
        var wa = total > 0.0 ? a.MassKg / total : 0.5;
        var position = a.BodyFixedPosition * wa + b.BodyFixedPosition * (1.0 - wa);
        return new DestructionEvent(a.BodyId, position, total, a.FuelKg + b.FuelKg, SysMath.Max(a.ReachMetres, b.ReachMetres), a.Primary && b.Primary);
    }
}
