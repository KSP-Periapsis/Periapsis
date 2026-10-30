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
        // Plan 627: every vessel can be renamed (the original's tracking station offers it for any object).
        if (VesselTypes.CleanName(name) is not { } cleaned)
            return "a vessel needs a name";
        if (string.Equals(cleaned, entry.Vessel.Name, StringComparison.Ordinal))
            return null;
        if (entry.TypeName is null && IsDebrisName(entry.Vessel.Name) != IsDebrisName(cleaned))
            World.SetVesselType(index, VesselTypes.Effective(entry.Kind, entry.Vessel.Name, null));
        World.RenameVessel(index, cleaned);
        // Plan 688: an asteroid is saved as its own node, so the name goes there too.
        if (entry.Kind == VesselKind.SpaceObject && entry.SpaceObject is { } rock)
            World.SetSpaceObject(index, rock.WithName(cleaned));
        if (index == PrimaryVesselIndex && _flight is not null)
            _flight = _flight.WithName(cleaned);
        // Plan 756: a contract that remembers the vessel by name follows it.
        if (!string.IsNullOrEmpty(entry.Vessel.Name))
            Contracts?.VesselRenamed(entry.Vessel.Name!, cleaned);
        return null;
    }

    /// <summary>
    /// Plan 756: set by a head that asks the player for the controlled vessel's name and type (the original's "Rename Vessel" in a command part's window: a name and the list of types). While set,
    /// <see cref="ExecuteAction"/> of <see cref="ActionRenameVessel"/> calls it with the vessel's index; the dialog's OK then calls <see cref="RenameAndRetype"/>.
    /// </summary>
    public Action<int>? RenameVesselPrompt { get; set; }

    /// <summary>Plan 756: renames craft <paramref name="index"/> and gives it the type <paramref name="typeName"/> (null leaves the type); both are saved with the vessel. Returns null, or why not (the name is checked first and nothing changes on a refusal).</summary>
    public string? RenameAndRetype(int index, string? name, string? typeName)
    {
        if (index < 0 || index >= World.Vessels.Count)
            return "no such vessel";
        if (VesselTypes.CleanName(name) is null)
            return "a vessel needs a name";
        if (typeName is not null && (World.Vessels[index].Kind != VesselKind.Craft || !VesselTypes.IsChoice(VesselTypes.Canonical(typeName))))
            return "not a vessel type";
        // The type first: a rename that makes a debris-named vessel a ship keeps its type (see RenameVesselTo).
        if (typeName is not null && SetVesselTypeTo(index, typeName) is { } typeRefusal)
            return typeRefusal;
        return RenameVesselTo(index, name);
    }

    /// <summary>The longest plaque text a flag takes.</summary>
    public const int MaxPlaqueLength = 240;

    /// <summary>
    /// Plan 627: the dialog's default flag name, "Flag N" for the next flag [H: the original's default site name is not in the install's data].
    /// </summary>
    public string DefaultFlagName() => CrewInputRules.NextFlagName(this);

    /// <summary>
    /// Plan 627: set by a head that asks the player for a flag's name and plaque. While set, <see cref="RequestPlantFlag"/> calls it (once the planting is allowed) instead of planting;
    /// the dialog's OK then calls <see cref="PlantFlag"/>, its Cancel does nothing (the original's dialog has Cancel, which plants nothing).
    /// </summary>
    public Action<string>? FlagNamePrompt { get; set; }

    /// <summary>
    /// Plan 627: the flag action (key, button or part menu). Refused for the same reasons <see cref="PlantFlag"/> refuses; else asks the head's dialog, or, with no dialog, plants a
    /// flag with the default name. Returns null, or why not.
    /// </summary>
    public string? RequestPlantFlag()
    {
        if (FlagNamePrompt is null)
            return PlantFlag(DefaultFlagName());
        if (PlantFlagRefusal() is { } refusal)
            return refusal;
        FlagNamePrompt(DefaultFlagName());
        return null;
    }

    /// <summary>Install dialog text for an <c>#autoLOC</c> key (the original's flag dialog: 226963 Site Name:, 226969 Plaque Text:, 226975 OK, 226976 Cancel), else <paramref name="fallback"/>.</summary>
    public string DialogText(string autoLocKey, string fallback) =>
        Localization?.Lookup(Periapsis.Data.Science.ExperimentCatalogue.DefaultLanguage, autoLocKey) is { Length: > 0 } text ? text : fallback;

    /// <summary>The name a flag gets from what was typed: cleaned, or the default when nothing is left.</summary>
    public string FlagNameOrDefault(string? typed) => VesselTypes.CleanName(typed) ?? DefaultFlagName();

    /// <summary>Plan 627: gives flag <paramref name="index"/> a new name and plaque text. A blank name is refused; a blank plaque clears it. Returns null, or why not.</summary>
    public string? EditFlag(int index, string? name, string? plaqueText)
    {
        if (index < 0 || index >= World.Vessels.Count || World.Vessels[index].Kind != VesselKind.Flag)
            return "not a flag";
        if (RenameVesselTo(index, name) is { } refusal)
            return refusal;
        World.SetPlaqueText(index, plaqueText is null ? null : plaqueText.Length > MaxPlaqueLength ? plaqueText[..MaxPlaqueLength] : plaqueText);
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
