// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Crew;
using Periapsis.Sim.Save;

namespace Periapsis.Sim.Presentation;

/// <summary>Plan 324: recording a launch so it can be reverted, and putting the launch state back.</summary>
public sealed partial class DemoFreePlaySession
{
    /// <summary>What a revert needs, kept with the flight and saved with it; null when none was recorded (an old save, or a flight not launched from a building).</summary>
    public RevertRecord? Revert => World.Revert;

    /// <summary>
    /// Records the launch that has just spawned the primary vessel: the craft as launched, the building and site, the clock, the crew choice and the roster as it stood
    /// before anyone was seated. Call right after the spawn and the crew seating.
    /// </summary>
    /// <param name="craftName">The name for the player's line.</param>
    /// <param name="craftPath">The file launched.</param>
    /// <param name="craftText">The file's contents.</param>
    /// <param name="facility">The building: <see cref="RevertRecord.VabFacility"/> or <see cref="RevertRecord.SphFacility"/>.</param>
    /// <param name="site">The site launched from.</param>
    /// <param name="crewManifestByPartIndex">The editor's crew choice, or null.</param>
    public RevertRecord RecordLaunch(
        string craftName, string craftPath, string craftText, string facility, SpawnSite site, IReadOnlyDictionary<int, IReadOnlyList<string>>? crewManifestByPartIndex)
    {
        // Whoever the launch seated was available before it; the record keeps the roster as that.
        var before = World.Roster.Clone();
        foreach (var names in PrimaryCrew.Values)
        {
            foreach (var name in names)
                before.SetStatus(name, CrewStatus.Available);
        }
        var record = new RevertRecord(craftName, craftPath, facility, site.ToString(), UniversalTime, craftText, crewManifestByPartIndex, before);
        World.SetRevert(record);
        // Plan 406: what a revert puts back includes the science points and the subjects' progress as they stand at the launch.
        RealScienceLedger?.MarkLaunch();
        // Plan 421: so are the reputation and the contract progress.
        ContractsLaunchMark();
        return record;
    }

    /// <summary>
    /// Puts the clock back to the launch (<see cref="RevertRule.UtAfterRevert"/>). Call before the craft is spawned again, so it stands at the launch UT.
    /// </summary>
    public void RestoreLaunchClock(RevertRecord record)
    {
        Guard.ThrowIfNull(record);
        World.SetUniversalTime(RevertRule.UtAfterRevert(record));
        // Plan 406: the points and progress earned in the flight go with it.
        RealScienceLedger?.RestoreLaunch();
        // Plan 415: so do the funds: back to the balance right after the launch charge (a revert to launch pays nothing again).
        if (FundsActive)
            _funds!.RestoreLaunch();
        // Plan 421: and the reputation and the contracts as they stood at the launch.
        ContractsLaunchRestore();
    }

    /// <summary>
    /// After the craft is spawned again: the roster is the one from before the first launch and the seats are filled as the player chose then. A record with no roster
    /// leaves what the launch seated.
    /// </summary>
    public void RestoreLaunchCrew(RevertRecord record)
    {
        Guard.ThrowIfNull(record);
        if (record.RosterBefore is null)
            return;
        var parts = World.Vessels.Count > 0 ? World.Vessels[PrimaryVesselIndex].AssemblyParts : null;
        UseRosterForLaunch(record.RosterBefore.Clone(), LaunchCrew.ManifestByPartId(record.CrewManifest, parts));
    }

    /// <summary>Drops every vessel, the clock back to the launch and the record (a revert to the building: the flight is over).</summary>
    public void DiscardFlightForEditor(RevertRecord record)
    {
        Guard.ThrowIfNull(record);
        while (World.Vessels.Count > 0)
            World.RemoveVessel(World.Vessels.Count - 1);
        RestoreLaunchClock(record);
        // Plan 415: leaving for the building gives the launch charge back.
        if (FundsActive)
            _funds!.RefundLaunch();
        ContractsLaunchClear();
        if (record.RosterBefore is not null)
            World.SetRoster(record.RosterBefore.Clone());
        World.SetRevert(null);
    }
}
