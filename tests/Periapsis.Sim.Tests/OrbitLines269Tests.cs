// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Math;
using Periapsis.Sim.Orbit;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Vessel;
using SimWorld = Periapsis.Sim.World.World;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 269: the shared orbit-line sampler against values worked out by hand (radii, a(1 +- e), the SOI crossing), not against its own output.</summary>
public class OrbitLines269Tests
{
    private const int StarId = 1;
    private const int HomeId = 2;
    private const int MoonId = 3;
    private const double HomeMu = 3.5316e12;
    private const double HomeRadius = 600_000.0;
    private static readonly Vec3 HomeCentre = new(1.0e9, 4.0e8, 0.0);

    private static OrbitalElements Elements(double a, double e, double argPeriapsis = 0.0, double meanAnomaly = 0.0, int body = HomeId) =>
        new(a, e, 0.0, argPeriapsis, 0.0, meanAnomaly, 0.0, body);

    private static SimWorld HomeWorld(params RailsVessel[] vessels)
    {
        var bodies = new[]
        {
            new BodyRecord(StarId, 1.17e18, 1e15, null, 2.6e8),
            new BodyRecord(HomeId, HomeMu, 8.4e7, StarId, HomeRadius,
                new BodyEphemeris(Elements(1.35e10, 0.0, body: StarId))),
            new BodyRecord(MoonId, 6.5e10, 2.4e6, HomeId, 2.0e5,
                new BodyEphemeris(Elements(1.2e7, 0.0, body: HomeId))),
        };
        var positions = new Dictionary<int, Vec3>
        {
            [StarId] = Vec3.Zero,
            [HomeId] = HomeCentre,
            [MoonId] = HomeCentre + new Vec3(1.2e7, 0, 0),
        };
        var world = new SimWorld(bodies, positions, 0.0);
        foreach (var vessel in vessels)
            world.AddVessel(vessel);
        return world;
    }

    private static OrbitLineQuery Query(Vec3 origin)
    {
        var q = OrbitLineQuery.Default;
        q.Origin = origin;
        q.FocusBodyId = HomeId;
        q.FocusBodyRadiusMetres = HomeRadius;
        q.HasCraftFocus = true;
        q.MapView = true;
        q.OrbitMetres = 2.0e6;
        q.VesselIndex = 0;
        return q;
    }

    [Fact]
    public void Circular_100_km_orbit_samples_every_point_at_radius_plus_100_km()
    {
        var world = HomeWorld(new RailsVessel(HomeId, Elements(HomeRadius + 100_000.0, 0.0), 0.0));
        var set = new OrbitLines().Sample(world, Query(new Vec3(5.0, 6.0, 7.0)));

        var line = Assert.Single(set.Lines, l => l.Kind == OrbitLineKind.Vessel);
        Assert.True(line.Closed);
        Assert.True(line.Count >= 2048);
        var worst = 0.0;
        for (var i = 0; i < line.Count; i++)
        {
            // Back to inertial, then relative to the body centre.
            var radius = (line.Points[i] + set.Origin - HomeCentre).Magnitude;
            worst = System.Math.Max(worst, System.Math.Abs(radius - (HomeRadius + 100_000.0)));
        }
        Assert.True(worst < 1.0, $"worst radius error {worst} m");
    }

