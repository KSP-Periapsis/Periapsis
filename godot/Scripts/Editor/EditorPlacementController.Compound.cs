// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Godot;
using Periapsis.Data.Parts;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;

namespace Periapsis.GodotHead;

/// <summary>
/// The two-click placement of a fuel line or strut (plan 336). The first click fixes the line's start on a part's surface (the ordinary surface mount, with its symmetry copies);
/// from then on a line follows the cursor from that start, and the second click on another part's surface sets the end and places the part. The rules (length, direction at both ends,
/// nothing in between, the link written to the draft) are the shared <see cref="EditorCompoundLink"/>; this file holds only the cursor, the ray casts and the ghost lines.
/// Escape or a still right click cancels both clicks at once.
/// </summary>
public sealed partial class EditorPlacementController
{
    private sealed record CompoundStart(EditorCandidate Candidate, Pose Pose, IReadOnlyList<EditorSymmetryCopy> Copies);

    private CompoundStart? _compoundStart;
    private Vec3 _compoundEnd;
    private Vec3 _compoundEndNormal;
    private EditorCompoundLink.Verdict _compoundVerdict;
    private string? _compoundTarget;
    private bool _compoundAimed;
    private Node3D? _compoundRoot;
    private readonly List<Node3D> _compoundGhosts = new();
    private readonly List<LinkedMeshNodes?> _compoundNodes = new();

    /// <summary>True between the two clicks of a fuel line or strut: the start is fixed and the line follows the cursor.</summary>
    public bool CompoundPending => _compoundStart is not null;

    /// <summary>The line's end now (assembly frame), the surface normal there, and whether the line may stand; null before the first click.</summary>
    public (Vec3 End, Vec3 Normal, bool Valid, string Reason, string? TargetEntryId, double Length)? CompoundEnd =>
        _compoundStart is null
            ? null
            : (_compoundEnd, _compoundEndNormal, _compoundAimed && _compoundVerdict.Ok, _compoundVerdict.Reason, _compoundTarget, _compoundVerdict.Length);

    /// <summary>The pose of the line's start between the clicks (assembly frame), or null.</summary>
    public Pose? CompoundStartPose => _compoundStart?.Pose;

    /// <summary>The ghost lines now drawn between the clicks (the primary first, then its symmetry copies).</summary>
    public IReadOnlyList<Node3D> CompoundGhosts => _compoundGhosts;

    /// <summary>The line nodes of each ghost line, in the same order (the harness reads where the drawn far end is).</summary>
    public IReadOnlyList<LinkedMeshNodes?> CompoundGhostNodes => _compoundNodes;

    private void ClearCompound()
    {
        _compoundStart = null;
        _compoundAimed = false;
        _compoundVerdict = default;
        _compoundTarget = null;
        foreach (var ghost in _compoundGhosts)
        {
            ghost.GetParent()?.RemoveChild(ghost);
            ghost.QueueFree();
        }
        _compoundGhosts.Clear();
        _compoundNodes.Clear();
        if (_compoundRoot is not null)
        {
            _compoundRoot.GetParent()?.RemoveChild(_compoundRoot);
            _compoundRoot.QueueFree();
            _compoundRoot = null;
        }
    }

    /// <summary>The click while a fuel line or strut is in hand: the first fixes the start, the second sets the end and places the part.</summary>
    private EditorCommitResult? CommitCompound(PartDefinition hand)
    {
        if (_compoundStart is null)
        {
            if (_wasRoot)
                return null;
            Hover();
            if (_candidate is not { Surface: true } candidate)
            {
                _hoverText = "A line starts on a part's surface";
                return null;
            }
            _compoundStart = new CompoundStart(candidate, _ghostPose, _copies);
            _scene.ClearGhost();
            _scene.SetNodeMarkers(Array.Empty<NodeMarker>());
            HoverCompound();
            return null;
        }

        HoverCompound();
        if (!_compoundAimed || !_compoundVerdict.Ok || _compoundTarget is not { } targetId)
            return null;
        var start = _compoundStart;
        var end = _compoundEnd;
        var normal = _compoundEndNormal;
        var draft = _draft();
        var beforeState = GrowthGuard is null ? null : draft.CaptureState();
        var before = draft.Entries.Count;
        var result = EditorPlacement.Commit(
            draft, _models.Definition, new EditorInHand(hand, _subtree, WasRoot: false), start.Candidate, start.Pose,
            drawnParentPose: null, _scene.Frames.Up, PoseOf);
        var warnings = new List<string>(result.Warnings);
        EditorCompoundLink.LinkLanded(draft, hand, result.LandedRoots, end, normal, targetId, CastSegment, warnings);
        foreach (var warning in warnings)
            GD.PushWarning("[Periapsis.Godot] editor placement: " + warning);
        // Plan 417: a fuel line or strut is a part too, and stops at the building's limit.
        if (beforeState is not null && GrowthGuard!(before, draft.Entries.Count) is { } refusal)
        {
            draft.RestoreState(beforeState);
            Clear();
            Changed();
            Refused?.Invoke(refusal);
            return null;
        }
        Clear();
        Changed();
        return result;
    }

