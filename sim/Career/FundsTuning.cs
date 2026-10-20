// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Sim.Career;

/// <summary>One row of <see cref="FundsTuning"/>: a value, where it comes from, and what would settle it.</summary>
/// <param name="Id">A stable name.</param>
/// <param name="Value">The number (a fraction or a plain value, see the id).</param>
/// <param name="Source">The label: <c>[C]</c> in the install, <c>[P]</c> probable, <c>[H]</c> hypothesis.</param>
/// <param name="Note">What it is and what observation would settle it.</param>
public sealed record FundsTuningRow(string Id, double Value, string Source, string Note);

/// <summary>
/// The funds rules' numbers that no install file holds (plan 415, career step 02), in one table with a source column so an owner observation corrects a row and not the code. The install has
/// the part costs, the resource unit costs and the existence of a minimum and a maximum vessel recovery; the values below are hypotheses.
/// </summary>
public static class FundsTuning
{
    /// <summary>The share of a vessel's value paid back when it is recovered at the space centre. <c>[H]</c>.</summary>
    public const double RecoveryAtCentre = 0.98;

    /// <summary>The share paid back at and beyond <see cref="RecoveryFarFraction"/> of the home body's half circumference. <c>[H]</c>.</summary>
    public const double RecoveryFloor = 0.25;

    /// <summary>The distance, as a fraction of half the home body's circumference, at which the share has fallen to <see cref="RecoveryFloor"/> (linear from the centre to there). <c>[H]</c>.</summary>
    public const double RecoveryFarFraction = 1.0;

    /// <summary>The table, one row per number (the tests and the plan read it).</summary>
    public static readonly IReadOnlyList<FundsTuningRow> Rows = new[]
    {
        new FundsTuningRow("recoveryAtCentre", RecoveryAtCentre, "[H]", "Share of the value paid back at the space centre. The install names a maximum vessel recovery (dictionary, strategy file) but gives no number. Owner observation: payout at the pad for a known craft."),
        new FundsTuningRow("recoveryFloor", RecoveryFloor, "[H]", "Share paid back far away (the minimum vessel recovery). Owner observation: payout at a far site for a known craft."),
        new FundsTuningRow("recoveryFarFraction", RecoveryFarFraction, "[H]", "Distance, in halves of the home body's circumference, at which the floor is reached; linear between. Owner observation as above."),
        new FundsTuningRow("launchClampsFree", 1.0, "[H]", "Launch clamps are left out of the launch charge and are not paid back (1 = left out)."),
        new FundsTuningRow("partDamageInRefund", 0.0, "[H]", "No impact damage reduces the refund yet (0 = none): the sim keeps no per-part damage record."),
        new FundsTuningRow("gainMultiplierOnRecovery", 1.0, "[H]", "The difficulty's funds rewards multiplier applies to a recovery's payout (1 = it does)."),
        new FundsTuningRow("resourceUnitCost", 1.0, "[C]", "Resource unit costs are the install's RESOURCE_DEFINITION unitCost (1 = read at run time)."),
        new FundsTuningRow("costIncludesFullResources", 1.0, "[P]", "A part's cfg cost includes its full resource content (dry cost = cost minus full content). The data is consistent with it (no part's cost is below its full content) and cannot prove it; a tank's editor readout settles it."),
    };

    /// <summary>
    /// The share of a vessel's value a recovery pays at <paramref name="distanceMetres"/> from the space centre on a body whose half circumference is <paramref name="halfCircumferenceMetres"/>:
    /// <see cref="RecoveryAtCentre"/> at the centre, falling linearly to <see cref="RecoveryFloor"/> at <see cref="RecoveryFarFraction"/> halves, and that beyond. <c>[H]</c>.
    /// </summary>
    public static double RecoveryFraction(double distanceMetres, double halfCircumferenceMetres, double maximumFactor = 1.0, double minimumFactor = 1.0)
    {
        // Plan 424: the recovery-transponder strategy scales the share at the centre (the maximum recovery) and the floor (the minimum recovery).
        var atCentre = RecoveryAtCentre * maximumFactor;
        var floor = RecoveryFloor * minimumFactor;
        if (halfCircumferenceMetres <= 0.0 || distanceMetres <= 0.0)
            return atCentre;
        var t = System.Math.Clamp(distanceMetres / (halfCircumferenceMetres * RecoveryFarFraction), 0.0, 1.0);
        return atCentre + (floor - atCentre) * t;
    }
}
