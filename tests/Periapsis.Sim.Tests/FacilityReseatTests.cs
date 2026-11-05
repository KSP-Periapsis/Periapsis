// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.IO;
using Periapsis.Data.Parts;
using Periapsis.Sim.Collision;
using Periapsis.Sim.Config;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Periapsis.Sim.Orbit;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Resources;
using Periapsis.Sim.Vessel;
using Periapsis.Sim.World;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 1488: a flag or a landed vessel standing on a facility is moved with the surface when the facility is upgraded (the collision world is replaced), and a buried flag is raised when a game loads.</summary>
public class FacilityReseatTests
{
    private const double Radius = 600_000.0;

    private const string BodyText = """
        BODY
        {
            id = 2
            name = Earth
            mu = 3.5316e12
            radius = 600000
            soi = 84159286
            parent = 0
            rotPeriod = 21600
        }
        """;

    private const string PodPart = "\nPART\n{\n    name = test.pod\n    title = Test Pod\n    category = Pods\n    mass = 0.8\n    CrewCapacity = 1\n}\n";

    private const string CraftText = "ship = Test Pod\nversion = periapsis-test\ntype = VAB\n\nPART\n{\n    part = test.pod_1\n    pos = 0,0,0\n    rot = 0,0,0,1\n}\n";

    private static DemoFreePlaySession Session()
    {
        var catalogue = PartCatalogue.FromText(TestCraftHelper.TestPartsText + PodPart);
        var densities = CraftResourceBuilder.DensityMap(ResourceDefinitionConfig.ParseAll(TestCraftHelper.TestResourcesText));
        var dir = Path.Combine(Path.GetTempPath(), "periapsis-reseat-" + System.Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var craftPath = Path.Combine(dir, "pod.craft");
        File.WriteAllText(craftPath, CraftText);
        return DemoFreePlaySession.Create(
            bodyId: 2, altitudeAboveSurface: DemoFreePlaySession.DefaultAltitudeMetres, bodiesConfigText: BodyText, spawnOnPad: false, elevationSampler: null,
            externalCraftPath: craftPath, externalPartCatalogue: catalogue, externalResourceDensities: densities, physicsConfig: DemoFreePlayRotationTests.MinimalPhysics());
    }

    /// <summary>A flat paved slab whose top is at <paramref name="topRadius"/> from the body's centre, under the +X axis.</summary>
    private static FacilityCollisionWorld Slab(double topRadius)
    {
        var world = new FacilityCollisionWorld();
        world.AddBox("pad", true, 0, "Test", new Vec3(topRadius - 5.0, 0, 0), Vec3.UnitX, Vec3.UnitY, Vec3.UnitZ, new Vec3(5.0, 200, 200));
        return world;
    }

    private static int AddFlag(DemoFreePlaySession s, Vec3 bodyFixed)
    {
        s.World.AddVessel(new WorldVessel(new RailsVessel(s.PadBodyId, new OrbitalElements(700_000, 0, 0, 0, 0, 0, 0, s.PadBodyId), 0, "Flag"), Inventory: null, Kind: VesselKind.Flag));
        var index = s.World.Vessels.Count - 1;
        s.World.SetLandedBodyFixed(index, bodyFixed);
        return index;
    }

    [Fact]
    public void A_flag_on_the_pad_follows_the_surface_up_each_upgrade_and_one_off_the_pad_stays()
    {
        var s = Session();
        s.AttachFacilityCollision(Slab(Radius + 1.0));
        var onPad = AddFlag(s, new Vec3(Radius + 1.0, 10.0, 20.0));
        var onGrass = AddFlag(s, new Vec3(Radius, 5000.0, 0.0)); // beside the slab: no facility under it
        s.AttachFacilityCollision(Slab(Radius + 3.0)); // level 2
        Assert.Equal(3.0, s.World.Vessels[onPad].LandedBodyFixed!.Value.X - Radius, 6);
        Assert.Equal(10.0, s.World.Vessels[onPad].LandedBodyFixed!.Value.Y, 3); // along the ground: unchanged (the move is radial, a part in 300 000 per metre of lift)
        Assert.Equal(20.0, s.World.Vessels[onPad].LandedBodyFixed!.Value.Z, 3);
        Assert.Equal(Radius, s.World.Vessels[onGrass].LandedBodyFixed!.Value.X, 6);
        s.AttachFacilityCollision(Slab(Radius + 4.5)); // level 3
        Assert.Equal(4.5, s.World.Vessels[onPad].LandedBodyFixed!.Value.X - Radius, 6);
    }

    [Fact]
    public void A_flag_buried_in_the_pad_when_a_game_loads_is_raised_onto_it_and_a_standing_one_is_left()
    {
        var s = Session();
        var buried = AddFlag(s, new Vec3(Radius + 1.0, 0.0, 0.0));
        var standing = AddFlag(s, new Vec3(Radius + 3.0, 50.0, 0.0));
        s.AttachFacilityCollision(Slab(Radius + 3.0)); // the first world: no old one, as when a save loads
        Assert.Equal(3.0, s.World.Vessels[buried].LandedBodyFixed!.Value.X - Radius, 6);
        Assert.Equal(3.0, s.World.Vessels[standing].LandedBodyFixed!.Value.X - Radius, 6);
    }
}
