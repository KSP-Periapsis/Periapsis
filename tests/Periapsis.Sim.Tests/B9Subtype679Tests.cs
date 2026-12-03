// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Craft;
using Periapsis.Data.Geometry;
using Periapsis.Data.Parts;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Periapsis.Sim.Physics;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 679: a placed part's hull, extent box and drag cube follow its saved B9 subtype (the objects that subtype hides), and the subtype's texture, material and attachment node modifiers are read
/// from its config. Hand-written fixtures (no mod corpus).
/// </summary>
public class B9Subtype679Tests
{
    private const string Text = """
        PART
        {
            name = b9Hatch
            mass = 0.2
            node_stack_top = 0,1,0, 0,1,0, 1
            node_stack_bottom = 0,-1,0, 0,-1,0, 1
            MODULE
            {
                name = ModuleB9PartSwitch
                moduleID = Subtype
                SUBTYPE
                {
                    name = Short
                    transform = HatchShort
                    TEXTURE
                    {
                        texture = Fixture/Short
                        normalMap = Fixture/ShortN
                    }
                }
                SUBTYPE
                {
                    name = Long
                    transform = HatchLong
                    NODE
                    {
                        name = bottom
                        position = 0, -2, 0
                        orientation = 0, -1, 0
                        size = 2
                    }
                    NODE
                    {
                        name = nowhere
                        position = 9, 9, 9
                    }
                    TEXTURE
                    {
                        texture = Fixture/Long
                        transform = HatchLong
                        transform = Rim
                    }
                    MATERIAL
                    {
                        shader = Fixture/Shiny
                        color = 0.5, 0.25, 1
                        transform = Rim
                    }
                }
            }
        }
        PART
        {
            name = b9Same
            mass = 0.2
            MODULE
            {
                name = ModuleB9PartSwitch
                moduleID = Subtype
                SUBTYPE
                {
                    name = One
                    transform = Body
                }
                SUBTYPE
                {
                    name = Two
                    transform = Body
                }
            }
        }
        PART
        {
            name = b9Two
            mass = 0.2
            MODULE
            {
                name = ModuleB9PartSwitch
                moduleID = A
                SUBTYPE { name = A1
                    transform = X }
                SUBTYPE { name = A2
                    transform = Y }
            }
            MODULE
            {
                name = ModuleB9PartSwitch
                moduleID = B
                SUBTYPE { name = B1
                    transform = Z }
                SUBTYPE { name = B2
                    transform = W }
            }
        }
        """;

    private static PartCatalogue Catalogue() => PartCatalogue.FromText(Text);

    private static PartDefinition Bound(PartDefinition d, string module, string subtype) =>
        d.WithB9Choices(new Dictionary<string, string> { [module] = subtype });

    [Fact]
    public void The_extent_key_is_null_for_the_default_subtype_and_names_the_hidden_objects_for_another()
    {
        var hatch = Catalogue().ByName["b9Hatch"];
        Assert.Equal(new[] { "HatchLong" }, hatch.B9HiddenTransforms.ToArray()); // the default (first, priority tie) is Short
        Assert.Null(hatch.B9ExtentKey);
        var longHatch = Bound(hatch, "Subtype", "Long");
        Assert.Equal("b9=HatchShort", longHatch.B9ExtentKey);
        Assert.Equal(PartExtentKey.B9KeyOf(new[] { "b", "a.c" }), PartExtentKey.B9KeyOf(new[] { "a.c", "b" })); // order does not matter
        Assert.Equal("b9=a_c,b", PartExtentKey.B9KeyOf(new[] { "b", "a.c" }));
        Assert.Null(Bound(hatch, "Subtype", "Short").B9ExtentKey);
        Assert.Null(Catalogue().ByName["b9Same"].B9ExtentKey);
    }

