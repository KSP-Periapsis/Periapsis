// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using System.Text;
using Periapsis.Data.Parts;
using Periapsis.Sim.Presentation;
using Txt = Periapsis.Data.Localization.OwnText;

namespace Periapsis.Sim.Craft;

/// <summary>The editor's stage readout: the per-stage analysis by raw stage index and the craft's total delta-v (null when there is none).</summary>
public sealed record EditorStageReadout(
    IReadOnlyDictionary<int, EditorStageAnalysis.StageAnalysisRow> ByStage,
    double? TotalDeltaV);

/// <summary>
/// The staging rules of the vessel editor (plan 275), shared by the Unity and Godot heads (the rules were Unity's staging panel's own until then). One instance
/// follows one editor's draft: it auto-stages the primary parts the player places (engines, decouplers and clamps, parachutes, fairings), tells which
/// members a stage row shows and which of them are secondary, notices when the stage assignments changed (<see cref="Sync"/>) and runs the stage analysis the
/// cards read. The head draws; it never decides where a part goes.
/// <para>
/// Numbering: <see cref="EditorAssemblyDraftEntry.Stage"/> keeps the file's direction (a higher raw value fires earlier). The player-facing number inverts it
/// (<see cref="DisplayNumber"/>): the raw-highest stage is "Stage 0", the one that fires first, and sits at the bottom of the column.
/// </para>
/// </summary>
public sealed partial class EditorStaging
{
    /// <summary>The gravitational parameter and radius of the home body, for the sea-level thrust-to-weight the cards show.</summary>
    public const double HomeBodyMu = 3.5316e12;
    public const double HomeBodyRadiusMetres = 600000;

    private readonly PartCatalogue _catalogue;
    private readonly HashSet<string> _autoStagedIds = new(StringComparer.Ordinal);
    /// <summary>Plan 411: the parts this staging placed itself (not a loaded file's), the only ones the booster ordering may move.</summary>
    private readonly HashSet<string> _autoPlacedIds = new(StringComparer.Ordinal);
    private readonly HashSet<string> _decouplerNames = new(StringComparer.Ordinal);
    private readonly HashSet<string> _parachuteNames = new(StringComparer.Ordinal);
    private EditorAssemblyDraft? _draft;
    private string? _lastSignature;
    private int _lastCrewVersion;

    /// <summary>Plan 471: the mass of the people the craft would launch with, kg by entry id (null: nobody). The head gives it from the crew manifest and the config's <c>kerbalCrewMass</c>.</summary>
    public Func<EditorAssemblyDraft, IReadOnlyDictionary<string, double>?>? CrewMassKgByEntryId { get; set; }

    /// <summary>Plan 471: changes when the crew manifest changes (<see cref="Periapsis.Sim.Crew.EditorCrewAssignment.Version"/>), so <see cref="Sync"/> reports it.</summary>
    public Func<int>? CrewVersion { get; set; }

    private EditorBodyChoice? _body;
    private EditorCondition _condition = EditorCondition.SeaLevel;
    private int _bodyVersion;
    private int _lastBodyVersion;

    /// <summary>Plan 592: the bodies the readout can be for (the home body first); empty until the head gives them. The choice lasts as long as this staging (the editor session).</summary>
    public IReadOnlyList<EditorBodyChoice> Bodies { get; set; } = Array.Empty<EditorBodyChoice>();

    /// <summary>Plan 592: the body the readout is for; null (nothing chosen) is the home body at sea level, as before.</summary>
    public EditorBodyChoice? Body => _body;

    /// <summary>Plan 592: the altitude (or vacuum) the readout is for.</summary>
    public EditorCondition Condition => _condition;

    /// <summary>Plan 592: chooses the body and condition the readout is for; <see cref="Sync"/> then reports a change so the cards are rebuilt.</summary>
    public void Choose(EditorBodyChoice? body, EditorCondition condition)
    {
        if (Equals(body, _body) && condition == _condition)
            return;
        _body = body;
        _condition = condition;
        _bodyVersion++;
    }

