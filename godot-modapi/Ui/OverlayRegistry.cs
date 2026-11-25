// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Linq;

namespace Periapsis.GodotHead.Ui;

/// <summary>One overlay the map can show (plan 689): a switch with a name, a group heading and a line of detail (a scale, the network's mode).</summary>
public sealed class OverlayEntry
{
    /// <summary>A stable id ("resource:Ore", "network").</summary>
    public required string Id { get; init; }

    /// <summary>The heading the entry is listed under ("Resources", "Network").</summary>
    public required string Group { get; init; }

    /// <summary>The name of the row.</summary>
    public required string Label { get; init; }

    /// <summary>True while the overlay has something to show (a body surveyed, the network on); an entry that is not available is not listed.</summary>
    public required Func<bool> Available { get; init; }

    /// <summary>True while the overlay is switched on.</summary>
    public required Func<bool> IsOn { get; init; }

    /// <summary>Switches the overlay (a press of the row).</summary>
    public required Action Toggle { get; init; }

    /// <summary>The line under the row (the scale of the colours, the mode); empty for none.</summary>
    public Func<string> Detail { get; init; } = () => "";
}

/// <summary>
/// The overlays the map offers (plan 689). A new overlay is one <see cref="Register"/> call from the code that draws it: the Overlays tool of the rail lists whatever is registered, so a new
/// overlay never needs a button of its own.
/// </summary>
public sealed class OverlayRegistry
{
    private readonly List<OverlayEntry> _entries = new();

    /// <summary>Every registered entry, in the order registered.</summary>
    public IReadOnlyList<OverlayEntry> Entries => _entries;

    /// <summary>Adds an overlay; an id registered twice replaces the first.</summary>
    public void Register(OverlayEntry entry)
    {
        _entries.RemoveAll(e => e.Id == entry.Id);
        _entries.Add(entry);
    }

    /// <summary>The entry with this id, or null.</summary>
    public OverlayEntry? Find(string id) => _entries.FirstOrDefault(e => e.Id == id);
}
