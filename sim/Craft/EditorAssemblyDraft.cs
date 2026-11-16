// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Scene;
using Periapsis.Data.Parts;
using Periapsis.Sim.Math;
using Periapsis.Sim.Units;

namespace Periapsis.Sim.Craft;

/// <summary>
/// One placement in a mutable <see cref="EditorAssemblyDraft"/>: a part, its computed pose
/// in assembly space, and which parent entry/node it is attached to. <see cref="ParentEntryId"/>
/// and <see cref="ParentNodeKey"/> are both null for the root entry. <see cref="Stage"/> is null
/// for an unstaged part, matching <c>.craft</c>'s <c>istg = -1</c> convention
/// (docs/01-config-container-format.md §12.6.2.5) without adopting the sentinel in memory.
/// </summary>
public readonly record struct EditorAssemblyDraftEntry(
    string EntryId,
    string PartName,
    Pose AssemblyPose,
    string? ParentEntryId,
    string? ParentNodeKey,
    string? ChildNodeKey,
    double? MassTonnes,
    string? SymmetryGroupId = null,
    Pose? NaturalAssemblyPose = null,
    int? Stage = null,
    PartLaunchSettings? LaunchSettings = null,
    string? FuelLineTargetEntryId = null,
    LinkedMeshAttachment? LinkedMesh = null,
    string? StrutTargetEntryId = null,
    int MirrorAxis = -1, // plan 638: a Radial twin is a true reflection: the part's own axis (0 to 2) its drawn geometry is negated along before the pose turns it (the craft file's mir = 1,1,-1); -1: not flipped
    IReadOnlyList<Periapsis.Data.Config.ConfigNode>? KeptModules = null) // plan 663: the MODULE nodes of the loaded craft this build does not implement, kept as read and written back as read (never edited here)
{
    /// <summary>The entry a compound part (fuel line or strut) reaches (plan 336), or null.</summary>
    public string? LinkTargetEntryId => FuelLineTargetEntryId ?? StrutTargetEntryId;
}

/// <summary>
/// Snapshot of an <see cref="EditorAssemblyDraft"/> in the same shape the read-only
/// <see cref="CraftAssembly"/> exposes: a per-part pose list plus centre of mass.
/// </summary>
public readonly record struct EditorAssemblyDraftSnapshot(
    IReadOnlyList<CraftAssemblyPart> Parts,
    Vec3 CentreOfMass);

/// <summary>
/// One row of <see cref="EditorAssemblyDraft.GetStages"/>: a stage slot (which may be empty)
/// and the entries currently assigned to it, in draft insertion order.
/// </summary>
public readonly record struct EditorStageRow(
    int Index,
    IReadOnlyList<EditorAssemblyDraftEntry> Members);

/// <summary>
/// Mutable write-side counterpart to the read-only <see cref="CraftAssembly"/>
/// (docs/plans/017-editor-catalogue-and-attach.md Solution §7): a tree of part placements
/// built up click by click in the vessel editor, rather than parsed from a <c>.craft</c> file.
/// All poses are in assembly space (docs/09-simulation-core.md §1.1.1) — the same frame
/// <c>CraftAssembly.Parts</c> already use — so <see cref="Snapshot"/> feeds
/// <c>SimPresentationAdapter</c>'s existing assembly→body mapping without any conversion of
/// its own. This type does not read or write <c>.craft</c> files; its shape is a forward
/// reference to what plan 018 will serialize (<c>pos</c>/<c>rot</c>/<c>link</c>/<c>attN</c>,
/// docs/01-config-container-format.md §12.6), not an implementation of that serialization.
/// </summary>
public sealed partial class EditorAssemblyDraft
{
    private readonly VersionedList<EditorAssemblyDraftEntry> _entries = new();
    private int _stateVersion;

    /// <summary>Plan 409: counts every change of the craft (a part added, moved or edited, a stage or symmetry group changed, the flag). Equal values mean the draft is exactly as it was; a head compares it instead of walking the parts.</summary>
    public int Version => _entries.Version + _stateVersion;
    private readonly Dictionary<string, EditorSymmetryMethod> _groupSymmetryMethods = new(StringComparer.Ordinal);
    private int _nextEntryId;
    private int _nextGroupId;
    private int _stageCount;
    private readonly EditorFacility _facility;

    /// <summary>Get the default symmetry method for this facility: Radial for SPH, Mirror for VAB (owner decision 2026-10-23, plan 561).</summary>
    private EditorSymmetryMethod DefaultSymmetryMethod =>
        _facility == EditorFacility.SPH ? EditorSymmetryMethod.Radial : EditorSymmetryMethod.Mirror;

    private EditorSymmetryMethod _toolMethod;

    /// <summary>The craft's flag url (plan 350, the <c>missionFlag</c> header of the <c>.craft</c>); null means the agency flag. Not part of the part list: a change does not touch the entries.</summary>
    public string? MissionFlag
    {
        get => _missionFlag;
        set
        {
            _missionFlag = value;
            ++_stateVersion;
        }
    }

    private string? _missionFlag;

    /// <summary>
    /// Create a new draft for the given facility. Defaults VAB if not specified for
    /// backwards compatibility.
    /// </summary>
    public EditorAssemblyDraft(EditorFacility facility = EditorFacility.VAB)
    {
        _facility = facility;
        _toolMethod = DefaultSymmetryMethod;
    }
    private int _radialCount = 1;
    private bool _surfaceSnap = true;
    private EditorHangarTool _hangarTool = EditorHangarTool.Place;

    /// <summary>
    /// Playtest cap (metres) on translation away from the pose captured at attach
    /// (docs/plans/017c-editor-offset-and-rotate.md). Hangar-tune, then lock.
    /// </summary>
    public const double OffsetLimitMetres = 1.0;

    /// <summary>
    /// Mirror (even split about the parent's cylinder, counts 1/2/3/4/6/8) or Radial
    /// (a fixed-angle same-side pair, counts 1/2 only — docs/plans/017b-editor-symmetry.md).
    /// Switching onto Radial clamps a count above 2 down to 2.
    /// </summary>
    public EditorSymmetryMethod ToolMethod
    {
        get => _toolMethod;
        set
        {
            _toolMethod = value;
            // Plan 561 (owner): Radial is the plane mirror now, 1x or 2x only; switching onto it drops a larger count to 2x. Mirror keeps 1/2/3/4/6/8.
            if (_toolMethod == EditorSymmetryMethod.Radial && _radialCount > 2)
                _radialCount = 2;
        }
    }

    /// <summary>
    /// Copy count: 1, 2, 3, 4, 6, or 8 on Mirror; 1 or 2 on Radial. 1 = single part,
    /// no extra copies. Setting above 2 while Radial is selected clamps to 2.
    /// </summary>
    public int RadialCount
    {
        get => _radialCount;
        set => _radialCount = _toolMethod == EditorSymmetryMethod.Radial && value > 2 ? 2 : value;
    }

    /// <summary>
    /// When true, hull attach snaps the in-hand part's azimuth around the parent
    /// cylinder to 8 meridians (45°). Height along the tank stays free. Extra
    /// Mirror/Radial copies still fan from that snapped pose as usual. Defaults
    /// on; hold Alt in the hangar to bypass for one hover.
    /// </summary>
    public bool SurfaceSnap
    {
        get => _surfaceSnap;
        set => _surfaceSnap = value;
    }

    /// <summary>
    /// Plan 1433: true (the default) when the Move and Rotate gizmos work along the selected part's own axes, false for the assembly's axes (the original's local/absolute toggle).
    /// </summary>
    public bool GizmoLocalAxes { get; set; } = true;

    /// <summary>Flips <see cref="GizmoLocalAxes"/>.</summary>
    public void ToggleGizmoLocalAxes() => GizmoLocalAxes = !GizmoLocalAxes;

    /// <summary>
    /// Place (pick-up), Move, Rotate, or Re-root (plan 393: a click makes the part the root, <see cref="ReRoot"/>).
    /// </summary>
    public EditorHangarTool HangarTool
    {
        get => _hangarTool;
        set => _hangarTool = value;
    }

    /// <summary>
    /// The facility where this draft is being created: either the Vehicle Assembly
    /// Building (VAB) or the Spaceplane Hangar (SPH). Determines behavioural defaults
    /// like default symmetry method and presentation-layer framing.
    /// </summary>
    public EditorFacility Facility => _facility;

    /// <summary>All current entries, in insertion (attach) order. Empty until a root is placed.</summary>
    public IReadOnlyList<EditorAssemblyDraftEntry> Entries => _entries;

    /// <summary>Entry id of the root part, or null if nothing has been placed yet.</summary>
    public string? RootEntryId => _entries.Count > 0 ? _entries[0].EntryId : null;

