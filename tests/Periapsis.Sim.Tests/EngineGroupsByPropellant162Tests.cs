// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Periapsis.Sim.Resources;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 162: engines that burn different propellants never share a thruster group, so a solid motor bolted to a
/// liquid tank is not merged into the liquid engine's group (it used to inherit the liquid mix and keep adding thrust
/// from the tank's liquid propellant after its own solid fuel was gone).
/// </summary>
public class EngineGroupsByPropellant162Tests
{
    private const string Catalogue = """
        PART
        {
            name = liquidEng
            category = Engine
            mass = 0.5
            MODULE
            {
                name = ModuleEngines
                maxThrust = 60
                atmosphereCurve
                {
                    key = 0 345
                    key = 1 85
                }
                PROPELLANT
                {
                    name = LiquidFuel
                    ratio = 0.9
                }
                PROPELLANT
                {
                    name = Oxidizer
                    ratio = 1.1
                }
            }
        }
        PART
        {
            name = solidMotor
            category = Engine
            mass = 0.1
            MODULE
            {
                name = ModuleEngines
                maxThrust = 18
                atmosphereCurve
                {
                    key = 0 200
                    key = 1 100
                }
                PROPELLANT
                {
                    name = SolidFuel
                    ratio = 1.0
                }
            }
        }
        """;

    private static readonly HashSet<string> Decouplers = new(StringComparer.Ordinal);
    private static readonly ResourceDefinition Lf = ResourceDefinition.Create("LiquidFuel", 5.0);
    private static readonly ResourceDefinition Ox = ResourceDefinition.Create("Oxidizer", 5.0);
    private static readonly ResourceDefinition Sf = ResourceDefinition.Create("SolidFuel", 7.5);

    private static readonly Dictionary<string, double> Densities = new()
    {
        ["LiquidFuel"] = 5.0, ["Oxidizer"] = 5.0, ["SolidFuel"] = 7.5,
    };

    private static CraftAssemblyPart P(string id, string name, string? parent) =>
        new(id, name, new Pose(Vec3.Zero, Quat.Identity), 1.0, null, ParentInstanceId: parent);

    // One feed section: tank -> liquid engine + four solid motors (no decoupler between).
    private static List<CraftAssemblyPart> Stack()
    {
        var parts = new List<CraftAssemblyPart> { P("tank", "tank", null), P("liq", "liquidEng", "tank") };
        for (var i = 1; i <= 4; i++)
            parts.Add(P("sep" + i, "solidMotor", "tank"));
        return parts;
    }

    private static ResourceInventory Inventory(double solid) => new(1000, new[]
    {
        ResourceTank.Create(Lf, 100, 100, 0, ownerPartInstanceId: "tank"),
        ResourceTank.Create(Ox, 100, 100, 0, ownerPartInstanceId: "tank"),
        ResourceTank.Create(Sf, solid, 32, 0, ownerPartInstanceId: "tank"),
    });

    private static IReadOnlyList<ActiveEngines.ThrusterGroup> Groups(
        List<CraftAssemblyPart> parts, ResourceInventory inv, params string[] engines) =>
        ActiveEngines.BuildThrusterGroups(
            parts, new HashSet<string>(engines, StringComparer.Ordinal),
            PartCatalogue.FromText(Catalogue).ByName, Decouplers, inv, Densities);

    [Fact]
    public void Liquid_and_solid_engines_in_one_feed_section_form_two_groups()
    {
        var parts = Stack();
        var groups = Groups(parts, Inventory(32), "liq", "sep1", "sep2", "sep3", "sep4");

        Assert.Equal(2, groups.Count);
        var solid = groups.Single(g => g.EnginePartIndices.Count == 4);
        var liquid = groups.Single(g => g.EnginePartIndices.Count == 1);
        Assert.Equal("liq", parts[liquid.EnginePartIndices[0]].PartInstanceId);
        var solidMix = Assert.Single(solid.Thruster.PropellantMix);
        Assert.Equal("SolidFuel", solidMix.Name);
        Assert.Contains(liquid.Thruster.PropellantMix, e => e.Name == "LiquidFuel");
        Assert.DoesNotContain(liquid.Thruster.PropellantMix, e => e.Name == "SolidFuel");
        Assert.True(System.Math.Abs(liquid.Thruster.ThrustForceNewtons - 60_000) < 1.0);
    }

    [Fact]
    public void After_the_solid_fuel_is_gone_only_the_liquid_group_is_live()
    {
        var parts = Stack();
        var inv = Inventory(0);
        var groups = Groups(parts, inv, "liq", "sep1", "sep2", "sep3", "sep4");

        var live = ActiveEngines.LiveGroups(groups, inv);

        var only = Assert.Single(live);
        Assert.Single(only.EnginePartIndices);
        Assert.True(System.Math.Abs(only.Thruster.ThrustForceNewtons - 60_000) < 1.0);
    }

    [Fact]
    public void Engines_of_one_kind_in_one_section_still_share_one_group()
    {
        var parts = Stack();
        var solids = Groups(parts, Inventory(32), "sep1", "sep2", "sep3", "sep4");
        var liquids = Groups(parts, Inventory(32), "liq");

        Assert.Equal(4, Assert.Single(solids).EnginePartIndices.Count);
        Assert.Single(liquids);
    }
}
