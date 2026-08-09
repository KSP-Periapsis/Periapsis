using Periapsis.Data.Craft;
using Periapsis.Data.Parts;
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Config;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Vessel;

namespace Periapsis.Sim.Tests;

public class DemoCraftContentTests
{
    private static string FindContentFile(string fileName)
    {
        foreach (var c in EnumerateCandidates(fileName))
        {
            if (File.Exists(c))
                return c;
        }

        throw new FileNotFoundException($"content/{fileName} not found from test host.");
    }

    private static IEnumerable<string> EnumerateCandidates(string fileName)
    {
        yield return Path.Combine(Directory.GetCurrentDirectory(), "content", fileName);
        yield return Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "content", fileName));
        yield return Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "content", fileName));

        var dir = new DirectoryInfo(Directory.GetCurrentDirectory());
        while (dir is not null)
        {
            yield return Path.Combine(dir.FullName, "content", fileName);
            dir = dir.Parent;
        }
    }

    [Fact]
    public void Demo_parts_catalogue_loads_two_masses()
    {
        var path = FindContentFile("demo-parts.cfg");
        var cat = PartCatalogue.FromText(File.ReadAllText(path));
        Assert.True(cat.ByName.ContainsKey("demo.probeCore"));
        Assert.True(cat.ByName.ContainsKey("demo.fuelTank"));
        Assert.Equal(1.5, cat.ByName["demo.probeCore"].Mass);
        Assert.Equal(4.0, cat.ByName["demo.fuelTank"].Mass);
        Assert.NotEqual(cat.ByName["demo.probeCore"].Mass, cat.ByName["demo.fuelTank"].Mass);
    }

    [Fact]
    public void Demo_craft_parses_links_and_dry_mass_sum()
    {
        var craftPath = FindContentFile("demo-craft.craft");
        var partsPath = FindContentFile("demo-parts.cfg");
        var craft = CraftDocument.Parse(File.ReadAllText(craftPath));
        var cat = PartCatalogue.FromText(File.ReadAllText(partsPath));

        Assert.Equal(2, craft.Parts.Count);
        Assert.Equal("Demo Probe", craft.Ship);

        var adj = craft.BuildLinkAdjacency();
        Assert.Equal(2, adj.Count);
        Assert.Contains(1, adj[0]);
        Assert.Contains(0, adj[1]);

        var est = CraftMassEstimate.EstimateDryMass(craft, cat);
        Assert.False(est.HasMissing);
        Assert.Equal(5.5, est.TotalMass, precision: 12);
        Assert.Equal(1.5 + 4.0, est.TotalMass, precision: 12);
    }

    [Fact]
    public void Demo_craft_assembly_com_not_at_origin()
    {
        var craft = CraftDocument.Parse(File.ReadAllText(FindContentFile("demo-craft.craft")));
        var cat = PartCatalogue.FromText(File.ReadAllText(FindContentFile("demo-parts.cfg")));
        var asm = CraftAssembly.Build(craft, cat);

        Assert.True(asm.CentreOfMass.Magnitude > 0.1,
            $"Expected CoM offset, got {asm.CentreOfMass}");
        // tank at y=2 mass 4, core at 0 mass 1.5 → CoM y = 8/5.5
        Assert.Equal(8.0 / 5.5, asm.CentreOfMass.Y, precision: 9);
    }

    [Fact]
    public void Demo_craft_spawn_circular_and_advance_one_step()
    {
        var bodies = BodyCatalogueConfig.Parse(File.ReadAllText(FindContentFile("demo-bodies.cfg")));
        Assert.True(bodies.Bodies.TryGetValue(2, out var body));
        var single = body with { ParentId = null };

        var craft = CraftDocument.Parse(File.ReadAllText(FindContentFile("demo-craft.craft")));
        var cat = PartCatalogue.FromText(File.ReadAllText(FindContentFile("demo-parts.cfg")));
        var densities = CraftResourceBuilder.DensityMap(
            ResourceDefinitionConfig.ParseAll(File.ReadAllText(FindContentFile("demo-resources.cfg"))));

        var spawn = CraftSpawn.ToCircularOrbit(
            craft, cat, single, altitudeAboveSurface: 200_000, universalTime: 0,
            useAssemblyCom: true, resourceDensities: densities);

        Assert.Equal(5.5, spawn.DryMass, precision: 12);
        Assert.Equal(2, spawn.PartCount);
        Assert.NotNull(spawn.AssemblyCentreOfMass);
        Assert.True(spawn.AssemblyCentreOfMass!.Value.Magnitude > 0.1);
        Assert.Equal("Demo Probe", spawn.Vessel.Name);
        Assert.NotEmpty(spawn.Inventory.Tanks);
        // wet = 5.5 + 80 * 0.005 = 5.9
        Assert.Equal(5.9, spawn.WetMass, precision: 12);

        // Advance ≥1 rails step without throw
        var world = new Periapsis.Sim.World.World(
            new[] { single },
            new Dictionary<int, Periapsis.Sim.Math.Vec3> { [single.Id] = Periapsis.Sim.Math.Vec3.Zero },
            0);
        world.AddVessel(spawn.Vessel);
        world.AdvanceRails(1.0, maxStep: 1.0);
        Assert.Equal(1.0, world.UniversalTime, precision: 9);
    }

    [Fact]
    public void Demo_inventory_builder_wet_mass_hand_calculation()
    {
        var craft = CraftDocument.Parse(File.ReadAllText(FindContentFile("demo-craft.craft")));
        var cat = PartCatalogue.FromText(File.ReadAllText(FindContentFile("demo-parts.cfg")));
        var densities = CraftResourceBuilder.DensityMap(
            ResourceDefinitionConfig.ParseAll(File.ReadAllText(FindContentFile("demo-resources.cfg"))));

        var built = CraftResourceBuilder.BuildInventory(craft, cat, densities);
        Assert.Equal(5.5, built.DryMass, precision: 12);
        Assert.Equal(80 * 0.005, built.PropellantMass, precision: 12);
        Assert.Equal(5.9, built.WetMass, precision: 12);
        Assert.Equal(2, built.Inventory.Tanks.Count);
        Assert.Equal("LiquidFuel", built.Inventory.Tanks[0].Definition.Name);
        Assert.Equal(30, built.Inventory.Tanks[0].Amount, precision: 12);
        Assert.Equal(1, built.Inventory.Tanks[0].Stage);
        Assert.Equal(50, built.Inventory.Tanks[1].Amount, precision: 12);
        Assert.Equal(0, built.Inventory.Tanks[1].Stage);
        Assert.Empty(built.UnknownResourceNames);
    }

    [Fact]
    public void Unknown_resource_density_defaults_to_one_with_warning()
    {
        var craft = CraftDocument.Parse("""
            ship = T
            PART
            {
            	part = a_1
            	pos = 0,0,0
            }
            """);
        var cat = PartCatalogue.FromText("""
            PART
            {
            	name = a
            	mass = 2
            	RESOURCE
            	{
            		name = MysteryGoo
            		amount = 3
            		maxAmount = 3
            	}
            }
            """);

        var built = CraftResourceBuilder.BuildInventory(craft, cat, densities: null);
        Assert.Equal(2.0, built.DryMass, precision: 12);
        Assert.Equal(3.0, built.PropellantMass, precision: 12); // density 1.0
        Assert.Contains("MysteryGoo", built.UnknownResourceNames);
        Assert.NotEmpty(built.Warnings);
    }
}

