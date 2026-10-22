// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Globalization;
using Godot;
using Periapsis.Data.Craft;
using Periapsis.Data.Parts;
using Periapsis.Sim.Craft;

namespace Periapsis.GodotHead;

/// <summary>
/// The editor's fairing build mode (plan 485): the player shapes a fairing base's shell one cross-section at a time with the mouse. The cursor is read on the vertical plane through the
/// base's axis that faces the camera: its height above the base and its distance from the axis give the next section, brought inside the part config's limits by the shared rule
/// (<see cref="FairingBuild.Place"/>: the height range above the last section, the radius between the cap and the widest, a radius near the last section's or the cap's snaps). A translucent
/// preview shows the surface the next section would add; a left click adds it (the shell is drawn and saved from the second section on); a right click or Escape ends the build and keeps the shell
/// as built so far. Building again from the part window starts a new shell from the base ring; ending it before the first new section keeps the shell the part had.
/// The controller (<see cref="EditorPlacementController"/>) owns the input; this class owns the state and the drawing.
/// </summary>
public sealed class EditorFairingBuild
{
    private readonly EditorScene _scene;
    private readonly EditorPartModels _models;
    private readonly Func<EditorAssemblyDraft> _draft;

    private string? _entryId;
    private int _index = -1;
    private PartDefinition? _part;
    private FairingBuildSpec? _spec;
    private FairingShell? _before;
    private string? _variant;
    private readonly List<FairingSection> _sections = new();
    private FairingSection? _candidate;
    private FairingSection? _drawnCandidate;
    private bool _touched;

    public EditorFairingBuild(EditorScene scene, EditorPartModels models, Func<EditorAssemblyDraft> draft)
    {
        _scene = scene;
        _models = models;
        _draft = draft;
    }

    /// <summary>Raised after a section was added or taken away (the draft's shell changed).</summary>
    public event Action? Changed;

    /// <summary>True while a fairing is being built.</summary>
    public bool Active => _entryId is not null;

    /// <summary>The draft entry of the base being built, or null.</summary>
    public string? EntryId => _entryId;

    /// <summary>The sections built so far, the base ring first.</summary>
    public IReadOnlyList<FairingSection> Sections => _sections;

    /// <summary>The section a click would add now (inside the limits), or null while the cursor does not meet the plane.</summary>
    public FairingSection? Candidate => _candidate;

    /// <summary>The part config's limits for the base being built.</summary>
    public FairingBuildSpec? Spec => _spec;

    /// <summary>A line for the status bar.</summary>
    public string Describe()
    {
        var ci = CultureInfo.InvariantCulture;
        var added = _sections.Count - 1;
        var next = _candidate is { } c ? string.Format(ci, " Next: {0:F2} m up, radius {1:F2} m.", c.Height, c.Radius) : "";
        return $"Building the fairing: {added} section{(added == 1 ? "" : "s")}.{next} Click adds a section (Alt: fine), right-click steps back one section, a section pulled in to the axis closes the fairing, Escape finishes.";
    }

    /// <summary>
    /// Starts building the shell of the base at a draft entry from its base ring. The shell the part had is hidden while it is rebuilt; ending before the first new section puts it back.
    /// Returns false for an entry that is not a fairing base.
    /// </summary>
    public bool Begin(string entryId)
    {
        var draft = _draft();
        if (Active)
            End();
        if (!draft.TryGetEntry(entryId, out var entry) || _models.Definition(entry.PartName) is not { } part || FairingBuildSpec.Read(part) is not { } spec)
            return false;
        var index = IndexOf(draft, entryId);
        if (index < 0)
            return false;
        _entryId = entryId;
        _index = index;
        _part = part;
        _spec = spec;
        _before = entry.LaunchSettings?.Fairing;
        _variant = entry.LaunchSettings?.SelectedVariant;
        _sections.Clear();
        _sections.Add(FairingBuild.FirstSection(spec));
        _candidate = null;
        _drawnCandidate = null;
        _touched = false;
        // The shell is drawn from the first new section on; until then the part shows its bare ring.
        foreach (var i in MemberIndices(draft, entryId))
            _scene.SetFairingShell(i, entry.PartName, null, _variant);
        return true;
    }

    /// <summary>Follows the cursor: works out the next section and draws its preview. Called every frame while building.</summary>
    public void Update(Vector2 cursor, bool fine)
    {
        if (!Active || _spec is not { } spec || _scene.HolderAt(_index) is not { } holder)
            return;
        _candidate = SectionAt(holder, cursor, fine, spec);
        if (SameSection(_candidate, _drawnCandidate))
            return;
        _drawnCandidate = _candidate;
        var last = _sections[^1];
        foreach (var i in MemberIndices(_draft(), _entryId!))
            _scene.SetFairingPreview(i, _candidate is null ? null : last, _candidate);
    }

    /// <summary>Adds the section the cursor asks for. False when there is none (the cursor is off the plane).</summary>
    public bool AddSection()
    {
        if (!Active || _candidate is not { } section)
            return false;
        _sections.Add(section);
        CommitShell();
        _candidate = null;
        _drawnCandidate = null;
        if (_spec is { } spec && FairingBuild.IsClosing(spec, section))
            End(); // plan 514: a section at the narrowest radius closes the fairing to a point and finishes the build
        return true;
    }

