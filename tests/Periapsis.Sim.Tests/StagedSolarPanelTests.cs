// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.IO;
using System.Linq;
using Periapsis.Data.Parts;
using Periapsis.Sim.Config;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Resources;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>A deployable solar panel the player put alone in a stage keeps its stage row in flight, and pressing the stage deploys it.</summary>
public class StagedSolarPanelTests
{
    private const int P = DemoFreePlaySession.PrimaryVesselIndex;

    private const string PartsText = """
        PART { name = a.probe
            title = Probe
            category = Pods
            mass = 0.05
            MODULE { name = ModuleCommand
                minimumCrew = 0 }
            RESOURCE { name = ElectricCharge
                amount = 100
                maxAmount = 100
                flowMode = ALL_VESSEL }
        }
        PART { name = a.panel
            title = Panel
            category = Electrical
            mass = 0.02
            MODULE { name = ModuleDeployableSolarPanel
                animationName = deploy
                retractable = true
                chargeRate = 1.0 }
        }
        """;

    private const string CraftText =
        "ship = Panel stage\nversion = periapsis-test\ntype = VAB\n"
        + "\nPART\n{\npart = a.probe_1\npos = 0,0,0\nrot = 0,0,0,1\nlink = a.panel_2\nistg = -1\n}\n"
        + "\nPART\n{\npart = a.panel_2\npos = 0,0,0.5\nrot = 0,0,0,1\nlink = a.probe_1\nistg = 0\n}\n";

    [Fact]
    public void A_panel_only_stage_is_listed_and_pressing_it_deploys_the_panel()
    {
        var catalogue = PartCatalogue.FromText(PartsText);
        var densities = CraftResourceBuilder.DensityMap(ResourceDefinitionConfig.ParseAll("RESOURCE_DEFINITION { name = ElectricCharge\n density = 0 }"));
        var dir = Path.Combine(Path.GetTempPath(), "periapsis-1436-" + System.Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var craftPath = Path.Combine(dir, "panel.craft");
            File.WriteAllText(craftPath, CraftText);
            var s = DemoFreePlaySession.Create(
                bodyId: 2, altitudeAboveSurface: 200_000, bodiesConfigText: TestCraftHelper.TestBodiesText, spawnOnPad: false, elevationSampler: null,
                externalCraftPath: craftPath, externalPartCatalogue: catalogue, externalResourceDensities: densities,
                physicsConfig: DemoFreePlayRotationTests.MinimalPhysics());
            s.Step(0.02);

            var rows = s.BuildFlightHudSnapshot()!.Value.StageStack!;
            var row = Assert.Single(rows);
            Assert.Equal(0, row.Stage);
            Assert.True(row.IsNextStageToFire);
            Assert.Equal(1, Assert.Single(row.IconGroups).Count);
            Assert.Equal(DeployPhase.Retracted, s.DeployStateOf(s.World.Vessels[P], "a.panel_2").Phase);

            s.SetControls(s.CurrentControls with { StageRequested = true });
            s.Step(0.02);
            Assert.NotEqual(DeployPhase.Retracted, s.DeployStateOf(s.World.Vessels[P], "a.panel_2").Phase);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }
}
