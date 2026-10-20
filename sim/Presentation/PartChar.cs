// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using Periapsis.Data.Parts;

namespace Periapsis.Sim.Presentation;

/// <summary>
/// The char of an ablative heat shield as the colour its surface is multiplied by (plan 448). The config's burn colour curves are read at the fraction of ablator
/// left (<see cref="CharSpec"/>) and the colour is applied as a darkening: <c>1 - alpha (1 - burn)</c> per channel, so a full shield (burn white) is
/// untouched and a spent one (burn black, alpha 0.8) draws at a fifth of its brightness <b>[H: the original's shader does the mixing; this is the same direction and
/// strength read from the config's alpha]</b>.
/// </summary>
public static class PartChar
{
    /// <summary>The per-channel multiplier of the part's colour for the ablator left (0..1 of full); 1 means unchanged.</summary>
    public static (float R, float G, float B) Multiplier(CharSpec spec, double ablatorFraction)
    {
        if (spec is null)
            throw new ArgumentNullException(nameof(spec));
        var (r, g, b, a) = spec.ColourAt(ablatorFraction);
        return (Mix(r, a), Mix(g, a), Mix(b, a));
    }

    private static float Mix(float burn, float alpha) => 1f - alpha * (1f - burn);
}
