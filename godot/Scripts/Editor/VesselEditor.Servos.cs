// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.IO;
using System.Linq;
using Godot;
using Periapsis.Data.Robotics;
using Periapsis.Sim.Robotics;

namespace Periapsis.GodotHead;

/// <summary>
/// The servos in the vessel editor (plan 432, robotics step 3): the joint geometry of the install's servo models (read once, in the background), the part window's target row that poses the parts a servo carries
/// in the draft, and the range-of-motion preview and its sweep, which pose the view only (<see cref="EditorServoRules.PreviewPoses"/>, the same function flight poses with).
/// </summary>
public sealed partial class VesselEditor
{
    /// <summary>Seconds a sweep takes to go from the soft minimum to the soft maximum.</summary>
    public const double SweepSeconds = 3.0;

    private (string EntryId, double Min, double Max, double Elapsed)? _sweep;
    private int _previewDraftVersion = -1;
    private string? _previewEntry;

    /// <summary>The servo parts that can be posed: empty until the models are read (a moment after the editor opens) or when no install is present.</summary>
    public ServoCatalogue Servos => _servos.Value;

    private ServoCatalogue BuildServoCatalogue()
    {
        try
        {
            var installRoot = Path.GetDirectoryName(_gameDataDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
            if (string.IsNullOrEmpty(installRoot))
                return ServoCatalogue.Empty;
            var geometry = RoboticJointGeometry.BuildByPartName(_catalogue.Parts.ToList(), installRoot);
            return new ServoCatalogue(_catalogue.ByName, geometry);
        }
        catch (Exception ex)
        {
            GD.PushWarning($"[Periapsis.Godot] servo joint geometry not read: {ex.Message}");
            return ServoCatalogue.Empty;
        }
    }

    /// <summary>The part window changed a servo row: the draft's poses (the parts the servo carries moved) and the servo's own node are drawn again, the centres and the status follow.</summary>
    private void OnServoChanged()
    {
        _sweep = null;
        _previewDraftVersion = -1;
        _previewEntry = null;
        _scene.RefreshPoses(_draft);
        _scene.RefreshServos(_draft);
        _scene.ClearPreviewFlag();
        UpdateStatus();
        RefreshCentres();
    }

    /// <summary>Shows the entry's symmetry set at <paramref name="coordinate"/> (clamped to the soft limits): the view only, the draft is untouched.</summary>
    public void ShowServoPreview(string entryId, double coordinate)
    {
        if (!_draft.TryGetEntry(entryId, out _) || Servos is not { HasServos: true } servos)
            return;
        var poses = EditorServoRules.PreviewPoses(_draft, entryId, servos, coordinate);
        var coordinates = EditorServoRules.PreviewCoordinates(_draft, entryId, servos, coordinate);
        _scene.ShowPreview(_draft, poses, coordinates);
        _previewDraftVersion = _draft.Version;
        _previewEntry = entryId;
    }

    /// <summary>Starts a sweep of the entry's soft range, once, in the view.</summary>
    public void StartSweep(string entryId)
    {
        if (!_draft.TryGetEntry(entryId, out var entry) || Servos is not { HasServos: true } servos || !servos.TryGet(entry.PartName, out var part))
            return;
        var (min, max) = ServoMotion.SoftLimits(part.Spec, entry.LaunchSettings?.Robotics ?? new RoboticSettings());
        _sweep = (entryId, min, max, 0.0);
        ShowServoPreview(entryId, min);
    }

    /// <summary>True while a sweep plays.</summary>
    public bool Sweeping => _sweep is not null;

    /// <summary>Ends a preview or a sweep: the view goes back to the draft's poses.</summary>
    public void EndPreview()
    {
        _sweep = null;
        _previewEntry = null;
        _previewDraftVersion = -1;
        _scene.ClearPreview(_draft);
    }

    private void TickServoPreview(double delta)
    {
        if (_sweep is { } sweep)
        {
            var elapsed = sweep.Elapsed + delta;
            if (elapsed >= SweepSeconds)
            {
                EndPreview();
                return;
            }
            _sweep = (sweep.EntryId, sweep.Min, sweep.Max, elapsed);
            ShowServoPreview(sweep.EntryId, sweep.Min + (sweep.Max - sweep.Min) * (elapsed / SweepSeconds));
            return;
        }
        // Any change of the craft ends a preview that is showing.
        if (_scene.PreviewActive && _draft.Version != _previewDraftVersion)
            EndPreview();
    }
}