    public bool TryGetEntry(string entryId, out EditorAssemblyDraftEntry entry)
    {
        var i = IndexOf(entryId);
        if (i < 0)
        {
            entry = default;
            return false;
        }

        entry = _entries[i];
        return true;
    }

    /// <summary>
    /// Place the first part of the draft at the assembly-space origin with identity
    /// orientation — the same fallback <c>CraftAssembly.ReadPose</c> uses for a missing
    /// <c>pos</c>/<c>rot</c>. Throws if a root already exists; <see cref="Detach"/> it first.
    /// </summary>
    public string PlaceRoot(string partName, double? massTonnes = null) =>
        PlaceRoot(partName, Pose.Identity, massTonnes);

    /// <summary>
    /// Place the first part of the draft at <paramref name="assemblyPose"/>. Throws if any
    /// entry is already present; use <see cref="InsertRoot"/> to put a picked-up root back
    /// in front of leftover parked parts.
    /// </summary>
    public string PlaceRoot(string partName, Pose assemblyPose, double? massTonnes = null)
    {
        Guard.ThrowIfNullOrWhiteSpace(partName);
        if (_entries.Count > 0)
            throw new InvalidOperationException(
                "Draft already has a root entry; detach it before placing a new one.");

        var id = NextEntryId();
        _entries.Add(new EditorAssemblyDraftEntry(id, partName, assemblyPose, null, null, null, massTonnes, NaturalAssemblyPose: assemblyPose));
        return id;
    }

    /// <summary>
    /// Insert a new root at index 0 at <paramref name="assemblyPose"/>, even when parked
    /// leftover parts still occupy the list. Those leftovers stay unparented (parked). Used
    /// when dropping a part that was picked up as the previous root.
    /// </summary>
    public string InsertRoot(string partName, Pose assemblyPose, double? massTonnes = null)
    {
        Guard.ThrowIfNullOrWhiteSpace(partName);
        var id = NextEntryId();
        _entries.Insert(0, new EditorAssemblyDraftEntry(id, partName, assemblyPose, null, null, null, massTonnes, NaturalAssemblyPose: assemblyPose));
        return id;
    }

    /// <summary>
    /// Attach a new part to the entry <paramref name="parentEntryId"/>, mating
    /// <paramref name="parentNode"/> (one of the parent's own attach nodes) with the new
    /// part's own <paramref name="childNode"/>. The child's assembly-space pose is computed by
    /// <see cref="ComputeChildPose"/> from the two nodes' decoded position/direction. Returns
    /// the new entry's id.
    /// </summary>
    public string Attach(
        string parentEntryId,
        AttachmentNode parentNode,
        string childPartName,
        AttachmentNode childNode,
        double? childMassTonnes = null)
    {
        Guard.ThrowIfNullOrWhiteSpace(parentEntryId);
        Guard.ThrowIfNullOrWhiteSpace(childPartName);

        var parentIndex = IndexOf(parentEntryId);
        if (parentIndex < 0)
            throw new ArgumentException($"No entry with id '{parentEntryId}'.", nameof(parentEntryId));

        var parent = _entries[parentIndex];
        var childPose = ComputeChildPose(parent.AssemblyPose, parentNode, childNode);
        return AttachAt(parentEntryId, parentNode, childPartName, childNode, childPose, childMassTonnes);
    }

    /// <summary>
    /// Attach a new part at an already-computed assembly-space pose, bypassing
    /// <see cref="ComputeChildPose"/>. The vessel editor's live hover preview needs this: it
    /// mates nodes directly against the parent's <i>rendered</i> transform (matching whatever the
    /// user actually saw snapped in the Unity scene), then converts that render-space pose back
    /// to assembly space via <c>CraftAssembly.BodyToAssemblyPose</c> — mating in assembly space
    /// via <see cref="ComputeChildPose"/> and converting forward does not reproduce the same
    /// result (a node's local position/direction are not themselves reinterpreted through the
    /// assembly↔body change of basis, so the two paths disagree once rendered; see
    /// <c>CraftAssembly.BodyToAssemblyOrientation</c>'s own doc comment). <see cref="Attach"/>
    /// itself now delegates here once it has computed a pose the ordinary way.
    /// </summary>
    public string AttachAt(
        string parentEntryId,
        AttachmentNode parentNode,
        string childPartName,
        AttachmentNode childNode,
        Pose childAssemblyPose,
        double? childMassTonnes = null,
        int mirrorAxis = -1)
    {
        Guard.ThrowIfNullOrWhiteSpace(parentEntryId);
        Guard.ThrowIfNullOrWhiteSpace(childPartName);

        var parentIndex = IndexOf(parentEntryId);
        if (parentIndex < 0)
            throw new ArgumentException($"No entry with id '{parentEntryId}'.", nameof(parentEntryId));

        if (IsNodeOccupied(parentEntryId, parentNode.Key))
            throw new InvalidOperationException(
                $"Node '{parentNode.Key}' on entry '{parentEntryId}' is already occupied.");

        var id = NextEntryId();
        _entries.Add(new EditorAssemblyDraftEntry(
            id, childPartName, childAssemblyPose, parentEntryId, parentNode.Key, childNode.Key, childMassTonnes,
            NaturalAssemblyPose: childAssemblyPose, MirrorAxis: mirrorAxis));
        return id;
    }

    /// <summary>
    /// True if <paramref name="nodeKey"/> on <paramref name="entryId"/> is already mated:
    /// either this entry attached to its parent through that node
    /// (<see cref="EditorAssemblyDraftEntry.ChildNodeKey"/>), or some other entry attached
    /// to this one through that node (<see cref="EditorAssemblyDraftEntry.ParentNodeKey"/>).
    /// Unknown entry ids are unoccupied. Stack nodes are exclusive (a second mate would
    /// occupy the same point). <c>node_attach</c> is a surface-mount flag, not a snap
    /// point — any number of parts may side-mount on the same parent.
    /// </summary>
    public bool IsNodeOccupied(string entryId, string nodeKey)
    {
        Guard.ThrowIfNullOrWhiteSpace(entryId);
        Guard.ThrowIfNullOrWhiteSpace(nodeKey);

        if (AttachmentNode.IsSurfaceKey(nodeKey))
            return false;

        foreach (var e in _entries)
        {
            if (string.Equals(e.EntryId, entryId, StringComparison.Ordinal)
                && string.Equals(e.ChildNodeKey, nodeKey, StringComparison.Ordinal))
                return true;

            if (string.Equals(e.ParentEntryId, entryId, StringComparison.Ordinal)
                && string.Equals(e.ParentNodeKey, nodeKey, StringComparison.Ordinal))
                return true;
        }

        return false;
    }

    /// <summary>
    /// Place a part freely on the canvas — it has no parent and is not the root. It will
    /// appear semi-transparent in the editor and is excluded from save/flight until it is
    /// attached to the root tree. The root is always the first entry (index 0); this method
    /// adds subsequent entries with <c>ParentEntryId == null</c>.
    /// </summary>
    public string PlaceFree(string partName, Pose assemblyPose, double? massTonnes = null)
    {
        Guard.ThrowIfNullOrWhiteSpace(partName);
        var id = NextEntryId();
        _entries.Add(new EditorAssemblyDraftEntry(id, partName, assemblyPose, null, null, null, massTonnes, NaturalAssemblyPose: assemblyPose));
        return id;
    }

    /// <summary>
    /// A copy holding only the root and the entries connected to it, in the same order, with the
    /// same stages, symmetry groups and tool state. Free-placed parts and anything attached to them
    /// are left out: they are editor scratch, not part of the craft, so saving or launching must not
    /// see them (a parentless non-root part made the saved file fail to load, and flew with the
    /// craft). This draft is not changed.
    /// </summary>
    public EditorAssemblyDraft CopyConnectedToRoot()
    {
        var copy = new EditorAssemblyDraft(_facility)
        {
            _nextEntryId = _nextEntryId,
            _nextGroupId = _nextGroupId,
            _stageCount = _stageCount,
            _toolMethod = _toolMethod,
            _radialCount = _radialCount,
            _surfaceSnap = _surfaceSnap,
            _hangarTool = _hangarTool,
            MissionFlag = MissionFlag,
            WheelCatalogue = WheelCatalogue,
        };
        foreach (var e in _entries)
        {
            if (IsConnectedToRoot(e.EntryId))
                copy._entries.Add(e);
        }
        foreach (var kv in _groupSymmetryMethods)
            copy._groupSymmetryMethods[kv.Key] = kv.Value;
        return copy;
    }

