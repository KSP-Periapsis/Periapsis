// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;
using System.IO;
using Periapsis.Mod.AlarmClock;
using System.Linq;
using Periapsis.Data.Parts;
using Periapsis.Sim.Config;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Presentation;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 1582: the tracking station's "clear all debris": which vessels it takes and that it goes through the Terminate remover.</summary>
public sealed class TrackingClearDebrisTests
{
    private const int Home = 2;

    private static readonly string CommandPartsText = TrackingClearDebrisPartsText();

    private static string TrackingClearDebrisPartsText() =>
        GimbalEndToEndTests.GimballedPartsText.Replace("title = Test Pod", "title = Test Pod\nMODULE\n{\n    name = ModuleCommand\n}");

    private sealed class Rig
    {
        public DemoFreePlaySession S = null!;
        public string Craft = "";
        public PartCatalogue Catalogue = null!;
        public IReadOnlyDictionary<string, double> Densities = null!;

        public int Orbiting(string name, string? type)
        {
            var index = S.TryAddOrbitalVessel(Craft, Catalogue, Densities, Home, 200_000, 20);
            Assert.True(index > 0);
            S.World.RenameVessel(index, name);
            if (type is not null)
                S.World.SetVesselType(index, type);
            return index;
        }
    }

    private static Rig Create(string partsText)
    {
        var catalogue = PartCatalogue.FromText(partsText);
        var densities = CraftResourceBuilder.DensityMap(ResourceDefinitionConfig.ParseAll(TestCraftHelper.TestResourcesText));
        var dir = Path.Combine(TestTemp.Root, "periapsis-1582-" + System.Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var craftPath = Path.Combine(dir, "gimbal-test.craft");
        File.WriteAllText(craftPath, GimbalEndToEndTests.GimballedCraftText);
        var session = DemoFreePlaySession.Create(
            bodyId: Home, altitudeAboveSurface: 0, bodiesConfigText: TrackingStation334Tests.RotatingBodyText, spawnOnPad: true, elevationSampler: null,
            externalCraftPath: craftPath, externalPartCatalogue: catalogue, externalResourceDensities: densities,
            physicsConfig: DragCubeSamplerTests.Fixture());
        return new Rig { S = session, Craft = craftPath, Catalogue = catalogue, Densities = densities };
    }

    [Fact]
    public void Only_crewless_debris_is_selected_and_removed_the_rest_stays()
    {
        var rig = Create(GimbalEndToEndTests.GimballedPartsText);
        var first = rig.Orbiting("piece-a", "Debris");
        var crewed = rig.Orbiting("piece-b", "Debris");
        var ship = rig.Orbiting("kept-ship", "Ship");
        var last = rig.Orbiting("piece-c", "Debris");
        var jeb = rig.S.World.Roster.Members[0].Name;
        rig.S.World.SetCrew(crewed, new Dictionary<string, IReadOnlyList<string>> { ["p"] = new[] { jeb } });
        rig.S.World.Roster.SetStatus(jeb, Periapsis.Sim.Crew.CrewStatus.Assigned);
        var before = rig.S.World.Vessels.Count;

        Assert.Equal(new[] { first, last }, rig.S.DebrisToClear().ToArray());
        Assert.Equal(2, rig.S.ClearDebris());

        Assert.Equal(before - 2, rig.S.World.Vessels.Count);
        var names = rig.S.World.Vessels.Select(v => v.Vessel.Name).ToList();
        Assert.DoesNotContain("piece-a", names);
        Assert.DoesNotContain("piece-c", names);
        Assert.Contains("piece-b", names);
        Assert.Contains("kept-ship", names);
        Assert.Equal(2, rig.S.RemovalCount);
        Assert.Empty(rig.S.DebrisToClear()); // a second press finds nothing: the crewed one stays
        Assert.Equal(0, rig.S.ClearDebris());
        Assert.Contains("piece-b", rig.S.World.Vessels.Select(v => v.Vessel.Name));
        Assert.True(ship > 0);
    }

    [Fact]
    public void A_debris_vessel_with_a_command_part_is_kept()
    {
        var rig = Create(CommandPartsText);
        rig.Orbiting("typed-debris-with-pod", "Debris");
        Assert.Empty(rig.S.DebrisToClear());
        Assert.Equal(0, rig.S.ClearDebris());
    }

    [Fact]
    public void An_alarm_on_a_cleared_vessel_reads_it_as_gone()
    {
        var rig = Create(GimbalEndToEndTests.GimballedPartsText);
        var piece = rig.Orbiting("piece-d", "Debris");
        var alarm = rig.S.AddManualAlarm("look at it", 600, piece);
        Assert.Equal(piece, rig.S.AlarmVesselIndex(alarm));
        Assert.Equal(1, rig.S.ClearDebris());
        Assert.Equal(-1, rig.S.AlarmVesselIndex(alarm));
    }
}
