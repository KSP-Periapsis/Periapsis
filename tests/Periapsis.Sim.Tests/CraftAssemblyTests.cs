using Periapsis.Data.Craft;
using Periapsis.Data.Parts;
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Vessel;

namespace Periapsis.Sim.Tests;

public class CraftAssemblyTests
{
    [Fact]
    public void Single_part_at_origin_com_origin()
    {
        var craft = CraftDocument.Parse("""
            PART
            {
            	part = core_1
            	pos = 0,0,0
            	rot = 0,0,0,1
            }
            """);
        var cat = PartCatalogue.FromText("""
            PART { name = core mass = 1 }
            """);
        // multi-line
        cat = PartCatalogue.FromText("""
            PART
            {
            	name = core
            	mass = 1
            }
            """);

        var asm = CraftAssembly.Build(craft, cat);
        Assert.Equal(0, asm.CentreOfMass.X, precision: 12);
        Assert.Equal(0, asm.CentreOfMass.Y, precision: 12);
        Assert.Equal(0, asm.CentreOfMass.Z, precision: 12);
        Assert.Single(asm.Parts);
    }

    [Fact]
    public void Two_equal_masses_com_midpoint()
    {
        var craft = CraftDocument.Parse("""
            PART
            {
            	part = a_1
            	pos = 0,0,0
            }
            PART
            {
            	part = b_2
            	pos = 4,0,0
            }
            """);
        var cat = PartCatalogue.FromText("""
            PART
            {
            	name = a
            	mass = 2
            }
            PART
            {
            	name = b
            	mass = 2
            }
            """);

        var asm = CraftAssembly.Build(craft, cat);
        Assert.Equal(2, asm.CentreOfMass.X, precision: 9);
        Assert.Equal(0, asm.CentreOfMass.Y, precision: 9);
    }

    [Fact]
    public void Unequal_masses_com_closer_to_heavier()
    {
        var craft = CraftDocument.Parse("""
            PART
            {
            	part = light_1
            	pos = 0,0,0
            }
            PART
            {
            	part = heavy_2
            	pos = 3,0,0
            }
            """);
        var cat = PartCatalogue.FromText("""
            PART
            {
            	name = light
            	mass = 1
            }
            PART
            {
            	name = heavy
            	mass = 2
            }
            """);

        var asm = CraftAssembly.Build(craft, cat);
        // CoM = (0*1 + 3*2) / 3 = 2
        Assert.Equal(2, asm.CentreOfMass.X, precision: 9);
        Assert.True(asm.CentreOfMass.X > 1.5);
    }

    [Fact]
    public void Rotated_part_pose_retained()
    {
        var craft = CraftDocument.Parse("""
            PART
            {
            	part = wing_1
            	pos = 1,2,3
            	rot = 0, 0, 0.70710678118, 0.70710678118
            }
            """);
        var asm = CraftAssembly.Build(craft, (IReadOnlyDictionary<string, PartDefinition>?)null);
        var p = asm.Parts[0];
        Assert.Equal(1, p.LocalPose.Position.X, precision: 9);
        Assert.Equal(2, p.LocalPose.Position.Y, precision: 9);
        Assert.Equal(3, p.LocalPose.Position.Z, precision: 9);
        Assert.True(System.Math.Abs(p.LocalPose.Rotation.W - 1) > 0.1, "rotation should not be identity");
    }

    [Fact]
    public void Spawn_with_assembly_com_keeps_orbit_radius()
    {
        const double mu = 1e14;
        const double R = 6e6;
        var body = new BodyRecord(1, mu, 1e12, null, R);
        var cat = PartCatalogue.FromText("""
            PART
            {
            	name = a
            	mass = 1
            }
            PART
            {
            	name = b
            	mass = 3
            }
            """);
        var craft = CraftDocument.Parse("""
            ship = Offset
            PART
            {
            	part = a_1
            	pos = 0,0,0
            }
            PART
            {
            	part = b_2
            	pos = 10,0,0
            }
            """);

        const double h = 80_000;
        var result = CraftSpawn.ToCircularOrbit(
            craft, cat, body, h, universalTime: 0, useAssemblyCom: true);

        Assert.NotNull(result.Assembly);
        Assert.NotNull(result.AssemblyCentreOfMass);
        Assert.Equal(7.5, result.AssemblyCentreOfMass!.Value.X, precision: 6); // (0+30)/4
        Assert.Equal(R + h, result.Vessel.Elements.SemiMajorAxis, precision: 6);
        Assert.Equal(0, result.Vessel.Elements.Eccentricity, precision: 12);
        Assert.Equal(4, result.DryMass, precision: 12);
    }
}
