// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.IO;
using System.Linq;
using Periapsis.Data.Parts;
using Xunit;

namespace Periapsis.Data.Tests;

/// <summary>Plan 195 M2: the converter reader against the install's real parts, with the M1 table's literal rates.</summary>
[Trait("Tier", "Install")]
public class ResourceConverterData195Tests
{
    [InstallFact]
    public void The_two_fuel_cells_read_with_the_table_rates_and_the_ore_processors_are_out_of_scope()
    {
        var root = KspCorpus.InstallRootRequired;
        var gameData = Path.Combine(root, "GameData");
        Assert.True(Directory.Exists(gameData), "missing in the install: " + gameData);

        var (catalogue, _) = InstallCache.PartCatalogueFrom(gameData);
        var byName = ResourceConverterData.BuildByPartName(catalogue.Parts);

        Assert.Equal(2, byName.Count); // 4 parts carry the module; ISRU and MiniISRU generate heat
        Assert.False(byName.ContainsKey("ISRU"));
        Assert.False(byName.ContainsKey("MiniISRU"));

        void Check(string part, double lf, double ox, double ec)
        {
            var entry = Assert.Single(byName[part]);
            Assert.Equal(0.95, entry.FillAmount, 9);
            Assert.Equal(lf, entry.Inputs.Single(i => i.ResourceName == "LiquidFuel").Ratio, 9);
            Assert.Equal(ox, entry.Inputs.Single(i => i.ResourceName == "Oxidizer").Ratio, 9);
            Assert.Equal(2, entry.Inputs.Count);
            Assert.All(entry.Inputs, i => Assert.Equal("STAGE_PRIORITY_FLOW", i.FlowModeToken));
            var output = Assert.Single(entry.Outputs);
            Assert.Equal("ElectricCharge", output.ResourceName);
            Assert.Equal(ec, output.Ratio, 9);
            Assert.False(output.DumpExcess);
        }
        Check("FuelCell", 0.0016875, 0.0020625, 1.5);
        Check("FuelCellArray", 0.02025, 0.02475, 18.0);
    }
}
