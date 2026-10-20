// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Sim.CommNet;

/// <summary>One tuning value of the communication network and where it comes from.</summary>
/// <param name="Key">The value's name.</param>
/// <param name="Value">The value (a flag is 1 or 0).</param>
/// <param name="Source"><c>[C]</c> in the install, <c>[H]</c> a hypothesis, <c>[OBS]</c> an owner observation (cite the record).</param>
/// <param name="Note">What it is and the observation that settles it (<c>[VERIFY]</c>).</param>
public sealed record CommNetTuningRow(string Key, double Value, string Source, string Note);

/// <summary>
/// The one table of communication-network values the install does not hold (commnet roadmap rule 1): each is a labelled <c>[H]</c> until the owner records an observation in
/// <c>docs/observations/</c>. A part's own stated value always wins over these. Later steps add their rows (range formula constants, occlusion margins) to <see cref="Rows"/>.
/// </summary>
public sealed class CommNetTuning
{
    /// <summary>Key of <see cref="DefaultCombinable"/>.</summary>
    public const string DefaultCombinableKey = "defaultCombinable";

    /// <summary>Key of <see cref="DefaultCombinableExponent"/>.</summary>
    public const string DefaultCombinableExponentKey = "defaultCombinableExponent";

    /// <summary>The rows, in a stable order.</summary>
    public IReadOnlyList<CommNetTuningRow> Rows { get; }

    /// <summary>
    /// Whether an antenna whose config does not state <c>antennaCombinable</c> adds to others. <c>[H]</c> false: the install states the key on 11 of 49 blocks (10 true, 1 false) and on
    /// none of the 38 internal antennas, so an absent key reads as "does not combine" <c>[VERIFY: the in-game range of two identical antennas that state no key]</c>.
    /// </summary>
    public bool DefaultCombinable => Get(DefaultCombinableKey) > 0.5;

    /// <summary>
    /// The exponent of an antenna whose config does not state <c>antennaCombinableExponent</c>. <c>[H]</c> 1 (plain sum): the install states the key on one block of 49, with the value 1; the
    /// other ten combinable antennas state none <c>[VERIFY: the in-game combined range for 2 and 3 identical antennas]</c>.
    /// </summary>
    public double DefaultCombinableExponent => Get(DefaultCombinableExponentKey);

    /// <summary>Key of <see cref="StrengthCurve"/>.</summary>
    public const string StrengthCurveKey = "strengthCurve";

    /// <summary>Key of <see cref="PathRule"/>.</summary>
    public const string PathRuleKey = "pathRule";

    /// <summary>Key of <see cref="OcclusionMarginMetres"/>.</summary>
    public const string OcclusionMarginKey = "occlusionMarginMetres";

    /// <summary>
    /// How a link's signal falls with distance (commnet step 03). <c>[H]</c> linear <c>[VERIFY: the displayed signal at half the range, and at the range edge]</c>.
    /// </summary>
    public SignalCurve StrengthCurve => Get(StrengthCurveKey) > 0.5 ? SignalCurve.Smooth : SignalCurve.Linear;

    /// <summary>How the links of a path make its strength (commnet step 03). <c>[H]</c> the product <c>[VERIFY: the signal over one relay]</c>.</summary>
    public PathStrengthRule PathRule => Get(PathRuleKey) > 0.5 ? PathStrengthRule.Minimum : PathStrengthRule.Product;

    /// <summary>
    /// The margin added to a body's radius by the line-of-sight test (commnet step 04). <c>[H]</c> none: the install records no figure and the roadmap only says "a small margin"
    /// <c>[VERIFY: how far above the limb a vessel loses a station]</c>.
    /// </summary>
    public double OcclusionMarginMetres => Get(OcclusionMarginKey);

    /// <summary>A table over <paramref name="rows"/>.</summary>
    public CommNetTuning(IEnumerable<CommNetTuningRow> rows) => Rows = rows.ToList();

    private double Get(string key)
    {
        foreach (var row in Rows)
            if (row.Key == key)
                return row.Value;
        return 0.0;
    }

    /// <summary>The shipped table.</summary>
    public static CommNetTuning Default { get; } = new(new[]
    {
        new CommNetTuningRow(DefaultCombinableKey, 0.0, "[H]", "an absent antennaCombinable reads as false (38 internal antennas state none); VERIFY with two identical antennas that state no key"),
        new CommNetTuningRow(DefaultCombinableExponentKey, 1.0, "[H]", "an absent antennaCombinableExponent reads as 1, the one value the install states (1 of 49 blocks); VERIFY the in-game combined range for 2 and 3 identical antennas"),
        new CommNetTuningRow(StrengthCurveKey, 0.0, "[H]", "0 linear s = 1 - d/range, 1 the eased 3x^2 - 2x^3; VERIFY the displayed signal at half the range and at the range edge"),
        new CommNetTuningRow(PathRuleKey, 0.0, "[H]", "0 the product of the link strengths, 1 the weakest link; VERIFY the signal of a vessel reaching a station through one relay"),
        new CommNetTuningRow(OcclusionMarginKey, 0.0, "[H]", "metres added to a body's radius in the line-of-sight test; none recorded; VERIFY how far above the limb a vessel loses a station"),
    });

    /// <summary>The table the running game uses; a test sets it back.</summary>
    public static CommNetTuning Current { get; set; } = Default;
}
