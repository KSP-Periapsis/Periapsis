using Periapsis.Data.Craft;
using Periapsis.Data.Parts;
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Orbit;
using Periapsis.Sim.Vessel;

namespace Periapsis.Sim.Tests;

public class CraftSpawnTests
{
    private const double Mu = 1e14;
    private const double R = 6_000_000;
    private const int BodyId = 1;

    private static readonly BodyRecord Body = new(
        BodyId, Mu, SphereOfInfluenceRadius: 1e12, ParentId: null, EquatorialRadius: R);

    [Fact]
    public void One_part_craft_circular_orbit()
    {
        var catalogue = PartCatalogue.FromText("""
            PART
            {
            	name = probeCore
            	mass = 0.5
            }
            """);

        var craft = CraftDocument.Parse("""
            ship = Probe1
            PART
            {
            	part = probeCore_42
            }
            """);

        const double h = 100_000;
        var result = CraftSpawn.ToCircularOrbit(craft, catalogue, Body, h, universalTime: 10);

        Assert.Equal("Probe1", result.Vessel.Name);
        Assert.Equal(BodyId, result.Vessel.DominantBodyId);
        Assert.Equal(10, result.Vessel.UniversalTime);
        Assert.Equal(R + h, result.Vessel.Elements.SemiMajorAxis, precision: 6);
        Assert.Equal(0, result.Vessel.Elements.Eccentricity, precision: 12);
        Assert.Equal(1, result.PartCount);
        Assert.Equal(0.5, result.DryMass, precision: 12);
        Assert.Equal(0.5, result.Inventory.TotalMass, precision: 12);

        Assert.Equal(OrbitSituation.BoundEllipse,
            OrbitSituationClassifier.Classify(result.Vessel.Elements));
    }

    [Fact]
    public void Two_part_craft_sums_mass()
    {
        var catalogue = PartCatalogue.FromText("""
            PART
            {
            	name = pod
            	mass = 1.0
            }
            PART
            {
            	name = tank
            	mass = 2.5
            }
            """);

        var craft = CraftDocument.Parse("""
            ship = Duo
            PART
            {
            	part = pod_1
            }
            PART
            {
            	part = tank_2
            }
            """);

        var result = CraftSpawn.ToCircularOrbit(craft, catalogue, Body, altitudeAboveSurface: 200_000, universalTime: 0);
        Assert.Equal(2, result.PartCount);
        Assert.Equal(3.5, result.DryMass, precision: 12);
        Assert.Equal(3.5, result.Inventory.DryMass, precision: 12);
        Assert.True(result.Vessel.Elements.SemiMajorAxis > R);
        Assert.Equal(OrbitSituation.BoundEllipse,
            OrbitSituationClassifier.Classify(result.Vessel.Elements));
    }

    [Fact]
    public void Missing_catalogue_entry_fails()
    {
        var catalogue = PartCatalogue.FromText("""
            PART
            {
            	name = onlyKnown
            	mass = 1
            }
            """);

        var craft = CraftDocument.Parse("""
            PART
            {
            	part = ghost_99
            }
            """);

        var ex = Assert.Throws<InvalidOperationException>(() =>
            CraftSpawn.ToCircularOrbit(craft, catalogue, Body, 50_000, 0));
        Assert.Contains("ghost", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Absolute_radius_spawn()
    {
        var catalogue = PartCatalogue.FromText("""
            PART
            {
            	name = core
            	mass = 1
            }
            """);
        var craft = CraftDocument.Parse("""
            PART
            {
            	part = core_1
            }
            """);

        const double a = 7e6;
        var result = CraftSpawn.ToCircularOrbitRadius(craft, catalogue.ByName, Body, a, 0);
        Assert.Equal(a, result.Vessel.Elements.SemiMajorAxis, precision: 6);
        Assert.Equal(0, result.Vessel.Elements.Eccentricity, precision: 12);
    }
}