    [Fact]
    public void Elliptic_orbit_extremes_and_markers_sit_at_a_times_one_plus_minus_e()
    {
        const double rp = 700_000.0;
        const double ra = 2_400_000.0;
        var a = 0.5 * (rp + ra);
        var e = (ra - rp) / (ra + rp);
        var world = HomeWorld(new RailsVessel(HomeId, Elements(a, e, argPeriapsis: 0.7, meanAnomaly: 1.0), 0.0));
        var set = new OrbitLines().Sample(world, Query(Vec3.Zero));

        var line = Assert.Single(set.Lines, l => l.Kind == OrbitLineKind.Vessel);
        double max = 0, min = double.MaxValue;
        for (var i = 0; i < line.Count; i++)
        {
            var r = (line.Points[i] - (HomeCentre - set.Origin)).Magnitude;
            max = System.Math.Max(max, r);
            min = System.Math.Min(min, r);
        }
        Assert.True(System.Math.Abs(max - a * (1 + e)) < 1e-4 * ra, $"max {max} vs {a * (1 + e)}");
        Assert.True(System.Math.Abs(min - a * (1 - e)) < 1e-4 * rp, $"min {min} vs {a * (1 - e)}");

        var pe = Assert.Single(set.Markers, m => m.Kind == OrbitMarkerKind.Periapsis);
        var ap = Assert.Single(set.Markers, m => m.Kind == OrbitMarkerKind.Apoapsis);
        Assert.True(System.Math.Abs((pe.Position - HomeCentre).Magnitude - a * (1 - e)) < 1e-3);
        Assert.True(System.Math.Abs((ap.Position - HomeCentre).Magnitude - a * (1 + e)) < 1e-3);
        Assert.True(System.Math.Abs(pe.AltitudeMetres - (rp - HomeRadius)) < 1e-3);
        Assert.True(System.Math.Abs(ap.AltitudeMetres - (ra - HomeRadius)) < 1e-3);
        Assert.Equal("Pe 100.0 km", pe.Label);
        Assert.Equal("Ap 1,800.0 km", ap.Label);
    }

    [Fact]
    public void Hyperbolic_orbit_has_a_periapsis_marker_only()
    {
        var el = Elements(-2_000_000.0, 1.5);
        var world = HomeWorld(new RailsVessel(HomeId, el, 0.0));
        var set = new OrbitLines().Sample(world, Query(Vec3.Zero));
        Assert.Single(set.Markers);
        Assert.Equal(OrbitMarkerKind.Periapsis, set.Markers[0].Kind);
    }

    [Fact]
    public void Patched_segment_starts_where_the_path_crosses_the_sphere_of_influence()
    {
        // The ForwardOrbitPath fixture: a transfer from the parent's inner region through the child's SOI at +X.
        const double rp = 2e7, ra = 1.03e8;
        var bodies = new[]
        {
            new BodyRecord(1, 1e14, 5e9, null),
            new BodyRecord(2, 1e12, 5e6, 1),
        };
        var childCentre = new Vec3(1e8, 0, 0);
        var positions = new Dictionary<int, Vec3> { [1] = Vec3.Zero, [2] = childCentre };
        var world = new SimWorld(bodies, positions, 0.0);
        var el = new OrbitalElements(0.5 * (rp + ra), (ra - rp) / (ra + rp), 0, System.Math.PI, 0, 0, 0, 1);
        var vessel = new RailsVessel(1, el, 0.0);
        world.AddVessel(vessel);

        var truth = ForwardOrbitPath.Sample(vessel, bodies, positions, null, 0.0, 2048);
        Assert.Equal(2, truth.NextBodyId);
        var crossing = truth.Current[truth.Current.Count - 1].Relative; // about body 1 at the origin

        var query = OrbitLineQuery.Default;
        query.VesselIndex = 0;
        query.MapView = true;
        query.FocusBodyId = 1;
        query.FocusBodyRadiusMetres = 1e6;
        query.OrbitMetres = 1e9;
        var set = new OrbitLines().Sample(world, query);
        var current = Assert.Single(set.Lines, l => l.Kind == OrbitLineKind.Vessel);
        var patch = Assert.Single(set.Lines, l => l.Kind == OrbitLineKind.Patch);

        Assert.Equal(2, patch.AttractorId);
        Assert.False(current.Closed);
        // The patch's first drawn point is the crossing (independent: the last point of the walk about body 1), to a metre.
        var gap = (patch.Points[0] - crossing).Magnitude;
        Assert.True(gap < 1.0, $"patch start is {gap} m from the crossing");
        Assert.True((current.Points[current.Count - 1] - crossing).Magnitude < 1e-6);
        // And it lies on the child's sphere of influence, within the refinement's bisection error.
        var fromChild = (patch.Points[0] - childCentre).Magnitude;
        Assert.True(System.Math.Abs(fromChild - 5e6) < 5e4, $"crossing is {fromChild} m from the child");
    }