    /// <param name="catalogue">The part catalogue (part names to definitions).</param>
    public EditorStaging(PartCatalogue catalogue)
    {
        Guard.ThrowIfNull(catalogue);
        _catalogue = catalogue;
        foreach (var def in catalogue.Parts)
        {
            if (PartStagingEligibility.IsStagedDecouplerOrClamp(def))
                _decouplerNames.Add(def.Name);
            if (PartStagingEligibility.IsParachute(def))
                _parachuteNames.Add(def.Name);
        }
    }

    /// <summary>The number the player sees for a raw stage: the raw-highest stage (it fires first) is 0.</summary>
    public static int DisplayNumber(EditorAssemblyDraft draft, int rawStage) => draft.StageCount - 1 - rawStage;

    /// <summary>True for the stage that fires first (the raw-highest).</summary>
    public static bool IsActive(EditorAssemblyDraft draft, int rawStage) => rawStage == draft.StageCount - 1;

    /// <summary>The card title: <c>Stage N</c>, with <c>(current)</c> on the stage that fires first.</summary>
    public static string Title(EditorAssemblyDraft draft, int rawStage) =>
        IsActive(draft, rawStage)
            ? Txt.Get("#PERI_stg_title_current", DisplayNumber(draft, rawStage).ToString(CultureInfo.InvariantCulture))
            : Txt.Get("#PERI_stg_title", DisplayNumber(draft, rawStage).ToString(CultureInfo.InvariantCulture));

    /// <summary>The stage rows in the order the column shows them: the stage that fires first at the bottom, so the list is the draft's rows reversed.</summary>
    public static IReadOnlyList<EditorStageRow> ColumnRows(EditorAssemblyDraft draft)
    {
        var stages = draft.GetStages();
        var rows = new List<EditorStageRow>(stages.Count);
        for (var i = stages.Count - 1; i >= 0; i--)
            rows.Add(stages[i]);
        return rows;
    }

    // ---- following a draft ---------------------------------------------------------------------------------------------------------

    /// <summary>
    /// Brings the staging up to date with <paramref name="draft"/>: true when the draft is another one or its stage assignments changed since the last call (or <paramref name="force"/>), after
    /// the primary parts that are still unstaged were staged. A draft that arrives with its parts (a loaded craft) counts as staged by its file: auto-staging is for
    /// parts the player places afterwards. Call it every frame; it does nothing while nothing changed.
    /// </summary>
    public bool Sync(EditorAssemblyDraft draft, bool force = false)
    {
        Guard.ThrowIfNull(draft);
        var swapped = !ReferenceEquals(draft, _draft);
        if (swapped)
        {
            _draft = draft;
            _autoStagedIds.Clear();
            _autoPlacedIds.Clear();
            foreach (var e in draft.Entries)
                _autoStagedIds.Add(e.EntryId);
            _lastLinkSignature = LinkSignature(draft); // a loaded craft keeps the staging its file has
        }
        var linkSignature = LinkSignature(draft);
        var linksChanged = linkSignature != _lastLinkSignature;
        // Plan 471: another person in a seat is another mass in the readout, so the cards are built again.
        var crewVersion = CrewVersion?.Invoke() ?? 0;
        var crewChanged = crewVersion != _lastCrewVersion;
        _lastCrewVersion = crewVersion;
        var bodyChanged = _bodyVersion != _lastBodyVersion;
        _lastBodyVersion = _bodyVersion;
        if (!force && !swapped && !linksChanged && !crewChanged && !bodyChanged && Signature(draft) == _lastSignature)
            return false;
        AutoStagePrimaryParts(draft);
        // Plan 365: a fuel line added or removed changes which engines share fuel, so the asparagus order is applied again (not on a plain stage drag: that stays the player's).
        if (linksChanged)
            ApplyFuelLineStaging(draft);
        _lastLinkSignature = linkSignature;
        _lastSignature = Signature(draft);
        return true;
    }

