// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Mod.NearFuture;
using Periapsis.Sim.CommNet;
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 1445: the feed ray rule on synthetic dishes (no install): nearest extended dish along the beam, scale, own body, behind the feed, off the beam.</summary>
public class AntennaFeedGeometryTests
{
    // A square dish of half-size <half> in the plane y = <y>, centred on x = z = 0 (two triangles).
    private static DishSource Dish(string id, double y, double half, double range, double x = 0)
    {
        var a = new Vec3(x - half, y, -half);
        var b = new Vec3(x + half, y, -half);
        var c = new Vec3(x + half, y, half);
        var d = new Vec3(x - half, y, half);
        return new DishSource(id, "Dish " + id, range, new[] { a, b, c, a, c, d });
    }

    private static FeedSource Feed(string id = "feed", double scale = 1.0, double ray = 500.0) => new(id, new Vec3(0, 0, 0), new Vec3(0, 1, 0), scale, ray);

    [Fact]
    public void A_feed_facing_an_extended_dish_gets_its_added_range_times_the_feed_scale()
    {
        var hit = AntennaFeedGeometry.Cast(Feed(scale: 0.75), new[] { Dish("d", 10, 2, 9e9) });
        Assert.NotNull(hit);
        Assert.Equal("d", hit!.Value.ReflectorPartId);
        Assert.Equal(6.75e9, hit.Value.BonusMetres, 3);
        Assert.Equal(10.0, hit.Value.DistanceMetres, 6);
        Assert.Equal("Dish d", hit.Value.ReflectorTitle);
    }

    [Fact]
    public void A_dish_behind_the_feed_off_the_beam_or_beyond_the_ray_is_not_used()
    {
        Assert.Null(AntennaFeedGeometry.Cast(Feed(), new[] { Dish("d", -10, 2, 1e9) })); // behind
        Assert.Null(AntennaFeedGeometry.Cast(Feed(), new[] { Dish("d", 10, 2, 1e9, x: 20) })); // beam passes beside it
        Assert.Null(AntennaFeedGeometry.Cast(Feed(), new[] { Dish("d", 600, 2, 1e9) })); // farther than RayDistance
        Assert.NotNull(AntennaFeedGeometry.Cast(Feed(ray: 1000), new[] { Dish("d", 600, 2, 1e9) })); // a longer ray reaches it
        Assert.Null(AntennaFeedGeometry.Cast(Feed(), Array.Empty<DishSource>()));
    }

    [Fact]
    public void The_dish_nearest_the_feed_counts_and_the_feeds_own_part_is_skipped()
    {
        var near = Dish("near", 5, 2, 1e6);
        var far = Dish("far", 50, 2, 9e9);
        var hit = AntennaFeedGeometry.Cast(Feed(), new[] { far, near });
        Assert.Equal("near", hit!.Value.ReflectorPartId);
        Assert.Equal(1e6, hit.Value.BonusMetres, 3);
        var own = AntennaFeedGeometry.Cast(Feed(id: "near"), new[] { near, far }); // the feed part's own dish is not a hit: the far one is
        Assert.Equal("far", own!.Value.ReflectorPartId);
    }

    [Fact]
    public void A_tilted_beam_hits_a_tilted_dish_and_misses_when_turned_away()
    {
        var feed = new FeedSource("feed", new Vec3(0, 0, 0), new Vec3(1, 1, 0), 1.0, 500.0);
        var dish = new DishSource("d", "D", 1e9, new[] { new Vec3(8, 12, -2), new Vec3(12, 8, -2), new Vec3(10, 10, 3) });
        Assert.NotNull(AntennaFeedGeometry.Cast(feed, new[] { dish }));
        Assert.Null(AntennaFeedGeometry.Cast(feed with { Direction = new Vec3(0, 0, 1) }, new[] { dish }));
    }
}
