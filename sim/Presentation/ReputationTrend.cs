// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using Txt = Periapsis.Data.Localization.OwnText;
using Periapsis.Sim.Career;

namespace Periapsis.Sim.Presentation;

/// <summary>
/// Plan 426: what the top bar says of reputation beside its value: which way it last moved (an arrow up after a gain, down after a loss, none while nothing has changed it) and a tooltip with the last changes. Read
/// from the short log <see cref="ReputationAccount"/> keeps in <c>career.json</c>. How long the original shows its arrow is an owner observation.
/// </summary>
public static class ReputationTrend
{
    /// <summary>How many log lines the tooltip shows.</summary>
    public const int TooltipLines = 6;

    /// <summary>1 after a gain, -1 after a loss, 0 when the log is empty or the last change was nothing.</summary>
    public static int Direction(IReadOnlyList<ReputationLogEntry> log)
    {
        if (log.Count == 0)
            return 0;
        var delta = log[log.Count - 1].Delta;
        return delta > 1e-9 ? 1 : delta < -1e-9 ? -1 : 0;
    }

    /// <summary>The words for a log line's reason.</summary>
    public static string ReasonText(string reason) => reason switch
    {
        nameof(ReputationReason.ContractReward) => Txt.Get("#PERI_rtr_done"),
        nameof(ReputationReason.ContractFailure) => Txt.Get("#PERI_rtr_failed"),
        nameof(ReputationReason.ContractCancel) => Txt.Get("#PERI_rtr_cancelled"),
        nameof(ReputationReason.ContractDecline) => Txt.Get("#PERI_rtr_declined"),
        nameof(ReputationReason.Progression) => Txt.Get("#PERI_rtr_milestone"),
        nameof(ReputationReason.CrewLoss) => Txt.Get("#PERI_rtr_crew_lost"),
        nameof(ReputationReason.Cheat) => Txt.Get("#PERI_rtr_debug"),
        nameof(ReputationReason.Revert) => Txt.Get("#PERI_rtr_reverted"),
        _ => reason,
    };

    /// <summary>"Reputation 120", then the last changes newest first ("+14  Contract completed"); a label that is a dictionary key is left out.</summary>
    public static string Tooltip(double value, IReadOnlyList<ReputationLogEntry> log)
    {
        var inv = CultureInfo.InvariantCulture;
        var lines = new List<string> { Txt.Get("#PERI_rtr_title", value.ToString("N0", inv)) };
        for (var i = log.Count - 1; i >= 0 && lines.Count <= TooltipLines; i--)
        {
            var entry = log[i];
            var sign = entry.Delta >= 0.0 ? "+" : "-";
            var text = sign + System.Math.Abs(entry.Delta).ToString("0.##", inv) + "  " + ReasonText(entry.Reason);
            if (!string.IsNullOrWhiteSpace(entry.Label) && !entry.Label.StartsWith("#autoLOC", StringComparison.Ordinal) && !string.Equals(entry.Label, ReasonText(entry.Reason), StringComparison.Ordinal))
                text += "  " + entry.Label;
            lines.Add(text);
        }
        if (log.Count == 0)
            lines.Add(Txt.Get("#PERI_rtr_none"));
        return string.Join("\n", lines);
    }
}
