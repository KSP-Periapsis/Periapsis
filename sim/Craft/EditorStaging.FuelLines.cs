// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Text;
using Periapsis.Data.Parts;
using Periapsis.Sim.Presentation;

namespace Periapsis.Sim.Craft;

/// <summary>
/// Staging of fuel-line craft (plan 365). Engines that draw fuel through fuel lines (asparagus staging) all light in the first stage, and each decoupler
/// pair keeps a stage of its own, the outermost pair (the one whose tanks drain first) first. Only craft that carry a fuel line with a target are touched.
/// </summary>
public sealed partial class EditorStaging
{
    private string? _lastLinkSignature;

    /// <summary>True when the draft has at least one fuel line that reaches another part.</summary>
    private static bool HasFuelLines(EditorAssemblyDraft draft)
    {
        foreach (var e in draft.Entries)
            if (e.FuelLineTargetEntryId is not null)
                return true;
        return false;
    }

    /// <summary>A signature of the fuel lines: which line reaches which part. A change means the engines that share fuel changed.</summary>
    private static string LinkSignature(EditorAssemblyDraft draft)
    {
        var sb = new StringBuilder();
        foreach (var e in draft.Entries)
            if (e.FuelLineTargetEntryId is not null)
                sb.Append(e.EntryId).Append('>').Append(e.FuelLineTargetEntryId).Append(',');
        return sb.ToString();
    }

    /// <summary>The feed topology of the connected part of the draft, cut at the decouplers and clamps.</summary>
    private ActiveEngines.FeedTopology Topology(EditorAssemblyDraft draft) =>
        ActiveEngines.BuildFeedTopology(draft.CopyConnectedToRoot().Snapshot(_catalogue.ByName).Parts, _decouplerNames);

    private bool IsEngineEntry(EditorAssemblyDraftEntry e) =>
        _catalogue.TryGet(e.PartName, out var def) && def is not null && PartStagingEligibility.IsEngine(def);

    private bool IsClampEntry(EditorAssemblyDraftEntry e) =>
        _catalogue.TryGet(e.PartName, out var def) && LaunchClampData.HasClamp(def);

    private bool IsDecouplerEntry(EditorAssemblyDraftEntry e) => _decouplerNames.Contains(e.PartName);

    /// <summary>
    /// The staged engine, other than <paramref name="entry"/>, that shares fuel with it through a fuel line (one of the two can draw from the other's section), or
    /// null. Engines on one section with no line between them are not related.
    /// </summary>
    private EditorAssemblyDraftEntry? FindCrossFedEngine(EditorAssemblyDraft draft, EditorAssemblyDraftEntry entry, bool onlyStaged)
    {
        if (!HasFuelLines(draft))
            return null;
        var topology = Topology(draft);
        if (!topology.SectionOfPart.TryGetValue(entry.EntryId, out var mine))
            return null;
        foreach (var other in draft.Entries)
        {
            if (string.Equals(other.EntryId, entry.EntryId, StringComparison.Ordinal)
                || (onlyStaged && other.Stage is null)
                || !IsEngineEntry(other)
                || !topology.SectionOfPart.TryGetValue(other.EntryId, out var theirs))
                continue;
            if (topology.Feeds(mine, theirs) || topology.Feeds(theirs, mine))
                return other;
        }
        return null;
    }