    [Fact]
    public void Patch_is_anchored_where_the_next_body_will_be_not_where_it_is()
    {
        // As above, but the child moves: a circular orbit round the parent at 1e8 m. The vessel reaches the far side of its ellipse after half a period; the
        // child is placed so that it is on +X then. A patch drawn about the child's present position would start ~4e7 m from the crossing.
        const double rp = 2e7, ra = 1.03e8, muParent = 1e14, childOrbit = 1e8;
        var a = 0.5 * (rp + ra);
        var halfPeriod = System.Math.PI * System.Math.Sqrt(a * a * a / muParent);
        var childRate = System.Math.Sqrt(muParent / (childOrbit * childOrbit * childOrbit));
        var childMean = -childRate * halfPeriod; // mean anomaly now: it reaches 0 (on +X) at the arrival
        var childElements = new OrbitalElements(childOrbit, 0, 0, 0, 0, childMean, 0, 1);
        var bodies = new[]
        {
            new BodyRecord(1, muParent, 5e9, null),
            new BodyRecord(2, 1e12, 5e6, 1, null, new BodyEphemeris(childElements)),
        };
        var childNow = TwoBody.StateFromElements(muParent, childElements, 0.0).Position;
        var positions = new Dictionary<int, Vec3> { [1] = Vec3.Zero, [2] = childNow };
        var world = new SimWorld(bodies, positions, 0.0);
        var el = new OrbitalElements(a, (ra - rp) / (ra + rp), 0, System.Math.PI, 0, 0, 0, 1);
        world.AddVessel(new RailsVessel(1, el, 0.0));

        var query = OrbitLineQuery.Default;
        query.VesselIndex = 0;
        query.MapView = true;
        query.FocusBodyId = 1;
        query.FocusBodyRadiusMetres = 1e6;
        query.OrbitMetres = 1e9;
        var set = new OrbitLines().Sample(world, query);
        var current = Assert.Single(set.Lines, l => l.Kind == OrbitLineKind.Vessel);
        var patch = Assert.Single(set.Lines, l => l.Kind == OrbitLineKind.Patch);

        var gap = (patch.Points[0] - current.Points[current.Count - 1]).Magnitude;
        Assert.True(gap < 1.0, $"patch starts {gap} m from the end of the current segment");
        // The crossing is on the child's sphere of influence where the child is at the crossing time (read from the walk's own last sample),
        // not where it is now.
        var tCross = ForwardOrbitPath.Sample(world.Vessels[0].Vessel, bodies, positions, null, 0.0, 2048).Current[^1].Ut;
        var childAtCrossing = TwoBody.StateFromElements(muParent, childElements, tCross).Position;
        Assert.True(System.Math.Abs((patch.Points[0] - childAtCrossing).Magnitude - 5e6) < 5e4);
        Assert.True((patch.Points[0] - childNow).Magnitude > 1e7, "the patch is not drawn about the child's present position");
    }

    [Fact]
    public void Body_orbits_follow_the_tier_rule_and_sit_on_their_circle()
    {
        var world = HomeWorld(new RailsVessel(HomeId, Elements(HomeRadius + 100_000.0, 0.0), 0.0));
        var lines = new OrbitLines();

        // System tier: the planet's orbit, not the moon's.
        var system = Query(Vec3.Zero);
        system.OrbitMetres = 1e11;
        system.FocusBodyRadiusMetres = 2.6e8;
        system.FocusBodyId = StarId;
        system.HasCraftFocus = false;
        var set = lines.Sample(world, system);
        var planet = Assert.Single(set.Lines, l => l.Kind == OrbitLineKind.Body && l.OwnerId == HomeId);
        Assert.Equal(1f, planet.Alpha);
        // Plan 382: the moon's orbit is no longer dropped, it is a faint line when it is a speck on screen.
        Assert.True(set.Lines.SingleOrDefault(l => l.OwnerId == MoonId)?.Alpha is null or < 0.2f);
        // The star is at the origin: every point is 1.35e10 from it.
        Assert.True(System.Math.Abs((planet.Points[0] - (Vec3.Zero - set.Origin)).Magnitude - 1.35e10) < 1.0);

        // Soi tier with a craft: the moon of the focus body.
        var soi = Query(Vec3.Zero);
        soi.OrbitMetres = 10 * HomeRadius;
        set = lines.Sample(world, soi);
        var moon = Assert.Single(set.Lines, l => l.Kind == OrbitLineKind.Body && l.OwnerId == MoonId);
        Assert.Equal(MoonId, moon.OwnerId);
        Assert.True(System.Math.Abs((moon.Points[100] - HomeCentre).Magnitude - 1.2e7) < 1.0);
    }

