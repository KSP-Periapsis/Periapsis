// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;
using System.Text;

namespace Periapsis.Sim.Presentation;

/// <summary>One experiment that still holds data and would lose it to "Clean experiments" (plan 1425).</summary>
/// <param name="PartTitle">The part the experiment is on.</param>
/// <param name="ExperimentTitle">The held result's title.</param>
/// <param name="Value">What the data is worth in words (Mits, and the science it would earn).</param>
public sealed record CleanWarningRow(string PartTitle, string ExperimentTitle, string Value);

/// <summary>The question the head asks before the lab throws held data away: which lab, and what would be lost (plan 1425).</summary>
public sealed record CleanConfirmRequest(int VesselIndex, string VesselName, string LabPartId, IReadOnlyList<CleanWarningRow> Rows)
{
    /// <summary>The dialog's text: one line per experiment that holds data.</summary>
    public string Text
    {
        get
        {
            var sb = new StringBuilder("These experiments still hold data. Cleaning throws it away:");
            foreach (var r in Rows)
            {
                sb.Append('\n').Append(r.PartTitle).Append(": ").Append(r.ExperimentTitle);
                if (!string.IsNullOrEmpty(r.Value))
                    sb.Append(" (").Append(r.Value).Append(')');
            }
            return sb.ToString();
        }
    }
}
