// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Scene;
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Frames;
using Periapsis.Sim.Math;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Presentation;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 220: paving is solid, grass is the drawn terrain 1 m lower; the rule that picks between them.</summary>
public class SitePavingRadiusTests
{
    private const int BodyId = 5;
    private const double R = 600000.0;

    private static (BodyRecord Body, BodyElevationSampler Sampler) World()
    {
        var map = new SceneMapAssetData("kerbin_height_new", "kerbin_height_new", 16, 8, 1, new byte[16 * 8]);
        var sampler = BodyElevationSampler.BuildFromBindings(new[] { new HeightBinding(map, 1000.0, 0.0) });
        sampler.AddSiteFlatten(new BodyElevationSampler.SiteFlatten(BodyId, 0, 0, R, 2500, 5000, RenderDropMetres: 1.0));
        return (new BodyRecord(BodyId, 3.5e12, 1e12, null, EquatorialRadius: R), sampler);
    }

    private static double Levelled(BodyRecord b, BodyElevationSampler s, double d) => SurfaceQuery.GroundRadius(b, s, d / R, 0);

    [Fact]
    public void DrawnTerrainIsOneMetreUnderTheLevelledPlaneInsideTheSite()
    {
        var (b, s) = World();
        Assert.InRange(Levelled(b, s, 1000) - SurfaceQuery.ContactRadius(b, s, 1000 / R, 0), 0.5, 1.0);
        Assert.True(s.SiteInfluence(BodyId, 1000 / R, 0) > 0);
    }

    [Fact]
    public void NoReportInsideSite_PavingIsTheLevelledPlane()
    {
        var (b, s) = World();
        var lev = Levelled(b, s, 1000);
        Assert.Equal(lev, DemoFreePlaySession.ResolvePavingRadius(false, 0, true, () => lev));
    }

    [Fact]
    public void CurrentReportWithGroundHit_PavingIsThatHit()
    {
        var (b, s) = World();
        var hit = Levelled(b, s, 1000);
        Assert.Equal(hit, DemoFreePlaySession.ResolvePavingRadius(true, hit, true, () => throw new InvalidOperationException()));
    }

    [Fact]
    public void CurrentReportAllNull_PavingIsNoneSoTerrainIsTheDrawnGrass()
    {
        Assert.Equal(0.0, DemoFreePlaySession.ResolvePavingRadius(true, 0, true, () => throw new InvalidOperationException()));
    }

    [Fact]
    public void AgedReportInsideSite_PavingIsLevelledAgain_AndOutsideSiteNone()
    {
        var (b, s) = World();
        var lev = Levelled(b, s, 1000);
        Assert.Equal(lev, DemoFreePlaySession.ResolvePavingRadius(false, 0, true, () => lev));
        Assert.Equal(0.0, DemoFreePlaySession.ResolvePavingRadius(false, 0, false, () => lev));
    }

    [Fact]
    public void LevelledTerrainProbeStandsOnThePlaneAndDefaultProbeOnTheGrass()
    {
        var (b, s) = World();
        var p = BodyFixedFrame.FromElevationSpherical(1000 / R, 0, R + 50);
        var dir = (-p).Normalized;
        Assert.True(new TerrainGroundProbe(b, s, levelled: true).TryCast(p, dir, 100, out var plane));
        Assert.True(new TerrainGroundProbe(b, s).TryCast(p, dir, 100, out var grass));
        Assert.InRange(grass.Distance - plane.Distance, 0.5, 1.0);
        Assert.Equal(Levelled(b, s, 1000), plane.Point.Magnitude, 2);
    }
}
