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
        Assert.Equal(0.8, def.MassTonnes);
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
        Assert.Null(cat.ByName["c"].MassTonnes);
    }

    [Fact]
    public void Duplicate_names_first_definition_wins_in_Parts_and_ByName()
    {
        var cat = PartCatalogue.FromText("""
            PART
            {
            	name = fuelTankSmall
            	title = First
            }
            PART
            {
            	name = fuelTankSmall
            	title = Second
            }
            """);

        Assert.Single(cat.Parts);
        Assert.Equal("First", cat.Parts[0].Title);
        Assert.Equal("First", cat.ByName["fuelTankSmall"].Title);
    }

    [Fact]
    public void FromDirectory_skips_zDeprecated_folder()
    {
        var root = Path.Combine(Path.GetTempPath(), "periapsis-cat-" + Guid.NewGuid().ToString("N"));
        try
        {
            var live = Path.Combine(root, "Parts");
            var dead = Path.Combine(root, "zDeprecated", "Parts");
            Directory.CreateDirectory(live);
            Directory.CreateDirectory(dead);
            File.WriteAllText(Path.Combine(live, "live.cfg"), """
                PART
                {
                	name = liveTank
                }
                """);
            File.WriteAllText(Path.Combine(dead, "dead.cfg"), """
                PART
                {
                	name = deadTank
                }
                """);

            var (cat, errors) = PartCatalogue.FromDirectory(root);
            Assert.Empty(errors);
            Assert.Single(cat.Parts);
            Assert.Equal("liveTank", cat.Parts[0].Name);
            Assert.False(cat.ByName.ContainsKey("deadTank"));
        }
        finally
        {
            if (Directory.Exists(root))
                Directory.Delete(root, true);
        }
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
