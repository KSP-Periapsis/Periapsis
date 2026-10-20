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
    /// <summary>The wiki page plan 444 took the combination exponent, the signal curve, the DSN powers and the control rules from (owner-approved secondary source, <c>[P]</c>).</summary>
    public const string WikiCommNetUrl = "https://wiki.kerbalspaceprogram.com/wiki/CommNet";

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
    /// The exponent of an antenna whose config does not state <c>antennaCombinableExponent</c>. <c>[P]</c> 0.75 (plan 444: the wiki's CommNet page, owner-approved secondary source,
    /// <see cref="WikiCommNetUrl"/>; the install states the key on one block of 49, with the value 1, and the other ten combinable antennas state none).
    /// </summary>
    public double DefaultCombinableExponent => Get(DefaultCombinableExponentKey);

    /// <summary>Key of <see cref="StrengthCurve"/>.</summary>
    public const string StrengthCurveKey = "strengthCurve";

    /// <summary>Key of <see cref="PathRule"/>.</summary>
    public const string PathRuleKey = "pathRule";

    /// <summary>Key of <see cref="OcclusionMarginMetres"/>.</summary>
    public const string OcclusionMarginKey = "occlusionMarginMetres";

    /// <summary>
    /// How a link's signal falls with distance (commnet step 03). <c>[P]</c> the eased curve <c>s = (3 - 2x) x^2</c>, <c>x = 1 - d / range</c> (plan 444, the wiki's CommNet page,
    /// <see cref="WikiCommNetUrl"/>).
    /// </summary>
    public SignalCurve StrengthCurve => Get(StrengthCurveKey) > 0.5 ? SignalCurve.Smooth : SignalCurve.Linear;

    /// <summary>How the links of a path make its strength (commnet step 03). <c>[H]</c> the product <c>[VERIFY: the signal over one relay]</c>.</summary>
    public PathStrengthRule PathRule => Get(PathRuleKey) > 0.5 ? PathStrengthRule.Minimum : PathStrengthRule.Product;

    /// <summary>
    /// The margin added to a body's radius by the line-of-sight test (commnet step 04). <c>[H]</c> none: the install records no figure and the roadmap only says "a small margin"
    /// <c>[VERIFY: how far above the limb a vessel loses a station]</c>.
    /// </summary>
    public double OcclusionMarginMetres => Get(OcclusionMarginKey);

    /// <summary>Key of <see cref="ConnectionHoldSolves"/>.</summary>
    public const string ConnectionHoldKey = "connectionHoldSolves";

    /// <summary>Key of <see cref="TransmitRateScalesWithSignal"/>.</summary>
    public const string TransmitScalesKey = "transmitRateScalesWithSignal";

    /// <summary>Key of <see cref="SignalBars"/>.</summary>
    public const string SignalBarsKey = "signalBars";

    /// <summary>Key of <see cref="WeakSignalBelow"/>.</summary>
    public const string WeakSignalKey = "weakSignalBelow";

    /// <summary>Key of <see cref="StrongSignalFrom"/>.</summary>
    public const string StrongSignalKey = "strongSignalFrom";

    /// <summary>
    /// How many solves in a row a vessel's connected or not-connected state must hold before control and the messages follow it (commnet step 05: no flicker at the range edge).
    /// <c>[H]</c> 2 solves, as the limb hysteresis of step 04.
    /// </summary>
    public int ConnectionHoldSolves => System.Math.Max(1, (int)System.Math.Round(Get(ConnectionHoldKey)));

    /// <summary>
    /// Whether science data is sent at a rate scaled by the signal strength (commnet step 06). <c>[H]</c> yes, the roadmap's candidate; 0 sends at the antenna's full rate whenever there is a
    /// connection <c>[VERIFY: whether a weaker signal slows a transmission]</c>.
    /// </summary>
    public bool TransmitRateScalesWithSignal => Get(TransmitScalesKey) > 0.5;

    /// <summary>The number of bars of the signal indicator (commnet step 07). <c>[H]</c> 4 <c>[VERIFY by screenshot of the original]</c>.</summary>
    public int SignalBars => System.Math.Max(1, (int)System.Math.Round(Get(SignalBarsKey)));

    /// <summary>A link below this strength is drawn as weak (commnet step 07). <c>[H]</c> a third.</summary>
    public double WeakSignalBelow => Get(WeakSignalKey);

    /// <summary>A link from this strength up is drawn as strong (commnet step 07). <c>[H]</c> two thirds.</summary>
    public double StrongSignalFrom => Get(StrongSignalKey);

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
        new CommNetTuningRow(DefaultCombinableExponentKey, 0.75, "[P] " + WikiCommNetUrl, "an absent antennaCombinableExponent reads as 0.75 (wiki, secondary source); the install states the key on 1 of 49 blocks, with the value 1"),
        new CommNetTuningRow(StrengthCurveKey, 1.0, "[P] " + WikiCommNetUrl, "1 the eased s = (3 - 2x) x^2 with x = 1 - d/range (wiki, secondary source), 0 linear s = x"),
        new CommNetTuningRow(PathRuleKey, 0.0, "[H]", "0 the product of the link strengths, 1 the weakest link; VERIFY the signal of a vessel reaching a station through one relay"),
        new CommNetTuningRow(OcclusionMarginKey, 0.0, "[H]", "metres added to a body's radius in the line-of-sight test; none recorded; VERIFY how far above the limb a vessel loses a station"),
        new CommNetTuningRow(ConnectionHoldKey, 2.0, "[H]", "solves a connected or not-connected state must hold before control and messages follow; VERIFY the original's flicker behaviour at the range edge"),
        new CommNetTuningRow(TransmitScalesKey, 1.0, "[H]", "1 the transmission rate is the antenna's rate times the signal strength, 0 the full rate; VERIFY whether a weaker signal slows a transmission"),
        new CommNetTuningRow(SignalBarsKey, 4.0, "[H]", "bars of the signal indicator; VERIFY with a screenshot of the original"),
        new CommNetTuningRow(WeakSignalKey, 1.0 / 3.0, "[H]", "a link under this strength is drawn weak; VERIFY with a screenshot of the original overlay"),
        new CommNetTuningRow(StrongSignalKey, 2.0 / 3.0, "[H]", "a link from this strength up is drawn strong; VERIFY with a screenshot of the original overlay"),
    });

    /// <summary>The table the running game uses; a test sets it back.</summary>
    public static CommNetTuning Current { get; set; } = Default;
}
