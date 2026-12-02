// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Math;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.World;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 2145: which vessels stand on a launch site (the pure rule the space centre's pad or runway click lists them by). Landed on the site's body within the site's radius counts;
/// a flying vessel over the site, another body, or a flag, clamp or space object does not. The negative controls are the cases that must stay out.
/// </summary>
public class LaunchSiteOccupancyTests
{
    private const int HomeBody = 1;
    private const double Radius = 100.0;
    private static readonly Vec3 Site = new(6_371_000.0, 0.0, 0.0);

    private static Vec3 Offset(double metres) => new(Site.X, metres, 0.0);

    private static IReadOnlyList<int> OnSite(params SiteVesselCandidate[] candidates) =>
        LaunchSiteOccupancy.IndicesOnSite(candidates, HomeBody, Site, Radius);

    [Fact]
    public void A_craft_and_a_person_landed_on_the_pad_are_listed_in_order()
    {
        var found = OnSite(
            new SiteVesselCandidate(0, VesselKind.Craft, HomeBody, Site),
            new SiteVesselCandidate(1, VesselKind.Eva, HomeBody, Offset(12.0)));
        Assert.Equal(new[] { 0, 1 }, found);
    }

    [Fact]
    public void Negative_control_a_vessel_flying_over_the_pad_is_not_listed()
    {
        // No landed point: the vessel is in the air above the site, so it does not stand on it.
        var found = OnSite(new SiteVesselCandidate(0, VesselKind.Craft, HomeBody, null));
        Assert.Empty(found);
    }

    [Fact]
    public void Negative_control_a_vessel_landed_beyond_the_radius_is_not_listed()
    {
        // Just outside the 100 m clearance (a rover parked 150 m off is not on the pad), and just inside it is.
        Assert.Empty(OnSite(new SiteVesselCandidate(0, VesselKind.Craft, HomeBody, Offset(150.0))));
        Assert.Equal(new[] { 0 }, OnSite(new SiteVesselCandidate(0, VesselKind.Craft, HomeBody, Offset(99.0))));
    }

    [Fact]
    public void Negative_control_a_landed_vessel_on_another_body_is_not_listed()
    {
        var found = LaunchSiteOccupancy.IndicesOnSite(
            new[] { new SiteVesselCandidate(0, VesselKind.Craft, 5, Site) }, HomeBody, Site, Radius);
        Assert.Empty(found);
    }

    [Fact]
    public void Negative_control_flags_clamps_and_space_objects_never_stand_on_a_site()
    {
        var found = OnSite(
            new SiteVesselCandidate(0, VesselKind.Flag, HomeBody, Site),
            new SiteVesselCandidate(1, VesselKind.GroundFixture, HomeBody, Site),
            new SiteVesselCandidate(2, VesselKind.SpaceObject, HomeBody, Site));
        Assert.Empty(found);
    }

    [Fact]
    public void Debris_landed_on_the_pad_is_listed_because_it_obstructs_a_launch()
    {
        // Debris is a craft kind (told apart by its name), so a piece landed on the pad counts like any craft.
        Assert.Equal(new[] { 3 }, OnSite(new SiteVesselCandidate(3, VesselKind.Craft, HomeBody, Site)));
    }

    [Fact]
    public void An_empty_site_lists_nothing()
    {
        Assert.Empty(OnSite());
    }
}
