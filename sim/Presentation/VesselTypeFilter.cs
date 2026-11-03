// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Text;
using Periapsis.Sim.World;

namespace Periapsis.Sim.Presentation;

/// <summary>
/// Plan 1426: which kinds of vessel are shown, in one place for the Tracking Station's list and map, the flight's Vessels window and the flight map's markers. A set of
/// <see cref="TrackingClass"/> (craft, debris, crew, flags, asteroids) with every one shown by default; it is kept per game (<c>vesseltypes.cfg</c>) by the head. The selected or
/// targeted vessel is drawn whatever the set says (the caller decides that; this class only answers for a kind).
/// </summary>
public sealed class VesselTypeFilter
{
    /// <summary>The kinds in the order the buttons are drawn.</summary>
    public static readonly IReadOnlyList<TrackingClass> Classes = new[] { TrackingClass.Craft, TrackingClass.Debris, TrackingClass.Crew, TrackingClass.Flag, TrackingClass.Asteroid };

    private readonly HashSet<TrackingClass> _shown = new(Classes);

    /// <summary>Raised after the set changed.</summary>
    public event Action? Changed;

    /// <summary>True when the kind is shown.</summary>
    public bool Shows(TrackingClass cls) => _shown.Contains(cls);

    /// <summary>True when the row is shown: its kind is on, or it has no kind (a released clamp, which the lists do not filter).</summary>
    public bool Shows(VesselListEntry row) => TrackingStationModel.ClassOf(row) is not { } cls || _shown.Contains(cls);

    /// <summary>True when a world vessel of this kind is shown (the map's markers).</summary>
    public bool Shows(VesselKind kind, string? name, string? typeName) => TrackingStationModel.ClassOf(kind, name, typeName) is not { } cls || _shown.Contains(cls);

    /// <summary>True when every kind is shown.</summary>
    public bool IsAll => _shown.Count == Classes.Count;

    /// <summary>Turns one kind on or off.</summary>
    public void Set(TrackingClass cls, bool shown)
    {
        if (shown ? _shown.Add(cls) : _shown.Remove(cls))
            Changed?.Invoke();
    }

    /// <summary>Flips one kind.</summary>
    public void Toggle(TrackingClass cls) => Set(cls, !Shows(cls));

    /// <summary>Shows every kind.</summary>
    public void ShowAll()
    {
        var before = _shown.Count;
        foreach (var cls in Classes)
            _shown.Add(cls);
        if (_shown.Count != before)
            Changed?.Invoke();
    }

    /// <summary>Shows only <paramref name="cls"/>.</summary>
    public void ShowOnly(TrackingClass cls)
    {
        if (_shown.Count == 1 && _shown.Contains(cls))
            return;
        _shown.Clear();
        _shown.Add(cls);
        Changed?.Invoke();
    }

    /// <summary>The filter of the station's list this set equals (All, or the one kind shown), or null when several but not all are shown.</summary>
    public TrackingFilter? AsTrackingFilter()
    {
        if (IsAll)
            return TrackingFilter.All;
        if (_shown.Count != 1)
            return null;
        return _shown.First() switch
        {
            TrackingClass.Craft => TrackingFilter.Craft,
            TrackingClass.Debris => TrackingFilter.Debris,
            TrackingClass.Crew => TrackingFilter.Crew,
            TrackingClass.Asteroid => TrackingFilter.Asteroids,
            _ => TrackingFilter.Flags,
        };
    }

    /// <summary>Makes the set the station's list filter says.</summary>
    public void SetFromTrackingFilter(TrackingFilter filter)
    {
        switch (filter)
        {
            case TrackingFilter.All: ShowAll(); break;
            case TrackingFilter.Craft: ShowOnly(TrackingClass.Craft); break;
            case TrackingFilter.Debris: ShowOnly(TrackingClass.Debris); break;
            case TrackingFilter.Crew: ShowOnly(TrackingClass.Crew); break;
            case TrackingFilter.Asteroids: ShowOnly(TrackingClass.Asteroid); break;
            default: ShowOnly(TrackingClass.Flag); break;
        }
    }

    /// <summary>The name of a kind in the buttons' tooltips ("Flags").</summary>
    public static string Label(TrackingClass cls) => cls switch
    {
        TrackingClass.Craft => "Craft",
        TrackingClass.Debris => "Debris",
        TrackingClass.Crew => "Crew",
        TrackingClass.Asteroid => "Asteroids",
        _ => "Flags",
    };

    /// <summary>The set as the file's text and a signature: the shown kinds' names, comma separated, in <see cref="Classes"/> order.</summary>
    public string ToCfg()
    {
        var text = new StringBuilder();
        foreach (var cls in Classes)
        {
            if (_shown.Contains(cls))
                text.Append(text.Length > 0 ? "," : "").Append(cls);
        }
        return "shown = " + text + "\n";
    }

    /// <summary>Reads a file's text: missing text or a missing line gives every kind shown; unknown names are skipped.</summary>
    public static VesselTypeFilter Parse(string? text)
    {
        var filter = new VesselTypeFilter();
        if (string.IsNullOrWhiteSpace(text))
            return filter;
        foreach (var line in text.Split('\n'))
        {
            var parts = line.Split('=', 2);
            if (parts.Length != 2 || parts[0].Trim() != "shown")
                continue;
            filter._shown.Clear();
            foreach (var name in parts[1].Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                if (Enum.TryParse<TrackingClass>(name, out var cls) && Classes.Contains(cls))
                    filter._shown.Add(cls);
            }
            return filter;
        }
        return filter;
    }
}