    /// <summary>
    /// Every unstaged, root-connected part that carries a primary stage action gets staged. A parachute joins one dedicated stage at the very bottom of the raw
    /// sequence (it fires last). Anything else gets a fresh stage of its own, shared with a directly node-connected decoupler or engine partner
    /// (<see cref="FindDecouplerEnginePartner"/>): a decoupler separating and the engine it releases igniting happen together. Runs until nothing is left, re-reading the
    /// unstaged entries each time (a symmetry set staged on one pass is not staged again). Parked parts and secondary parts are left alone.
    /// </summary>
    public void AutoStagePrimaryParts(EditorAssemblyDraft draft)
    {
        if (draft.Entries.Count == 0)
        {
            _autoStagedIds.Clear();
            return;
        }
        var stagedAny = false;
        var fresh = new HashSet<string>(StringComparer.Ordinal);
        var freshClamps = new List<string>();
        while (true)
        {
            EditorAssemblyDraftEntry? next = null;
            PartDefinition? nextDef = null;
            foreach (var e in draft.GetUnstagedEntries())
            {
                if (_autoStagedIds.Contains(e.EntryId) || !draft.IsConnectedToRoot(e.EntryId))
                    continue;
                if (!_catalogue.TryGet(e.PartName, out var def) || def is null)
                    continue;
                if (PartStagingEligibility.HasStageAction(def))
                {
                    next = e;
                    nextDef = def;
                    break;
                }
            }
            if (next is not { } entry || nextDef is null)
                break;

            int stage;
            EditorAssemblyDraftEntry? partner = null;
            if (PartStagingEligibility.IsParachute(nextDef))
            {
                stage = FindOrCreateParachuteStage(draft);
            }
            else if (LaunchClampData.HasClamp(nextDef))
            {
                // Plan 1520: a launch clamp goes into the launch stage (the one the first press fires, displayed "Stage 0"), never a stage of its own beside it.
                stage = FindOrCreateLaunchStage(draft);
                freshClamps.Add(entry.EntryId);
            }
            else
            {
                partner = FindDecouplerEnginePartner(draft, entry, nextDef);
                if (partner is { } clampPartner && IsClampEntry(clampPartner))
                    partner = null; // plan 1520: a clamp never pairs with an engine, it goes to the launch stage on its own
                // Plan 365: engines that draw fuel through fuel lines light together in one stage, and a decoupler never joins such an engine's stage (each decoupler
                // pair keeps a stage of its own so the boosters can be dropped one pair at a time). Both leave the pairing rule out.
                var crossFedEngine = PartStagingEligibility.IsEngine(nextDef) ? FindCrossFedEngine(draft, entry, onlyStaged: true) : null;
                if (crossFedEngine is not null
                    || (partner is { } pairedEntry && IsEngineEntry(pairedEntry) && FindCrossFedEngine(draft, pairedEntry, onlyStaged: false) is not null))
                    partner = null;
                // Join the partner's stage when it was staged in an earlier pass; else start a fresh one, shared with the partner if it is unstaged too.
                stage = crossFedEngine?.Stage ?? (partner is { Stage: { } existing } ? existing : draft.AddStage());
            }

            draft.AssignStage(entry.EntryId, stage);
            foreach (var member in draft.GetGroupMembers(entry.EntryId))
            {
                _autoStagedIds.Add(member.EntryId);
                fresh.Add(member.EntryId);
                _autoPlacedIds.Add(member.EntryId);
            }
            stagedAny = true;

            if (partner is { Stage: null } unstagedPartner)
            {
                draft.AssignStage(unstagedPartner.EntryId, stage);
                foreach (var member in draft.GetGroupMembers(unstagedPartner.EntryId))
                {
                    _autoStagedIds.Add(member.EntryId);
                    fresh.Add(member.EntryId);
                    _autoPlacedIds.Add(member.EntryId);
                }
            }
        }
        if (stagedAny)
        {
            OrderBoostersAndDecouplers(draft, _autoPlacedIds);
            ApplyFuelLineStaging(draft);
            // Plan 1520: engines or decouplers staged in the same call may have opened a stage above the clamp's; the clamp follows to the launch stage.
            // A clamp left alone in a stage of its own by an earlier call (the first engine came after it) is brought along too; one the player put among other parts stays.
            foreach (var e in draft.Entries)
            {
                if (e.Stage is not int s || !_autoPlacedIds.Contains(e.EntryId) || freshClamps.Contains(e.EntryId) || !IsClampEntry(e))
                    continue;
                if (draft.Entries.Where(o => o.Stage == s).All(IsClampEntry))
                    freshClamps.Add(e.EntryId);
            }
            if (freshClamps.Count > 0)
            {
                foreach (var id in freshClamps)
                {
                    if (!draft.TryGetEntry(id, out var clamp) || clamp.Stage is null)
                        continue;
                    var launch = FindOrCreateLaunchStage(draft);
                    if (clamp.Stage != launch)
                        draft.AssignStage(id, launch);
                }
                RemoveEmptyStages(draft);
            }
        }
    }

