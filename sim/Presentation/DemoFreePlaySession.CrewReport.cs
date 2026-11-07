// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Save;
using Periapsis.Sim.Science;
using Periapsis.Sim.World;

namespace Periapsis.Sim.Presentation;

/// <summary>
/// Plan 412: the crew report from the Crew window. A person aboard sits in a part; when that part carries the crew report experiment (a command pod or a cockpit does), the Crew window offers
/// "Crew report" for that person and runs it through the same call the part window's button makes (<see cref="RunExperiment"/>, plan 405): the result, the ledger event and the science
/// dialog are the experiment's own. Nothing here decides a rule of the experiment.
/// </summary>
public sealed partial class DemoFreePlaySession
{
    /// <summary>The experiment id the crew report has in the install's definitions.</summary>
    public const string CrewReportExperimentId = "crewReport";

    /// <summary>
    /// Where a person aboard the controlled craft would run the crew report: the vessel index, the part they sit in and the index of that part's crew report module. Null when the person
    /// is not aboard the controlled craft, or their part has no crew report experiment (so the Crew window shows no button).
    /// </summary>
    public (int Vessel, string PartId, int Module)? CrewReportTargetFor(string crewName)
    {
        if (PrimaryKind != VesselKind.Craft || PrimaryVesselIndex < 0 || PrimaryVesselIndex >= World.Vessels.Count)
            return null;
        var entry = World.Vessels[PrimaryVesselIndex];
        foreach (var (partId, names) in entry.Crew ?? new Dictionary<string, IReadOnlyList<string>>())
        {
            if (!names.Contains(crewName) || !TryFindPart(entry, partId, out var part))
                continue;
            var modules = ExperimentModulesOf(part.PartName);
            for (var k = 0; k < modules.Count; k++)
                if (string.Equals(modules[k].ExperimentId, CrewReportExperimentId, StringComparison.Ordinal))
                    return (PrimaryVesselIndex, partId, k);
            return null;
        }
        return null;
    }

    /// <summary>True when the Crew window should offer a crew report for the person (their part has the experiment).</summary>
    public bool CrewReportAvailable(string crewName) => CrewReportTargetFor(crewName) is not null;

    /// <summary>Null when the person's crew report can run now, else why not ("holds a result", "not in this situation", ...); "no crew report here" when their part has none.</summary>
    public string? CrewReportRefusal(string crewName) =>
        CrewReportTargetFor(crewName) is { } t ? ExperimentRunRefusal(t.Vessel, t.PartId, t.Module) : "no crew report here";

    /// <summary>Plan 494: the science still to gain from <paramref name="crewName"/>'s crew report now (<see cref="ExperimentScienceRemaining"/>), or null.</summary>
    public double? CrewReportScienceRemaining(string crewName) =>
        CrewReportTargetFor(crewName) is { } t ? ExperimentScienceRemaining(t.Vessel, t.PartId, t.Module) : null;

    /// <summary>Plan 552: the short label of the Crew window's report button: "Review" for a held result, else "Report" and the science still to gain (the part window's badge).</summary>
    public string CrewReportButtonLabel(string crewName) =>
        CrewReportRefusal(crewName) == ActionText.HoldsResult ? Periapsis.Data.Localization.OwnText.Get("#PERI_sd_review") : Periapsis.Data.Localization.OwnText.Get("#PERI_sd_report") +ScienceRemainingBadge(CrewReportScienceRemaining(crewName));

    /// <summary>
    /// Runs the crew report of the part the person sits in (the science dialog opens with its result). A part that already holds its report opens the dialog on it instead, so the person can keep,
    /// transmit or reset it. Returns null, or why not.
    /// </summary>
    public string? RunCrewReport(string crewName)
    {
        if (CrewReportTargetFor(crewName) is not { } t)
            return "no crew report here";
        // Plan 746: a pod that can stack runs the next report; only one that cannot opens the held one.
        // Plan 760: a second report of the same situation is refused (plan 418's one result per subject), not opened.
        if (ExperimentRunRefusal(t.Vessel, t.PartId, t.Module) == ActionText.HoldsResult && ScienceStateOf(t.Vessel, t.PartId).Module(t.Module).Data is not null)
        {
            RequestScienceDialog(new ScienceDialogRequest(t.Vessel, VesselNameOf(t.Vessel), t.PartId, t.Module, ScienceDialogMode.Review));
            return null;
        }
        return RunExperiment(t.Vessel, t.PartId, t.Module);
    }
}
