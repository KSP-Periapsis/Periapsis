// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Config;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Periapsis.Sim.Presentation;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 260: spawning at a named site from a live session. The runway position is checked against the other path that
/// produces one, the bootstrap's (<c>DemoFreePlaySession.Create</c> given the resolved runway point), so the two agree.
/// </summary>
public sealed class SiteSpawn260Tests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "periapsis-site-" + Guid.NewGuid().ToString("N"));
    private readonly string _craft;
    private readonly PartCatalogue _catalogue = PartCatalogue.FromText(TestCraftHelper.TestPartsText);
    private readonly IReadOnlyDictionary<string, double> _densities =
        CraftResourceBuilder.DensityMap(ResourceDefinitionConfig.ParseAll(TestCraftHelper.TestResourcesText));

    public SiteSpawn260Tests()
    {
        Directory.CreateDirectory(_dir);
        _craft = Path.Combine(_dir, "test-craft.craft");
        File.WriteAllText(_craft, TestCraftHelper.TestCraftText);
    }

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private DemoFreePlaySession Create(Vec3? surface = null, Vec3? nose = null) =>
        DemoFreePlaySession.Create(
            bodyId: 2,
            bodiesConfigText: TestCraftHelper.TestBodiesText,
            spawnOnPad: true,
            externalCraftPath: _craft,
            externalPartCatalogue: _catalogue,
            externalResourceDensities: _densities,
            surfaceSpawnBodyFixed: surface,
            surfaceSpawnNoseBodyFixed: nose);

    [Fact]
    public void Runway_spawn_lands_where_the_bootstrap_path_puts_it()
    {
        // Path 1: what the bootstrap does for a first runway launch - resolve the point, hand it to Create.
        var reference = Create();
        var body = reference.World.Bodies.First(b => b.Id == reference.PadBodyId);
        var spawn = DemoFreePlaySession.ResolveRunwayBodyFixedPosition(body, null);
        var nose = DemoFreePlaySession.ResolveRunwayNoseBodyFixed(spawn);
        var viaCreate = Create(spawn, nose);

        // Path 2: a live pad session respawned at the runway.
        var live = Create();
        var result = live.TrySpawnCraftAtSite(_craft, _catalogue, _densities, SpawnSite.Runway);

        Assert.True(result.Spawned);
        Assert.Equal(SpawnSite.Runway, result.Site);
        Assert.False(result.RunwayFellBack);
        Assert.Equal("Runway", live.PrimaryLaunchSite);
        var a = viaCreate.PrimaryPhysics!.Value.Position;
        var b = live.PrimaryPhysics!.Value.Position;
        Assert.True((a - b).Magnitude < 1e-6, $"runway positions differ by {(a - b).Magnitude} m");
        // And it is not the pad.
        Assert.True((b - reference.PadBodyFixedPosition).Magnitude > 100.0 || (b.Magnitude - reference.PadBodyFixedPosition.Magnitude) != 0);
        var qa = viaCreate.EffectiveAttitude;
        var qb = live.EffectiveAttitude;
        Assert.True(System.Math.Abs(qa.X * qb.X + qa.Y * qb.Y + qa.Z * qb.Z + qa.W * qb.W) > 1 - 1e-9);
    }

    [Fact]
    public void Pad_spawn_reports_the_pad()
    {
        var live = Create();
        Assert.False(live.TrySpawnCraftAtSite(_craft, _catalogue, _densities, SpawnSite.Pad).Spawned); // plan 796: the craft already on the pad refuses the launch
        Assert.Null(live.ClearLaunchSite(SpawnSite.Pad));

        var result = live.TrySpawnCraftAtSite(_craft, _catalogue, _densities, SpawnSite.Pad);

        Assert.True(result.Spawned);
        Assert.Equal(SpawnSite.Pad, result.Site);
        Assert.False(result.RunwayFellBack);
        Assert.Equal("Pad", live.PrimaryLaunchSite);
    }

    [Fact]
    public void Missing_craft_does_not_spawn()
    {
        var live = Create();

        var result = live.TrySpawnCraftAtSite(Path.Combine(_dir, "missing.craft"), _catalogue, _densities, SpawnSite.Runway);

        Assert.False(result.Spawned);
    }

    [Fact]
    public void Runway_needs_a_body_with_a_radius()
    {
        var noRadius = new BodyRecord(2, 1e14, 3.5316e12, null);
        var withRadius = new BodyRecord(2, 1e14, 3.5316e12, null, 600_000);

        Assert.False(DemoFreePlaySession.TryResolveRunwaySpawn(new[] { noRadius }, 2, null, out _, out _));
        Assert.False(DemoFreePlaySession.TryResolveRunwaySpawn(new[] { withRadius }, 99, null, out _, out _));
        Assert.True(DemoFreePlaySession.TryResolveRunwaySpawn(new[] { withRadius }, 2, null, out var spawn, out var nose));
        Assert.True(System.Math.Abs(nose.Magnitude - 1.0) < 1e-9);
        Assert.True(System.Math.Abs(Vec3.Dot(nose, spawn.Normalized)) < 1e-9, "the nose is level");
    }
}
