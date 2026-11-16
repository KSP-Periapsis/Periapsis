// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.IO;
using System.Linq;
using Periapsis.Data.Parts;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Presentation;
using Xunit;
using Xunit.Abstractions;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 1732: the stock rover <c>Crater Crawler</c> (install <c>Ships/SPH</c>). Its steerable wheels ahead of the centre of mass steer one way and
/// those behind it the other (the part config's <c>autoSteeringAdjust</c>), and a steering setting on one wheel of a symmetry pair reaches its
/// counterpart. Install-backed: the tests report nothing and pass without an install.
/// </summary>
[Trait("Tier", "Install")]
public class RearWheelSteerTests
{
    private readonly ITestOutputHelper _out;
    public RearWheelSteerTests(ITestOutputHelper o) => _out = o;

    private const int P = DemoFreePlaySession.PrimaryVesselIndex;

    private static DemoFreePlaySession? CraterCrawler(ITestOutputHelper output)
    {
        var root = Periapsis.Data.Tests.KspCorpus.InstallRoot;
        if (root == null) { output.WriteLine("no install"); return null; }
        var craftPath = Path.Combine(root, "Ships", "SPH", "Crater Crawler.craft");
        var partDatabase = Path.Combine(root, "PartDatabase.cfg");
        var physicsCfg = Path.Combine(root, "Physics.cfg");
        if (!File.Exists(craftPath) || !File.Exists(partDatabase) || !File.Exists(physicsCfg))
        {
            output.WriteLine("no Crater Crawler, PartDatabase or Physics.cfg");
            return null;
        }
        var dataDir = Path.Combine(root, "KSP_x64_Data");
        var gameData = Path.Combine(root, "GameData");
        var (catalogue, _) = InstallCache.PartCatalogueFrom(gameData);
        var densities = Periapsis.Sim.Config.ResourceDefinitionConfig.DensitiesKgPerUnitFromDirectory(gameData);
        return DemoFreePlaySession.Create(
            bodyId: Periapsis.Data.Scene.StockBodyConfigGenerator.GetBodyId("Kerbin"),
            altitudeAboveSurface: DemoFreePlaySession.DefaultAltitudeMetres,
            bodiesConfigText: InstallCache.StockBodiesText(dataDir),
            spawnOnPad: true,
            elevationSampler: null,
            externalCraftPath: craftPath,
            externalPartCatalogue: catalogue,
            externalResourceDensities: densities,
            physicsConfig: Periapsis.Data.Physics.PhysicsConfig.ParseFile(physicsCfg),
            dragCubes: Periapsis.Data.Parts.DragCubeSet.ParseFile(partDatabase));
    }

    [Trait("Tier", "Install")]
    [InstallFact]
    public void Crater_Crawler_wheels_ahead_and_behind_the_centre_of_mass_steer_opposite_ways()
    {
        var session = CraterCrawler(_out);
        if (session is null)
            return;
        var ids = session.SteerableWheelIds(P);
        Assert.NotEmpty(ids);
        var ahead = 0;
        var behind = 0;
        foreach (var id in ids)
        {
            var sign = session.ResolvedWheelSteerSign(P, id);
            if (session.WheelFootAlongNose(P, id) >= session.WheelSteerReference(P))
            {
                Assert.Equal(1.0, sign);
                ahead++;
            }
            else
            {
                Assert.Equal(-1.0, sign);
                behind++;
            }
        }
        Assert.True(ahead > 0 && behind > 0, $"ahead {ahead}, behind {behind}");
    }

    [Trait("Tier", "Install")]
    [InstallFact]
    public void A_steering_setting_on_one_wheel_of_a_symmetry_pair_reaches_its_counterpart()
    {
        var session = CraterCrawler(_out);
        if (session is null)
            return;
        var parts = session.World.Vessels[P].AssemblyParts!;
        var wheel = session.SteerableWheelIds(P)[0];
        var group = parts.Single(p => p.PartInstanceId == wheel).SymmetryGroupId;
        Assert.NotNull(group);
        var counterparts = parts.Where(p => p.SymmetryGroupId == group && p.PartInstanceId != wheel).Select(p => p.PartInstanceId).ToList();
        Assert.NotEmpty(counterparts);
        var others = session.SteerableWheelIds(P).Where(id => id != wheel && !counterparts.Contains(id)).ToList();

        Assert.Null(session.ToggleWheelSteerDirection(P, wheel));
        Assert.True(session.WheelSteeringInverted(P, wheel));
        foreach (var id in counterparts)
            Assert.True(session.WheelSteeringInverted(P, id), $"counterpart {id} did not invert");
        foreach (var id in others)
            Assert.False(session.WheelSteeringInverted(P, id), $"wheel {id} outside the pair inverted");

        Assert.Null(session.ToggleWheelSteeringEnabled(P, wheel));
        Assert.False(session.WheelSteeringEnabled(P, wheel));
        foreach (var id in counterparts)
            Assert.False(session.WheelSteeringEnabled(P, id), $"counterpart {id} stayed enabled");
    }
}
