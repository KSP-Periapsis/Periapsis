// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using Periapsis.Data.Science;
using Txt = Periapsis.Data.Localization.OwnText;
using Periapsis.Sim.Crew;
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

    /// <summary>Plan 791: a result filed into a lab becomes data: <c>value x (1 + surface) x (1 + context) x homeworld</c>, rounded up (<c>[P]</c>, wiki, see <see cref="ScienceLabRules"/>).</summary>
    private ScienceData LabDataOf(int vesselIndex, ScienceData data)
    {
        var entry = World.Vessels[vesselIndex];
        var body = FindBody(World, entry.Vessel.DominantBodyId);
        var landedOrSplashed = IsVesselLanded(vesselIndex) || IsSplashedVessel(vesselIndex);
        var inContext = string.Equals(data.BodyName, body.Name, StringComparison.Ordinal);
        var landedAtHome = landedOrSplashed && string.Equals(body.Name, HomeBodyName, StringComparison.Ordinal);
        var def = ScienceExperiments?.Find(data.ExperimentId);
        var value = def is null ? data.Amount : ScienceValueEstimate.Base(def, ScienceBodies, data.BodyName, data.Situation);
        return data with { Amount = ScienceLabRules.DataFor(value, landedOrSplashed, inContext, landedAtHome), LabBoost = 0.0 };
    }

    /// <summary>The stored science a lab sends: whole points only (<c>[P]</c>, wiki), as one datum.</summary>
    private static ScienceData? LabScienceAsData(PartScienceState state) =>
        state.Lab is { } l && ScienceLabRules.TransmittableScience(l.StoredScience) is var whole and >= LabTransmitMinScience - 1e-9
            ? new ScienceData("lab-science", "lab", Txt.Get("#PERI_sc_lab_science"), whole, 1.0, 1.0, "", "", ScienceSituation.InSpaceLow)
            : null;

    // ---- level up crew -----------------------------------------------------------------------------------------------------------------

    /// <summary>Null when lab <paramref name="partId"/> can level up the crew aboard now, else why not (<c>[P]</c>, wiki: a link home and a scientist aboard).</summary>
    public string? LevelUpCrewRefusal(int vesselIndex, string partId)
    {
        if (vesselIndex != PrimaryVesselIndex || !TryFindPart(World.Vessels[vesselIndex], partId, out var part) || !TryLabOf(part.PartName, out _, out _))
            return Txt.Get("#PERI_sc_no_lab");
        var entry = World.Vessels[vesselIndex];
        if (entry.Crew is not { Count: > 0 } aboard || !aboard.Values.SelectMany(n => n).Any())
            return Txt.Get("#PERI_sc_lab_no_crew");
        if (!aboard.Keys.Any(id => ScientistLevelsIn(entry, id).Count > 0))
            return Txt.Get("#PERI_sc_lab_need_sci_aboard");
        if (!IsConnectedHome(vesselIndex))
            return Txt.Get("#PERI_sc_lab_no_conn");
        return null;
    }

    /// <summary>Level Up Crew (plan 791): the crew aboard get the experience they have earned this flight counted now, as on recovery. Null, or why not.</summary>
    public string? LevelUpCrew(int vesselIndex, string partId)
    {
        if (LevelUpCrewRefusal(vesselIndex, partId) is { } refusal)
            return refusal;
        var people = World.Vessels[vesselIndex].Crew!.Values.SelectMany(n => n).Distinct(StringComparer.Ordinal).ToList();
        foreach (var person in people)
        {
            var levelBefore = Roster.Find(person) is { } m ? ExperienceOf(m, includeCurrentFlight: false).Level : 0;
            World.Roster.Update(person, m => CrewFlightLog.Commit(m));
            if (Roster.Find(person) is { } after && CrewExperienceEnabled && ExperienceOf(after, includeCurrentFlight: false).Level > levelBefore)
                PostMessage(MessageCategory.Crew, MessageSeverity.Good, Txt.Get("#PERI_msg_level_reached", person, ExperienceOf(after, includeCurrentFlight: false).Level.ToString(CultureInfo.InvariantCulture)),
                    Txt.Get("#PERI_msg_level_reached_text", person, LevelText(after)));
        }
        PostMessage(MessageCategory.Science, MessageSeverity.Info, Txt.Get("#PERI_sc_lab_levelled"), Txt.Get("#PERI_sc_lab_levelled_body"));
        return null;
    }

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
            return Txt.Get("#PERI_sc_no_lab");
        var crew = World.Vessels[vesselIndex].Crew is { } c && c.TryGetValue(partId, out var names) ? names.Count : 0;
        if (crew < lab.CrewsRequired)
            return Txt.Get("#PERI_sc_lab_need_crew", lab.CrewsRequired.ToString(CultureInfo.InvariantCulture));
        if (!lab.CanResetConnectedModules)
            return Txt.Get("#PERI_sc_lab_cannot_clean");
        return CleanableExperiments(vesselIndex).Any() ? null : Txt.Get("#PERI_sc_lab_no_clean");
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
        PostMessage(MessageCategory.Science, MessageSeverity.Info, Txt.Get("#PERI_sc_lab_cleaned_title"),
            Txt.Get(n == 1 ? "#PERI_sc_lab_cleaned_one" : "#PERI_sc_lab_cleaned_n", n.ToString(CultureInfo.InvariantCulture)));
        return null;
    }

    // ---- clean experiments asks first (plan 1425) -------------------------------------------------------------------------------------

    /// <summary>The experiments aboard that Clean would reset and that still hold a result: part, experiment and what the result is worth (empty when none holds data).</summary>
    public IReadOnlyList<CleanWarningRow> CleanExperimentsHoldingData(int vesselIndex)
    {
        var rows = new List<CleanWarningRow>();
        foreach (var (id, k) in CleanableExperiments(vesselIndex))
        {
            if (ScienceStateOf(vesselIndex, id).Module(k).Data is not { } d)
                continue;
            var title = TryFindPart(World.Vessels[vesselIndex], id, out var p) ? GetPartInfo(vesselIndex, id)?.DisplayName ?? p.PartName ?? id : id;
            var value = d.Amount.ToString("0.#", CultureInfo.InvariantCulture) + " Mits";
            var worth = ScienceValueLine(d, ScienceExperiments?.Find(d.ExperimentId));
            if (worth.Length > 0 && !worth.StartsWith("Sandbox", StringComparison.Ordinal))
                value += ", " + char.ToLowerInvariant(worth[0]) + worth.Substring(1);
            rows.Add(new CleanWarningRow(title, d.Title, value));
        }
        return rows;
    }

    private CleanConfirmRequest? _cleanConfirm;

    /// <summary>The question the head should show before the lab cleans, or null.</summary>
    public CleanConfirmRequest? PendingCleanConfirm => _cleanConfirm;

    /// <summary>The Clean action: cleans at once when no experiment holds data, else asks (the head shows <see cref="PendingCleanConfirm"/>). Null, or why not.</summary>
    private string? AskOrCleanExperiments(int vesselIndex, string partId)
    {
        if (LabCleanRefusal(vesselIndex, partId) is { } refusal)
            return refusal;
        var rows = CleanExperimentsHoldingData(vesselIndex);
        if (rows.Count == 0)
            return CleanExperiments(vesselIndex, partId);
        _cleanConfirm = new CleanConfirmRequest(vesselIndex, VesselNameOf(vesselIndex), partId, rows);
        return null;
    }

    /// <summary>The player said Clean: runs the pending clean and closes the question. Null, or why not.</summary>
    public string? ConfirmCleanExperiments()
    {
        var request = _cleanConfirm;
        _cleanConfirm = null;
        return request is null ? Txt.Get("#PERI_sc_lab_nothing_confirm") : CleanExperiments(request.VesselIndex, request.LabPartId);
    }

    /// <summary>The player said Cancel: nothing is cleaned.</summary>
    public void CancelCleanExperiments() => _cleanConfirm = null;

    // ---- collect all into the lab (plan 1290) ----------------------------------------------------------------------------------------

    /// <summary>Every result held outside a lab: (part, module or container, data index, data). Experiments first, then containers' stored data, highest index first.</summary>
    private List<(string PartId, int Module, int DataIndex, ScienceData Data)> LabCollectCandidates(int vesselIndex)
    {
        var list = new List<(string, int, int, ScienceData)>();
        if (World.Vessels[vesselIndex].AssemblyParts is not { } parts)
            return list;
        foreach (var p in parts)
        {
            if (TryLabOf(p.PartName, out _, out _) || !HasScienceModules(p.PartName))
                continue;
            var state = ScienceStateOf(vesselIndex, p.PartInstanceId);
            var experiments = ExperimentModulesOf(p.PartName);
            for (var k = 0; k < experiments.Count; k++)
                if (state.Module(k).Data is { } d)
                    list.Add((p.PartInstanceId, k, 0, d));
            if (ContainerModulesOf(p.PartName).Count > 0)
                for (var i = state.Stored.Count - 1; i >= 0; i--)
                    list.Add((p.PartInstanceId, ScienceDialogRequest.ContainerModule, i, state.Stored[i]));
        }
        return list;
    }

    /// <summary>Null when lab <paramref name="labId"/> can take results from the craft now, else why not (its crew, and something it can take).</summary>
    public string? LabCollectAllRefusal(int vesselIndex, string labId)
    {
        if (vesselIndex != PrimaryVesselIndex || PrimaryKind != Periapsis.Sim.World.VesselKind.Craft || !TryFindPart(World.Vessels[vesselIndex], labId, out var part) || !TryLabOf(part.PartName, out var lab, out _))
            return Txt.Get("#PERI_sc_no_lab");
        var crew = World.Vessels[vesselIndex].Crew is { } c && c.TryGetValue(labId, out var names) ? names.Count : 0;
        if (crew < lab.CrewsRequired)
            return Txt.Get("#PERI_sc_lab_need_crew", lab.CrewsRequired.ToString(CultureInfo.InvariantCulture));
        var all = LabCollectCandidates(vesselIndex);
        if (all.Count == 0)
            return Txt.Get("#PERI_sc_lab_no_elsewhere");
        string? firstWhy = null;
        foreach (var x in all)
        {
            var t = LabTargetFor(vesselIndex, x.PartId, x.Data, labId);
            if (t is { Why: null })
                return null;
            firstWhy ??= t?.Why;
        }
        return firstWhy ?? Txt.Get("#PERI_sc_lab_takes_none");
    }

    /// <summary>Plan 1290 ("Collect all" on a lab): files every result aboard into this lab by the per-result Lab rules, then says what went and what stayed. Null, or why not.</summary>
    public string? LabCollectAll(int vesselIndex, string labId)
    {
        if (LabCollectAllRefusal(vesselIndex, labId) is { } refusal)
            return refusal;
        var taken = 0;
        var reasons = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var x in LabCollectCandidates(vesselIndex))
        {
            if (FileIntoLab(vesselIndex, x.PartId, x.Module, x.DataIndex, x.Data, labId) is { } why)
                reasons[why] = reasons.GetValueOrDefault(why) + 1;
            else
                taken++;
        }
        var skipped = reasons.Values.Sum();
        var detail = Txt.Get(taken == 1 ? "#PERI_sc_lab_taken_one" : "#PERI_sc_lab_taken_n", taken.ToString(CultureInfo.InvariantCulture));
        if (skipped > 0)
            detail += "; " + Txt.Get("#PERI_sc_lab_skipped", skipped.ToString(CultureInfo.InvariantCulture), string.Join(", ", reasons.Select(r => r.Key + (r.Value > 1 ? " x" + r.Value.ToString(CultureInfo.InvariantCulture) : ""))));
        PostMessage(MessageCategory.Science, taken > 0 ? MessageSeverity.Good : MessageSeverity.Warning, Txt.Get("#PERI_sc_lab_collect_title"), detail, toast: true);
        return null;
    }

    // ---- transmit the stored science -------------------------------------------------------------------------------------------------

    /// <summary>Null when lab <paramref name="partId"/> can start sending its stored science, else why not.</summary>
    public string? LabTransmitRefusal(int vesselIndex, string partId)
    {
        if (vesselIndex != PrimaryVesselIndex || !TryFindPart(World.Vessels[vesselIndex], partId, out var part) || !TryLabOf(part.PartName, out _, out _))
            return Txt.Get("#PERI_sc_no_lab");
        var state = ScienceStateOf(vesselIndex, partId);
        if (state.Lab?.Running ?? false)
            return Txt.Get("#PERI_sc_lab_stop_first");
        if (LabScienceAsData(state) is not { } data || data.Amount < LabTransmitMinScience - 1e-9)
            return Txt.Get("#PERI_sc_lab_not_enough");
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
        // Plan 791 [P] (wiki): whole points go; the fraction stays in the lab.
        var left = System.Math.Max(0.0, (state.Lab?.StoredScience ?? 0.0) - data.Amount);
        SetScienceState(vesselIndex, job.SourcePartId, state.WithLab((state.Lab ?? new LabState(false, 0.0, 0.0)) with { StoredScience = left, Running = false }));
        RaiseLabScienceBanked(job.VesselName, job.SourcePartId, data.Amount);
        PostMessage(MessageCategory.Science, MessageSeverity.Good, Txt.Get("#PERI_sc_lab_sent_title"),
            Txt.Get("#PERI_sc_lab_sent_body", data.Amount.ToString("0.#", CultureInfo.InvariantCulture)));
    }

    private void CancelLabTransmission(int vesselIndex, ScienceTransmitJob job, ScienceData data, double fraction, string reason)
    {
        if (fraction > 1e-9)
        {
            var sent = data.Amount * fraction;
            var state = ScienceStateOf(vesselIndex, job.SourcePartId);
            SetScienceState(vesselIndex, job.SourcePartId, state.WithLab((state.Lab ?? new LabState(false, 0.0, 0.0)) with { StoredScience = System.Math.Max(0.0, (state.Lab?.StoredScience ?? 0.0) - sent) }));
            RaiseLabScienceBanked(job.VesselName, job.SourcePartId, sent);
        }
        PostMessage(MessageCategory.Science, MessageSeverity.Warning, Txt.Get("#PERI_sc_lab_cancel_title"),
            Txt.Get("#PERI_sc_lab_cancel_body", reason));
    }
}
