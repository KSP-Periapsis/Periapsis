using Periapsis.Sim.Bodies;
using Periapsis.Sim.Config;
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Tests;

public class DemoBodiesTests
{
    private static string FindDemoBodiesPath()
    {
        var candidates = new[]
        {
            Path.Combine(Directory.GetCurrentDirectory(), "content", "demo-bodies.cfg"),
            Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "content", "demo-bodies.cfg")),
            Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "content", "demo-bodies.cfg")),
        };
        foreach (var c in candidates)
        {
            if (File.Exists(c))
                return c;
        }

        // Walk up from cwd
        var dir = new DirectoryInfo(Directory.GetCurrentDirectory());
        while (dir is not null)
        {
            var p = Path.Combine(dir.FullName, "content", "demo-bodies.cfg");
            if (File.Exists(p))
                return p;
            dir = dir.Parent;
        }

        throw new FileNotFoundException("content/demo-bodies.cfg not found from test host.");
    }

    [Fact]
    public void Demo_catalogue_loads_and_selects_child_soi()
    {
        var path = FindDemoBodiesPath();
        var text = File.ReadAllText(path);
        var cat = BodyCatalogueConfig.Parse(text);
        Assert.True(cat.Bodies.Count >= 2);
        Assert.True(cat.Bodies.ContainsKey(1));
        Assert.True(cat.Bodies.ContainsKey(2));

        var bodies = cat.ToList();
        // Place planet (id 2) centre at +X; moon (id 3) far away so it does not claim the probe.
        var planetCentre = new Vec3(12e6, 0, 0);
        var positions = new Dictionary<int, Vec3>
        {
            [1] = Vec3.Zero,
            [2] = planetCentre,
        };
        if (cat.Bodies.ContainsKey(3))
            positions[3] = planetCentre + new Vec3(50e6, 0, 0);

        var insidePlanetSoi = planetCentre + new Vec3(1000, 0, 0);
        Assert.True((insidePlanetSoi - planetCentre).Magnitude < cat[2].SphereOfInfluenceRadius);
        if (cat.Bodies.ContainsKey(3))
            Assert.True((insidePlanetSoi - positions[3]).Magnitude > cat[3].SphereOfInfluenceRadius);

        var id = SphereOfInfluence.SelectDominant(bodies, insidePlanetSoi, positions);
        Assert.Equal(2, id);

        // Far from planet → root
        var far = new Vec3(1e12, 0, 0);
        Assert.Equal(1, SphereOfInfluence.SelectDominant(bodies, far, positions));
    }
}

