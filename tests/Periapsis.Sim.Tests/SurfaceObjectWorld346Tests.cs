// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Scene;
using Periapsis.Data.Tests;
using Periapsis.Sim.Collision;
using Periapsis.Sim.Frames;
using Periapsis.Sim.Math;
using Periapsis.Sim.Presentation;
using Xunit.Abstractions;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 346: the collision world built from a placed surface object (install-backed). The island airfield's strip must be level where a craft takes off
/// (a ray cast straight down along the take-off run hits one flat deck), and the mobile pad's deck, which the install gives no collider, must be there.
/// </summary>
[Trait("Tier", "Install")]
public class SurfaceObjectWorld346Tests
{
    private readonly ITestOutputHelper _out;

    public SurfaceObjectWorld346Tests(ITestOutputHelper output) => _out = output;

    private static (FacilityCollisionWorld World, SpaceCentreSiteFrame Frame, SurfaceObjectRecord Record, SurfaceObjectSource Source)? Build(string name)
    {
        if (KspCorpus.InstallRoot is not { } root || SurfaceObjectSource.Open(root) is not { } source)
            return null;
        var record = source.Records.First(r => r.Name == name);
        var frame = SurfaceSites.FrameOf(record, 600000, null)!;
        var result = source.Extract(record);
        var world = new FacilityCollisionWorld();
        new FacilityCollisionWorldBuilder(world, frame, skipInactive: true).AddFacility(
            name, 0, result.RootNode!, (0f, 0f, 0f), SceneQuaternion.Identity, record.LocalScale);
        return (world, frame, record, source);
    }

    [InstallFact]
    public void IslandStrip_ColliderIsTheDeckPlane_ForTheFirstEightyMetres_ThenTheTerrainCarriesOn()
    {
        if (Build("IslandAirfield") is not { } built)
            return;
        var (world, frame, _, _) = built;
        var down = new Vec3(-frame.Up.X, -frame.Up.Y, -frame.Up.Z);
        // From the spawn point (-277, -66.2) east-ward along the marker's x axis (-0.98, 0, 0.20).
        double? edge = null;
        for (var d = 0.0; d <= 380.0; d += 5.0)
        {
            var from = frame.LocalToBodyFixed((-277.0 - 0.98 * d, 60.0, -66.2 + 0.20 * d));
            Assert.True(world.TryRaycast(new Vec3(from.X, from.Y, from.Z), down, 200.0, out var hit), $"nothing under the strip at {d} m");
            var height = 60.0 - hit.Distance;
            if (d % 50 == 0) _out.WriteLine($"  east-ward {d} m: {height:F2}");
            if (edge is null && System.Math.Abs(height - SurfaceSites.IslandDeckLocalHeightMetres) > 0.7)
            {
                // The structures' own collider can stand a little proud of the deck (18.52 m at 70 m); a drop is what ends it.
                if (height < SurfaceSites.IslandDeckLocalHeightMetres - 0.7)
                    edge = d;
                else
                    continue;
            }
            if (edge is null)
                Assert.InRange(height, 17.8, 18.6);
        }
        _out.WriteLine($"the collider's flat part ends {edge} m from the spawn point");
        Assert.NotNull(edge);
        Assert.InRange(edge.Value, 60.0, 120.0);
    }

    [InstallFact]
    public void IslandStrip_ColliderAlsoHasTheDeckPlaneWestward()
    {
        if (Build("IslandAirfield") is not { } built)
            return;
        var (world, frame, _, _) = built;
        var down = new Vec3(-frame.Up.X, -frame.Up.Y, -frame.Up.Z);
        // From the spawn point the other way, along the marker's -x axis (0.98, 0, -0.20): where the deck's flat top has 850 m before it ends (x 573).
        var flatTo = 0.0;
        for (var d = 0.0; d <= 800.0; d += 5.0)
        {
            var from = frame.LocalToBodyFixed((-277.0 + 0.98 * d, 60.0, -66.2 - 0.20 * d));
            if (!world.TryRaycast(new Vec3(from.X, from.Y, from.Z), down, 200.0, out var hit))
                break;
            if (System.Math.Abs(60.0 - hit.Distance - SurfaceSites.IslandDeckLocalHeightMetres) > 0.7)
                continue;
            flatTo = d;
        }
        _out.WriteLine($"the collider has the deck plane (within 0.7 m) up to {flatTo} m westward");
        Assert.True(flatTo > 0);
    }

    [InstallFact]
    public void MobilePad_HasNoAuthoredDeckUnderTheSpawnMarker()
    {
        if (Build("Cove_Launch_Site") is not { } built)
            return;
        var (world, frame, _, _) = built;
        // The install's own colliders do not cover the deck; SurfaceSites gives it one. Here: only the authored world, no deck yet.
        var down = new Vec3(-frame.Up.X, -frame.Up.Y, -frame.Up.Z);
        var from = frame.LocalToBodyFixed((-0.04, 30.0, -4.0));
        var hasAuthored = world.TryRaycast(new Vec3(from.X, from.Y, from.Z), down, 100.0, out var hit);
        _out.WriteLine(hasAuthored ? $"authored surface under the marker at {30.0 - hit.Distance:F3} ({world.Shapes[hit.ShapeIndex].Name})" : "no authored surface under the marker");
        Assert.False(hasAuthored, "if the install ever authors the deck, SurfaceSites.MobilePadDeckCentreLocal is not needed");
    }
}
