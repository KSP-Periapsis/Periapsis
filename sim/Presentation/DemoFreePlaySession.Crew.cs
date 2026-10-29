// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;
using Periapsis.Sim.Crew;

namespace Periapsis.Sim.Presentation;

/// <summary>Plan 071a: who is aboard. The roster and seats live on <see cref="World"/>; this fills and reports them.</summary>
public sealed partial class DemoFreePlaySession
{
    private IReadOnlyDictionary<string, IReadOnlyList<string>>? _launchManifest;

    /// <summary>The game's roster.</summary>
    public CrewRoster Roster => World.Roster;

    /// <summary>Seat capacity of a part of the catalogue, 0 when unknown (plan 071a §3).</summary>
    public int CrewCapacityOf(string partName) =>
        _partCatalogueByName is not null && _partCatalogueByName.TryGetValue(partName, out var def)
            ? PartCrewCapacity.Read(def)
            : 0;

    /// <summary>The primary vessel's seats: every part with capacity, root first, in assembly order.</summary>
    private IReadOnlyList<SeatPart> PrimarySeatParts()
    {
        if (World.Vessels.Count <= PrimaryVesselIndex || World.Vessels[PrimaryVesselIndex].AssemblyParts is not { } parts)
            return Array.Empty<SeatPart>();
        return parts.Select(p => new SeatPart(p.PartInstanceId, CrewCapacityOf(p.PartName), p.ParentInstanceId is null))
            .Where(s => s.Capacity > 0)
            .ToList();
    }

    /// <summary>
    /// Plan 071a §4: fill the launched craft's seats — the explicit manifest if one was given (071c),
    /// otherwise the default fill — and mark those people assigned. A craft without seats launches empty.
    /// </summary>
    internal void FillLaunchCrew()
    {
        var seats = PrimarySeatParts();
        if (seats.Count == 0)
            return;
        var occupancy = _launchManifest is { } manifest
            ? CrewAssignment.ApplyManifest(seats, World.Roster, manifest)
            : CrewAssignment.DefaultFill(seats, World.Roster);
        World.SetCrew(PrimaryVesselIndex, occupancy.Count > 0 ? occupancy : null);
        CrewAssignment.MarkAssigned(World.Roster, occupancy);
        SyncCrewMass(); // plan 471: the people seated are part of the craft's mass from the first look
    }

    /// <summary>
    /// Plan 165: seat available people in the current primary vessel's empty seats by the default fill, as a launch
    /// does. For a vessel that joined the world without crew (an orbit spawn). Returns how many were seated, or 0 when
    /// it already has crew or no seats.
    /// </summary>
    public int CrewPrimaryFromRoster()
    {
        if (PrimaryCrew.Count > 0)
            return 0;
        var before = World.Roster?.Members.Count(m => m.Status == CrewStatus.Assigned) ?? 0;
        _launchManifest = null;
        FillLaunchCrew();
        var after = World.Roster?.Members.Count(m => m.Status == CrewStatus.Assigned) ?? 0;
        return after - before;
    }

    /// <summary>
    /// Replace the roster for a fresh launch (the active game's persistent roster) and refill the craft's
    /// seats from it, optionally from an explicit <paramref name="manifest"/> (part id → names). Whoever the
    /// default fill had seated from the old roster is released first.
    /// </summary>
    public void UseRosterForLaunch(CrewRoster roster, IReadOnlyDictionary<string, IReadOnlyList<string>>? manifest = null)
    {
        Guard.ThrowIfNull(roster);
        World.SetCrew(PrimaryVesselIndex, null);
        // A launch starts a world with only the new craft: anyone the saved roster has aboard a vessel
        // that is not in this world is released, or they would never be assignable again.
        var aboard = new HashSet<string>(World.Vessels.Where(v => v.Crew is not null)
            .SelectMany(v => v.Crew!.Values.SelectMany(n => n)), StringComparer.Ordinal);
        foreach (var m in roster.Members.ToList())
        {
            if (m.Status is CrewStatus.Assigned or CrewStatus.Eva && m.IsPlayerCrew && !aboard.Contains(m.Name))
                roster.SetStatus(m.Name, CrewStatus.Available);
        }
        World.SetRoster(roster);
        _launchManifest = manifest;
        FillLaunchCrew();
    }

