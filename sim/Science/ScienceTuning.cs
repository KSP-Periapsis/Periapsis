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
        ("usage masks (ScienceUsage)", "[H]", "docs/33 section 9: the install states the masks, never their bits; read from the pods' 5 / -1 and the probe parts' 1 / 8"),
        ("result text pick order and the stable pick among repeats", "[H]", "docs/33 section 8: key shapes counted in ScienceDefs.cfg; the original's pick rule is not in the data"),
        ("value estimate (ScienceValueEstimate)", "[P]", "career step 05 doc: baseValue x situation multiplier, capped, x recovery or xmitDataScalar; step 06 owns the real rule"),
        ("reset of a non-rerunnable experiment needs a person outside", "[H]", "docs/33 section 9: no key states it; owner observation of the goo"),
        ("an experiment is in reach of a person outside within interactionRange of the part's surface", "[H]", "docs/33 section 9: the key gives metres, not what they are measured from"),
        ("transmission is packet by packet, a packet needs its charge in the pool", "[P]", "docs/33 section 10: packet size, interval and charge are data; stalling for lack of charge is ours"),
        ("lab: Mits per second and science per Mit (ScienceLabRules)", "[P]", "docs/33 section 11: the converter keys are data; how they combine is not; owner observation of the lab's rate needed"),
        ("a scientist counts as one star", "[H]", "no crew experience levels in the sim"),
    };
}