    [Fact]
    public void The_alternatives_are_one_per_distinct_hidden_set_and_none_when_the_subtypes_hide_alike()
    {
        var catalogue = Catalogue();
        var alternatives = B9PartSwitch.HiddenAlternatives(catalogue.ByName["b9Hatch"]);
        Assert.Equal(new[] { "b9=HatchShort" }, alternatives.Select(a => a.B9ExtentKey!).ToArray());
        Assert.Empty(B9PartSwitch.HiddenAlternatives(catalogue.ByName["b9Same"])); // both subtypes show Body
        Assert.Empty(B9PartSwitch.HiddenAlternatives(PartCatalogue.FromText("PART\n{\nname = plain\nmass = 1\n}").ByName["plain"]));
        // Two switchers of two subtypes each: 4 combinations, the default's is not an alternative.
        var two = B9PartSwitch.HiddenAlternatives(catalogue.ByName["b9Two"]);
        Assert.Equal(3, two.Count);
        Assert.Equal(3, two.Select(a => a.B9ExtentKey).Distinct().Count());
    }

    [Fact]
    public void The_extent_table_finds_the_most_specific_entry_and_falls_back()
    {
        DragCube Cube(double y) => new("Default", Enumerable.Range(0, 6).Select(_ => new DragCubeFace(1, 1, 1)).ToArray(), new Vec3d(0, 0, 0), new Vec3d(1, y, 1));
        var table = new Dictionary<string, DragCube>
        {
            ["p"] = Cube(1),
            [PartExtentKey.Of("p", null, "b9=A")] = Cube(2),
            [PartExtentKey.Of("p", "V", "b9=A")] = Cube(3),
            [PartExtentKey.Of("p", "V")] = Cube(4),
        };
        Assert.True(PartExtentKey.TryGet(table, "p", null, null, out var plain));
        Assert.Equal(1, plain.Extent.Y);
        Assert.True(PartExtentKey.TryGet(table, "p", null, "b9=A", out var b9));
        Assert.Equal(2, b9.Extent.Y);
        Assert.True(PartExtentKey.TryGet(table, "p", "V", "b9=A", out var both));
        Assert.Equal(3, both.Extent.Y);
        Assert.True(PartExtentKey.TryGet(table, "p", "V", null, out var variant));
        Assert.Equal(4, variant.Extent.Y);
        Assert.True(PartExtentKey.TryGet(table, "p", "W", "b9=B", out var unknown)); // no entry of its own: the plain box
        Assert.Equal(1, unknown.Extent.Y);
    }

    [Fact]
    public void A_launched_part_carries_the_key_of_its_saved_subtype()
    {
        var catalogue = Catalogue();
        static string Craft(string subtype) =>
            "ship = Probe\nversion = 1.0\ntype = VAB\nPART\n{\n\tpart = b9Hatch_1\n\tpos = 0,0,0\n\trot = 0,0,0,1\n"
            + (subtype.Length == 0 ? "" : "\tMODULE\n\t{\n\t\tname = ModuleB9PartSwitch\n\t\tmoduleID = Subtype\n\t\tcurrentSubtype = " + subtype + "\n\t}\n") + "}\n";
        Assert.Null(CraftAssembly.Build(CraftDocument.Parse(Craft("")), catalogue.ByName).Parts.Single().B9Key);
        Assert.Null(CraftAssembly.Build(CraftDocument.Parse(Craft("Short")), catalogue.ByName).Parts.Single().B9Key);
        Assert.Equal("b9=HatchShort", CraftAssembly.Build(CraftDocument.Parse(Craft("Long")), catalogue.ByName).Parts.Single().B9Key);
    }

    [Fact]
    public void The_ground_contact_reads_the_hull_of_the_subtype_and_a_cache_is_not_reused_across_subtypes()
    {
        var hulls = new Dictionary<string, Vec3d[]>
        {
            ["b9Hatch"] = new[] { new Vec3d(0, 0, 5) },
            [PartExtentKey.Of("b9Hatch", null, "b9=HatchShort")] = new[] { new Vec3d(0, 0, 9) },
        };
        var pose = new Pose(Vec3.Zero, Quat.Identity);
        var plain = new CraftAssemblyPart("a", "b9Hatch", pose, 100.0);
        var other = plain with { B9Key = "b9=HatchShort" };
        double Reach(CraftAssemblyPart p, SupportPointCache? previous = null) =>
            new SupportPointCache(new[] { p }, null, null, hulls, previous).Points(Vec3.Zero).Max(v => v.Magnitude);
        Assert.Equal(5.0, Reach(plain), 6);
        Assert.Equal(9.0, Reach(other), 6);
        var first = new SupportPointCache(new[] { plain }, null, null, hulls);
        Assert.Equal(9.0, new SupportPointCache(new[] { other }, null, null, hulls, first).Points(Vec3.Zero).Max(v => v.Magnitude), 6);
    }

