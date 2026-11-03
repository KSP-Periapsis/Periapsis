// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Save;

namespace Periapsis.GodotHead.Ui;

/// <summary>
/// Plan 1426: the vessel type filter of the current game (<see cref="VesselTypeFilter"/>) and where it is written (<c>vesseltypes.cfg</c> in the game's folder). Static, like
/// <see cref="WindowLayoutStore"/>, because the Tracking Station, the flight's Vessels window and both maps read and write the same one. The flight and the station call
/// <see cref="Use"/> when they start; a run that belongs to no game keeps the filter in memory only. Every change is written at once.
/// </summary>
public static class VesselTypeFilterStore
{
    private static GameFolder? _folder;
    private static string? _slug;
    private static VesselTypeFilter _filter = new();

    /// <summary>The filter in force.</summary>
    public static VesselTypeFilter Filter => _filter;

    /// <summary>Starts using a game's filter (read from its folder); a null folder or slug gives every kind shown and nothing written.</summary>
    public static void Use(GameFolder? folder, string? slug)
    {
        _filter.Changed -= Save;
        _folder = folder;
        _slug = slug;
        _filter = folder is not null && !string.IsNullOrEmpty(slug) ? folder.ReadVesselTypeFilter(slug) : new VesselTypeFilter();
        _filter.Changed += Save;
    }

    private static void Save()
    {
        if (_folder is not null && !string.IsNullOrEmpty(_slug))
            _folder.WriteVesselTypeFilter(_slug!, _filter);
    }
}