    /// <summary>One step of the second click's hover: the end under the cursor, whether the line may stand, and the ghost lines.</summary>
    private void HoverCompound()
    {
        if (_compoundStart is not { } start || _hand is not { } hand)
            return;
        var draft = _draft();
        var frames = _scene.Frames;
        var camera = _scene.Camera;
        var rayOriginGodot = camera.ProjectRayOrigin(_cursor);
        var rayDirectionGodot = camera.ProjectRayNormal(_cursor);
        var maxLength = EditorCompoundLink.MaxLengthMetres(hand);
        var startPoint = start.Pose.Position;

        _compoundAimed = false;
        _compoundVerdict = default;
        _compoundTarget = null;
        _scene.SetMarker(null);

        if (_rays.TryCast(OtherPartMeshes(), rayOriginGodot, rayDirectionGodot, out var hit, out var mesh, out var normalGodot) && mesh is not null
            && _scene.PartIndexOf(mesh) is var index && index >= 0 && index < draft.Entries.Count)
        {
            var target = draft.Entries[index];
            var surface = EditorSurfaceAttach.Resolve(
                target.AssemblyPose, frames.ToAssembly(hit), frames.DirectionToAssembly(normalGodot).Normalized,
                frames.ToAssembly(rayOriginGodot), frames.DirectionToAssembly(rayDirectionGodot).Normalized,
                draft.SurfaceSnap && !Input.IsKeyPressed(Key.Alt), TargetProbe(index));
            _compoundEnd = surface.Point;
            _compoundEndNormal = surface.Normal;
            _compoundAimed = true;
            _compoundTarget = target.EntryId;
            _compoundVerdict = EditorCompoundLink.Evaluate(start.Candidate.ParentEntryId, target.EntryId, startPoint, surface.Point, maxLength, CastSegment);
            _hoverText = _compoundVerdict.Ok
                ? string.Format(CultureInfo.InvariantCulture, "Line to {0}: {1:0.00} m", target.PartName, _compoundVerdict.Length)
                : "Line blocked: " + _compoundVerdict.Reason + (_compoundVerdict.BlockedByEntryId is { } blocker && draft.TryGetEntry(blocker, out var blockedBy) ? " (" + blockedBy.PartName + ")" : "");
            _scene.SetMarker(surface.Point);
        }
        else
        {
            // Nothing under the cursor: the end follows it at the start's depth, drawn as a line that cannot be placed.
            var origin = frames.ToAssembly(rayOriginGodot);
            var direction = frames.DirectionToAssembly(rayDirectionGodot).Normalized;
            var depth = System.Math.Max(0.1, Vec3.Dot(startPoint - origin, direction));
            _compoundEnd = origin + direction * depth;
            _compoundEndNormal = -direction;
            _hoverText = "Click another part's surface for the line's end";
        }

        ShowCompoundGhosts(hand, start, _compoundAimed && _compoundVerdict.Ok);
    }

