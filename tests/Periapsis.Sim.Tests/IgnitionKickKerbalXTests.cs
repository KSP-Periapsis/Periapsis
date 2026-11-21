// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.IO;
using System.Linq;
using Periapsis.Data.Parts;
using Periapsis.Data.Physics;
using Periapsis.Data.Scene;
using Periapsis.Sim.Config;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Resources;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 1896 (ported from 1890): the stock Kerbal X, coasting at 80 km with only its centre stage-3 engine left, lit at full throttle with
/// no attitude command. Lighting the engine must not kick the body rate (the plan 1888 ascent saw a rate jump at
/// ignition with MechJeb in the loop; this is the same engine with no mod and no command). No install is read but the
/// stock parts, so the test is install-backed.
/// </summary>
[Trait("Tier", "Install")]
public class IgnitionKickKerbalXTests
{
    private static DemoFreePlaySession Session(double altitude)
    {
        var root = Periapsis.Data.Tests.KspCorpus.InstallRootRequired;
        var dir = Path.Combine(TestTemp.Root, "periapsis-ignition-kx-" + System.Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var craftPath = Path.Combine(dir, "Kerbal X.craft");
        File.Copy(Path.Combine(root, "Ships", "VAB", "Kerbal X.craft"), craftPath);
        var gameData = Path.Combine(root, "GameData");
        var (catalogue, _) = InstallCache.PartCatalogueFrom(gameData);
        return DemoFreePlaySession.Create(
            bodyId: StockBodyConfigGenerator.GetBodyId("Kerbin"),
            altitudeAboveSurface: altitude,
            bodiesConfigText: InstallCache.StockBodiesText(Path.Combine(root, "KSP_x64_Data")),
            externalCraftPath: craftPath,
            externalPartCatalogue: catalogue,
            externalResourceDensities: ResourceDefinitionConfig.DensitiesKgPerUnitFromDirectory(gameData),
            physicsConfig: PhysicsConfig.ParseFile(Path.Combine(root, "Physics.cfg")),
            dragCubes: DragCubeSet.ParseFile(Path.Combine(root, "PartDatabase.cfg")));
    }

    [InstallFact]
    public void Lighting_the_centre_engine_of_the_stock_Kerbal_X_in_a_coast_does_not_kick_the_body_rate()
    {
        var s = Session(80_000);
        s.StabilityAssistEnabled = false;
        const double dt = 1.0 / 30.0;

        // Drop the lower stages with the staging key (each press is followed by a coast so the decouplers act) until
        // only the centre stage-3 engine is firing when the throttle is raised for one tick.
        var alone = false;
        for (var k = 0; k < 6 && !alone; k++)
        {
            s.SetControls(s.CurrentControls with { StageRequested = true, Throttle = 0 });
            s.Step(dt);
            s.SetControls(s.CurrentControls with { StageRequested = false, Throttle = 0 });
            for (var i = 0; i < 10; i++)
                s.Step(dt);
            // Light for one tick to see which engines fire, then put the throttle back to zero.
            s.SetControls(s.CurrentControls with { Throttle = 1.0 });
            s.Step(dt);
            alone = s.BurningEnginePartIds.Count == 1
                    && s.BurningEnginePartIds.All(id => id.StartsWith("liquidEngine1-2", System.StringComparison.Ordinal));
            s.SetControls(s.CurrentControls with { Throttle = 0 });
        }
        Assert.True(alone, "staging never left the centre stage-3 engine as the only one firing");

        for (var i = 0; i < 30; i++)
            s.Step(dt);
        var before = s.AngularVelocity;
        s.SetControls(s.CurrentControls with { Throttle = 1.0 });
        s.Step(dt);
        var kick = (s.AngularVelocity - before).Magnitude;
        Assert.True(kick < 0.02, $"lighting the centre engine changed the body rate by {kick:F5} rad/s in one tick");

        for (var i = 0; i < 10; i++)
            s.Step(dt);
        var total = (s.AngularVelocity - before).Magnitude;
        Assert.True(total < 0.02, $"the centre engine turned the body by {total:F5} rad/s over 11 ticks with no command");
    }
}