    /// <summary>
    /// Puts a craft with fuel lines into asparagus order. The engines that share fuel all go to the stage that fires first (the highest of the stages they were
    /// in; stages they leave empty are removed), and the stages that hold only decouplers of the fuel-line sections are ordered by how far each section's
    /// fuel travels: the section that feeds the most sections after it (the outermost) separates first. A decoupler stage that sat above the engines' stage is
    /// moved below it. Stages that hold other parts, and craft without fuel lines, are left as they are.
    /// </summary>
    public void ApplyFuelLineStaging(EditorAssemblyDraft draft)
    {
        Guard.ThrowIfNull(draft);
        if (!HasFuelLines(draft) || draft.StageCount == 0)
            return;

        // 1. One ignition stage per group of engines that share fuel. A merge renumbers the stages, so the groups are read again after each one.
        for (var pass = 0; pass < 16; pass++)
        {
            var groups = EngineGroups(draft, Topology(draft));
            var unmerged = groups.FirstOrDefault(g => g.Select(e => e.Stage!.Value).Distinct().Count() > 1);
            if (unmerged is null)
                break;

            // The highest of the stages the group's engines were in; stages they leave empty are removed, highest first so the lower indices stay valid.
            var target = unmerged.Max(e => e.Stage!.Value);
            var leaving = unmerged.Select(e => e.Stage!.Value).Where(st => st != target).Distinct().ToList();
            foreach (var engine in unmerged)
                if (CurrentStage(draft, engine.EntryId) != target)
                    draft.AssignStage(engine.EntryId, target);
            foreach (var stage in leaving.OrderByDescending(st => st))
            {
                if (draft.Entries.All(e => e.Stage != stage))
                    draft.RemoveStage(stage);
            }
        }

        var topology = Topology(draft);
        var depth = SectionDepths(topology);
        foreach (var group in EngineGroups(draft, topology))
        {
            // 2. The decoupler-only stages of the fuel-line sections, outermost first.
            var rows = new List<(int Raw, int Depth, List<EditorAssemblyDraftEntry> Members)>();
            foreach (var row in draft.GetStages())
            {
                if (row.Members.Count == 0)
                    continue;
                var pure = true;
                var rowDepth = -1;
                foreach (var m in row.Members)
                {
                    if (!IsDecouplerEntry(m) || !topology.SectionOfPart.TryGetValue(m.EntryId, out var section) || depth[section] < 0)
                    {
                        pure = false;
                        break;
                    }
                    rowDepth = System.Math.Max(rowDepth, depth[section]);
                }
                if (pure)
                    rows.Add((row.Index, rowDepth, row.Members.ToList()));
            }

            // The lowest raw slot gets the least outer section: the raw-highest stage fires first and must hold the outermost.
            var slots = rows.Select(r => r.Raw).OrderBy(x => x).ToList();
            var ordered = rows.OrderBy(r => r.Depth).ThenBy(r => r.Raw).ToList();
            for (var i = 0; i < ordered.Count; i++)
            {
                if (ordered[i].Raw == slots[i])
                    continue;
                foreach (var m in ordered[i].Members)
                    draft.AssignStage(m.EntryId, slots[i]);
            }

            // 3. The engines fire before any of those decouplers.
            var topDecoupler = rows.Count == 0 ? -1 : rows.Max(r => r.Raw);
            var engineStage = CurrentStage(draft, group[0].EntryId);
            if (engineStage >= 0 && engineStage < topDecoupler)
                draft.MoveStage(engineStage, draft.StageCount - 1);
        }
    }

    /// <summary>The staged engines of the draft grouped by the fuel they share (one can draw from the other's section through fuel lines, transitively); groups of two or more.</summary>
    private List<List<EditorAssemblyDraftEntry>> EngineGroups(EditorAssemblyDraft draft, ActiveEngines.FeedTopology topology)
    {
        var engines = new List<EditorAssemblyDraftEntry>();
        foreach (var e in draft.Entries)
            if (e.Stage is not null && IsEngineEntry(e) && topology.SectionOfPart.ContainsKey(e.EntryId))
                engines.Add(e);
        var parent = new int[engines.Count];
        for (var i = 0; i < parent.Length; i++)
            parent[i] = i;
        int Find(int x) => parent[x] == x ? x : parent[x] = Find(parent[x]);
        for (var i = 0; i < engines.Count; i++)
        {
            for (var j = i + 1; j < engines.Count; j++)
            {
                var a = topology.SectionOfPart[engines[i].EntryId];
                var b = topology.SectionOfPart[engines[j].EntryId];
                if (topology.Feeds(a, b) || topology.Feeds(b, a))
                    parent[Find(i)] = Find(j);
            }
        }
        var byRoot = new Dictionary<int, List<EditorAssemblyDraftEntry>>();
        for (var i = 0; i < engines.Count; i++)
        {
            var root = Find(i);
            if (!byRoot.TryGetValue(root, out var list))
                byRoot[root] = list = new List<EditorAssemblyDraftEntry>();
            list.Add(engines[i]);
        }
        return byRoot.Values.Where(g => g.Count >= 2).ToList();
    }

    private static int CurrentStage(EditorAssemblyDraft draft, string entryId) =>
        draft.TryGetEntry(entryId, out var e) && e.Stage is int s ? s : -1;

    /// <summary>
    /// For each section, how many sections its fuel can travel on to (the longest chain of fuel lines starting at it), or -1 when it has no fuel-line connection at
    /// all. The outermost section of an asparagus craft has the highest value, the core the lowest of the connected ones (0).
    /// </summary>
    private static int[] SectionDepths(ActiveEngines.FeedTopology topology)
    {
        var n = topology.Reach.Count;
        var depth = new int[n];
        var connected = new bool[n];
        for (var a = 0; a < n; a++)
            for (var b = 0; b < n; b++)
                if (topology.Feeds(a, b))
                {
                    connected[a] = true;
                    connected[b] = true;
                }
        for (var i = 0; i < n; i++)
            depth[i] = connected[i] ? 0 : -1;
        // Feeds is transitive, so the number of sections a section feeds is a rank that increases outward along any chain.
        for (var a = 0; a < n; a++)
        {
            if (!connected[a])
                continue;
            var count = 0;
            for (var b = 0; b < n; b++)
                if (topology.Feeds(a, b))
                    count++;
            depth[a] = count;
        }
        return depth;
    }
}
