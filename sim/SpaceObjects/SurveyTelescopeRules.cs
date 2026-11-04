// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;

namespace Periapsis.Sim.SpaceObjects;

/// <summary>What the infrared survey telescope is doing (docs/41 section 10.1).</summary>
public enum SurveyTelescopeStatus
{
    /// <summary>Switched off (<c>#autoLOC_6002289</c>).</summary>
    Off,

    /// <summary>On, but no part of the vessel generates power (<c>#autoLOC_6002293</c>).</summary>
    NoPower,

    /// <summary>On, but no antenna to send what it gathers (<c>#autoLOC_6002294</c>).</summary>
    NoAntenna,

    /// <summary>On, but the vessel is not on an orbit about the star (<c>#autoLOC_6002295</c>).</summary>
    NotSolar,

    /// <summary>On, but its orbit passes near no planet's (<c>#autoLOC_6002292</c>).</summary>
    Misaligned,

    /// <summary>Mapping the objects that pass near a planet (<c>#autoLOC_6002291</c>).</summary>
    Mapping,
}

/// <summary>
/// Plan 1465 (docs/41 section 10.1): the survey telescope's own on and off, and the planet it maps. The install's texts (<c>#autoLOC_6002281</c> to <c>6002295</c>) say that the telescope
/// starts and stops "object tracking", that it "cannot activate without a power generator", "without an antenna", and "needs to be activated on a solar orbit", and that it reads "Mapping &lt;body&gt;" or
/// "Misaligned with &lt;body&gt;"; they carry no number, so the order of the checks and the way a body is chosen are <c>[H]</c>.
/// </summary>
public static class SurveyTelescopeRules
{
    /// <summary>The key of the start action's text, "Start Object Tracking" [C].</summary>
    public const string StartKey = "#autoLOC_6002281";

    /// <summary>The key of the stop action's text, "Stop Object Tracking" [C].</summary>
    public const string StopKey = "#autoLOC_6002286";

    /// <summary>The key of the "Mapping &lt;&lt;1&gt;&gt;" line [C].</summary>
    public const string MappingKey = "#autoLOC_6002291";

    /// <summary>The key of the "Misaligned with &lt;&lt;1&gt;&gt;" line [C].</summary>
    public const string MisalignedKey = "#autoLOC_6002292";

    /// <summary>The status from what the vessel has; the first failing check names the refusal [H] (switch, power, antenna, orbit, alignment: the order of the install's texts).</summary>
    public static SurveyTelescopeStatus Status(bool on, bool hasPower, bool hasAntenna, bool onSolarOrbit, bool alignedWithBody)
    {
        if (!on)
            return SurveyTelescopeStatus.Off;
        if (!hasPower)
            return SurveyTelescopeStatus.NoPower;
        if (!hasAntenna)
            return SurveyTelescopeStatus.NoAntenna;
        if (!onSolarOrbit)
            return SurveyTelescopeStatus.NotSolar;
        return alignedWithBody ? SurveyTelescopeStatus.Mapping : SurveyTelescopeStatus.Misaligned;
    }

    /// <summary>The install's key for a status that is not a body line: "Off" 6002289, "Error" 6002290 for a missing part or orbit (whose own sentence is the reason).</summary>
    public static string KeyOf(SurveyTelescopeStatus status) => status switch
    {
        SurveyTelescopeStatus.Off => "#autoLOC_6002289",
        SurveyTelescopeStatus.NoPower or SurveyTelescopeStatus.NoAntenna or SurveyTelescopeStatus.NotSolar => "#autoLOC_6002290",
        SurveyTelescopeStatus.Misaligned => MisalignedKey,
        _ => MappingKey,
    };

    /// <summary>The sentence that says why a telescope cannot activate (<c>6002293</c>, <c>6002294</c>, <c>6002295</c>, with the part's name for &lt;&lt;1&gt;&gt;), or null.</summary>
    public static string? ReasonKey(SurveyTelescopeStatus status) => status switch
    {
        SurveyTelescopeStatus.NoPower => "#autoLOC_6002293",
        SurveyTelescopeStatus.NoAntenna => "#autoLOC_6002294",
        SurveyTelescopeStatus.NotSolar => "#autoLOC_6002295",
        _ => null,
    };

    /// <summary>
    /// The planet a telescope maps [H]: of the planets whose band the telescope's orbit passes near (<see cref="SpaceObjectRules.PassesNear"/>), the one whose orbit is nearest the telescope's own
    /// size (smallest ratio of the larger semi-major axis to the smaller); -1 when it passes near none.
    /// </summary>
    public static int MappedBody(double semiMajorAxis, double eccentricity, IReadOnlyList<double> planetSemiMajorAxes)
    {
        var best = -1;
        var bestRatio = double.PositiveInfinity;
        var a = System.Math.Abs(semiMajorAxis);
        for (var i = 0; i < planetSemiMajorAxes.Count; i++)
        {
            var p = planetSemiMajorAxes[i];
            if (!(p > 0.0) || !SpaceObjectRules.PassesNear(semiMajorAxis, eccentricity, p))
                continue;
            var ratio = System.Math.Max(a, p) / System.Math.Min(a, p);
            if (ratio < bestRatio)
            {
                bestRatio = ratio;
                best = i;
            }
        }
        return best;
    }

    /// <summary>
    /// Whether a spawn pass makes one more object for a group around a telescope's planet [H]: the spawn time has come (or was never set) and the group's untracked objects are under its ceiling
    /// (<see cref="SpaceObjectRules.PerSurveyTelescopeUntracked"/> a telescope; the install's <c>perSentinelSpawnGroupMaxLimit</c>). Unlike the home group it has no minimum to fill at once.
    /// </summary>
    public static bool GroupSpawnDue(double universalTime, int untracked, double nextSpawnUt, int ceiling) =>
        untracked < ceiling && (double.IsNaN(nextSpawnUt) || universalTime >= nextSpawnUt);
}