    /// <summary>
    /// Plan 071a/260: seat the launched craft from the active game's roster. The editor's manifest (by part index) is mapped onto
    /// the primary vessel's part ids; the roster is the game's persistent save when it has one, else the session's own. Applied
    /// only when there is a manifest or an active game (<see cref="LaunchCrew.ShouldApply"/>).
    /// </summary>
    /// <param name="manifestByPartIndex">The editor's manifest, or null.</param>
    /// <param name="activeGameSlug">The active game, or null/empty for none.</param>
    /// <param name="persistentSaveText">The game's persistent save text, or null when it has none or could not be read.</param>
    /// <returns>A warning to log when the saved roster could not be read (the default was used), else null.</returns>
    public string? UseGameRosterForLaunch(
        IReadOnlyDictionary<int, IReadOnlyList<string>>? manifestByPartIndex,
        string? activeGameSlug,
        string? persistentSaveText)
    {
        var parts = World.Vessels.Count > 0 ? World.Vessels[0].AssemblyParts : null;
        var manifest = LaunchCrew.ManifestByPartId(manifestByPartIndex, parts);
        var choice = LaunchCrew.ChooseRoster(Roster, persistentSaveText, World.Bodies, World.BodyPositions, World.BodyVelocities);
        if (LaunchCrew.ShouldApply(manifest, activeGameSlug))
        {
            // Plan 733: the tourists of a tour accepted since the game's roster was last saved are only in the live roster; without them the launch roster (and with it the
            // revert record's roster) would not have them, and a revert would take them away while the contract stays.
            foreach (var live in Roster.Members)
            {
                if (live.Role == CrewRole.Tourist && choice.Roster.Find(live.Name) is null)
                    choice.Roster.Add(live);
            }
            UseRosterForLaunch(choice.Roster, manifest);
        }
        return choice.Warning;
    }

    /// <summary>Everyone aboard the primary vessel, by part id, in seat order (empty when nobody is aboard).</summary>
    public IReadOnlyDictionary<string, IReadOnlyList<string>> PrimaryCrew =>
        World.Vessels.Count > PrimaryVesselIndex && World.Vessels[PrimaryVesselIndex].Crew is { } crew
            ? crew
            : new Dictionary<string, IReadOnlyList<string>>();

    /// <summary>The last time people died with their part or vessel, and who (plan 071a; shown once on the HUD).</summary>
    public (double Time, IReadOnlyList<string> Names)? LastCrewLoss { get; private set; }

    /// <param name="lost">Who was lost, or null/empty for nobody.</param>
    /// <param name="vesselName">The vessel they were lost with; null for the controlled one (plan 364: the message names it).</param>
    private void RecordCrewLoss(IReadOnlyList<string>? lost, string? vesselName = null)
    {
        if (lost is not { Count: > 0 })
            return;
        LastCrewLoss = (UniversalTime, lost);
        var vessel = vesselName ?? (World.Vessels.Count > PrimaryVesselIndex ? World.Vessels[PrimaryVesselIndex].Vessel.Name : null) ?? "";
        PostCrewLost(lost, vessel);
        // Plan 421: dying costs reputation (a person who goes missing and returns does not), and a rescue of one of them fails.
        ContractsCrewKilled(lost);
    }

    /// <summary>
    /// After a load: anyone aboard an EVA vessel is outside (the save writes them as assigned, the
    /// stock literal; docs/01 §12.4.1), anyone aboard a craft is assigned.
    /// </summary>
    public void NormaliseCrewStatuses()
    {
        foreach (var v in World.Vessels)
        {
            if (v.Crew is not { } crew)
                continue;
            foreach (var name in crew.Values.SelectMany(n => n))
                World.Roster.SetStatus(name, v.Kind == Periapsis.Sim.World.VesselKind.Eva ? CrewStatus.Eva : CrewStatus.Assigned);
        }
    }
}