    [Fact]
    public void Tier_and_visibility_rules()
    {
        Assert.Equal(OrbitLodTier.Close, OrbitLines.ComputeTier(7.9, 1.0, 8, 15));
        Assert.Equal(OrbitLodTier.Soi, OrbitLines.ComputeTier(8.1, 1.0, 8, 15));
        Assert.Equal(OrbitLodTier.System, OrbitLines.ComputeTier(15.1, 1.0, 8, 15));
        Assert.Equal(OrbitLodTier.System, OrbitLines.ComputeTier(1.0, 0.0, 8, 15));

        // Planet orbit: only at System. Moon orbit: never at System; at Soi for the focused body's moons.
        Assert.True(OrbitLines.IsBodyOrbitVisible(OrbitLodTier.System, 2, 1, 1, false, 1e9, out _));
        Assert.False(OrbitLines.IsBodyOrbitVisible(OrbitLodTier.Soi, 2, 1, 2, false, 1e9, out _));
        Assert.False(OrbitLines.IsBodyOrbitVisible(OrbitLodTier.System, 3, 2, 2, false, 1e9, out _));
        Assert.True(OrbitLines.IsBodyOrbitVisible(OrbitLodTier.Soi, 3, 2, 2, false, 1e7, out var dimmed));
        Assert.False(dimmed);
        Assert.False(OrbitLines.IsBodyOrbitVisible(OrbitLodTier.Soi, 3, 2, 3, false, 1e7, out dimmed));
        Assert.False(OrbitLines.IsBodyOrbitVisible(OrbitLodTier.Soi, 3, 2, 2, false, 1.3e8, out _));
        Assert.True(OrbitLines.IsBodyOrbitVisible(OrbitLodTier.Close, 3, 2, 2, true, 1e9, out _));

        Assert.True(OrbitLines.HideVesselOrbitForCloseCamera(true, false, 399, 400));
        Assert.False(OrbitLines.HideVesselOrbitForCloseCamera(true, true, 399, 400));
        Assert.False(OrbitLines.IsVesselOrbitVisible(false, false, OrbitLodTier.System));
        Assert.True(OrbitLines.IsVesselOrbitVisible(false, true, OrbitLodTier.System));
    }

    [Fact]
    public void Moon_orbit_strength_follows_apparent_size_and_focus_family()
    {
        const int Planet = 2, Moon = 3, Other = 5;
        // Focused parent: full strength whatever the size; the focused moon's own: full as well (a sibling of it too).
        Assert.Equal(1f, OrbitLines.BodyOrbitAlpha(OrbitLodTier.System, true, Moon, Planet, Planet, Planet, false, 0, out _));
        Assert.Equal(1f, OrbitLines.BodyOrbitAlpha(OrbitLodTier.System, true, 4, Planet, Moon, OrbitLines.FamilyBodyId(Moon, Planet), false, 0, out _));
        // A planet's orbit always in the map, except (plan 435) the focused planet's own, which is a line through the view up close.
        Assert.Equal(0f, OrbitLines.BodyOrbitAlpha(OrbitLodTier.Close, true, Planet, 1, Planet, Planet, false, 0, out _));
        Assert.Equal(1f, OrbitLines.BodyOrbitAlpha(OrbitLodTier.Close, true, Other, 1, Planet, Planet, false, 0, out _));
        // Another system's moon: by size, smooth, never zero.
        float Alpha(double px) => OrbitLines.BodyOrbitAlpha(OrbitLodTier.System, true, Other + 1, Other, Planet, Planet, false, px, out _);
        Assert.Equal(0f, Alpha(2));
        Assert.Equal(OrbitLines.MoonOrbitFaintAlpha, Alpha(4));
        Assert.Equal(1f, Alpha(OrbitLines.MoonOrbitFullPixels), 3);
        Assert.Equal(1f, Alpha(400), 3);
        var previous = 0f;
        for (var px = 3.0; px <= 30.0; px += 1.0)
        {
            var a = Alpha(px);
            Assert.True(a >= previous - 1e-6f && a > 0f);
            previous = a;
        }
        Assert.True(Alpha(16) > 0.3f && Alpha(16) < 0.9f);
        // Picking: only a moon wide enough on screen or in the focus family is its own target.
        Assert.False(OrbitLines.IsMoonPickable(Other, Planet, 5));
        Assert.True(OrbitLines.IsMoonPickable(Other, Planet, 21));
        Assert.True(OrbitLines.IsMoonPickable(Planet, Planet, 0));
        Assert.True(OrbitLines.IsMoonPickable(1, Planet, 0));
        // 12e6 m orbit seen from 1e9 m with 1000 px per radian: 12 px.
        Assert.Equal(12.0, OrbitLines.ApparentOrbitPixels(1.2e7, 0, 1e9, 1000), 6);
    }