    [Fact]
    public void Node_edits_move_turn_and_resize_the_named_node_of_the_bound_subtype_only()
    {
        var hatch = Catalogue().ByName["b9Hatch"];
        var shortBottom = hatch.GetAttachmentNodes().Single(n => n.Key == "node_stack_bottom");
        var k = hatch.NodeScale; // node positions are config units times the part's node scale
        Assert.Equal(-1.0 * k, shortBottom.PosY, 9);
        Assert.Equal(1, shortBottom.SizeClass);

        var longHatch = Bound(hatch, "Subtype", "Long");
        var bottom = longHatch.GetAttachmentNodes().Single(n => n.Key == "node_stack_bottom");
        Assert.Equal(-2.0 * k, bottom.PosY, 9);
        Assert.Equal(-1.0, bottom.DirY, 9);
        Assert.Equal(2, bottom.SizeClass);
        Assert.Equal(1.0 * k, longHatch.GetAttachmentNodes().Single(n => n.Key == "node_stack_top").PosY, 9); // not listed: the part's own
        Assert.Equal(2, longHatch.GetAttachmentNodes().Count); // an edit of a node the part does not have adds none
        Assert.Equal(-1.0 * k, hatch.GetAttachmentNodes().Single(n => n.Key == "node_stack_bottom").PosY, 9); // the shared definition is not changed
        Assert.Same(longHatch.GetAttachmentNodes(), longHatch.GetAttachmentNodes());
    }

    [Fact]
    public void Texture_and_material_edits_of_the_bound_subtypes_are_read_from_the_config()
    {
        var hatch = Catalogue().ByName["b9Hatch"];
        var shortState = hatch.B9State!;
        var shortTexture = Assert.Single(shortState.TextureList);
        Assert.Equal("Fixture/Short", shortTexture.MainUrl);
        Assert.Equal("Fixture/ShortN", shortTexture.BumpUrl);
        Assert.Empty(shortTexture.Transforms);
        Assert.Empty(shortState.MaterialList);
        Assert.Empty(shortState.NodeEditList);

        var longState = Bound(hatch, "Subtype", "Long").B9State!;
        var longTexture = Assert.Single(longState.TextureList);
        Assert.Equal("Fixture/Long", longTexture.MainUrl);
        Assert.Equal(new[] { "HatchLong", "Rim" }, longTexture.Transforms.ToArray());
        var material = Assert.Single(longState.MaterialList);
        Assert.Equal("Fixture/Shiny", material.Shader);
        Assert.Equal("0.5, 0.25, 1", material.Colour);
        Assert.Equal(new[] { "Rim" }, material.Transforms.ToArray());
        Assert.Equal(2, longState.NodeEditList.Count);
    }

    [Fact]
    public void A_part_whose_switcher_names_objects_must_keep_its_model_objects_by_name()
    {
        var catalogue = Catalogue();
        Assert.True(catalogue.ByName["b9Hatch"].ShowsObjectsByName); // plan 2121: a head must not collapse such a model into nameless meshes
        Assert.True(catalogue.ByName["b9Two"].ShowsObjectsByName);
        var others = PartCatalogue.FromText("""
            PART
            {
                name = fuelOnly
                mass = 1
                MODULE
                {
                    name = ModuleB9PartSwitch
                    moduleID = T
                    SUBTYPE
                    {
                        name = A
                    }
                    SUBTYPE
                    {
                        name = B
                    }
                }
            }
            PART
            {
                name = plain
                mass = 1
            }
            """);
        Assert.False(others.ByName["fuelOnly"].ShowsObjectsByName); // a fuel-only switch names no object: its model may still be collapsed
        Assert.False(others.ByName["plain"].ShowsObjectsByName);
    }
}