    /// <summary>
    /// Plan 1520: the raw index of the launch stage, the raw-highest one (it fires first, displayed "Stage 0"). A craft with no stage yet, or whose top stage is the
    /// parachutes' (a dedicated stage that fires last), gets a new one on top.
    /// </summary>
    public int FindOrCreateLaunchStage(EditorAssemblyDraft draft)
    {
        var top = draft.StageCount - 1;
        if (top < 0)
            return draft.AddStage();
        var members = draft.Entries.Where(e => e.Stage == top).ToList();
        if (members.Count > 0 && members.All(m => _parachuteNames.Contains(m.PartName)))
            return draft.AddStage();
        return top;
    }

    /// <summary>
    /// The raw index of the parachute stage: an existing stage whose members are all parachutes (looked for fresh on every call, so it stays right when the player
    /// moves or removes it), else a new one at the bottom of the raw sequence.
    /// </summary>
    public int FindOrCreateParachuteStage(EditorAssemblyDraft draft)
    {
        foreach (var row in draft.GetStages())
        {
            if (row.Members.Count == 0)
                continue;
            var allParachutes = true;
            foreach (var member in row.Members)
            {
                if (!_catalogue.TryGet(member.PartName, out var def) || def is null || !PartStagingEligibility.IsParachute(def))
                {
                    allParachutes = false;
                    break;
                }
            }
            if (allParachutes)
                return row.Index;
        }
        return draft.InsertStageAtBottom();
    }

    /// <summary>
    /// The directly stack-node-connected neighbour (parent or child, never a surface attachment) that pairs with <paramref name="entry"/> as a decoupler and engine:
    /// whichever role the entry is not. Looked for in both directions (a decoupler under an engine, and an engine under a decoupler).
    /// </summary>
    public EditorAssemblyDraftEntry? FindDecouplerEnginePartner(EditorAssemblyDraft draft, EditorAssemblyDraftEntry entry, PartDefinition entryDef)
    {
        var entryIsEngine = PartStagingEligibility.IsEngine(entryDef);
        var entryIsDecoupler = !entryIsEngine && PartStagingEligibility.IsStagedDecouplerOrClamp(entryDef);
        if (!entryIsEngine && !entryIsDecoupler)
            return null;

        // Plan 411: only an engine ABOVE the decoupler (its parent) pairs with it: that engine lights as the stage below is dropped. An engine below a
        // decoupler is carried by it (a booster on its decoupler) and must light in an earlier stage, so it does not pair.
        if (entryIsDecoupler && entry.ParentEntryId is not null && entry.ParentNodeKey is not null
            && !AttachmentNode.IsSurfaceKey(entry.ParentNodeKey)
            && draft.TryGetEntry(entry.ParentEntryId, out var parent)
            && _catalogue.TryGet(parent.PartName, out var parentDef) && parentDef is not null
            && IsOppositeRole(entryIsEngine, entryIsDecoupler, parentDef))
            return parent;

        foreach (var candidate in draft.Entries)
        {
            if (!entryIsEngine)
                break;
            if (!string.Equals(candidate.ParentEntryId, entry.EntryId, StringComparison.Ordinal))
                continue;
            if (candidate.ParentNodeKey is null || AttachmentNode.IsSurfaceKey(candidate.ParentNodeKey))
                continue;
            if (!_catalogue.TryGet(candidate.PartName, out var childDef) || childDef is null)
                continue;
            if (IsOppositeRole(entryIsEngine, entryIsDecoupler, childDef))
                return candidate;
        }
        return null;
    }