    [Fact]
    public void Vessel_path_cache_survives_rounding_noise_and_throttles_a_burn()
    {
        var world = HomeWorld(new RailsVessel(HomeId, Elements(HomeRadius + 100_000.0, 0.01), 0.0));
        var lines = new OrbitLines();
        var vessel = world.Vessels[0].Vessel;
        var first = lines.GetVesselPath(world, 0, vessel, 256, 0.0);
        Assert.NotNull(first);

        // 1e-12 relative noise on an element is still the same shape.
        var el = vessel.Elements;
        var noisy = new RailsVessel(HomeId, el with { SemiMajorAxis = el.SemiMajorAxis * (1 + 1e-12) }, 0.0);
        Assert.Same(first, lines.GetVesselPath(world, 0, noisy, 256, 0.01));

        // A burn changes a: inside the rebuild interval the old path stays, after it a new one is built.
        var burned = new RailsVessel(HomeId, el with { SemiMajorAxis = el.SemiMajorAxis * 1.01 }, 0.0);
        Assert.Same(first, lines.GetVesselPath(world, 0, burned, 256, 0.02));
        var rebuilt = lines.GetVesselPath(world, 0, burned, 256, 0.2);
        Assert.NotSame(first, rebuilt);
        Assert.Equal(1, lines.VesselCacheMisses);

        // A different sample count is a different path at once.
        Assert.NotSame(rebuilt, lines.GetVesselPath(world, 0, burned, 128, 0.21));
    }

    [Fact]
    public void A_landed_vessel_draws_no_path()
    {
        var world = HomeWorld(new RailsVessel(HomeId, Elements(HomeRadius + 100_000.0, 0.0), 0.0));
        var query = Query(Vec3.Zero);
        query.VesselLandedOrCrashed = true;
        var set = new OrbitLines().Sample(world, query);
        Assert.DoesNotContain(set.Lines, l => l.Kind == OrbitLineKind.Vessel);
        Assert.Empty(set.Markers);
    }

    [Fact]
    public void Map_wheel_on_a_body_is_a_proportional_18_percent_step_342()
    {
        Assert.Equal(0.82, MapCameraRules.WheelZoomMultiplier(false, 0.01, 1), 1e-12);
        Assert.Equal(0.82, MapCameraRules.WheelZoomMultiplier(false, 50, 1), 1e-12);
        Assert.Equal(1.0, MapCameraRules.WheelZoomMultiplier(false, 3, 1) * MapCameraRules.WheelZoomMultiplier(false, 3, -1), 1e-12);
        // 1.5e9 m (system view) to 19.5 km (a small moon at its closest zoom) is 57 notches of 18 %; the same distance took thousands at 2 %.
        var notches = System.Math.Log(1.5e9 / 19_500.0) / -System.Math.Log(0.82);
        Assert.True(notches < 60);
    }

