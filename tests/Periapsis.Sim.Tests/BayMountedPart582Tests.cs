// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Config;
using Periapsis.Data.Geometry;
using Periapsis.Data.Parts;
using Periapsis.Sim.Aero;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Vec3d = Periapsis.Data.Geometry.Vec3d;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 582: a part surface-mounted on a bay's inner wall is inside the closed bay though its mesh pokes through the wall.</summary>
public class BayMountedPart582Tests
{
    private static DragCube Box(string label, double x, double y, double z) => new(
        label,
        new[]
        {
            new DragCubeFace(y * z, 0.6, 1), new DragCubeFace(y * z, 0.6, 1),
            new DragCubeFace(x * z, 0.6, 1), new DragCubeFace(x * z, 0.6, 1),
            new DragCubeFace(x * y, 0.6, 1), new DragCubeFace(x * y, 0.6, 1),
        },
        new Vec3d(0, 0, 0), new Vec3d(x, y, z));

    private static PartDefinition Plain(string name) =>
        new(name, 1.0, name, "Parts", null, new ConfigNode("PART", new ConfigElement[] { new ConfigPair("name", name) }));

    private static IReadOnlyList<BayEnclosure> Run(Vec3 sensorOrigin, bool surfaceLinked)
    {
        var bayDef = new PartDefinition("bay", 1.0, "bay", "Parts", null, new ConfigNode("PART", new ConfigElement[]
        {
            new ConfigPair("name", "bay"),
            new ConfigNode("MODULE", new ConfigElement[]
            {
                new ConfigPair("name", "ModuleCargoBay"), new ConfigPair("DeployModuleIndex", "0"), new ConfigPair("closedPosition", "1"),
                new ConfigPair("lookupRadius", "5"),
            }),
            new ConfigNode("MODULE", new ConfigElement[] { new ConfigPair("name", "ModuleAnimateGeneric") }),
        }));
        var defs = new Dictionary<string, PartDefinition> { ["bay"] = bayDef, ["sensor"] = Plain("sensor") };
        var cubes = new Dictionary<string, PartDragCubes>
        {
            ["bay"] = new PartDragCubes("T/bay", new[] { Box("Default", 2, 4, 2), Box("A", 2, 4, 2), Box("B", 20, 20, 20) }),
            // The sensor's mesh is 2.4 m wide: it pokes through the 2 m bay's wall.
            ["sensor"] = new PartDragCubes("T/sensor", new[] { Box("Default", 2.4, 0.4, 0.4) }),
        };
        var parts = new List<CraftAssemblyPart>
        {
            new("bay_1", "bay", new Pose(Vec3.Zero, Quat.Identity), 100),
            new("sensor_2", "sensor", new Pose(sensorOrigin, Quat.Identity), 1,
                AttachLinks: surfaceLinked ? new[] { new CraftAttachLink("srfAttach", "bay_1", true) } : null),
        };
        var dragCubes = new DragCube?[] { cubes["bay"].ByLabel["Default"], cubes["sensor"].ByLabel["Default"] };
        return CargoBayAero.FindEnclosures(parts, dragCubes, defs, cubes);
    }

    [Fact]
    public void A_sensor_mounted_on_the_inner_wall_is_inside_though_its_mesh_pokes_out()
    {
        Assert.Contains("sensor_2", Run(new Vec3(0.6, 0, 0), surfaceLinked: true)[0].EnclosedPartIds);
    }

    [Fact]
    public void The_same_sensor_without_a_surface_link_is_not_inside()
    {
        Assert.DoesNotContain("sensor_2", Run(new Vec3(0.6, 0, 0), surfaceLinked: false)[0].EnclosedPartIds);
    }

    [Fact]
    public void A_surface_mounted_part_whose_origin_is_on_the_outer_skin_is_not_inside()
    {
        Assert.DoesNotContain("sensor_2", Run(new Vec3(1.05, 0, 0), surfaceLinked: true)[0].EnclosedPartIds);
    }
}
