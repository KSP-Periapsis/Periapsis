// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using Godot;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead;

/// <summary>
/// The deploy state of the placed parts in the vessel editor (plan 332): a solar panel, antenna, radiator, leg or gear is drawn extended or folded as its
/// "start extended / retracted" choice says (<see cref="PartWindowModel.EditorStartsExtended"/>), and when the choice changes the animation plays from where the part was
/// to the new state. The pose is the flight head's own (<see cref="DeployNodes"/>, the clip sampled at a fraction), so the editor and the launched craft agree. A rebuild of
/// the scene puts every part straight into its chosen state, without playing anything.
/// </summary>
public sealed class EditorDeployPreview
{
    /// <summary>How much of the stroke the preview plays in a second (a full deploy takes 1.25 s).</summary>
    public const double FractionPerSecond = 0.8;

    private sealed class Item
    {
        public required string EntryId { get; init; }
        public required string PartName { get; init; }
        public required DeployNodes Nodes { get; init; }
        public double Current;
        public double Target;
    }

    private readonly EditorPartModels _models;
    private readonly List<Item> _items = new();

    public EditorDeployPreview(EditorPartModels models) => _models = models;

    /// <summary>The number of parts that carry a deploy animation in the editor now.</summary>
    public int Count => _items.Count;

    /// <summary>True while any part is still on its way to its state.</summary>
    public bool Animating
    {
        get
        {
            foreach (var item in _items)
            {
                if (Math.Abs(item.Current - item.Target) > 1e-9)
                    return true;
            }
            return false;
        }
    }

    /// <summary>The fraction toward extended the part of an entry is drawn at now (0 folded, 1 extended), or null when it has no deploy animation.</summary>
    public double? FractionOf(string entryId) => Find(entryId)?.Current;

    /// <summary>The fraction the part of an entry is moving toward, or null when it has no deploy animation.</summary>
    public double? TargetOf(string entryId) => Find(entryId)?.Target;

    /// <summary>The deploy nodes of an entry (the harness reads the drawn pose through them), or null.</summary>
    public DeployNodes? NodesOf(string entryId) => Find(entryId)?.Nodes;

    private Item? Find(string entryId) => _items.Find(i => string.Equals(i.EntryId, entryId, StringComparison.Ordinal));

    /// <summary>Captures the deploy animation of every placed part that has one, each straight in its chosen state. <paramref name="holders"/> is in the draft's order.</summary>
    public void Rebuild(EditorAssemblyDraft draft, IReadOnlyList<Node3D> holders)
    {
        _items.Clear();
        var entries = draft.Entries;
        for (var i = 0; i < entries.Count && i < holders.Count; i++)
        {
            var entry = entries[i];
            if (_models.Definition(entry.PartName) is not { } definition || !PartWindowModel.IsEditorDeployable(definition))
                continue;
            if (holders[i].GetChildCount() == 0 || holders[i].GetChild(0) is not Node3D clone)
                continue;
            if (DeployNodes.Capture(clone, definition, _models.Extract(entry.PartName), 0.0) is not { } nodes)
                continue;
            var target = TargetFraction(definition, entry);
            nodes.Apply(target, null, 0.0);
            _items.Add(new Item { EntryId = entry.EntryId, PartName = entry.PartName, Nodes = nodes, Current = target, Target = target });
        }
    }

    /// <summary>
    /// Reads every part's chosen state from the draft again (a window changed a launch setting, which reaches the whole symmetry set): a part whose choice differs from
    /// what it shows starts playing toward it. Returns how many parts started moving.
    /// </summary>
    public int Refresh(EditorAssemblyDraft draft)
    {
        var started = 0;
        foreach (var item in _items)
        {
            if (!draft.TryGetEntry(item.EntryId, out var entry) || _models.Definition(item.PartName) is not { } definition)
                continue;
            var target = TargetFraction(definition, entry);
            if (Math.Abs(target - item.Target) < 1e-9)
                continue;
            item.Target = target;
            started++;
        }
        return started;
    }

    /// <summary>Plays the animations on by <paramref name="deltaSeconds"/>. Returns true when a part moved (the caller then settles whatever depends on the pose).</summary>
    public bool Process(double deltaSeconds)
    {
        var moved = false;
        foreach (var item in _items)
        {
            if (Math.Abs(item.Current - item.Target) <= 1e-9)
                continue;
            var step = FractionPerSecond * deltaSeconds;
            item.Current = item.Current < item.Target ? Math.Min(item.Target, item.Current + step) : Math.Max(item.Target, item.Current - step);
            item.Nodes.Apply(item.Current, null, deltaSeconds);
            moved = true;
        }
        return moved;
    }

    private static double TargetFraction(Periapsis.Data.Parts.PartDefinition definition, EditorAssemblyDraftEntry entry) =>
        PartWindowModel.EditorStartsExtended(definition, entry.LaunchSettings ?? default) ? 1.0 : 0.0;
}