    /// <summary>Plan 1654: zoomed out until a moon's orbit is a speck, the moon goes (its family's too), unless it is kept; zoomed in it is drawn in full.</summary>
    [Fact]
    public void A_moon_hides_at_far_zoom_unless_kept()
    {
        Assert.Equal(0f, OrbitLines.MoonScreenFade(OrbitLines.MoonHidePixels), 1e-6f);
        Assert.Equal(0.5f, OrbitLines.MoonScreenFade(0.5 * (OrbitLines.MoonHidePixels + OrbitLines.MoonShowPixels)), 1e-6f);
        Assert.Equal(1f, OrbitLines.MoonScreenFade(OrbitLines.MoonShowPixels), 1e-6f);

        var world = HomeWorld(new RailsVessel(HomeId, Elements(HomeRadius + 100_000.0, 0.0), 0.0));
        var lines = new OrbitLines();
        var far = Query(HomeCentre);
        far.PixelsPerRadian = 900.0;
        far.OrbitMetres = 1.0e10; // the moon's 12,000 km orbit is about one pixel
        var set = lines.Sample(world, far);
        Assert.Equal(0f, set.MoonFade[MoonId], 1e-6f);
        Assert.DoesNotContain(set.Lines, l => l.Kind == OrbitLineKind.Body && l.OwnerId == MoonId);

        far.KeepMoonIds = new HashSet<int> { MoonId }; // the target, the focus or a body the path enters
        set = lines.Sample(world, far);
        Assert.Equal(1f, set.MoonFade[MoonId], 1e-6f);
        Assert.Contains(set.Lines, l => l.Kind == OrbitLineKind.Body && l.OwnerId == MoonId);

        var near = Query(HomeCentre);
        near.PixelsPerRadian = 900.0;
        near.OrbitMetres = 2.0e7;
        set = lines.Sample(world, near);
        Assert.Equal(1f, set.MoonFade[MoonId], 1e-6f);
        Assert.Equal(1f, Assert.Single(set.Lines, l => l.Kind == OrbitLineKind.Body && l.OwnerId == MoonId).Alpha, 1e-6f);
    }

    [Fact]
    public void Lines_outside_the_focused_system_fade_with_the_camera_distance_508()
    {
        Assert.Equal(0f, OrbitLines.SystemLinesFade(2.0e7, 1.0e7), 1e-6f);   // 2 extents: hidden
        Assert.Equal(0f, OrbitLines.SystemLinesFade(3.0e7, 1.0e7), 1e-6f);   // 3 extents: still hidden
        Assert.Equal(0.5f, OrbitLines.SystemLinesFade(4.5e7, 1.0e7), 1e-6f); // half way
        Assert.Equal(1f, OrbitLines.SystemLinesFade(6.0e7, 1.0e7), 1e-6f);   // 6 extents: full
        // A planet's orbit round the star is faded, a moon of the family is not.
        var star = OrbitLines.StarBodyId;
        Assert.Equal(0f, OrbitLines.BodyOrbitAlpha(OrbitLodTier.System, true, 5, star, 5, 5, false, 0.0, out _, 0f), 1e-6f);
        Assert.Equal(1f, OrbitLines.BodyOrbitAlpha(OrbitLodTier.Soi, true, 6, 5, 5, 5, false, 100.0, out _, 0f), 1e-6f);
        Assert.Equal(1f, OrbitLines.BodyOrbitAlpha(OrbitLodTier.System, true, 3, star, 5, 5, false, 0.0, out _, 1f), 1e-6f);
    }

    [Fact]
    public void Map_body_focus_zooms_to_a_few_percent_over_the_surface_342_508()
    {
        // Plan 508: 1.05 radii (was 1.5). A small moon (13 km) can be approached to 13.65 km, the home body (600 km) to 630 km; a craft focus and an unknown radius keep the map floor.
        Assert.Equal(13_650.0, MapCameraRules.OrbitMinMetres(true, false, 13_000), 1e-6);
        Assert.Equal(630_000.0, MapCameraRules.OrbitMinMetres(true, false, 600_000), 1e-6);
        Assert.Equal(MapCameraRules.MapCraftMinZoomMetres, MapCameraRules.OrbitMinMetres(true, true, 13_000)); // plan 1310: a craft zooms closer than the moon it is at
        Assert.True(MapCameraRules.OrbitMinMetres(true, true, 13_000) < MapCameraRules.OrbitMinMetres(true, false, 13_000));
        Assert.Equal(700_000.0, MapCameraRules.OrbitMinMetres(true, false, 0.0));
        Assert.Equal(13_650.0, MapCameraRules.ClampOrbitMetres(1_000.0, true, false, 13_000), 1e-6);
        Assert.Equal(1.5e6, MapCameraRules.ClampOrbitMetres(1.5e6, true, false, 13_000), 1e-6);
    }

