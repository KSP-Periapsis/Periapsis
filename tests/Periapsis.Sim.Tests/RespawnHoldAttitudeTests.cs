// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Presentation;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 273: a craft launched from the space-centre hub into a session that already flew another craft must not inherit that flight's stability-assist
/// hold. The hold is an attitude in the old craft's frame; left in place it turns the new craft toward it (found as an Aeris launched on the runway after
/// a Kerbal X pad flight yawing 13 degrees off the runway in four seconds). <see cref="DemoFreePlaySession.SetPrimaryAttitude"/> already says the same
/// for a placed craft; the respawn path now does it too.
/// </summary>
public class RespawnHoldAttitudeTests
{
    [Fact]
    public void RespawnDropsTheStabilityHoldOfTheCraftBefore()
    {
        var catalogue = PartCatalogue.FromText(TestCraftHelper.TestPartsText);
        var densities = CraftResourceBuilder.DensityMap(
            Periapsis.Sim.Config.ResourceDefinitionConfig.ParseAll(TestCraftHelper.TestResourcesText));
        var dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "periapsis-respawnhold-" + System.Guid.NewGuid().ToString("N"));
        System.IO.Directory.CreateDirectory(dir);
        var craftPath = System.IO.Path.Combine(dir, "test-craft.craft");
        System.IO.File.WriteAllText(craftPath, TestCraftHelper.TestCraftText);

        // A coasting craft in orbit with assist on holds its attitude (the fixture of the coasting-hold tests).
        var session = DemoFreePlaySession.Create(
            bodyId: 2,
            altitudeAboveSurface: 200_000,
            bodiesConfigText: TestCraftHelper.TestBodiesText,
            spawnOnPad: false,
            elevationSampler: null,
            externalCraftPath: craftPath,
            externalPartCatalogue: catalogue,
            externalResourceDensities: densities,
            physicsConfig: DemoFreePlayRotationTests.MinimalPhysics());
        session.StabilityAssistEnabled = true;
        session.SasRuleEnforced = false;
        for (var i = 0; i < 5; i++)
            session.Step(0.05);
        // The precondition: the first flight left a hold behind.
        Assert.NotNull(session.HoldAttitude);

        Assert.True(session.TrySpawnCraftOnPad(craftPath, catalogue, densities));

        Assert.Null(session.HoldAttitude);
    }
}