    /// <summary>The ghost lines: the primary's from its start to the end, and each symmetry copy's from its own start to the end carried onto it.</summary>
    private void ShowCompoundGhosts(PartDefinition hand, CompoundStart start, bool valid)
    {
        var draft = _draft();
        var poses = new List<Pose> { start.Pose };
        foreach (var copy in start.Copies)
            poses.Add(copy.Pose);
        _compoundRoot ??= new Node3D { Name = "CompoundGhosts" };
        if (_compoundRoot.GetParent() is null)
            _scene.AddChild(_compoundRoot);
        while (_compoundGhosts.Count > poses.Count)
        {
            var last = _compoundGhosts[^1];
            _compoundGhosts.RemoveAt(_compoundGhosts.Count - 1);
            _compoundNodes.RemoveAt(_compoundNodes.Count - 1);
            _compoundRoot.RemoveChild(last);
            last.QueueFree();
        }
        var transparency = valid ? EditorScene.GhostTransparency : 0.8f;
        for (var i = 0; i < poses.Count; i++)
        {
            if (i >= _compoundGhosts.Count)
            {
                var holder = _models.Instance(hand.Name, bottomOccupied: false);
                _compoundRoot.AddChild(holder);
                _compoundGhosts.Add(holder);
                _compoundNodes.Add(EditorLinkedMesh.Capture(holder, hand));
            }
            var ghost = _compoundGhosts[i];
            ghost.Transform = _scene.Frames.PartTransform(poses[i]);
            var end = _compoundEnd;
            var normal = _compoundEndNormal;
            if (i > 0 && _compoundTarget is { } targetId && draft.TryGetEntry(EditorCompoundLink.SweepCentre(draft, start.Candidate.ParentEntryId, targetId), out var centre))
                (end, normal) = EditorCompoundLink.SweepEnd(centre.AssemblyPose, start.Pose.Position, poses[i].Position, _compoundEnd, _compoundEndNormal);
            _compoundNodes[i]?.Apply(EditorCompoundLink.BuildLink(poses[i], end, normal));
            EditorScene.SetTransparency(ghost, transparency); // the editor's own ghost look (plan 335)
        }
    }

    /// <summary>The drawn meshes of every placed part except fuel lines and struts: what a line's end can land on and what can stand in its way (a line may cross another line).</summary>
    private IEnumerable<MeshInstance3D> OtherPartMeshes(Func<int, bool>? include = null)
    {
        var entries = _draft().Entries;
        return _scene.PlacedMeshes(i => i < entries.Count && IsConnectedIndex(i) && !(_models.Definition(entries[i].PartName) is { } def && EditorCompoundLink.IsCompound(def)) && (include is null || include(i)));
    }

    /// <summary>The mesh probe the surface rule re-aims with for the part at <paramref name="index"/> (the same ray, and again inward along a snapped normal).</summary>
    private EditorMeshProbe TargetProbe(int index)
    {
        var frames = _scene.Frames;
        var meshes = _scene.MeshesOf(index).ToList();
        return (Vec3 origin, Vec3 direction, out Vec3 point, out Vec3 normal) =>
        {
            if (_rays.TryCast(meshes, frames.ToGodot(origin), frames.DirectionToGodot(direction), out var p, out var m, out var n) && m is not null)
            {
                point = frames.ToAssembly(p);
                normal = frames.DirectionToAssembly(n).Normalized;
                return true;
            }
            point = default;
            normal = default;
            return false;
        };
    }

    /// <summary>The shared rule's ray cast: the first placed part (not a fuel line, a strut or one of the two parts named) a ray meets within a distance, in the assembly frame.</summary>
    private EditorCompoundLink.SegmentHit? CastSegment(Vec3 origin, Vec3 direction, double maxDistance, string? ignoreA, string? ignoreB)
    {
        var frames = _scene.Frames;
        var originGodot = frames.ToGodot(origin);
        var entries = _draft().Entries;
        var meshes = OtherPartMeshes(i => (ignoreA is null || !string.Equals(entries[i].EntryId, ignoreA, StringComparison.Ordinal))
            && (ignoreB is null || !string.Equals(entries[i].EntryId, ignoreB, StringComparison.Ordinal)));
        if (!_rays.TryCast(meshes, originGodot, frames.DirectionToGodot(direction), out var hit, out var mesh, out _) || mesh is null)
            return null;
        var distance = (hit - originGodot).Length();
        if (distance > maxDistance)
            return null;
        var index = _scene.PartIndexOf(mesh);
        return index >= 0 && index < entries.Count ? new EditorCompoundLink.SegmentHit(entries[index].EntryId, distance) : null;
    }
}
