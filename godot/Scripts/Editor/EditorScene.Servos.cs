// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;
using Godot;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Periapsis.Sim.Robotics;

namespace Periapsis.GodotHead;

/// <summary>
/// The servos of the placed parts (plan 432, robotics step 3): each hinge, piston and rotation servo's own moving node is posed at the coordinate the draft stands at (its effective target), and the range-of-motion
/// preview poses the view at another coordinate, with the parts the servo carries, without touching the draft.
/// </summary>
public sealed partial class EditorScene
{
    private readonly List<ServoNodes?> _servoNodes = new();

    /// <summary>Where the servo parts that can be posed come from (the editor builds them once from the install's models); null: none are.</summary>
    public System.Func<ServoCatalogue?>? ServosSource { get; set; }

    /// <summary>The servo parts that can be posed, or null (a fixture without joint geometry).</summary>
    public ServoCatalogue? Servos => ServosSource?.Invoke();

    /// <summary>True while the view shows a preview pose that is not the draft's.</summary>
    public bool PreviewActive { get; private set; }

    /// <summary>The moving nodes of the placed part at an index (the draft's order), or null for a part that is not a servo.</summary>
    public ServoNodes? ServoAt(int index) => index >= 0 && index < _servoNodes.Count ? _servoNodes[index] : null;

    private void CaptureServo(Node3D holder, string partName)
    {
        _servoNodes.Add(Servos is not null && Servos.TryGet(partName, out var part) ? ServoNodes.Capture(holder, part.Definition) : null);
    }

    /// <summary>Poses every servo's own node at the coordinate its draft entry stands at (its effective target).</summary>
    public void RefreshServos(EditorAssemblyDraft draft)
    {
        if (Servos is null)
            return;
        var entries = draft.Entries;
        for (var i = 0; i < entries.Count && i < _servoNodes.Count; i++)
        {
            if (_servoNodes[i] is not { } nodes || !Servos.TryGet(entries[i].PartName, out var part))
                continue;
            var coordinate = EditorServoRules.CoordinateOf(entries[i], Servos) ?? part.Spec.AuthoredCoordinate;
            nodes.Apply(ServoPose.JointLocal(part.Spec, part.Geometry, coordinate));
        }
        RayEpoch++;
    }

    /// <summary>
    /// Shows a preview: the parts at <paramref name="poses"/> (the draft's order) and each servo named in <paramref name="coordinates"/> (by entry id) with its own node at that coordinate. The draft is not read for
    /// poses and not changed. <see cref="ClearPreview"/> goes back to it.
    /// </summary>
    public void ShowPreview(EditorAssemblyDraft draft, IReadOnlyList<Pose> poses, IReadOnlyDictionary<string, double> coordinates)
    {
        PreviewActive = true;
        var entries = draft.Entries;
        for (var i = 0; i < entries.Count && i < _holders.Count && i < poses.Count; i++)
            _holders[i].Transform = Frames.PartTransform(poses[i], entries[i].MirrorAxis);
        if (Servos is not null)
        {
            for (var i = 0; i < entries.Count && i < _servoNodes.Count; i++)
            {
                if (_servoNodes[i] is not { } nodes || !Servos.TryGet(entries[i].PartName, out var part))
                    continue;
                var coordinate = coordinates.TryGetValue(entries[i].EntryId, out var c) ? c : EditorServoRules.CoordinateOf(entries[i], Servos) ?? part.Spec.AuthoredCoordinate;
                nodes.Apply(ServoPose.JointLocal(part.Spec, part.Geometry, coordinate));
            }
        }
        RayEpoch++;
    }

    /// <summary>The draft was drawn again by the caller: the view is no longer a preview.</summary>
    public void ClearPreviewFlag() => PreviewActive = false;

    /// <summary>Puts the view back on the draft's own poses.</summary>
    public void ClearPreview(EditorAssemblyDraft draft)
    {
        if (!PreviewActive)
            return;
        PreviewActive = false;
        RefreshPoses(draft);
        RefreshServos(draft);
    }
}
