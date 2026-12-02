// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Math;
using Periapsis.Sim.World;

namespace Periapsis.Sim.Presentation;

/// <summary>Plan 2145: one vessel as the launch-site rule sees it.</summary>
/// <param name="Index">The vessel's index in the world.</param>
/// <param name="Kind">Its kind.</param>
/// <param name="BodyId">The body it is dominated by.</param>
/// <param name="LandedBodyFixed">Its body-fixed point while it is landed, else null (flying, floating, or not on the ground).</param>
public readonly record struct SiteVesselCandidate(int Index, VesselKind Kind, int BodyId, Vec3? LandedBodyFixed);

/// <summary>
/// Plan 2145: which vessels stand on a launch site (a pad or a runway) and so can be offered to fly from the space centre. A vessel counts when it is landed on the site's body within
/// the site's radius of the site's point. A flag, a released clamp and an asteroid or comet never stand on a site, and a vessel flying over it does not count.
/// </summary>
public static class LaunchSiteOccupancy
{
    /// <summary>True for a kind that can stand on the ground at a site (a craft, a person, debris). Flags, released clamps and space objects never do.</summary>
    public static bool CanStandOnSite(VesselKind kind) => kind is not (VesselKind.Flag or VesselKind.GroundFixture or VesselKind.SpaceObject);

    /// <summary>
    /// The indices of the candidates landed on <paramref name="siteBodyId"/> within <paramref name="radiusMetres"/> of <paramref name="sitePoint"/> (body-fixed), in the order given.
    /// </summary>
    public static IReadOnlyList<int> IndicesOnSite(IEnumerable<SiteVesselCandidate> candidates, int siteBodyId, Vec3 sitePoint, double radiusMetres)
    {
        var found = new List<int>();
        foreach (var candidate in candidates)
        {
            if (!CanStandOnSite(candidate.Kind) || candidate.BodyId != siteBodyId || candidate.LandedBodyFixed is not { } at)
                continue;
            if ((at - sitePoint).Magnitude < radiusMetres)
                found.Add(candidate.Index);
        }
        return found;
    }
}