    [Fact]
    public void Map_camera_limits_and_toggle_distances()
    {
        Assert.Equal(MapCameraRules.MapCraftMinZoomMetres, MapCameraRules.OrbitMinMetres(true, true, 600_000));
        Assert.Equal(5.0, MapCameraRules.OrbitMinMetres(false, true, 600_000));
        Assert.Equal(720_000.0, MapCameraRules.OrbitMinMetres(false, false, 600_000), 1e-6);
        Assert.Equal(30_000.0, MapCameraRules.OrbitMaxMetresForMode(false, true));
        Assert.Equal(1e12, MapCameraRules.OrbitMaxMetresForMode(true, true));
        Assert.Equal(MapCameraRules.MapCraftMinZoomMetres, MapCameraRules.ClampOrbitMetres(double.NaN, true, true, 600_000));
        Assert.Equal(30_000.0, MapCameraRules.ClampOrbitMetres(1e6, false, true, 600_000));

        // Entering: 2.5 radii (1.5e6 m for a 600 km body). Leaving: the saved distance, or 100 m with none, clamped to the craft's limits.
        Assert.Equal(1_500_000.0, MapCameraRules.MapEntryOrbitMetres(600_000), 1e-6);
        Assert.Equal(40.0, MapCameraRules.MapExitOrbitMetres(40.0, 600_000));
        Assert.Equal(100.0, MapCameraRules.MapExitOrbitMetres(null, 600_000));
        Assert.Equal(30_000.0, MapCameraRules.MapExitOrbitMetres(1e9, 600_000));

        // Focusing a body keeps the distance between its canonical framing (2.5 radii) and 40 radii: a 600 km body, from far out and from inside.
        Assert.Equal(24_000_000.0, MapCameraRules.FocusBodyOrbitMetres(6.5e8, 600_000), 1e-3);
        Assert.Equal(1_500_000.0, MapCameraRules.FocusBodyOrbitMetres(10.0, 600_000), 1e-3);
        Assert.Equal(5_000_000.0, MapCameraRules.FocusBodyOrbitMetres(5_000_000.0, 600_000), 1e-3);

        // A notch zooms in by 12 % on a craft, never the wrong way.
        Assert.Equal(0.88, MapCameraRules.WheelZoomMultiplier(true, 5, 1), 1e-12);
        Assert.Equal(1.12, MapCameraRules.WheelZoomMultiplier(true, 5, -1), 1e-12);
    }

    [Fact]
    public void Focus_cycle_walks_bodies_then_crafts_then_none_and_wraps()
    {
        const int bodies = 3, crafts = 2; // slots 0-2 bodies, 3-4 crafts, 5 none
        Assert.Equal(6, MapCameraRules.FocusSlotCount(bodies, crafts));
        Assert.Equal(3, MapCameraRules.CurrentFocusSlot(0, -1, bodies, crafts));
        Assert.Equal(1, MapCameraRules.CurrentFocusSlot(-1, 1, bodies, crafts));
        Assert.Equal(5, MapCameraRules.CurrentFocusSlot(-1, -1, bodies, crafts));
        Assert.Equal(0, MapCameraRules.NextFocusSlot(5, +1, bodies, crafts));
        Assert.Equal(5, MapCameraRules.NextFocusSlot(0, -1, bodies, crafts));
        MapCameraRules.ResolveFocusSlot(4, bodies, crafts, out var body, out var craft);
        Assert.Equal((-1, 1), (body, craft));
        MapCameraRules.ResolveFocusSlot(2, bodies, crafts, out body, out craft);
        Assert.Equal((2, -1), (body, craft));
        MapCameraRules.ResolveFocusSlot(5, bodies, crafts, out body, out craft);
        Assert.Equal((-1, -1), (body, craft));
    }
}
