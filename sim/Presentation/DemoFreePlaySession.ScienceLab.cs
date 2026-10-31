// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using Periapsis.Data.Science;
using Periapsis.Sim.Messages;
using Periapsis.Sim.Science;

namespace Periapsis.Sim.Presentation;

/// <summary>
/// Plan 788: what the lab does besides researching (research itself is plan 405, <c>ScienceTransmit.cs</c>): it cleans the experiments aboard and it sends the science it
/// stored. The stored science goes home as one transmission job whose "data" is the stored science (<c>[H]</c>: one Mit per point, sent at the full value, as a researched
/// datum is) and is banked as a lab-science event when the last packet is gone.
/// </summary>
public sealed partial class DemoFreePlaySession
{
    /// <summary>The job source marking a lab's stored science (a container is -1, an experiment module is its index).</summary>
    private const int LabSourceModule = -2;

    /// <summary>The least stored science a lab will send <c>[H]</c> (the install's "not enough useful findings" text says a minimum exists, not its value).</summary>
    public const double LabTransmitMinScience = 1.0;

    /// <summary>Charge per second a researching lab draws: the converter's <c>powerRequirement</c> plus the lab's <c>RESOURCE_PROCESS</c> <c>[H]</c>.</summary>
    private static double LabChargePerSecond(ScienceLabModule lab, ScienceConverterModule converter) =>
        converter.PowerRequirement + System.Math.Max(0.0, lab.ChargePerSecond);

    private static ScienceData? LabScienceAsData(PartScienceState state) =>
        state.Lab is { StoredScience: > 1e-9 } l
            ? new ScienceData("lab-science", "lab", "Lab science", l.StoredScience, 1.0, 1.0, "", "", ScienceSituation.InSpaceLow)
            : null;

    // ---- clean experiments ------------------------------------------------------------------------------------------------------------

    private IEnumerable<(string PartId, int Module)> CleanableExperiments(int vesselIndex)
    {
        if (World.Vessels[vesselIndex].AssemblyParts is not { } parts)
            yield break;
        foreach (var p in parts)
        {
            var modules = ExperimentModulesOf(p.PartName);
            var state = ScienceStateOf(vesselIndex, p.PartInstanceId);
            for (var k = 0; k < modules.Count; k++)
            {
                var ms = state.Module(k);
                if ((ms.Deployed || ms.Data is not null) && modules[k].Resettable)
                    yield return (p.PartInstanceId, k);
            }
        }
    }

    /// <summary>Null when lab <paramref name="partId"/> can clean the experiments aboard now, else why not.</summary>
    public string? LabCleanRefusal(int vesselIndex, string partId)
    {
        if (vesselIndex != PrimaryVesselIndex || !TryFindPart(World.Vessels[vesselIndex], partId, out var part) || !TryLabOf(part.PartName, out var lab, out _))
            return "no lab";
        var crew = World.Vessels[vesselIndex].Crew is { } c && c.TryGetValue(partId, out var names) ? names.Count : 0;
        if (crew < lab.CrewsRequired)
            return "needs " + lab.CrewsRequired.ToString(CultureInfo.InvariantCulture) + " crew in the lab";
        if (!lab.CanResetConnectedModules)
            return "this lab cannot clean experiments";
        return CleanableExperiments(vesselIndex).Any() ? null : "no experiment to clean";
    }

    /// <summary>Resets every experiment aboard that can be reset (the lab's "Clean experiments", plan 788): results are thrown away, one-shot experiments are ready again. Null, or why not.</summary>
    public string? CleanExperiments(int vesselIndex, string partId)
    {
        if (LabCleanRefusal(vesselIndex, partId) is { } refusal)
            return refusal;
        var n = 0;
        foreach (var (id, k) in CleanableExperiments(vesselIndex).ToList())
        {
            var state = ScienceStateOf(vesselIndex, id);
            SetScienceState(vesselIndex, id, state.WithModule(new ExperimentModuleState(k, false, false, null)));
            if (TryFindPart(World.Vessels[vesselIndex], id, out var p))
                PlayExperimentAnimation(vesselIndex, id, p.PartName, open: false);
            n++;
        }
        PostMessage(MessageCategory.Science, MessageSeverity.Info, "Experiments cleaned",
            n.ToString(CultureInfo.InvariantCulture) + (n == 1 ? " experiment" : " experiments") + " ready to run again");
        return null;
    }

    // ---- transmit the stored science -------------------------------------------------------------------------------------------------

    /// <summary>Null when lab <paramref name="partId"/> can start sending its stored science, else why not.</summary>
    public string? LabTransmitRefusal(int vesselIndex, string partId)
    {
        if (vesselIndex != PrimaryVesselIndex || !TryFindPart(World.Vessels[vesselIndex], partId, out var part) || !TryLabOf(part.PartName, out _, out _))
            return "no lab";
        var state = ScienceStateOf(vesselIndex, partId);
        if (state.Lab?.Running ?? false)
            return "stop the research first";
        if (LabScienceAsData(state) is not { } data || data.Amount < LabTransmitMinScience - 1e-9)
            return "not enough science stored";
        return TransmitRefusal(vesselIndex, data);
    }

    /// <summary>Starts sending the science a lab stored through the best antenna (plan 788). Null, or why not.</summary>
    public string? TransmitLabScience(int vesselIndex, string partId)
    {
        if (LabTransmitRefusal(vesselIndex, partId) is { } refusal)
            return refusal;
        return StartTransmission(vesselIndex, partId, LabSourceModule, LabScienceAsData(ScienceStateOf(vesselIndex, partId))!);
    }

    private void RaiseLabScienceBanked(string vesselName, string partId, double science) =>
        RaiseLabBanked(new ScienceEvent(ScienceEventKind.LabRecovered, World.UniversalTime, vesselName, partId, "", "", "", ScienceSituation.Landed, 0.0, science));

    private void RaiseLabBanked(ScienceEvent ev)
    {
        ScienceLedger.Record(ev);
        ScienceEventRaised?.Invoke(ev);
    }

    private void CompleteLabTransmission(int vesselIndex, ScienceTransmitJob job, ScienceData data)
    {
        var state = ScienceStateOf(vesselIndex, job.SourcePartId);
        SetScienceState(vesselIndex, job.SourcePartId, state.WithLab((state.Lab ?? new LabState(false, 0.0, 0.0)) with { StoredScience = 0.0, Running = false }));
        RaiseLabScienceBanked(job.VesselName, job.SourcePartId, data.Amount);
        PostMessage(MessageCategory.Science, MessageSeverity.Good, "Transmitted lab science",
            data.Amount.ToString("0.#", CultureInfo.InvariantCulture) + " science sent");
    }

    private void CancelLabTransmission(int vesselIndex, ScienceTransmitJob job, ScienceData data, double fraction)
    {
        if (fraction > 1e-9)
        {
            var sent = data.Amount * fraction;
            var state = ScienceStateOf(vesselIndex, job.SourcePartId);
            SetScienceState(vesselIndex, job.SourcePartId, state.WithLab((state.Lab ?? new LabState(false, 0.0, 0.0)) with { StoredScience = System.Math.Max(0.0, data.Amount - sent) }));
            RaiseLabScienceBanked(job.VesselName, job.SourcePartId, sent);
        }
        PostMessage(MessageCategory.Science, MessageSeverity.Warning, "Transmission cancelled: lab science",
            "Out of electric charge; the rest of the science stays in the lab");
    }
}
