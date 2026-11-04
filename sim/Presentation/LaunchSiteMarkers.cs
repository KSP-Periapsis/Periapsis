// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Frames;
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Presentation;

/// <summary>Plan 484: a launch site as the tracking station marks it on the home body: the same place and name the craft picker offers.</summary>
/// <param name="Site">The site's identity (<see cref="SpawnSite"/>).</param>
/// <param name="Label">The name the craft picker shows ("Space centre launch pad").</param>
/// <param name="BodyId">The body it is on.</param>
/// <param name="BodyFixedUnit">The unit vector from the body's centre to the site, body-fixed.</param>
/// <param name="IsRunway">A runway or a pad (the icon).</param>
public sealed record LaunchSiteMarker(SpawnSite Site, string Label, int BodyId, Vec3 BodyFixedUnit, bool IsRunway);

/// <summary>Plan 484: the launch sites the tracking station marks, in the craft picker's order (pads and runways of the space centre first, then <see cref="SurfaceSites.LaunchSites"/>).</summary>
public static class LaunchSiteMarkers
{
    /// <summary>The picker's name of the space centre's own pad.</summary>
    public static string PadLabel => Periapsis.Data.Localization.OwnText.Get("#PERI_sim_pad");

    /// <summary>The picker's name of the space centre's own runway.</summary>
    public static string RunwayLabel => Periapsis.Data.Localization.OwnText.Get("#PERI_sim_runway");

    /// <summary>
    /// The space centre's pad and runway at <paramref name="padBodyFixed"/> and <paramref name="runwayBodyFixed"/> followed by <paramref name="others"/> (the placed objects' places, null for one the install does not
    /// have), each as a marker on body <paramref name="bodyId"/>. A site with no place is left out; the list is what the craft picker offers, no more.
    /// </summary>
    public static IReadOnlyList<LaunchSiteMarker> Build(int bodyId, Vec3 padBodyFixed, Vec3? runwayBodyFixed, IEnumerable<(SurfaceLaunchSite Site, Vec3? BodyFixed)> others)
    {
        var list = new List<LaunchSiteMarker>();
        if (padBodyFixed.SqrMagnitude > 0.0)
            list.Add(new LaunchSiteMarker(SpawnSite.Pad, PadLabel, bodyId, padBodyFixed.Normalized, false));
        if (runwayBodyFixed is { } runway && runway.SqrMagnitude > 0.0)
            list.Add(new LaunchSiteMarker(SpawnSite.Runway, RunwayLabel, bodyId, runway.Normalized, true));
        foreach (var (site, place) in others)
        {
            if (place is { } at && at.SqrMagnitude > 0.0)
                list.Add(new LaunchSiteMarker(site.Site, site.Label, bodyId, at.Normalized, site.IsRunway));
        }
        return list;
    }
}