    /// <summary>
    /// True if <paramref name="entryId"/> is the root or can trace its parent chain back to
    /// the root (index 0). Free-placed parts (ParentEntryId == null, not index 0) return false.
    /// </summary>
    public bool IsConnectedToRoot(string entryId)
    {
        var index = IndexOf(entryId);
        if (index < 0) return false;
        if (index == 0) return true;

        var visited = new HashSet<string>(StringComparer.Ordinal);
        var current = _entries[index];
        while (current.ParentEntryId is string parentId)
        {
            if (!visited.Add(parentId)) return false; // cycle guard
            var parentIdx = IndexOf(parentId);
            if (parentIdx < 0) return false;
            if (parentIdx == 0) return true;
            current = _entries[parentIdx];
        }
        return false; // ParentEntryId is null but not the root → free part
    }

    /// <summary>
    /// Remove <paramref name="entryId"/> and every entry attached beneath it, directly or
    /// transitively — the whole subtree, never just the one entry. Removing the root clears
    /// the entire draft. A no-op if <paramref name="entryId"/> is not present.
    /// </summary>
    public void Detach(string entryId) => DetachTaking(entryId);

    /// <summary>
    /// Remove all entries from the draft and reset the hangar tool state (symmetry
    /// method/count, surface snap, active tool) to its defaults. The draft becomes empty
    /// (no root). Resetting the tool state matters as much as clearing entries: a leftover
    /// <see cref="RadialCount"/> above 1 from earlier symmetry placements silently forces
    /// every subsequent attach into surface-mount-only mode (see
    /// <c>PlacementController.UpdateCandidateAndFollowCursor</c>'s <c>surfaceOnly</c> gate),
    /// which fails for ordinary stack-mounted parts — a fresh draft should behave like a
    /// fresh session, not carry that forward.
    /// </summary>
    public void Clear()
    {
        _entries.Clear();
        _groupSymmetryMethods.Clear();
        ++_stateVersion;
        _toolMethod = DefaultSymmetryMethod;
        _radialCount = 1;
        _surfaceSnap = true;
        _hangarTool = EditorHangarTool.Place;
        _stageCount = 0;
        ++_stateVersion;
    }

    /// <summary>
    /// Same as <see cref="Detach"/>, but returns the removed entries in their previous list
    /// order so a cancelled pick-up can put them back via <see cref="RestoreEntries"/>.
    /// Empty if <paramref name="entryId"/> is not present.
    /// </summary>
    public IReadOnlyList<EditorAssemblyDraftEntry> DetachTaking(string entryId)
    {
        Guard.ThrowIfNullOrWhiteSpace(entryId);
        var index = IndexOf(entryId);
        if (index < 0)
            return Array.Empty<EditorAssemblyDraftEntry>();

        if (index == 0)
        {
            // Root: its "subtree" is everything, including free-placed parts.
            var all = new List<EditorAssemblyDraftEntry>(_entries);
            _entries.Clear();
            return all;
        }

        // Free-placed or attached: take this entry and everything mounted beneath it
        // (including radial/surface children). A free part with no children is just itself.
        var toRemove = CollectDescendantIds(entryId);
        var taken = new List<EditorAssemblyDraftEntry>();
        foreach (var e in _entries)
        {
            if (toRemove.Contains(e.EntryId))
                taken.Add(e);
        }

        _entries.RemoveAll(e => toRemove.Contains(e.EntryId));
        DissolveSmallGroups();
        RemoveEmptyStages();
        return taken;
    }

    /// <summary>
    /// Remove exactly these ids (no extra descendants). Placement pick-up
    /// calls this after <see cref="RemoveSymmetrySiblings"/> plus
    /// <see cref="GetSubtree"/> so only the clicked tree leaves the draft.
    /// Taking the root does not also take unlisted parked parts —
    /// <see cref="DetachTaking(string)"/> still clears the whole draft.
    /// </summary>
    public IReadOnlyList<EditorAssemblyDraftEntry> DetachTakingIds(IReadOnlyList<string> ids)
    {
        if (ids is null)
            throw new ArgumentNullException(nameof(ids));
        if (ids.Count == 0)
            return Array.Empty<EditorAssemblyDraftEntry>();

        var set = new HashSet<string>(ids, StringComparer.Ordinal);
        var taken = new List<EditorAssemblyDraftEntry>();
        foreach (var e in _entries)
        {
            if (set.Contains(e.EntryId))
                taken.Add(e.LaunchSettings is { Fairing: not null } ls ? e with { LaunchSettings = ls with { Fairing = null } } : e); // plan 526: a picked-up fairing base loses its built shell
        }

        _entries.RemoveAll(e => set.Contains(e.EntryId));
        DissolveSmallGroups();
        RemoveEmptyStages();
        return taken;
    }

    /// <summary>
    /// Assign a new group id to every listed entry. Throws if fewer than two ids
    /// or any id is unknown. Returns the group id. The optional <paramref name="method"/>
    /// defaults to the current <see cref="ToolMethod"/> and determines which symmetry
    /// method (Mirror/Radial) formed this group (docs/01 §12.6.1, docs/plans/018b).
    /// </summary>
    public string FormGroup(IReadOnlyList<string> entryIds, EditorSymmetryMethod? method = null)
    {
        if (entryIds is null)
            throw new ArgumentNullException(nameof(entryIds));
        if (entryIds.Count < 2)
            throw new ArgumentException("A symmetry group needs at least two members.", nameof(entryIds));

        foreach (var id in entryIds)
        {
            if (IndexOf(id) < 0)
                throw new ArgumentException($"No entry with id '{id}'.", nameof(entryIds));
        }

        var gid = NextGroupId();
        var symmetryMethod = method ?? ToolMethod;
        _groupSymmetryMethods[gid] = symmetryMethod;
        ++_stateVersion;

        var set = new HashSet<string>(entryIds, StringComparer.Ordinal);
        for (var i = 0; i < _entries.Count; i++)
        {
            if (set.Contains(_entries[i].EntryId))
                _entries[i] = _entries[i] with { SymmetryGroupId = gid };
        }

        return gid;
    }

    /// <summary>
    /// Every entry sharing this entry's group id, including itself. Ungrouped → just this entry.
    /// Empty if the id is unknown.
    /// </summary>
    public IReadOnlyList<EditorAssemblyDraftEntry> GetGroupMembers(string entryId)
    {
        Guard.ThrowIfNullOrWhiteSpace(entryId);
        var index = IndexOf(entryId);
        if (index < 0)
            return Array.Empty<EditorAssemblyDraftEntry>();

        var gid = _entries[index].SymmetryGroupId;
        if (string.IsNullOrEmpty(gid))
            return new[] { _entries[index] };

        var result = new List<EditorAssemblyDraftEntry>();
        foreach (var e in _entries)
        {
            if (string.Equals(e.SymmetryGroupId, gid, StringComparison.Ordinal))
                result.Add(e);
        }

        return result;
    }

    /// <summary>
    /// Read the symmetry method (Mirror/Radial) that formed the group containing
    /// <paramref name="groupId"/>, or false if the group id is unknown or ungrouped.
    /// </summary>
    public bool TryGetGroupSymmetryMethod(string groupId, out EditorSymmetryMethod method)
    {
        if (string.IsNullOrEmpty(groupId))
        {
            method = EditorSymmetryMethod.Off;
            return false;
        }

        return _groupSymmetryMethods.TryGetValue(groupId, out method);
    }

    /// <summary>
    /// Delete every other member of this entry's symmetry group (and those
    /// members' subtrees). The clicked entry is ungrouped and left in place.
    /// No-op if the entry is not in a group.
    /// </summary>
    public void RemoveSymmetrySiblings(string entryId)
    {
        Guard.ThrowIfNullOrWhiteSpace(entryId);
        var members = GetGroupMembers(entryId);
        if (members.Count < 2)
            return;

        var drop = new HashSet<string>(StringComparer.Ordinal);
        foreach (var m in members)
        {
            if (string.Equals(m.EntryId, entryId, StringComparison.Ordinal))
                continue;
            foreach (var e in GetSubtree(m.EntryId))
                drop.Add(e.EntryId);
        }

        _entries.RemoveAll(e => drop.Contains(e.EntryId));
        DissolveSmallGroups();
    }

    /// <summary>
    /// Plan 477: sets the symmetry tool (method and copy count) to this entry's own symmetry set, so a part lifted off a craft (a loaded one included) carries its whole set in the hand:
    /// the other members are removed by the pick-up and the hand shows them again as copies. False, and the tool untouched, for a part in no set.
    /// </summary>
    public bool AdoptSymmetryOf(string entryId)
    {
        Guard.ThrowIfNullOrWhiteSpace(entryId);
        var members = GetGroupMembers(entryId);
        if (members.Count < 2 || members[0].SymmetryGroupId is not { Length: > 0 } gid || !TryGetGroupSymmetryMethod(gid, out var method) || method == EditorSymmetryMethod.Off)
            return false;
        ToolMethod = method;
        RadialCount = members.Count;
        return true;
    }

