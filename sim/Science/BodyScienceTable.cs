// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Science;

namespace Periapsis.Sim.Science;

/// <summary>
/// Per-body science multipliers and altitude thresholds (plan 404, <c>docs/33</c> section 3), keyed by body name. Built once at
/// load from <see cref="BodyScienceReader"/>; the confidence of each column is in <see cref="ScienceTuning.Sources"/>.
/// </summary>
public sealed class BodyScienceTable
{
    private readonly IReadOnlyDictionary<string, BodyScienceValues> _byName;

    public BodyScienceTable(IReadOnlyDictionary<string, BodyScienceValues> byName)
    {
        _byName = byName ?? throw new ArgumentNullException(nameof(byName));
    }

    /// <summary>Number of bodies with a block.</summary>
    public int Count => _byName.Count;

    /// <summary>The body's block, or null.</summary>
    public BodyScienceValues? Find(string bodyName) => bodyName != null && _byName.TryGetValue(bodyName, out var v) ? v : null;

    /// <summary>The multiplier of a situation at a body (0 when the body has no block).</summary>
    public double Multiplier(string bodyName, ScienceSituation situation) =>
        Find(bodyName)?.MultiplierFor(situation.ToMask()) ?? 0.0;

    /// <summary>
    /// The classifier input for a vessel at <paramref name="bodyName"/>: its thresholds from the table (a body with no block gets
    /// none, so everything off the ground reads as in space high).
    /// </summary>
    public ScienceSituationInput InputFor(string bodyName, double altitudeAboveSeaLevel, bool landed, bool inWater, double atmosphereTop)
    {
        var v = Find(bodyName);
        return new ScienceSituationInput(altitudeAboveSeaLevel, landed, inWater, atmosphereTop,
            v?.FlyingAltitudeThreshold ?? 0.0, v?.SpaceAltitudeThreshold ?? 0.0);
    }
}
