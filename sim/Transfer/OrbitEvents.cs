// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Orbit;

namespace Periapsis.Sim.Transfer;

/// <summary>One crossing of a sphere-of-influence boundary on a predicted path.</summary>
/// <param name="Ut">When the path crosses it.</param>
/// <param name="FromBodyId">The body whose sphere the path leaves.</param>
/// <param name="ToBodyId">The body whose sphere it enters (the parent's when leaving).</param>
/// <param name="Entering">True when the path enters a body's sphere (an encounter), false when it leaves one for its parent's.</param>
public readonly record struct SoiCrossing(double Ut, int FromBodyId, int ToBodyId, bool Entering);

/// <summary>When the events an alarm waits for happen: the times of a vessel's apsides and of its sphere-of-influence crossings. Pure functions of an orbit or a predicted path.</summary>
public static class OrbitEvents
{
    /// <summary>An orbit rounder than this has no apsis worth an alarm.</summary>
    public const double MinEccentricity = 1e-4;

    /// <summary>
    /// The time of the next periapsis (or apoapsis) of a bound orbit after <paramref name="nowUt"/>; null for an open orbit (the apoapsis has none, the periapsis may already be past), a
    /// circular one or a body without a mu.
    /// </summary>
    public static double? NextApsisUt(OrbitalElements elements, double mu, double nowUt, bool apoapsis)
    {
        if (mu <= 0.0 || elements.SemiMajorAxis <= 0.0 || elements.Eccentricity >= 1.0 || elements.Eccentricity < MinEccentricity)
            return null;
        var n = TwoBody.MeanMotion(mu, elements.SemiMajorAxis);
        if (n <= 0.0)
            return null;
        var mean = OrbitalMath.WrapTwoPi(elements.MeanAnomaly + n * (nowUt - elements.Epoch));
        var target = apoapsis ? System.Math.PI : 0.0;
        var ahead = OrbitalMath.WrapTwoPi(target - mean);
        return nowUt + ahead / n;
    }

    /// <summary>
    /// The sphere-of-influence crossings of a sampled path in order: the vessel's own segment ends where it reaches <see cref="ForwardOrbitPath.Result.NextBodyId"/>, and each patch after it ends at its
    /// <see cref="ForwardOrbitPath.Patch.ExitUt"/> when it leaves again. A closed orbit that never crosses gives none.
    /// </summary>
    public static IReadOnlyList<SoiCrossing> SoiCrossings(ForwardOrbitPath.Result path, IReadOnlyList<BodyRecord> bodies, int currentBodyId)
    {
        var list = new List<SoiCrossing>();
        if (path.NextBodyId is not int next || path.Current.Count == 0)
            return list;
        var from = currentBodyId;
        // Plan 1587: an encounter some revolutions on is entered where the path's crossing is, not at the end of the one revolution the segment draws.
        list.Add(new SoiCrossing(path.Crossing?.Ut ?? path.Current[^1].Ut, from, next, IsChildOf(bodies, next, from)));
        foreach (var patch in path.Patches)
        {
            if (patch.ExitUt is not double exit)
                break;
            var parent = ParentOf(bodies, patch.BodyId);
            if (parent is null)
                break;
            list.Add(new SoiCrossing(exit, patch.BodyId, parent.Value, Entering: false));
        }
        return list;
    }

    /// <summary>The first crossing after <paramref name="afterUt"/>, or null.</summary>
    public static SoiCrossing? NextSoiCrossing(ForwardOrbitPath.Result path, IReadOnlyList<BodyRecord> bodies, int currentBodyId, double afterUt)
    {
        foreach (var crossing in SoiCrossings(path, bodies, currentBodyId))
        {
            if (crossing.Ut > afterUt)
                return crossing;
        }
        return null;
    }

    private static int? ParentOf(IReadOnlyList<BodyRecord> bodies, int id)
    {
        foreach (var body in bodies)
        {
            if (body.Id == id)
                return body.ParentId;
        }
        return null;
    }

    private static bool IsChildOf(IReadOnlyList<BodyRecord> bodies, int child, int parent) => ParentOf(bodies, child) == parent;

    /// <summary>The words of an SOI alarm's title: "Vessel enters Mun's sphere of influence" or "leaves Kerbin's".</summary>
    public static string SoiTitle(string? vessel, SoiCrossing crossing, Func<int, string> bodyName)
    {
        var who = string.IsNullOrWhiteSpace(vessel) ? Periapsis.Data.Localization.OwnText.Get("#PERI_al_vessel") : vessel!;
        return crossing.Entering
            ? Periapsis.Data.Localization.OwnText.Get("#PERI_al_soi_enter", who, bodyName(crossing.ToBodyId))
            : Periapsis.Data.Localization.OwnText.Get("#PERI_al_soi_leave", who, bodyName(crossing.FromBodyId));
    }
}