    /// <summary>
    /// Pick-up unit: this entry and everything attached under it (one tree branch).
    /// Other members of its symmetry group (and <i>their</i> branches) are deleted,
    /// not picked up. Returns the detached branch in subtree order.
    /// </summary>
    public IReadOnlyList<EditorAssemblyDraftEntry> DetachBranchBreakingSymmetry(string entryId)
    {
        Guard.ThrowIfNullOrWhiteSpace(entryId);
        var subtree = GetSubtree(entryId);
        if (subtree.Count == 0)
            return Array.Empty<EditorAssemblyDraftEntry>();

        RemoveSymmetrySiblings(entryId);

        var ids = new List<string>(subtree.Count);
        foreach (var e in subtree)
            ids.Add(e.EntryId);
        return DetachTakingIds(ids);
    }

    /// <summary>
    /// Group members plus each member's attachment subtree. Placement pick-up
    /// no longer uses this: clicking one copy deletes the others
    /// (<see cref="RemoveSymmetrySiblings"/>) and lifts only that subtree.
    /// Does not walk the parent chain. Clicked entry first; remaining in list order.
    /// </summary>
    public IReadOnlyList<EditorAssemblyDraftEntry> GetPickupSet(string entryId)
    {
        Guard.ThrowIfNullOrWhiteSpace(entryId);
        var members = GetGroupMembers(entryId);
        if (members.Count == 0)
            return Array.Empty<EditorAssemblyDraftEntry>();

        var seen = new HashSet<string>(StringComparer.Ordinal);
        var result = new List<EditorAssemblyDraftEntry>();
        foreach (var e in GetSubtree(entryId))
        {
            if (seen.Add(e.EntryId))
                result.Add(e);
        }

        foreach (var member in members)
        {
            if (string.Equals(member.EntryId, entryId, StringComparison.Ordinal))
                continue;
            foreach (var e in GetSubtree(member.EntryId))
            {
                if (seen.Add(e.EntryId))
                    result.Add(e);
            }
        }

        return result;
    }

    /// <summary>X: on Mirror, 1 → 2 → 3 → 4 → 6 → 8 → 1; on Radial, 1 ↔ 2.</summary>
    public void CycleCount(bool reverse = false)
    {
        // Plan 561 (owner): Radial is 1x or 2x only (X and Shift+X toggle); Mirror cycles 1, 2, 3, 4, 6, 8.
        if (ToolMethod == EditorSymmetryMethod.Radial)
        {
            RadialCount = RadialCount == 2 ? 1 : 2;
            return;
        }

        var counts = EditorSymmetry.CopyCounts;
        var idx = 0;
        for (var i = 0; i < counts.Length; i++)
        {
            if (counts[i] == RadialCount)
            {
                idx = i;
                break;
            }
        }

        RadialCount = counts[(idx + (reverse ? counts.Length - 1 : 1)) % counts.Length]; // plan 514: Shift+X steps down
    }

    /// <summary>The largest count Radial offers (plan 561); Mirror has all of <see cref="EditorSymmetry.CopyCounts"/>.</summary>
    public const int MaxSymmetryCount = 2;

    /// <summary>R: Mirror ↔ Radial. Switching onto Radial clamps a count above 2 down to 2.</summary>
    public void ToggleMethod()
    {
        ToolMethod = ToolMethod == EditorSymmetryMethod.Mirror
            ? EditorSymmetryMethod.Radial
            : EditorSymmetryMethod.Mirror;
    }

    /// <summary>C: hull-azimuth snap on/off (8 meridians around the parent cylinder).</summary>
    public void ToggleSurfaceSnap() => SurfaceSnap = !SurfaceSnap;

    /// <summary>
    /// Number of stage slots that exist (indices <c>0 .. StageCount - 1</c>), independent of
    /// whether any part is currently assigned to each one. A freshly added stage
    /// (<see cref="AddStage"/>) counts here before anything is assigned to it — this is the
    /// state that makes an empty stage row representable at all, since <see cref="GetStages"/>
    /// otherwise has nothing to derive an empty row from.
    /// </summary>
    public int StageCount => _stageCount;

    /// <summary>
    /// Add a new stage slot above the current top (docs/plans/018-editor-staging.md Solution
    /// §Data model). Returns its index (<c>StageCount - 1</c> after the call). The new slot
    /// starts empty; existing unstaged parts are not moved into it.
    /// </summary>
    public int AddStage()
    {
        ++_stateVersion;
        return _stageCount++;
    }

    /// <summary>
    /// Insert a new stage slot at the very bottom of the raw sequence (index 0) — the opposite of
    /// <see cref="AddStage"/>, which adds above the current top. Every existing entry's
    /// <see cref="EditorAssemblyDraftEntry.Stage"/> shifts up by one to make room; which entries
    /// belong to which stage is unaffected, only the numeric slot each occupies. Returns 0, the
    /// new stage's index. For a stage that must always fire last regardless of how many more
    /// stages get added later — docs/plans/018-editor-staging.md: parachutes get one dedicated
    /// stage here, kept separate from whatever engine/decoupler stage is being auto-assigned via
    /// <see cref="AddStage"/> at the same time.
    /// </summary>
    public int InsertStageAtBottom()
    {
        for (var i = 0; i < _entries.Count; i++)
        {
            if (_entries[i].Stage is int s)
                _entries[i] = _entries[i] with { Stage = s + 1 };
        }

        _stageCount++;
        ++_stateVersion;
        return 0;
    }

    /// <summary>
    /// Remove stage <paramref name="stage"/>. Every entry at a stage above it drops by one,
    /// closing the gap; entries at exactly <paramref name="stage"/> drop by one too — merging
    /// into what is now the stage below — except when <paramref name="stage"/> is 0, where
    /// there is no stage below to merge into and those entries become unassigned instead.
    /// Symmetry siblings are not specifically handled here: every member of a group already
    /// carries the same <see cref="EditorAssemblyDraftEntry.Stage"/> value (enforced by
    /// <see cref="AssignStage"/>), so the same renumbering rule naturally keeps them together.
    /// Throws if <paramref name="stage"/> is out of <c>0 .. StageCount - 1</c>.
    /// </summary>
    public void RemoveStage(int stage)
    {
        if (stage < 0 || stage >= _stageCount)
            throw new ArgumentOutOfRangeException(nameof(stage), stage, $"Stage must be in 0..{_stageCount - 1}.");

        for (var i = 0; i < _entries.Count; i++)
        {
            if (_entries[i].Stage is not int s || s < stage)
                continue;

            var newStage = s - 1;
            _entries[i] = _entries[i] with { Stage = newStage >= 0 ? newStage : null };
        }

        _stageCount--;
        ++_stateVersion;
    }

    /// <summary>
    /// Move stage <paramref name="from"/> to position <paramref name="to"/>, shifting every stage
    /// strictly between the two by one to close the gap and open the new slot — the same "move an
    /// item to a new position in a list" semantics a drag-and-drop stage row reorder needs
    /// (docs/plans/018-editor-staging.md: building top-down, the last-added engine ends up wanting
    /// to fire first, and a player correcting that by hand reorders whole stages, not just single
    /// parts). Every entry's <see cref="EditorAssemblyDraftEntry.Stage"/> is renumbered in one
    /// pass over <see cref="_entries"/>; membership within a stage (which entries belong to it) is
    /// unaffected — only which numeric slot they occupy changes. No-op if
    /// <paramref name="from"/> equals <paramref name="to"/>. Throws if either is outside
    /// <c>0 .. StageCount - 1</c>.
    /// </summary>
    public void MoveStage(int from, int to)
    {
        if (from < 0 || from >= _stageCount)
            throw new ArgumentOutOfRangeException(nameof(from), from, $"Stage must be in 0..{_stageCount - 1}.");
        if (to < 0 || to >= _stageCount)
            throw new ArgumentOutOfRangeException(nameof(to), to, $"Stage must be in 0..{_stageCount - 1}.");
        if (from == to)
            return;

        for (var i = 0; i < _entries.Count; i++)
        {
            if (_entries[i].Stage is not int stage)
                continue;

            int newStage;
            if (stage == from)
                newStage = to;
            else if (from < to && stage > from && stage <= to)
                newStage = stage - 1;
            else if (from > to && stage >= to && stage < from)
                newStage = stage + 1;
            else
                continue;

            _entries[i] = _entries[i] with { Stage = newStage };
        }
    }

