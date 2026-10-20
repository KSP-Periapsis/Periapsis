// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Crew;
using Periapsis.Sim.Save;
using Periapsis.Sim.Science;
using Periapsis.Sim.World;

namespace Periapsis.Sim.Presentation;

/// <summary>Plan 344: renaming and retyping a craft, and the game mode that decides what becomes of crew who lose their vessel.</summary>
public sealed partial class DemoFreePlaySession
{
    private string _gameMode = GameModeRules.Sandbox;

    /// <summary>
    /// The game's mode (<see cref="GameInfo.Mode"/>): sandbox returns the crew of a terminated or destroyed vessel to the roster at once, any other mode sends them missing for
    /// <see cref="CrewRoster.RespawnDelaySeconds"/>. A host sets it from the active game's <c>game.json</c> once the session exists; the default is sandbox.
    /// </summary>
    public string GameMode
    {
        get => _gameMode;
        set
        {
            _gameMode = string.IsNullOrWhiteSpace(value) ? GameModeRules.Sandbox : value.Trim();
            World.CrewReturnsAtOnce = GameModeRules.CrewReturnsAtOnce(_gameMode);
            if (_scienceLedger is ScienceLedger real)
                real.Enabled = ScienceModeGate.Enabled(_gameMode);
        }
    }

    /// <summary>True while a vessel that is lost returns its crew to the roster at once (sandbox).</summary>
    public bool CrewReturnsAtOnce => World.CrewReturnsAtOnce;

    /// <summary>
    /// Gives vessel <paramref name="index"/> another name (plan 344). Only a craft (debris included) may be renamed; a blank name is refused. A decoupled piece keeps being
    /// debris when its new name no longer says so: its type is written down first. Returns null, or why not (nothing changed).
    /// </summary>
    public string? RenameVesselTo(int index, string? name)
    {
        if (index < 0 || index >= World.Vessels.Count)
            return "no such vessel";
        var entry = World.Vessels[index];
        if (entry.Kind != VesselKind.Craft)
            return "only a craft can be renamed";
        if (VesselTypes.CleanName(name) is not { } cleaned)
            return "a vessel needs a name";
        if (string.Equals(cleaned, entry.Vessel.Name, StringComparison.Ordinal))
            return null;
        if (entry.TypeName is null && IsDebrisName(entry.Vessel.Name) != IsDebrisName(cleaned))
            World.SetVesselType(index, VesselTypes.Effective(entry.Kind, entry.Vessel.Name, null));
        World.RenameVessel(index, cleaned);
        if (index == PrimaryVesselIndex && _flight is not null)
            _flight = _flight.WithName(cleaned);
        return null;
    }

    /// <summary>Gives craft <paramref name="index"/> the type <paramref name="typeName"/> (one of <see cref="VesselTypes.Choices"/>). Returns null, or why not (nothing changed).</summary>
    public string? SetVesselTypeTo(int index, string typeName)
    {
        if (index < 0 || index >= World.Vessels.Count)
            return "no such vessel";
        if (World.Vessels[index].Kind != VesselKind.Craft)
            return "only a craft has a type to change";
        if (VesselTypes.Canonical(typeName) is not { } canonical || !VesselTypes.IsChoice(canonical))
            return "not a vessel type";
        World.SetVesselType(index, canonical);
        return null;
    }
}
