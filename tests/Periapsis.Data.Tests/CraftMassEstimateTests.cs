using Periapsis.Data.Craft;
using Periapsis.Data.Parts;

namespace Periapsis.Data.Tests;

public class CraftMassEstimateTests
{
    [Fact]
    public void Two_part_craft_sums_catalogue_mass()
    {
        var catText = """
            PART
            {
            	name = pod
            	mass = 1.25
            }
            PART
            {
            	name = tank
            	mass = 0.5
            }
            """;
        var catalogue = PartCatalogue.FromText(catText);

        var craftText = """
            ship = Test
            PART
            {
            	part = pod_100
            }
            PART
            {
            	part = tank_200
            }
            """;
        var craft = CraftDocument.Parse(craftText);
        var est = CraftMassEstimate.EstimateDryMass(craft, catalogue);

        Assert.Equal(1.75, est.TotalMass, precision: 12);
        Assert.Equal(2, est.PartsWithMass);
        Assert.Equal(2, est.PartCount);
        Assert.Empty(est.MissingNames);
    }

    [Fact]
    public void Unknown_part_listed_in_missing()
    {
        var catalogue = PartCatalogue.FromText("""
            PART
            {
            	name = known
            	mass = 2
            }
            """);

        var craft = CraftDocument.Parse("""
            PART
            {
            	part = known_1
            }
            PART
            {
            	part = mystery_9
            }
            PART
            {
            	part = mystery_10
            }
            """);

        var est = CraftMassEstimate.EstimateDryMass(craft, catalogue);
        Assert.Equal(2.0, est.TotalMass, precision: 12);
        Assert.Equal(new[] { "mystery" }, est.MissingNames);
        Assert.True(est.HasMissing);
    }
}
