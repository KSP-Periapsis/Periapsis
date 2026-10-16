// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;
using Periapsis.Sim.Config;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Frames;
using Periapsis.Sim.Math;
using Periapsis.Sim.Presentation;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 286: a craft spawned on a surface point away from the pad (the runway) must stand at that point in the very first
/// frame, not only after the first step. The spawn used to leave the world's record of the vessel at the body-fixed numbers read as
/// inertial ones, so on a spinning body and a start time other than zero the first frames drew the craft a whole spin angle away
/// from where the first step put it (the Godot runway camera hung upside down, calibrated from that frame).
/// </summary>
public sealed class SurfaceSpawnFrame286Tests : IDisposable
{
    private const string SpinningBody = """
        BODY
        {
            id = 2
            name = Earth
            mu = 3.5316e12
            radius = 600000
            soi = 84159286
            parent = 0
            rotPeriod = 21600
        }
        """;

    private const double StartUt = 11700.7;
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "periapsis-286-" + Guid.NewGuid().ToString("N"));
    private readonly string _craft;
    private readonly PartCatalogue _catalogue = PartCatalogue.FromText(TestCraftHelper.TestPartsText);
    private readonly IReadOnlyDictionary<string, double> _densities =
        CraftResourceBuilder.DensityMap(ResourceDefinitionConfig.ParseAll(TestCraftHelper.TestResourcesText));

    public SurfaceSpawnFrame286Tests()
    {
        Directory.CreateDirectory(_dir);
        _craft = Path.Combine(_dir, "test-craft.craft");
        File.WriteAllText(_craft, TestCraftHelper.TestCraftText);
    }

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private DemoFreePlaySession CreateAt(Vec3? surface, Vec3? nose) =>
        DemoFreePlaySession.Create(
            bodyId: 2,
            bodiesConfigText: SpinningBody,
            spawnOnPad: true,
            externalCraftPath: _craft,
            externalPartCatalogue: _catalogue,
            externalResourceDensities: _densities,
            surfaceSpawnBodyFixed: surface,
            surfaceSpawnNoseBodyFixed: nose,
            startUniversalTime: StartUt);

    /// <summary>The longitude the vessel record gives, minus the one the live physics gives, in the body-fixed frame (degrees).</summary>
    private static double RecordVersusPhysicsDegrees(DemoFreePlaySession s)
    {
        // The world's own record of the vessel (what a rendered frame draws), not the live physics state.
        var phys = s.PrimaryPhysics!.Value;
        var body = s.World.Bodies.First(b => b.Id == phys.DominantBodyId);
        var record = s.World.Vessels[DemoFreePlaySession.PrimaryVesselIndex].Vessel.RelativeState(body.Mu);
        var theta = body.RotationAngleAt(s.UniversalTime);
        var fromRecord = BodyFixedFrame.FromInertial(record.Position, theta);
        var fromPhysics = BodyFixedFrame.FromInertial(phys.Position, theta);
        var cos = Vec3.Dot(fromRecord.Normalized, fromPhysics.Normalized);
        return System.Math.Acos(System.Math.Clamp(cos, -1.0, 1.0)) * 180.0 / System.Math.PI;
    }

    [Fact]
    public void Runway_spawn_record_stands_where_the_physics_does_before_any_step()
    {
        var reference = CreateAt(null, null);
        var body = reference.World.Bodies.First(b => b.Id == reference.PadBodyId);
        var spawn = DemoFreePlaySession.ResolveRunwayBodyFixedPosition(body, null);
        var nose = DemoFreePlaySession.ResolveRunwayNoseBodyFixed(spawn);

        var runway = CreateAt(spawn, nose);

        Assert.True(RecordVersusPhysicsDegrees(runway) < 0.01, $"the vessel record is {RecordVersusPhysicsDegrees(runway):F2} deg from the live state");
    }

    [Fact]
    public void Runway_respawn_in_a_live_session_stands_where_the_physics_does_before_any_step()
    {
        var live = CreateAt(null, null);
        for (var i = 0; i < 10; i++)
            live.Step(0.02);

        var result = live.TrySpawnCraftAtSite(_craft, _catalogue, _densities, SpawnSite.Runway);

        Assert.True(result.Spawned);
        Assert.Equal(SpawnSite.Runway, result.Site);
        Assert.True(RecordVersusPhysicsDegrees(live) < 0.01, $"the vessel record is {RecordVersusPhysicsDegrees(live):F2} deg from the live state");
    }

    [Fact]
    public void Pad_spawn_record_agrees_too()
    {
        var pad = CreateAt(null, null);

        Assert.True(RecordVersusPhysicsDegrees(pad) < 0.01);
    }
}
