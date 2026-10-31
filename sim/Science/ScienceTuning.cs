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
        ("value estimate (ScienceValueEstimate)", "[P]", "career step 05 doc: baseValue x situation multiplier, capped, x recovery or xmitDataScalar; the face value on an event, the points are the ledger's (next rows)"),
        ("subject cap = scienceCap x situation multiplier (ScienceSubjectValue.Cap)", "[P]", "career step 06 doc: 'the cap scaled by the body or situation multiplier'; the data states scienceCap and the multipliers, not how they combine; owner observation of a full return needed"),
        ("points = multiplier x Mits / dataScale x way home x (1 - earned / cap), at most cap - earned (ScienceLedger.Yield)", "[P]", "career step 06 doc: a repeat gives value x (1 - earned / cap); the curve is not in the data; three repeat runs of one experiment would close it"),
        ("way home: recovery slot when recovered, transmit scalar plus lab boost (to 1) when transmitted", "[P]", "docs/33 sections 3, 9 and 11: the slot and the scalars are data; their use is the step doc's"),
        ("a subject is listed from its first result, with 0 earned (archive)", "[H]", "career step 06 doc: 'every subject discovered'; no data says when the original lists one"),
        ("a revert restores the balance and subjects of the launch", "[H]", "career/README rule 3: confirm the original restores the launch-time state"),
        ("reset of a non-rerunnable experiment needs a person outside", "[H]", "docs/33 section 9: no key states it; owner observation of the goo"),
        ("an experiment is in reach of a person outside within interactionRange of the part's surface", "[H]", "docs/33 section 9: the key gives metres, not what they are measured from"),
        ("transmission is packet by packet, a packet needs its charge in the pool", "[P]", "docs/33 section 10: packet size, interval and charge are data; stalling for lack of charge is ours"),
        ("lab: data = value x (1 + surface 0.1) x (1 + context 0.25) x home 0.1, rounded up; 5 science per data; per-scientist-level daily share of the data left; 5 EC/s while loaded; 750 data, 500 science (ScienceLabRules)", "[P]", "https://wiki.kerbalspaceprogram.com/wiki/Mobile_Processing_Lab_MPL-LG-2 (owner-approved secondary source, read 2026-10-31); plan 791"),
        ("lab: a day is six hours", "[H]", "the wiki's per-day rates do not say which day"),
        ("the lab sends whole science points only, at least one", "[P]", "https://wiki.kerbalspaceprogram.com/wiki/Mobile_Processing_Lab_MPL-LG-2"),
    };
}
