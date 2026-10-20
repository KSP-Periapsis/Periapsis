// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using Periapsis.Sim.World;

namespace Periapsis.Sim.Presentation;

public sealed partial class DemoFreePlaySession
{
    /// <summary>Plan 438: the experiment id of the person's report taken outside (the install's <c>evaReport</c>).</summary>
    public const string EvaReportExperimentId = "evaReport";

    /// <summary>Plan 438: the experiment id of the person's surface sample (the install's <c>surfaceSample</c>).</summary>
    public const string SurfaceSampleExperimentId = "surfaceSample";

    /// <summary>
    /// Plan 438: where the controlled person runs experiment <paramref name="experimentId"/>: the vessel index, their own part and the index of that part's module for it. Null when nobody
    /// is outside or their part carries no such experiment (the Crew window then shows no button).
    /// </summary>
    public (int Vessel, string PartId, int Module)? EvaExperimentTarget(string experimentId)
    {
        if (PrimaryKind != VesselKind.Eva || PrimaryVesselIndex < 0 || PrimaryVesselIndex >= World.Vessels.Count)
            return null;
        var entry = World.Vessels[PrimaryVesselIndex];
        if (entry.AssemblyParts is not { } parts)
            return null;
        foreach (var part in parts)
        {
            if (!string.Equals(part.PartName, EvaPartName, StringComparison.Ordinal))
                continue;
            var modules = ExperimentModulesOf(part.PartName);
            for (var k = 0; k < modules.Count; k++)
                if (string.Equals(modules[k].ExperimentId, experimentId, StringComparison.Ordinal))
                    return (PrimaryVesselIndex, part.PartInstanceId, k);
        }
        return null;
    }

    /// <summary>Plan 438: null when the person outside can plant a flag now (standing, not on a ladder, the astronaut complex allows it), else why not.</summary>
    public string? PlantFlagRefusal() =>
        PrimaryKind != VesselKind.Eva ? "not outside"
        : EvaHeld ? "let go of the ladder first"
        : !_evaOnGround ? "only while standing on the ground"
        : FlagFacilityRefusal();

    /// <summary>Plan 438: true when the Crew window should offer experiment <paramref name="experimentId"/> to the person outside.</summary>
    public bool EvaExperimentAvailable(string experimentId) => EvaExperimentTarget(experimentId) is not null;

    /// <summary>
    /// Plan 438: null when the person outside can run <paramref name="experimentId"/> now, else why not: the facility level first (surface samples need the research building's
    /// level), then the experiment's own rules ("holds a result", "not in this situation", ...).
    /// </summary>
    public string? EvaExperimentRefusal(string experimentId)
    {
        if (EvaExperimentTarget(experimentId) is not { } t)
            return "not available here";
        if (string.Equals(experimentId, SurfaceSampleExperimentId, StringComparison.Ordinal) && SurfaceSampleFacilityRefusal() is { } facility)
            return facility;
        return ExperimentRunRefusal(t.Vessel, t.PartId, t.Module);
    }

    /// <summary>Plan 438: runs <paramref name="experimentId"/> for the person outside (a held result opens the science dialog on it). Returns null, or why not.</summary>
    public string? RunEvaExperiment(string experimentId)
    {
        if (EvaExperimentTarget(experimentId) is not { } t)
            return "not available here";
        if (string.Equals(experimentId, SurfaceSampleExperimentId, StringComparison.Ordinal) && SurfaceSampleFacilityRefusal() is { } facility)
            return facility;
        if (ScienceStateOf(t.Vessel, t.PartId).Module(t.Module).Data is not null)
        {
            RequestScienceDialog(new ScienceDialogRequest(t.Vessel, VesselNameOf(t.Vessel), t.PartId, t.Module, ScienceDialogMode.Review));
            return null;
        }
        return RunExperiment(t.Vessel, t.PartId, t.Module);
    }
}
