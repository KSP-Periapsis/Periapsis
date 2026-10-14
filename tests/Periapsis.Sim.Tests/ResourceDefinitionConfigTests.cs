// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Config;

namespace Periapsis.Sim.Tests;

public class ResourceDefinitionConfigTests
{
    [Fact]
    public void Parse_one_definition()
    {
        var text = """
            RESOURCE_DEFINITION
            {
            	name = TestPropellant
            	density = 0.005
            }
            """;

        var def = ResourceDefinitionConfig.Parse(text);
        Assert.Equal("TestPropellant", def.Name);
        // Config density is tonnes/unit; parsing converts to kg/unit (plan 053).
        Assert.Equal(5.0, def.DensityKgPerUnit, precision: 12);
    }

    [Fact]
    public void Parse_two_definitions()
    {
        var text = """
            RESOURCE_DEFINITION
            {
            	name = LF
            	density = 1.0
            }
            RESOURCE_DEFINITION
            {
            	name = Ox
            	density = 2.5
            }
            """;

        var all = ResourceDefinitionConfig.ParseAll(text);
        Assert.Equal(2, all.Count);
        Assert.Equal("LF", all[0].Name);
        Assert.Equal(1000.0, all[0].DensityKgPerUnit, precision: 12);
        Assert.Equal("Ox", all[1].Name);
        Assert.Equal(2500.0, all[1].DensityKgPerUnit, precision: 12);
    }

    [Fact]
    public void Rejects_missing_name()
    {
        var text = """
            RESOURCE_DEFINITION
            {
            	density = 0.1
            }
            """;

        Assert.Throws<InvalidOperationException>(() => ResourceDefinitionConfig.Parse(text));
    }

    [Fact]
    public void Ignores_unknown_pairs()
    {
        var text = """
            RESOURCE_DEFINITION
            {
            	name = Mono
            	density = 0.004
            	flowMode = ALL_VESSEL
            	unitCost = 1.2
            }
            """;

        var def = ResourceDefinitionConfig.Parse(text);
        Assert.Equal("Mono", def.Name);
        Assert.Equal(4.0, def.DensityKgPerUnit, precision: 12);
    }
}
