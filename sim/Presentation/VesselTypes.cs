// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.World;

namespace Periapsis.Sim.Presentation;

/// <summary>
/// Plan 344: the type a craft is given in the save (the <c>type</c> key of a vessel: Ship, Probe, Rover, Lander, Station, Base, Plane, Relay, Debris), the names the player may choose
/// between in the tracking station, and what a vessel's type is when the save names none. A person outside is "EVA" and a flag "Flag" (the kind decides those; they are not offered).
/// </summary>
public static class VesselTypes
{
    public const string Ship = "Ship", Probe = "Probe", Rover = "Rover", Lander = "Lander", Station = "Station", Base = "Base", Plane = "Plane", Relay = "Relay", Debris = "Debris";

    /// <summary>The type of a flag.</summary>
    public const string Flag = "Flag";

    /// <summary>The types a craft can be given, in the order of the selector.</summary>
    public static readonly IReadOnlyList<string> Choices = new[] { Ship, Probe, Rover, Lander, Station, Base, Plane, Relay, Debris };

    /// <summary>The canonical spelling of <paramref name="name"/> (the save may write another case), or the name itself when it is not one of <see cref="Choices"/> (a stock save's other types are kept as read); null for null or blank.</summary>
    public static string? Canonical(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return null;
        var trimmed = name.Trim();
        foreach (var choice in Choices)
        {
            if (string.Equals(choice, trimmed, StringComparison.OrdinalIgnoreCase))
                return choice;
        }
        return trimmed;
    }

    /// <summary>The words a player reads for a type (plan 1468); the type's name itself is the save's value and is never shown translated in a file.</summary>
    public static string Label(string type) => type switch
    {
        Ship => Periapsis.Data.Localization.OwnText.Get("#PERI_sim_vt_ship"),
        Probe => Periapsis.Data.Localization.OwnText.Get("#PERI_sim_vt_probe"),
        Rover => Periapsis.Data.Localization.OwnText.Get("#PERI_sim_vt_rover"),
        Lander => Periapsis.Data.Localization.OwnText.Get("#PERI_sim_vt_lander"),
        Station => Periapsis.Data.Localization.OwnText.Get("#PERI_sim_vt_station"),
        Base => Periapsis.Data.Localization.OwnText.Get("#PERI_sim_vt_base"),
        Plane => Periapsis.Data.Localization.OwnText.Get("#PERI_sim_vt_plane"),
        Relay => Periapsis.Data.Localization.OwnText.Get("#PERI_sim_vt_relay"),
        Debris => Periapsis.Data.Localization.OwnText.Get("#PERI_sim_vt_debris"),
        Flag => Periapsis.Data.Localization.OwnText.Get("#PERI_sim_vt_flag"),
        "Unknown" => Periapsis.Data.Localization.OwnText.Get("#PERI_sim_vt_unknown"),
        _ => type,
    };

    /// <summary>True when <paramref name="name"/> is one of the types the player can choose.</summary>
    public static bool IsChoice(string? name) => name is not null && Choices.Contains(name, StringComparer.Ordinal);

    /// <summary>
    /// A vessel's type as the station shows it: a person is EVA, a flag Flag; a craft takes the type it was given, else Debris when its name is a decoupled piece's, else Ship.
    /// </summary>
    public static string Effective(VesselKind kind, string? name, string? given) => kind switch
    {
        VesselKind.Eva => "EVA",
        VesselKind.Flag => Flag,
        VesselKind.GroundFixture => "Unknown",
        VesselKind.SpaceObject => Periapsis.Sim.SpaceObjects.SpaceObjectRules.VesselType,
        _ => Canonical(given) ?? (DemoFreePlaySession.IsDebrisName(name) ? Debris : Ship),
    };

    /// <summary>The longest name the rename accepts.</summary>
    public const int MaxNameLength = 48;

    /// <summary>The name a rename would give: trimmed, control characters turned into spaces, cut to <see cref="MaxNameLength"/>; null when nothing is left.</summary>
    public static string? CleanName(string? text)
    {
        if (text is null)
            return null;
        var chars = text.Select(c => char.IsControl(c) ? ' ' : c).ToArray();
        var cleaned = new string(chars).Trim();
        if (cleaned.Length > MaxNameLength)
            cleaned = cleaned[..MaxNameLength].TrimEnd();
        return cleaned.Length == 0 ? null : cleaned;
    }
}