    /// <summary>
    /// <paramref name="entryId"/> plus every unstaged ancestor reachable by walking its parent
    /// chain upward, stopping at the root or the first staged ancestor encountered — "a stage is
    /// also the passive parts up the stack, up to the next stage" (docs/plans/018-editor-staging.md).
    /// Does not fan into sibling branches, only the direct parent chain. Empty if
    /// <paramref name="entryId"/> is unknown.
    /// </summary>
    public IReadOnlyList<EditorAssemblyDraftEntry> GetPassiveAncestorChain(string entryId)
    {
        Guard.ThrowIfNullOrWhiteSpace(entryId);
        var index = IndexOf(entryId);
        if (index < 0)
            return Array.Empty<EditorAssemblyDraftEntry>();

        var result = new List<EditorAssemblyDraftEntry> { _entries[index] };
        var current = _entries[index];
        var visited = new HashSet<string>(StringComparer.Ordinal) { entryId };
        while (current.ParentEntryId is string parentId && visited.Add(parentId))
        {
            var idx = IndexOf(parentId);
            if (idx < 0)
                break;
            var parent = _entries[idx];
            if (parent.Stage != null)
                break; // hit the boundary of the next stage

            result.Add(parent);
            current = parent;
        }

        return result;
    }

    /// <summary>
    /// Every entry that visually belongs to <paramref name="stage"/>: each of its own staged
    /// members plus their passive ancestor chains (<see cref="GetPassiveAncestorChain"/>),
    /// unioned and de-duplicated — a shared passive ancestor between two members of the same
    /// stage (e.g. a paired decoupler+engine, docs/plans/018-editor-staging.md) is returned once.
    /// Throws if <paramref name="stage"/> is outside <c>0 .. StageCount - 1</c>.
    /// </summary>
    public IReadOnlyList<EditorAssemblyDraftEntry> GetStageHighlightSet(int stage)
    {
        if (stage < 0 || stage >= _stageCount)
            throw new ArgumentOutOfRangeException(nameof(stage), stage, $"Stage must be in 0..{_stageCount - 1}.");

        var result = new List<EditorAssemblyDraftEntry>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var e in _entries)
        {
            if (e.Stage != stage)
                continue;

            foreach (var ancestor in GetPassiveAncestorChain(e.EntryId))
            {
                if (seen.Add(ancestor.EntryId))
                    result.Add(ancestor);
            }
        }

