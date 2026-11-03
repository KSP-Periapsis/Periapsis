// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Presentation;
using Periapsis.Sim.World;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 1426: the shared vessel type filter (the Tracking Station, the Vessels window and the maps read one set).</summary>
public sealed class VesselTypeFilterTests
{
    [Fact]
    public void Every_kind_is_shown_by_default()
    {
        var filter = new VesselTypeFilter();
        Assert.True(filter.IsAll);
        foreach (var cls in VesselTypeFilter.Classes)
            Assert.True(filter.Shows(cls));
        Assert.Equal(TrackingFilter.All, filter.AsTrackingFilter());
    }

    [Fact]
    public void Kinds_toggle_one_by_one_and_a_flag_is_decided_from_the_world_vessel()
    {
        var filter = new VesselTypeFilter();
        var changes = 0;
        filter.Changed += () => changes++;
        filter.Set(TrackingClass.Flag, false);
        Assert.False(filter.Shows(VesselKind.Flag, "Here", null));
        Assert.True(filter.Shows(VesselKind.Craft, "Ship", null));
        Assert.True(filter.Shows(VesselKind.Craft, "Ship-debris", null)); // debris is its own kind, still on
        filter.Set(TrackingClass.Flag, false); // no change, no event
        Assert.Equal(1, changes);
        filter.Toggle(TrackingClass.Flag);
        Assert.True(filter.Shows(VesselKind.Flag, "Here", null));
        Assert.Equal(2, changes);
        Assert.True(filter.Shows(VesselKind.GroundFixture, "Clamp", null)); // a clamp has no kind and is never filtered here
    }

    [Fact]
    public void The_stations_single_choice_maps_to_the_set_and_back()
    {
        var filter = new VesselTypeFilter();
        filter.SetFromTrackingFilter(TrackingFilter.Flags);
        Assert.Equal(TrackingFilter.Flags, filter.AsTrackingFilter());
        Assert.True(filter.Shows(TrackingClass.Flag));
        Assert.False(filter.Shows(TrackingClass.Craft));
        filter.Set(TrackingClass.Crew, true);
        Assert.Null(filter.AsTrackingFilter()); // two kinds: no single filter says it
        filter.SetFromTrackingFilter(TrackingFilter.All);
        Assert.True(filter.IsAll);
    }

    [Fact]
    public void The_set_survives_a_round_trip_through_its_file_text_and_bad_text_shows_everything()
    {
        var filter = new VesselTypeFilter();
        filter.Set(TrackingClass.Debris, false);
        filter.Set(TrackingClass.Asteroid, false);
        var again = VesselTypeFilter.Parse(filter.ToCfg());
        Assert.Equal(filter.ToCfg(), again.ToCfg());
        Assert.False(again.Shows(TrackingClass.Debris));
        Assert.True(again.Shows(TrackingClass.Flag));
        Assert.True(VesselTypeFilter.Parse(null).IsAll);
        Assert.True(VesselTypeFilter.Parse("garbage").IsAll);
        Assert.Equal("shown = Craft\n", VesselTypeFilter.Parse("shown = Craft, Nonsense\n").ToCfg());
    }
}
