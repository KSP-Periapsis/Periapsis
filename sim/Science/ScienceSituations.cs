// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;

namespace Periapsis.Sim.Science;

/// <summary>What the classifier needs to know about a vessel at an instant (plan 404).</summary>
/// <param name="AltitudeAboveSeaLevelMetres">Distance above the body's sea-level datum.</param>
/// <param name="Landed">Resting on the ground or on a building.</param>
/// <param name="InWater">Floating, sinking or resting in the sea (the splashed case).</param>
/// <param name="AtmosphereTopMetres">The body's atmosphere top above sea level; zero or less for an airless body.</param>
/// <param name="FlyingThresholdMetres">The body's flying low / flying high boundary.</param>
/// <param name="SpaceThresholdMetres">The body's in space low / in space high boundary.</param>
public readonly record struct ScienceSituationInput(
    double AltitudeAboveSeaLevelMetres,
    bool Landed,
    bool InWater,
    double AtmosphereTopMetres,
    double FlyingThresholdMetres,
    double SpaceThresholdMetres);

/// <summary>
/// The situation classifier (plan 404, <c>docs/33</c> section 5). Pure. On the ground it is landed, or splashed when the
/// vessel is in the sea. Off the ground, over a body with an atmosphere, below the atmosphere top it is flying (low below the
/// body's flying threshold, high from it); at or above the atmosphere top, and always over an airless body, it is in space (low below
/// the body's space threshold, high from it). Passing the previous situation applies <see cref="ScienceTuning.HysteresisFraction"/>
/// to each boundary the vessel is near, so the result does not flip on noise.
/// </summary>
public static class ScienceSituations
{
    /// <summary>Classifies one instant; <paramref name="previous"/> null means no history (exact boundaries).</summary>
    public static ScienceSituation Classify(in ScienceSituationInput input, ScienceSituation? previous = null,
        double hysteresisFraction = ScienceTuning.HysteresisFraction)
    {
        if (input.InWater)
            return ScienceSituation.Splashed;
        if (input.Landed)
            return ScienceSituation.Landed;

        var altitude = input.AltitudeAboveSeaLevelMetres;
        var h = System.Math.Max(0.0, hysteresisFraction);
        var wasFlying = previous is ScienceSituation.FlyingLow or ScienceSituation.FlyingHigh;
        var wasSpace = previous is ScienceSituation.InSpaceLow or ScienceSituation.InSpaceHigh;

        if (input.AtmosphereTopMetres > 0)
        {
            var top = input.AtmosphereTopMetres;
            var topEdge = wasFlying ? top * (1.0 + h) : wasSpace ? top * (1.0 - h) : top;
            if (altitude < topEdge)
            {
                var edge = input.FlyingThresholdMetres;
                var highEdge = previous == ScienceSituation.FlyingHigh ? edge * (1.0 - h)
                    : previous == ScienceSituation.FlyingLow ? edge * (1.0 + h) : edge;
                return altitude >= highEdge ? ScienceSituation.FlyingHigh : ScienceSituation.FlyingLow;
            }
        }

        var space = input.SpaceThresholdMetres;
        var spaceEdge = previous == ScienceSituation.InSpaceHigh ? space * (1.0 - h)
            : previous == ScienceSituation.InSpaceLow ? space * (1.0 + h) : space;
        return altitude >= spaceEdge ? ScienceSituation.InSpaceHigh : ScienceSituation.InSpaceLow;
    }
}

/// <summary>Remembers the last situation so <see cref="ScienceSituations.Classify"/> can apply its hysteresis.</summary>
public sealed class ScienceSituationTracker
{
    private ScienceSituation? _last;

    /// <summary>The situation the last <see cref="Update"/> returned, or null before the first.</summary>
    public ScienceSituation? Last => _last;

    /// <summary>Classifies with the remembered situation and remembers the result.</summary>
    public ScienceSituation Update(in ScienceSituationInput input)
    {
        var s = ScienceSituations.Classify(input, _last);
        _last = s;
        return s;
    }

    /// <summary>Forgets the history (a vessel switch, a teleport).</summary>
    public void Reset() => _last = null;
}