        return result;
    }

    /// <summary>
    /// Assign <paramref name="entryId"/> — and every other member of its symmetry group, if
    /// any (docs/01-config-container-format.md §12.6.2.7: a mirror/radial set gets one stage
    /// entry, not one per part) — to <paramref name="stage"/>. Throws for an unknown entry id
    /// or a <paramref name="stage"/> outside <c>0 .. StageCount - 1</c>.
    /// </summary>
    public void AssignStage(string entryId, int stage)
    {
        Guard.ThrowIfNullOrWhiteSpace(entryId);
        if (IndexOf(entryId) < 0)
            throw new ArgumentException($"No entry with id '{entryId}'.", nameof(entryId));
        if (stage < 0 || stage >= _stageCount)
            throw new ArgumentOutOfRangeException(nameof(stage), stage, $"Stage must be in 0..{_stageCount - 1}.");

        SetStageForGroup(entryId, stage);
    }

    /// <summary>
    /// Clear <paramref name="entryId"/>'s stage assignment back to unstaged — again fanned
    /// across its whole symmetry group, mirroring <see cref="AssignStage"/>. No-op for an
    /// already-unstaged entry; throws for an unknown entry id.
    /// </summary>
    public void ClearStage(string entryId)
    {
        Guard.ThrowIfNullOrWhiteSpace(entryId);
        if (IndexOf(entryId) < 0)
            throw new ArgumentException($"No entry with id '{entryId}'.", nameof(entryId));

        SetStageForGroup(entryId, null);
    }

    private void SetStageForGroup(string entryId, int? stage)
    {
        var members = GetGroupMembers(entryId);
        foreach (var m in members)
        {
            var i = IndexOf(m.EntryId);
            if (i >= 0)
                _entries[i] = _entries[i] with { Stage = stage };
        }
    }

    /// <summary>
    /// Set <paramref name="entryId"/>'s launch settings (deploy state, resource fills, thrust limit)
    /// and apply the same settings to every current symmetry-group member (plan 075). Throws for
    /// an unknown entry id.
    /// </summary>
    public void SetLaunchSettings(string entryId, PartLaunchSettings settings)
    {
        Guard.ThrowIfNullOrWhiteSpace(entryId);
        if (IndexOf(entryId) < 0)
            throw new ArgumentException($"No entry with id '{entryId}'.", nameof(entryId));

        var members = GetGroupMembers(entryId);
        foreach (var m in members)
        {
            var i = IndexOf(m.EntryId);
            if (i >= 0)
                _entries[i] = _entries[i] with { LaunchSettings = settings };
        }
    }

    /// <summary>
    /// Change one launch setting of <paramref name="entryId"/> and of every current symmetry-group member, each from its own settings (plan 380: a part window row that
    /// must not overwrite the others' fills the way <see cref="SetLaunchSettings"/> does). Throws for an unknown entry id.
    /// </summary>
    public void UpdateLaunchSettings(string entryId, Func<PartLaunchSettings, PartLaunchSettings> change)
    {
        Guard.ThrowIfNullOrWhiteSpace(entryId);
        Guard.ThrowIfNull(change);
        if (IndexOf(entryId) < 0)
            throw new ArgumentException($"No entry with id '{entryId}'.", nameof(entryId));
        foreach (var m in GetGroupMembers(entryId))
        {
            var i = IndexOf(m.EntryId);
            if (i >= 0)
                _entries[i] = _entries[i] with { LaunchSettings = change(_entries[i].LaunchSettings ?? default) };
        }
    }

    /// <summary>Set the mass of one entry, tonnes (plan 380: a variant's mass delta rides on the part's own). One entry only. Throws for an unknown entry id.</summary>
    public void SetEntryMass(string entryId, double? massTonnes)
    {
        Guard.ThrowIfNullOrWhiteSpace(entryId);
        var i = IndexOf(entryId);
        if (i < 0)
            throw new ArgumentException($"No entry with id '{entryId}'.", nameof(entryId));
        _entries[i] = _entries[i] with { MassTonnes = massTonnes };
    }

    /// <summary>
    /// Move <paramref name="entryId"/> and everything attached beneath it by <paramref name="delta"/> in the assembly frame (plan 380: a variant moved the node the
    /// part hangs on). Parent and node keys are unchanged; the natural poses move with them. Throws for an unknown entry id.
    /// </summary>
    public void TranslateSubtree(string entryId, Vec3 delta)
    {
        Guard.ThrowIfNullOrWhiteSpace(entryId);
        if (IndexOf(entryId) < 0)
            throw new ArgumentException($"No entry with id '{entryId}'.", nameof(entryId));
        foreach (var e in GetSubtree(entryId))
        {
            var i = IndexOf(e.EntryId);
            if (i < 0)
                continue;
            var entry = _entries[i];
            var natural = entry.NaturalAssemblyPose is { } n ? new Pose(n.Position + delta, n.Rotation) : (Pose?)null;
            _entries[i] = entry with { AssemblyPose = new Pose(entry.AssemblyPose.Position + delta, entry.AssemblyPose.Rotation), NaturalAssemblyPose = natural };
        }
    }

    /// <summary>
    /// Pose the named entries (plan 432: a servo's target moved the parts on its moving side). Each entry takes the pose as its assembly pose and its natural pose, so a later nudge is limited against where it now sits. Parent and
    /// node keys do not change; an id not in the draft is skipped.
    /// </summary>
    public void SetEntryPoses(IReadOnlyDictionary<string, Pose> poses)
    {
        Guard.ThrowIfNull(poses);
        foreach (var kv in poses)
        {
            var i = IndexOf(kv.Key);
            if (i < 0)
                continue;
            _entries[i] = _entries[i] with { AssemblyPose = kv.Value, NaturalAssemblyPose = kv.Value };
        }
    }

    /// <summary>
    /// Replace the action-group assignments of <paramref name="entryId"/> (plan 375). With <paramref name="wholeSet"/> (the editor's rule: a
    /// symmetry set is always assigned together, owner decision) every member of the group takes them; without it only that entry (a craft
    /// being loaded, whose parts may differ). Throws for an unknown entry id.
    /// </summary>
    public void SetActionAssignments(string entryId, ActionAssignments? actions, bool wholeSet = true)
    {
        Guard.ThrowIfNullOrWhiteSpace(entryId);
        if (IndexOf(entryId) < 0)
            throw new ArgumentException($"No entry with id '{entryId}'.", nameof(entryId));
        IEnumerable<string> ids = wholeSet ? GetGroupMembers(entryId).Select(m => m.EntryId) : new[] { entryId };
        foreach (var id in ids)
        {
            var i = IndexOf(id);
            if (i < 0)
                continue;
            var settings = (_entries[i].LaunchSettings ?? default).WithActions(actions);
            _entries[i] = _entries[i] with { LaunchSettings = settings.IsEmpty ? null : settings };
        }
    }

    /// <summary>
    /// Replace the KAL program of <paramref name="entryId"/> (plan 459). One entry only, never its symmetry set: a KAL's actions map to the one part (<c>mapActionsToSymmetryParts = false</c>), and so does its
    /// program. A track names the entries it drives. Throws for an unknown entry id.
    /// </summary>
    public void SetKalProgram(string entryId, Periapsis.Sim.Robotics.KalProgram? program)
    {
        Guard.ThrowIfNullOrWhiteSpace(entryId);
        var i = IndexOf(entryId);
        if (i < 0)
            throw new ArgumentException($"No entry with id '{entryId}'.", nameof(entryId));
        var settings = (_entries[i].LaunchSettings ?? default).WithKal(program);
        _entries[i] = _entries[i] with { LaunchSettings = settings.IsEmpty ? null : settings };
    }

    /// <summary>
    /// Keep the <c>MODULE</c> nodes of a loaded craft part that this build does not implement (plan 663), to write back unchanged. One entry only (a module's own state is the part's own).
    /// Null or empty clears them. Throws for an unknown entry id.
    /// </summary>
    public void SetKeptModules(string entryId, IReadOnlyList<Periapsis.Data.Config.ConfigNode>? nodes)
    {
        Guard.ThrowIfNullOrWhiteSpace(entryId);
        var i = IndexOf(entryId);
        if (i < 0)
            throw new ArgumentException($"No entry with id '{entryId}'.", nameof(entryId));
        _entries[i] = _entries[i] with { KeptModules = nodes is { Count: > 0 } ? nodes : null };
    }

    /// <summary>The kept unsupported modules of an entry (plan 663), or null for none.</summary>
    public IReadOnlyList<Periapsis.Data.Config.ConfigNode>? KeptModulesOf(string entryId) =>
        TryGetEntry(entryId, out var entry) ? entry.KeptModules : null;

    /// <summary>The KAL program of an entry, or null for none (plan 459).</summary>
    public Periapsis.Sim.Robotics.KalProgram? KalProgramOf(string entryId) =>
        TryGetEntry(entryId, out var entry) ? entry.LaunchSettings?.Kal : null;

    /// <summary>The action-group assignments (overrides) of an entry, or null for the defaults (plan 375).</summary>
    public ActionAssignments? ActionAssignmentsOf(string entryId) =>
        TryGetEntry(entryId, out var entry) ? entry.LaunchSettings?.Actions : null;

    /// <summary>
    /// Point the fuel line <paramref name="entryId"/> at <paramref name="targetEntryId"/> (plan 084), or
    /// clear the target with null. Applies to that one entry only: a line's target is not a symmetry-group
    /// setting. Throws for an unknown entry id.
    /// </summary>
    public void SetFuelLineTarget(string entryId, string? targetEntryId)
    {
        Guard.ThrowIfNullOrWhiteSpace(entryId);
        var i = IndexOf(entryId);
        if (i < 0)
            throw new ArgumentException($"No entry with id '{entryId}'.", nameof(entryId));
        _entries[i] = _entries[i] with { FuelLineTargetEntryId = targetEntryId };
    }

    /// <summary>Point the strut <paramref name="entryId"/> at <paramref name="targetEntryId"/> (plan 336), or clear it with null. One entry only. Throws for an unknown entry id.</summary>
    public void SetStrutTarget(string entryId, string? targetEntryId)
    {
        Guard.ThrowIfNullOrWhiteSpace(entryId);
        var i = IndexOf(entryId);
        if (i < 0)
            throw new ArgumentException($"No entry with id '{entryId}'.", nameof(entryId));
        _entries[i] = _entries[i] with { StrutTargetEntryId = targetEntryId };
    }

    /// <summary>
    /// Removes every compound part (fuel line or strut) whose target entry is no longer in the draft (plan 336: when one end's part is gone the line is gone).
    /// A compound part with no target at all is left alone. Returns the removed entries' ids.
    /// </summary>
    public IReadOnlyList<string> RemoveDanglingLinks()
    {
        var removed = new List<string>();
        foreach (var e in _entries.ToArray())
        {
            if (e.LinkTargetEntryId is { } target && IndexOf(target) < 0)
                removed.Add(e.EntryId);
        }
        foreach (var id in removed)
        {
            if (IndexOf(id) >= 0)
                DetachTaking(id);
        }
        return removed;
    }

    /// <summary>
    /// Set where the compound part (fuel line or strut) <paramref name="entryId"/> reaches (plan 237), or clear it with
    /// null. One entry only. Throws for an unknown entry id.
    /// </summary>
    public void SetMirrorAxis(string entryId, int axis)
    {
        Guard.ThrowIfNullOrWhiteSpace(entryId);
        var i = IndexOf(entryId);
        if (i < 0)
            throw new ArgumentException($"No entry with id '{entryId}'.", nameof(entryId));
        _entries[i] = _entries[i] with { MirrorAxis = axis is >= 0 and <= 2 ? axis : -1 };
    }

    public void SetLinkedMesh(string entryId, LinkedMeshAttachment? linkedMesh)
    {
        Guard.ThrowIfNullOrWhiteSpace(entryId);
        var i = IndexOf(entryId);
        if (i < 0)
            throw new ArgumentException($"No entry with id '{entryId}'.", nameof(entryId));
        _entries[i] = _entries[i] with { LinkedMesh = linkedMesh };
    }

    /// <summary>
    /// Every stage slot from <c>StageCount - 1</c> down to 0 (highest fires first, per
    /// docs/01-config-container-format.md §12.6.2.5 — matches the same convention
    /// <c>sim/Resources/Staging.cs</c> already runs at flight time), each with its member
    /// entries in draft insertion order. A slot with no members is still present, empty.
    /// </summary>
    public IReadOnlyList<EditorStageRow> GetStages()
    {
        var rows = new List<EditorStageRow>(_stageCount);
        for (var stage = _stageCount - 1; stage >= 0; stage--)
        {
            var members = new List<EditorAssemblyDraftEntry>();
            foreach (var e in _entries)
            {
                if (e.Stage == stage)
                    members.Add(e);
            }

            rows.Add(new EditorStageRow(stage, members));
        }

        return rows;
    }

    /// <summary>Every entry with no stage assignment, in draft insertion order.</summary>
    public IReadOnlyList<EditorAssemblyDraftEntry> GetUnstagedEntries()
    {
        var result = new List<EditorAssemblyDraftEntry>();
        foreach (var e in _entries)
        {
            if (e.Stage is null)
                result.Add(e);
        }

        return result;
    }

    /// <summary>
    /// Apply a part-local delta (in this entry's assembly frame) to an attached
    /// child and its subtree. Other symmetry-group members get the same local
    /// delta in <i>their</i> frames. Parent/node keys and group ids are unchanged.
    /// No-op (false) for unknown ids or parked parts. The root is allowed
    /// (clamp is from its place-time pose).
    /// When <paramref name="clampTranslation"/> is set, the selected part's
    /// position stays within <see cref="OffsetLimitMetres"/> of its attach-time pose.
    /// </summary>
    public bool TryApplyLocalDelta(string entryId, Pose localDelta, bool clampTranslation)
    {
        Guard.ThrowIfNullOrWhiteSpace(entryId);
        if (!TryGetEntry(entryId, out var pivot))
            return false;
        if (!IsConnectedToRoot(entryId))
            return false;

        var oldPivot = pivot.AssemblyPose;
        var proposed = oldPivot.Compose(localDelta);
        if (clampTranslation)
            proposed = ClampTranslationToNatural(pivot, proposed);

        var applied = oldPivot.Inverse.Compose(proposed);
        ApplyRigidToSubtree(entryId, oldPivot, proposed);

        var members = GetGroupMembers(entryId);
        foreach (var m in members)
        {
            if (string.Equals(m.EntryId, entryId, StringComparison.Ordinal))
                continue;
            if (!TryGetEntry(m.EntryId, out var current))
                continue;
            var oldS = current.AssemblyPose;
            ApplyRigidToSubtree(m.EntryId, oldS, oldS.Compose(TwinLocalDelta(applied, pivot.MirrorAxis, current.MirrorAxis)));
        }

        return true;
    }

    /// <summary>
    /// Plan 653: the local delta (in a member's own pose frame) that makes the member move as the true reflection of the part the player moved. A flipped part's pose is <c>S·R·D</c> (S the reflection across
    /// the symmetry plane, D the negation of its flip axis), so the two geometry frames move by the same delta and the pose-frame deltas differ by the conjugation with D: the position component along the
    /// flip axis is negated, and a turn keeps the part of its axis along the flip axis and negates the rest (the axis of a turn is a pseudovector). Two parts flipped alike, or neither flipped (a Mirror
    /// pair, a turned copy, Radial 3 and up), take the delta unchanged.
    /// </summary>
    public static Pose TwinLocalDelta(Pose delta, int fromFlipAxis, int toFlipAxis)
    {
        if (fromFlipAxis == toFlipAxis)
            return delta;
        var sx = (fromFlipAxis == 0 ? -1.0 : 1.0) * (toFlipAxis == 0 ? -1.0 : 1.0);
        var sy = (fromFlipAxis == 1 ? -1.0 : 1.0) * (toFlipAxis == 1 ? -1.0 : 1.0);
        var sz = (fromFlipAxis == 2 ? -1.0 : 1.0) * (toFlipAxis == 2 ? -1.0 : 1.0);
        var det = sx * sy * sz;
        var p = delta.Position;
        var q = delta.Rotation;
        return new Pose(
            new Vec3(sx * p.X, sy * p.Y, sz * p.Z),
            new Quat(det * sx * q.X, det * sy * q.Y, det * sz * q.Z, q.W).Normalized);
    }

    /// <summary>
    /// Write assembly poses back from a snapshot (same entry ids). Used to
    /// reset a gizmo drag to the mouse-down state. Does not add or remove entries.
    /// </summary>
    public void ResetAssemblyPoses(IReadOnlyList<EditorAssemblyDraftEntry> snapshot)
    {
        if (snapshot is null)
            throw new ArgumentNullException(nameof(snapshot));
        foreach (var s in snapshot)
        {
            var i = IndexOf(s.EntryId);
            if (i < 0)
                continue;
            _entries[i] = _entries[i] with { AssemblyPose = s.AssemblyPose };
        }
    }

    private static Pose ClampTranslationToNatural(EditorAssemblyDraftEntry entry, Pose proposed)
    {
        var natural = entry.NaturalAssemblyPose ?? entry.AssemblyPose;
        var offset = proposed.Position - natural.Position;
        var mag = offset.Magnitude;
        if (mag <= OffsetLimitMetres || mag < 1e-16)
            return proposed;
        return new Pose(natural.Position + offset * (OffsetLimitMetres / mag), proposed.Rotation);
    }

    private void ApplyRigidToSubtree(string rootId, Pose oldRoot, Pose newRoot)
    {
        var subtree = GetSubtree(rootId);
        foreach (var e in subtree)
        {
            var i = IndexOf(e.EntryId);
            if (i < 0)
                continue;
            var next = string.Equals(e.EntryId, rootId, StringComparison.Ordinal)
                ? newRoot
                : newRoot.Compose(oldRoot.Inverse.Compose(_entries[i].AssemblyPose));
            _entries[i] = _entries[i] with { AssemblyPose = next };
        }
    }

    private void DissolveSmallGroups()
    {
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var e in _entries)
        {
            if (string.IsNullOrEmpty(e.SymmetryGroupId))
                continue;
            counts.TryGetValue(e.SymmetryGroupId, out var n);
            counts[e.SymmetryGroupId] = n + 1;
        }

        var orphanedGroups = new HashSet<string>(StringComparer.Ordinal);
        for (var i = 0; i < _entries.Count; i++)
        {
            var gid = _entries[i].SymmetryGroupId;
            if (string.IsNullOrEmpty(gid))
                continue;
            if (!counts.TryGetValue(gid, out var n) || n < 2)
            {
                _entries[i] = _entries[i] with { SymmetryGroupId = null };
                orphanedGroups.Add(gid);
            }
        }

        foreach (var gid in orphanedGroups)
            _groupSymmetryMethods.Remove(gid);
            ++_stateVersion;
    }

    /// <summary>
    /// Remove any stage slot that no longer has any member entries, and renumber the remaining
    /// stages to close the gaps (plan 052 §D). Called automatically after entries leave the draft
    /// via <see cref="DetachTaking"/> or <see cref="DetachTakingIds"/>. A pick-up and put-back
    /// (<see cref="RestoreEntries"/>) does not trigger this — the stage is preserved for the
    /// returning entries.
    /// </summary>
    private void RemoveEmptyStages()
    {
        if (_stageCount == 0)
            return;

        // Find which stages still have members
        var occupiedStages = new HashSet<int>();
        foreach (var e in _entries)
        {
            if (e.Stage is int s)
                occupiedStages.Add(s);
        }

        // Build a mapping from old stage → new stage (compacting gaps)
        var stageMap = new Dictionary<int, int>();
        var newStage = 0;
        for (var old = 0; old < _stageCount; old++)
        {
            if (occupiedStages.Contains(old))
            {
                stageMap[old] = newStage;
                newStage++;
            }
        }

        if (newStage == _stageCount)
            return; // no empty stages

        // Apply the renumbering
        for (var i = 0; i < _entries.Count; i++)
        {
            if (_entries[i].Stage is int s && stageMap.TryGetValue(s, out var ns))
                _entries[i] = _entries[i] with { Stage = ns };
        }

        _stageCount = newStage;
        ++_stateVersion;
    }

    private string NextGroupId() =>
        "g" + (_nextGroupId++).ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>
    /// The entry <paramref name="entryId"/> and every entry attached beneath it (children,
    /// grandchildren, …) — down the tree, never the parent chain. The clicked entry is first;
    /// remaining descendants follow in current list order. Empty if the id is unknown.
    /// Free-placed parts that are not attached under this entry are not included, even when
    /// <paramref name="entryId"/> is the root.
    /// </summary>
    public IReadOnlyList<EditorAssemblyDraftEntry> GetSubtree(string entryId)
    {
        Guard.ThrowIfNullOrWhiteSpace(entryId);
        var index = IndexOf(entryId);
        if (index < 0)
            return Array.Empty<EditorAssemblyDraftEntry>();

        var ids = CollectDescendantIds(entryId);
        var result = new List<EditorAssemblyDraftEntry>(ids.Count) { _entries[index] };
        foreach (var e in _entries)
        {
            if (ids.Contains(e.EntryId)
                && !string.Equals(e.EntryId, entryId, StringComparison.Ordinal))
                result.Add(e);
        }

        return result;
    }

    /// <summary>
    /// <paramref name="entryId"/> plus every entry that can trace its parent chain to it.
    /// Does not treat the draft root as "everything" — free-placed parts are only included
    /// if they actually attach under this id.
    /// </summary>
    private HashSet<string> CollectDescendantIds(string entryId)
    {
        var ids = new HashSet<string>(StringComparer.Ordinal) { entryId };
        bool changed;
        do
        {
            changed = false;
            foreach (var e in _entries)
            {
                if (e.ParentEntryId is string parentId && ids.Contains(parentId) && ids.Add(e.EntryId))
                    changed = true;
            }
        } while (changed);

        return ids;
    }

    /// <summary>
    /// Re-insert entries previously removed by <see cref="DetachTaking"/>, keeping each
    /// entry's id, pose, and parent/node keys. Used by the vessel editor to undo a pick-up
    /// on cancel. Throws if any entry id is already present.
    /// When <paramref name="asRoot"/> is set, the first restored entry is inserted at
    /// index 0 so a picked-up root stays the draft root in front of leftover parked parts.
    /// </summary>
    public void RestoreEntries(IReadOnlyList<EditorAssemblyDraftEntry> entries, bool asRoot = false)
    {
        if (entries is null)
            throw new ArgumentNullException(nameof(entries));
        if (entries.Count == 0)
            return;

        foreach (var e in entries)
        {
            if (IndexOf(e.EntryId) >= 0)
                throw new InvalidOperationException($"Entry '{e.EntryId}' is already in the draft.");
        }

        if (asRoot)
        {
            _entries.Insert(0, entries[0]);
            for (var i = 1; i < entries.Count; i++)
                _entries.Add(entries[i]);
            return;
        }

        foreach (var e in entries)
            _entries.Add(e);
    }

    /// <summary>
    /// Snapshot the current draft into the shape <see cref="CraftAssembly"/> exposes: a
    /// <see cref="CraftAssemblyPart"/> list (in entry order) plus centre of mass, computed by
    /// the same rule as <see cref="CraftAssembly.ComputeCom"/> (shared, not duplicated — that
    /// method was widened from <c>private</c> to <c>internal</c> for exactly this reuse). Pass the part catalogue for the centre of mass to
    /// include each part's <c>CoMOffset</c> as flight does (plan 303); without it the mass sits at part origins.
    /// </summary>
    public EditorAssemblyDraftSnapshot Snapshot(IReadOnlyDictionary<string, PartDefinition>? partCatalogue = null)
    {
        var parts = new List<CraftAssemblyPart>(_entries.Count);
        foreach (var e in _entries)
        {
            PartDefinition? crossDef = null;
            if (partCatalogue is not null)
                _ = partCatalogue.TryGetValue(e.PartName, out crossDef) || partCatalogue.TryGetValue(e.PartName.Replace('.', '_'), out crossDef);
            // Carry the parent link: feed-section code (ActiveEngines.BuildFeedSections) walks
            // it, and without it every part became its own section, so engines saw no tanks.
            parts.Add(new CraftAssemblyPart(e.EntryId, e.PartName, e.AssemblyPose, MassUnits.TonnesToKgOrNull(e.MassTonnes),
                // Plan 365: the stage number, so a decoupler's separation stage orders the fuel drain the way flight's does.
                Stage: e.Stage,
                ParentInstanceId: e.ParentEntryId,
                FuelLineTargetInstanceId: e.FuelLineTargetEntryId,
                StrutTargetInstanceId: e.StrutTargetEntryId,
                LinkedMesh: e.LinkedMesh,
                // Plan 303: the same mass-point rule as flight (CraftAssemblyPart.CoMOffsetOf). Without a catalogue the offset is absent, i.e. mass at origins.
                CoMOffset: partCatalogue is not null
                    && (partCatalogue.TryGetValue(e.PartName, out var def) || partCatalogue.TryGetValue(e.PartName.Replace('.', '_'), out def))
                    ? CraftAssemblyPart.CoMOffsetOf(def) : null,
                // Plan 634: crossfeed through a decoupler or pylon (the entry's setting, else the part config's default).
                CrossFeed: PartCrossfeed.EffectiveOf(crossDef, e.LaunchSettings?.CrossFeed),
                MirrorAxis: e.MirrorAxis,
                SymmetryGroupId: e.SymmetryGroupId)); // plan 1732
        }

        var com = CraftAssembly.ComputeCom(parts);
        return new EditorAssemblyDraftSnapshot(parts, com);
    }

    /// <summary>
    /// Plan 808: the catalogue the editor reads a wheel's steering default with (set by the editor and the craft loader; null leaves every wheel enabled by default, as before plan 807).
    /// </summary>
    public PartCatalogue? WheelCatalogue { get; set; }

    /// <summary>
    /// Plan 808: whether the wheel <paramref name="entryId"/> steers: the stored choice, else the position default (plan 807, owner 2026-10-31): a wheel at or ahead of the wheelbase
    /// midpoint (part origins of every non-leg wheel, along the control frame's nose) steers and one behind it stays straight. The part window shows this, the craft file stores it.
    /// </summary>
    public bool EffectiveSteeringEnabled(string entryId, PartCatalogue? catalogue = null)
    {
        var index = IndexOf(entryId);
        if (index < 0)
            return true;
        if (_entries[index].LaunchSettings?.SteeringEnabled is { } stored)
            return stored;
        catalogue ??= WheelCatalogue;
        if (catalogue is null)
            return true;
        var snapshot = Snapshot(catalogue.ByName);
        var nose = ControlFrames.Compute(snapshot.Parts, catalogue.ByName).Rotate(Vec3.UnitZ);
        var feet = new List<double>();
        var own = double.NaN;
        foreach (var part in snapshot.Parts)
        {
            if (!catalogue.TryGet(part.PartName, out var def) || !WheelPartData.TryParseWheel(def, out var spec) || spec.Kind == WheelKind.Leg)
                continue;
            var foot = WheelSteering.FootAlongNose(part.LocalPose.Position, snapshot.CentreOfMass, nose);
            feet.Add(foot);
            if (string.Equals(part.PartInstanceId, entryId, StringComparison.Ordinal))
                own = foot;
        }
        return double.IsNaN(own) || WheelSteering.DefaultEnabled(own, WheelSteering.Reference(feet));
    }

    private int IndexOf(string entryId)
    {
        for (var i = 0; i < _entries.Count; i++)
        {
            if (string.Equals(_entries[i].EntryId, entryId, StringComparison.Ordinal))
                return i;
        }

        return -1;
    }

    private string NextEntryId() =>
        (_nextEntryId++).ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>
    /// Compute the child part's assembly-space pose from a parent node and the child's own
    /// mating node (docs/plans/017-editor-catalogue-and-attach.md Solution §7). Node
    /// positions/directions are read in each part's own local (unrotated) model frame, matching
    /// how <see cref="AttachmentNode"/> decodes them (docs/01-config-container-format.md §7.1).
    ///
    /// Every parsed node direction points <i>away from its own part</i> (docs/09-simulation-core.md
    /// §1.1.1: <c>node_stack_top</c>'s direction is <c>0,1,0</c>, <c>node_stack_bottom</c>'s is
    /// <c>0,-1,0</c>). A legal mating is therefore <i>anti-aligned</i> in the shared assembly
    /// frame, not aligned: the child node's direction must end up pointing the opposite way
    /// from the parent node's own outward direction. The rotation applied to the child is the
    /// shortest-arc rotation taking the child node's local direction onto that target; two
    /// direction vectors constrain only that one axis, so roll about the mating axis is
    /// whatever the shortest-arc choice produces — no additional roll is authored here (the
    /// same kind of one-axis-pinned limitation docs/09 §1.1.1 notes for the assembly frame's
    /// own X/Z axes).
    /// Widened from <c>private</c> to <c>public</c> (matching <see cref="CraftAssembly.ComputeCom"/>'s
    /// own precedent for exactly this kind of reuse) so the vessel editor's own live hover
    /// preview can compute a candidate attach pose with this exact function rather than a second,
    /// independently-written approximation in Unity/render space — the two diverged in practice
    /// (docs/plans/017-editor-catalogue-and-attach.md placement bug: the previous Unity-side
    /// reimplementation applied raw node-local vectors directly against a part's *rendered*
    /// transform, which is this method's result additionally passed through
    /// <see cref="CraftAssembly.AssemblyToBodyPose"/> — a conjugation, not a plain rotation — so
    /// the hover ghost snapped to a different pose than <see cref="Attach"/> actually committed).
    /// </summary>
    public static Pose ComputeChildPose(Pose parentAssemblyPose, AttachmentNode parentNode, AttachmentNode childNode)
    {
        var parentNodeLocalPos = new Vec3(parentNode.PosX, parentNode.PosY, parentNode.PosZ);
        var parentNodeLocalDir = new Vec3(parentNode.DirX, parentNode.DirY, parentNode.DirZ);

        var parentNodeWorldPos = parentAssemblyPose.TransformPoint(parentNodeLocalPos);
        var parentNodeWorldDir = parentAssemblyPose.Rotation.Rotate(parentNodeLocalDir).Normalized;

        var childNodeLocalPos = new Vec3(childNode.PosX, childNode.PosY, childNode.PosZ);
        var childNodeLocalDir = new Vec3(childNode.DirX, childNode.DirY, childNode.DirZ).Normalized;

        // The child node's direction must be anti-aligned with the parent node's direction
        // (both point outward from their respective parts, so when connected they point
        // away from each other). This requires a 180° rotation when the nodes are on
        // opposite ends (e.g., parent bottom pointing down, child top pointing up).
        var targetChildDirWorld = -parentNodeWorldDir;
        var childRot = FromToRotation(childNodeLocalDir, targetChildDirWorld);

        // childPose.TransformPoint(childNodeLocalPos) must equal parentNodeWorldPos:
        //   childPos + childRot.Rotate(childNodeLocalPos) = parentNodeWorldPos
        var childPos = parentNodeWorldPos - childRot.Rotate(childNodeLocalPos);
        return new Pose(childPos, childRot);
    }

    /// <summary>
    /// Shortest-arc unit quaternion rotating unit vector <paramref name="from"/> onto unit
    /// vector <paramref name="to"/>. A local helper rather than a new <c>Quat</c> method: this
    /// task's file scope is limited to <c>sim/Craft</c> and <c>sim/Presentation</c>
    /// (docs/plans/017-editor-catalogue-and-attach-task.md Block 2), and <c>Quat</c>/<c>Vec3</c>
    /// already expose everything this needs (<c>Cross</c>, <c>Dot</c>, <c>Normalized</c>,
    /// <c>FromAxisAngle</c>) — no second math library, per the task's instruction.
    /// </summary>
    private static Quat FromToRotation(Vec3 from, Vec3 to)
    {
        var dot = Vec3.Dot(from, to);
        if (dot > 1.0 - 1e-9)
            return Quat.Identity;

        if (dot < -1.0 + 1e-9)
        {
            // 180°: from/to are anti-parallel, so cross(from, to) is zero/undefined — pick any
            // axis perpendicular to `from` instead.
            var axis = Vec3.Cross(Vec3.UnitX, from);
            if (axis.SqrMagnitude < 1e-12)
                axis = Vec3.Cross(Vec3.UnitY, from);
            return Quat.FromAxisAngle(axis, System.Math.PI);
        }

        var cross = Vec3.Cross(from, to);
        return new Quat(cross.X, cross.Y, cross.Z, 1.0 + dot).Normalized;
    }
}
