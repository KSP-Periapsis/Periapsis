using Periapsis.Data.Parts;

namespace Periapsis.Data.Tests;

public class PartCatalogueTests
{
    [Fact]
    public void Parse_name_and_mass()
    {
        var text = """
            PART
            {
            	name = mk1pod
            	mass = 0.8
            	title = Command Pod
            	category = Pods
            }
            """;

        var def = PartDefinition.Parse(text);
        Assert.Equal("mk1pod", def.Name);
        Assert.Equal(0.8, def.Mass);
        Assert.Equal("Command Pod", def.Title);
        Assert.Equal("Pods", def.Category);
        Assert.Equal("PART", def.SourceNode.Name);
    }

    [Fact]
    public void Missing_name_skipped_in_catalogue()
    {
        var text = """
            PART
            {
            	mass = 1.0
            	title = Nameless
            }
            PART
            {
            	name = good
            	mass = 0.5
            }
            """;

        var cat = PartCatalogue.FromText(text);
        Assert.Single(cat.Parts);
        Assert.Equal("good", cat.Parts[0].Name);
        Assert.False(PartDefinition.TryParse(
            Periapsis.Data.Config.ConfigParser.Parse(text).File!.Nodes.First(), out _));
    }

    [Fact]
    public void Multiple_parts_in_one_text()
    {
        var text = """
            PART
            {
            	name = a
            	mass = 1
            }
            PART
            {
            	name = b
            	mass = 2
            }
            PART
            {
            	name = c
            }
            """;

        var cat = PartCatalogue.FromText(text);
        Assert.Equal(3, cat.Parts.Count);
        Assert.True(cat.ByName.ContainsKey("a"));
        Assert.Null(cat.ByName["c"].Mass);
    }

    [Fact]
    public void Title_autoLOC_kept_raw()
    {
        var text = """
            PART
            {
            	name = fuelTank
            	title = #autoLOC_500442
            	mass = 0.125
            }
            """;

        var def = PartDefinition.Parse(text);
        Assert.Equal("#autoLOC_500442", def.Title);
    }
}
