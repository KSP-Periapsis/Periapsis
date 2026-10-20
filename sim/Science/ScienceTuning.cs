// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Sim.Science;

/// <summary>
/// The numbers of the science rules that no install data states (plan 404). One table with a source column, so a measurement
/// can replace a value without a code change. Everything else the step uses (thresholds, multipliers, masks) is read from the install.
/// </summary>
public static class ScienceTuning
{
    /// <summary>
    /// <c>[H]</c> The relative band around a situation boundary inside which the previous situation holds: a craft at 18,000 m
    /// that bobs by a few metres must not alternate between flying low and flying high. 1 % of the boundary altitude. Nothing in the
    /// data says the original does this; the step doc asks for it. An owner observation (watch the experiment title at a boundary)
    /// can replace it, down to 0.
    /// </summary>
    public const double HysteresisFraction = 0.01;

    /// <summary>Source column for the table above and the rules around it.</summary>
    public static readonly (string Name, string Confidence, string Source)[] Sources =
    {
        ("HysteresisFraction", "[H]", "career step 04 asks for hysteresis; no data states a value"),
        ("body multipliers, seven slots", "[P]", "docs/33 section 3: position and shape in each body object; slot labels not stated by the data"),
        ("flying and space thresholds", "[P]", "docs/33 section 3: the two floats after the multipliers; meaning from position and size"),
        ("airless bodies have no flying", "[P]", "docs/33 section 5: the flying threshold is stored for every body, flying needs an atmosphere"),
    };
}