    /// <summary>True when <paramref name="otherDef"/> has the role a partner of the entry has (a decoupler or clamp for an engine, an engine for a decoupler).</summary>
    public static bool IsOppositeRole(bool entryIsEngine, bool entryIsDecoupler, PartDefinition otherDef)
    {
        if (entryIsEngine)
            return PartStagingEligibility.IsStagedDecouplerOrClamp(otherDef);
        if (entryIsDecoupler)
            return PartStagingEligibility.IsEngine(otherDef);
        return false;
    }

    // ---- what a row shows -----------------------------------------------------------------------------------------------------------

    /// <summary>
    /// The members a row shows: parts with a primary stage action or a secondary (action group) one. A part the catalogue cannot resolve is kept: the panel never
    /// hides a part because it failed to classify it, only because it positively knows it is dead mass for staging (tanks, structure, wings).
    /// </summary>
    public IReadOnlyList<EditorAssemblyDraftEntry> FilterShowable(IReadOnlyList<EditorAssemblyDraftEntry> entries)
    {
        if (entries.Count == 0)
            return entries;
        var result = new List<EditorAssemblyDraftEntry>(entries.Count);
        foreach (var e in entries)
        {
            if (!_catalogue.TryGet(e.PartName, out var def) || def is null
                || PartStagingEligibility.HasStageAction(def)
                || PartStagingEligibility.IsActionGroupCandidate(def))
                result.Add(e);
        }
        return result;
    }

    /// <summary>
    /// True for a secondary (action group candidate) part that is not also primary: it is drawn dimmed and starts unstaged. A part the catalogue cannot resolve is
    /// primary (never downgraded for failing to classify).
    /// </summary>
    public bool IsSecondary(EditorAssemblyDraftEntry member)
    {
        if (!_catalogue.TryGet(member.PartName, out var def) || def is null)
            return false;
        return !PartStagingEligibility.HasStageAction(def) && PartStagingEligibility.IsActionGroupCandidate(def);
    }

    /// <summary>The entry ids of a stage's highlight set (its members and the passive parts up the stack to the next stage), for the hover on the craft.</summary>
    public static IReadOnlyList<string> HighlightIds(EditorAssemblyDraft draft, int rawStage) => Ids(draft.GetStageHighlightSet(rawStage));

    /// <summary>The entry ids of a list of entries.</summary>
    public static IReadOnlyList<string> Ids(IReadOnlyList<EditorAssemblyDraftEntry> entries)
    {
        var ids = new List<string>(entries.Count);
        foreach (var e in entries)
            ids.Add(e.EntryId);
        return ids;
    }

    // ---- drops ---------------------------------------------------------------------------------------------------------------------

    /// <summary>A part chip dropped on a stage (<paramref name="targetStage"/>) or on the unstaged row (null): it and its symmetry set take that stage or lose theirs.</summary>
    public static void DropPart(EditorAssemblyDraft draft, string entryId, int? targetStage)
    {
        if (string.IsNullOrEmpty(entryId))
            return;
        if (targetStage is { } stage)
            draft.AssignStage(entryId, stage);
        else
            draft.ClearStage(entryId);
    }

    /// <summary>A stage's header dropped on another stage: it moves there and the stages between shift. Dropped on the unstaged row nothing happens (there is no "unstage a whole stage").</summary>
    public static void DropStage(EditorAssemblyDraft draft, int fromStage, int? targetStage)
    {
        if (targetStage is { } to)
            draft.MoveStage(fromStage, to);
    }

    // ---- change signature and analysis ---------------------------------------------------------------------------------------------

