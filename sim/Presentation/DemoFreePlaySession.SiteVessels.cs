// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Presentation;

/// <summary>Plan 2127: a vessel standing on a launch site, as the space centre's marker over that site offers it.</summary>
/// <param name="Index">The vessel's index in the world.</param>
/// <param name="Name">The vessel's name.</param>
/// <param name="CrewCount">How many people are aboard.</param>
/// <param name="IsControlled">True for the vessel the player flies.</param>
/// <param name="RecoverRefusal">Why it cannot be recovered (debris), or null when Recover is offered.</param>
/// <param name="FlyRefusal">Why the player cannot go to it, or null when Fly is offered.</param>
public sealed record LaunchSiteVessel(int Index, string Name, int CrewCount, bool IsControlled, string? RecoverRefusal, string? FlyRefusal);

/// <summary>Plan 2127: what stands on the pad or the runway, for the space centre's marker (recover it or fly it).</summary>
public sealed partial class DemoFreePlaySession
{
    /// <summary>
    /// The vessels standing on <paramref name="site"/> now, each with what the player may do with it (recover it, or fly it). It is the reading the launch refusal of plan 796 uses,
    /// so a marker is shown exactly when a launch there would be refused. Empty when the site is clear.
    /// </summary>
    public IReadOnlyList<LaunchSiteVessel> VesselsOnSite(SpawnSite site, (Vec3 Surface, Vec3? Nose)? place = null)
    {
        // A runway the body cannot give is the pad itself (a launch falls back to it), so it has no vessels of its own to show.
        if (site == SpawnSite.Runway && !TryResolveRunway(out _, out _))
            return Array.Empty<LaunchSiteVessel>();
        var indices = ObstructingIndices(ResolveLaunchPoint(site, place));
        if (indices.Count == 0)
            return Array.Empty<LaunchSiteVessel>();
        var rows = VesselList().ToDictionary(r => r.Index);
        var found = new List<LaunchSiteVessel>();
        foreach (var index in indices)
        {
            if (!rows.TryGetValue(index, out var row))
                continue;
            var crew = TrackingInfoFor(index)?.Crew.Count ?? 0;
            found.Add(new LaunchSiteVessel(index, row.Name, crew, row.IsControlled, TrackingStationRules.Recover(row, PadBodyId), TrackingStationRules.Fly(row)));
        }
        return found;
    }
}
