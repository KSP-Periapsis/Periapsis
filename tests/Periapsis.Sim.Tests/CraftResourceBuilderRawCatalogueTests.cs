// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.IO;
using Periapsis.Data.Craft;
using Periapsis.Data.Parts;
using Periapsis.Sim.Craft;
using Xunit;
using Xunit.Abstractions;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 053: <see cref="CraftResourceBuilder.BuildInventory"/> on the <b>raw</b> (tonnes) install
/// catalogue. Before 053 this path summed dry tonnes with fuel kg: 1.465 + 1,040 = 1,041.5 "kg".
/// </summary>
[Trait("Tier", "Install")]
public class CraftResourceBuilderRawCatalogueTests
{
    private readonly ITestOutputHelper _out;
    public CraftResourceBuilderRawCatalogueTests(ITestOutputHelper o) => _out = o;

    private const string Craft = """
        ship = Mass units check
        PART
        {
            part = mk1pod.v2_1
            pos = 0,0,0
            rot = 0,0,0,1
        }
        PART
        {
            part = Decoupler.1_2
            pos = 0,-1,0
            rot = 0,0,0,1
        }
        PART
        {
            part = fuelTankSmall_3
            pos = 0,-2,0
            rot = 0,0,0,1
        }
        PART
        {
            part = liquidEngine3.v2_4
            pos = 0,-3,0
            rot = 0,0,0,1
        }
        """;

    [InstallFact]
    public void Raw_catalogue_gives_kg_dry_fuel_and_total()
    {
        var root = Periapsis.Data.Tests.KspCorpus.InstallRoot;
        if (root == null) { _out.WriteLine("no install"); return; }

        var gameData = Path.Combine(root, "GameData");
        var (catalogue, _) = InstallCache.PartCatalogueFrom(Path.Combine(gameData, "Squad", "Parts"));
        var densities = Periapsis.Sim.Config.ResourceDefinitionConfig.DensitiesKgPerUnitFromDirectory(gameData);

        var built = CraftResourceBuilder.BuildInventory(CraftDocument.Parse(Craft), catalogue, densities);
        _out.WriteLine($"dry={built.DryMassKg} prop={built.PropellantMassKg} wet={built.WetMassKg}");

        // By hand from the config values: pod 0.8 t + decoupler 0.04 t + small tank 0.125 t
        // + engine 0.5 t = 1.465 t = 1,465 kg dry. Small tank (catalogue RESOURCE fallback):
        // 90 LF + 110 Ox at 0.005 t/unit = 5 kg/unit -> 1,000 kg; the pod's 10 MonoPropellant at
        // 0.004 t/unit = 4 kg/unit -> 40 kg; electric charge is massless. Fuel 1,040 kg.
        Assert.Equal(1465.0, built.DryMassKg, precision: 6);
        Assert.Equal(1040.0, built.PropellantMassKg, precision: 6);
        Assert.Equal(2505.0, built.WetMassKg, precision: 6);
    }
}