    /// <summary>Takes the last built section away (the base ring stays).</summary>
    public bool RemoveLast()
    {
        if (!Active || _sections.Count <= 1)
            return false;
        _sections.RemoveAt(_sections.Count - 1);
        CommitShell();
        _drawnCandidate = null;
        return true;
    }

    /// <summary>Ends the build and keeps the shell as built so far. With no section built, the shell the part had before stays.</summary>
    public void End()
    {
        if (!Active)
            return;
        var draft = _draft();
        var entryId = _entryId!;
        var partName = _part!.Name;
        var variant = _variant;
        var restore = _touched ? FairingBuild.ShellOf(_sections, _before) : _before;
        foreach (var i in MemberIndices(draft, entryId))
        {
            _scene.SetFairingPreview(i, null, null);
            _scene.SetFairingShell(i, partName, restore, variant);
        }
        _entryId = null;
        _index = -1;
        _part = null;
        _spec = null;
        _before = null;
        _sections.Clear();
        _candidate = null;
        _drawnCandidate = null;
    }

    /// <summary>Where on screen (viewport pixels) the section at <paramref name="height"/> above the base and <paramref name="radius"/> from the axis is on the build plane (the harness aims the cursor with it); null when not building.</summary>
    public Vector2? ScreenOf(double height, double radius)
    {
        if (!Active || _scene.HolderAt(_index) is not { } holder || Plane(holder) is not { } plane)
            return null;
        var (origin, axis, _, across) = plane;
        var world = origin + axis * (float)height + across * (float)radius;
        return _scene.Camera.UnprojectPosition(world);
    }

    // ---- the plane ---------------------------------------------------------------------------------------------------------------

    /// <summary>The axis origin in the world, its direction, the plane's normal (facing the camera) and the in-plane direction across the axis; null when the camera looks along the axis.</summary>
    private (Vector3 Origin, Vector3 Axis, Vector3 Normal, Vector3 Across)? Plane(Node3D holder)
    {
        var transform = holder.GlobalTransform;
        var origin = transform * GodotFrames.ModelPoint(Vector3.Zero);
        var axis = (transform * GodotFrames.ModelPoint(Vector3.Up) - origin).Normalized();
        var forward = -_scene.Camera.GlobalTransform.Basis.Z;
        var normal = forward - axis * forward.Dot(axis);
        if (normal.LengthSquared() < 1e-6f)
            return null;
        normal = normal.Normalized();
        return (origin, axis, normal, normal.Cross(axis).Normalized());
    }

    private FairingSection? SectionAt(Node3D holder, Vector2 cursor, bool fine, FairingBuildSpec spec)
    {
        if (Plane(holder) is not { } plane)
            return null;
        var (origin, axis, normal, _) = plane;
        var camera = _scene.Camera;
        var from = camera.ProjectRayOrigin(cursor);
        var direction = camera.ProjectRayNormal(cursor);
        var denominator = direction.Dot(normal);
        if (Math.Abs(denominator) < 1e-6f)
            return null;
        var t = (origin - from).Dot(normal) / denominator;
        if (t <= 0f)
            return null;
        var offset = from + direction * t - origin;
        var height = offset.Dot(axis);
        var radius = (offset - axis * (float)height).Length();
        return FairingBuild.Place(spec, _sections[^1], height, radius, fine);
    }

    // ---- the draft ---------------------------------------------------------------------------------------------------------------

    private void CommitShell()
    {
        _touched = true;
        var draft = _draft();
        var shell = FairingBuild.ShellOf(_sections, _before);
        draft.UpdateLaunchSettings(_entryId!, settings => settings.WithFairing(shell));
        foreach (var i in MemberIndices(draft, _entryId!))
        {
            _scene.SetFairingPreview(i, null, null);
            _scene.SetFairingShell(i, _part!.Name, shell, _variant);
        }
        Changed?.Invoke();
    }

    private static int IndexOf(EditorAssemblyDraft draft, string entryId)
    {
        for (var i = 0; i < draft.Entries.Count; i++)
        {
            if (string.Equals(draft.Entries[i].EntryId, entryId, StringComparison.Ordinal))
                return i;
        }
        return -1;
    }

    /// <summary>The draft indices of the part and the other parts of its symmetry set (they take the same shell).</summary>
    private static List<int> MemberIndices(EditorAssemblyDraft draft, string entryId)
    {
        var list = new List<int>();
        foreach (var member in draft.GetGroupMembers(entryId))
        {
            var i = IndexOf(draft, member.EntryId);
            if (i >= 0)
                list.Add(i);
        }
        if (list.Count == 0)
        {
            var own = IndexOf(draft, entryId);
            if (own >= 0)
                list.Add(own);
        }
        return list;
    }

    private static bool SameSection(FairingSection? a, FairingSection? b)
    {
        if (a is null || b is null)
            return a is null && b is null;
        return Math.Abs(a.Value.Height - b.Value.Height) < 1e-4 && Math.Abs(a.Value.Radius - b.Value.Radius) < 1e-4;
    }
}