    /// <summary>
    /// A cheap change signature over what the rows depend on: the stage count, every entry's stage and its launch settings (deploy, thrust limit and resource fills
    /// change the delta-v, the thrust-to-weight and the mass).
    /// </summary>
    public static string Signature(EditorAssemblyDraft draft)
    {
        var sb = new StringBuilder();
        sb.Append(draft.StageCount).Append('|');
        foreach (var e in draft.Entries)
        {
            sb.Append(e.EntryId).Append(':').Append(e.Stage?.ToString(CultureInfo.InvariantCulture) ?? "u");
            if (e.LaunchSettings is { } ls && !ls.IsEmpty)
            {
                sb.Append(':').Append((int)ls.Deploy).Append(':')
                    .Append(ls.ThrustLimit?.ToString("R", CultureInfo.InvariantCulture) ?? "-");
                if (ls.ResourceFills is not null)
                {
                    foreach (var kv in ls.ResourceFills)
                        sb.Append(':').Append(kv.Key).Append('=').Append(kv.Value.ToString("R", CultureInfo.InvariantCulture));
                }
            }
            sb.Append(',');
        }
        return sb.ToString();
    }

    /// <summary>
    /// Runs <see cref="EditorStageAnalysis.Analyse"/> once for the whole draft (sea-level thrust-to-weight at the home body) and indexes it by raw stage. Empty with
    /// no stages.
    /// </summary>
    /// <param name="draft">The draft.</param>
    /// <param name="densitiesKgPerUnit">The install's resource densities (kg per unit); without them every stage reads 0 m/s.</param>
    public EditorStageReadout Analyse(EditorAssemblyDraft draft, IReadOnlyDictionary<string, double>? densitiesKgPerUnit)
    {
        var byStage = new Dictionary<int, EditorStageAnalysis.StageAnalysisRow>();
        if (draft.StageCount == 0)
            return new EditorStageReadout(byStage, null);
        // Plan 592: a chosen body gives its gravity and the pressure of the chosen altitude; none chosen is the home body at sea level, as before.
        var rows = EditorStageAnalysis.Analyse(
            draft, _catalogue.ByName, densitiesKgPerUnit, _body?.Mu ?? HomeBodyMu, _body?.RadiusMetres ?? HomeBodyRadiusMetres, _decouplerNames, _parachuteNames,
            crewMassKgByEntryId: CrewMassKgByEntryId?.Invoke(draft),
            ambientPressureAtm: _body is { } body ? body.PressureAtm(_condition) : null,
            ascentBody: _condition.Ascent ? _body : null);
        foreach (var row in rows)
            byStage[row.Stage] = row;
        return new EditorStageReadout(byStage, EditorStageAnalysis.TotalDeltaV(rows));
    }

    /// <summary>Plan 1671: the tooltip of a stage read on the ascent (the altitude in km, one decimal, and the pressure in atm, three); null in the other modes.</summary>
    public static string? AscentTipText(EditorStageAnalysis.StageAnalysisRow row) =>
        row.AscentAltitudeMetres is double alt && row.AscentPressureAtm is double atm
            ? Txt.Get("#PERI_stg_ascent_tip", (alt / 1000.0).ToString("F1", CultureInfo.InvariantCulture), atm.ToString("F3", CultureInfo.InvariantCulture))
            : null;

    /// <summary>The footer text: the craft's total delta-v, or a dash when there is none.</summary>
    public static string TotalText(EditorStageReadout readout) =>
        readout.TotalDeltaV is { } total && total > 0
            ? Txt.Get("#PERI_stg_total_dv", ((int)total).ToString(CultureInfo.InvariantCulture))
            : Txt.Get("#PERI_stg_total_dv_none");

    /// <summary>A card's delta-v and thrust-to-weight text (empty when the stage has neither).</summary>
    public static string ReadoutText(EditorStageAnalysis.StageAnalysisRow row) =>
        row.DeltaVMetresPerSecond > 0 || row.ThrustToWeightRatio > 0
            ? "dV " + ((int)row.DeltaVMetresPerSecond).ToString(CultureInfo.InvariantCulture)
                + "  TWR " + row.ThrustToWeightRatio.ToString("F1", CultureInfo.InvariantCulture)
            : "";

    /// <summary>The thrust-to-weight of the stage that fires first is shown red below this value.</summary>
    public const double LowTwr = 1.0;
}
