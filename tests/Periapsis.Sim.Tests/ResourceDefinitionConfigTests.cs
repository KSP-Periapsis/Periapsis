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
        Assert.Equal(0.005, def.Density, precision: 12);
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
        Assert.Equal(1.0, all[0].Density, precision: 12);
        Assert.Equal("Ox", all[1].Name);
        Assert.Equal(2.5, all[1].Density, precision: 12);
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
        Assert.Equal(0.004, def.Density, precision: 12);
    }
}
