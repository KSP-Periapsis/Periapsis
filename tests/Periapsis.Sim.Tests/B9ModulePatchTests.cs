// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 1390: the part switch's module patches (<c>MODULE { IDENTIFIER, DATA }</c> in a subtype), the always-hidden objects of <c>ModuleB9DisableTransform</c>, the subtype's part-level values,
/// node lines and <c>attachNode</c>, and <c>switchInFlight</c>. Hand-written fixtures (no mod corpus); the public documentation is https://github.com/blowfishpro/B9PartSwitch/wiki.
/// </summary>
public class B9ModulePatchTests
{
    private const string Text = """
        PART
        {
            name = b9Engine
            mass = 1
            maxTemp = 2000
            crashTolerance = 6
            node_stack_top = 0,1,0, 0,1,0, 1
            node_stack_bottom = 0,-1,0, 0,-1,0, 1
            node_attach = 1,0,0, 1,0,0
            MODULE
            {
                name = ModuleEngines
                engineID = Main
                maxThrust = 100
                PROPELLANT
                {
                    name = LiquidFuel
                    ratio = 0.9
                }
                PROPELLANT
                {
                    name = Oxidizer
                    ratio = 1.1
                }
                atmosphereCurve
                {
                    key = 0 300
                    key = 1 250
                }
            }
            MODULE
            {
                name = ModuleEngines
                engineID = Backup
                maxThrust = 5
            }
            MODULE
            {
                name = ModuleB9DisableTransform
                transform = AlwaysHidden
            }
            MODULE
            {
                name = ModuleB9PartSwitch
                moduleID = Mode
                switchInFlight = True
                SUBTYPE
                {
                    name = Big
                    transform = BigBell
                    node = top
                    node = bottom
                    maxTemp = 2400
                    stackSymmetry = 2
                    attachNode = 0, 0, 1, 0, 0, 1
                    MODULE
                    {
                        IDENTIFIER
                        {
                            name = ModuleEngines
                            engineID = Main
                        }
                        DATA
                        {
                            maxThrust = 400
                            PROPELLANT
                            {
                                name = LqdHydrogen
                                ratio = 1
                            }
                        }
                    }
                }
                SUBTYPE
                {
                    name = Small
                    transform = SmallBell
                    node = top
                    MODULE
                    {
                        IDENTIFIER
                        {
                            name = ModuleEngines
                            engineID = Main
                        }
                        DATA
                        {
                            maxThrust = 50
                        }
                    }
                    MODULE
                    {
                        IDENTIFIER
                        {
                            name = ModuleNotThere
                        }
                        DATA
                        {
                            x = 1
                        }
                    }
                }
            }
        }
        PART
        {
            name = b9Plain
            mass = 1
            MODULE
            {
                name = ModuleB9DisableTransform
                transform = Cap
                transform = Rim
            }
        }
        """;

    private static readonly PartCatalogue Catalogue = PartCatalogue.FromText(Text);

    private static IReadOnlyDictionary<string, string> Choose(string subtype) => new Dictionary<string, string> { ["Mode"] = subtype };

    private static Periapsis.Data.Config.ConfigNode ModuleOf(PartDefinition part, string engineId) =>
        part.SourceNode.Nodes.First(n => n.Name == "MODULE" && n.GetValues("name")[0] == "ModuleEngines" && n.GetValues("engineID")[0] == engineId);

    [Fact]
    public void A_patched_subtype_sets_the_named_module_s_values_and_replaces_its_nodes()
    {
        var part = Catalogue.ByName["b9Engine"];
        var big = part.WithB9Choices(Choose("Big"));
        var main = ModuleOf(big, "Main");
        Assert.Equal(new[] { "400" }, main.GetValues("maxThrust"));
        Assert.Equal(new[] { "LqdHydrogen" }, main.Nodes.Where(n => n.Name == "PROPELLANT").Select(n => n.GetValues("name")[0]).ToArray());
        Assert.Single(main.Nodes, n => n.Name == "atmosphereCurve"); // a node the DATA does not name stays
        Assert.Equal(new[] { "5" }, ModuleOf(big, "Backup").GetValues("maxThrust")); // the other engine module is not the one named
        Assert.Equal(new[] { "50" }, ModuleOf(part.WithB9Choices(Choose("Small")), "Main").GetValues("maxThrust"));
    }

    [Fact]
    public void The_default_subtype_is_the_first_and_its_patch_is_in_the_catalogue_definition()
    {
        var part = Catalogue.ByName["b9Engine"];
        Assert.Equal("400", ModuleOf(part, "Main").GetValues("maxThrust")[0]);
        Assert.True(DemoEngineModule.TryParseStockEngine(part, out var spec) && spec is not null);
        var bigThrust = spec!.MaxThrustNewtons;
        Assert.True(DemoEngineModule.TryParseStockEngine(part.WithB9Choices(Choose("Small")), out var small) && small is not null);
        Assert.Equal(8.0, bigThrust / small!.MaxThrustNewtons, 6); // 400 against 50
    }

    [Fact]
    public void A_patch_that_names_no_module_changes_nothing()
    {
        var small = Catalogue.ByName["b9Engine"].WithB9Choices(Choose("Small"));
        Assert.DoesNotContain(small.SourceNode.Nodes, n => n.Name == "MODULE" && n.GetValues("x").Count > 0);
    }

    [Fact]
    public void The_bound_definition_is_the_same_instance_every_time()
    {
        var part = Catalogue.ByName["b9Engine"];
        Assert.Same(part.WithB9Choices(Choose("Small")), part.WithB9Choices(Choose("Small")));
    }

    [Fact]
    public void A_flight_part_is_read_through_the_subtype_it_is_set_to()
    {
        var part = Catalogue.ByName["b9Engine"];
        var small = part.Variants is null && part.B9Modules[0].Subtypes.First(s => s.Name == "Small") is { } subtype
            ? B9PartSwitch.WithChoice(null, "Mode", subtype) : throw new InvalidOperationException();
        var asm = new CraftAssemblyPart("e1", "b9Engine", new Pose(Vec3.Zero, Quat.Identity), 1000.0, Stage: 0, KeptModules: small);
        var bound = asm.BoundDefinition(part);
        Assert.Equal("50", ModuleOf(bound, "Main").GetValues("maxThrust")[0]);
        Assert.Equal("b9Engine\u001dMode\u001f" + B9PartSwitch.SavedText(part.B9Modules[0].Subtypes.First(s => s.Name == "Small")), asm.BoundName);
        Assert.Equal("b9Engine", new CraftAssemblyPart("e2", "b9Engine", new Pose(Vec3.Zero, Quat.Identity), 1.0).BoundName);
    }

    [Fact]
    public void Active_engines_take_the_thrust_of_the_subtype_the_part_is_set_to()
    {
        var part = Catalogue.ByName["b9Engine"];
        var small = B9PartSwitch.WithChoice(null, "Mode", part.B9Modules[0].Subtypes.First(s => s.Name == "Small"));
        var parts = new List<CraftAssemblyPart>
        {
            new("tank", "b9Plain", new Pose(Vec3.Zero, Quat.Identity), 1.0, Stage: 0),
            new("e-default", "b9Engine", new Pose(Vec3.Zero, Quat.Identity), 1.0, Stage: 0),
            new("e-small", "b9Engine", new Pose(Vec3.Zero, Quat.Identity), 1.0, Stage: 0, KeptModules: small),
        };
        var densities = new Dictionary<string, double> { ["LqdHydrogen"] = 0.00007, ["LiquidFuel"] = 0.005, ["Oxidizer"] = 0.005 };
        var one = ActiveEngines.BuildThruster(parts, new HashSet<string> { "e-default" }, Catalogue.ByName, densities);
        var other = ActiveEngines.BuildThruster(parts, new HashSet<string> { "e-small" }, Catalogue.ByName, densities);
        Assert.NotNull(one);
        Assert.NotNull(other);
        Assert.Equal(8.0, one!.ThrustForceNewtons / other!.ThrustForceNewtons, 6);
    }

    [Fact]
    public void A_subtype_sets_the_part_level_values_it_names()
    {
        var part = Catalogue.ByName["b9Engine"];
        Assert.Equal(new[] { "2400" }, part.SourceNode.GetValues("maxTemp")); // the default (Big) sets it
        Assert.Equal(new[] { "2" }, part.SourceNode.GetValues("stackSymmetry"));
        var small = part.WithB9Choices(Choose("Small"));
        Assert.Equal(new[] { "2000" }, small.SourceNode.GetValues("maxTemp")); // a subtype that names none leaves the part's own
        Assert.Equal(new[] { "6" }, small.SourceNode.GetValues("crashTolerance"));
    }

    [Fact]
    public void Node_lines_enable_the_listed_nodes_and_hide_the_rest_a_subtype_names()
    {
        var part = Catalogue.ByName["b9Engine"];
        Assert.Contains(part.GetAttachmentNodes(), n => n.Key == "node_stack_bottom");
        Assert.DoesNotContain(part.WithB9Choices(Choose("Small")).GetAttachmentNodes(), n => n.Key == "node_stack_bottom");
        Assert.Contains(part.WithB9Choices(Choose("Small")).GetAttachmentNodes(), n => n.Key == "node_stack_top");
        var attach = part.GetAttachmentNodes().First(n => n.Key == "node_attach");
        Assert.Equal(1.0 * part.NodeScale, attach.PosZ, 9); // attachNode of the default subtype (config units times the node scale)
        Assert.Equal(1.0 * part.NodeScale, part.WithB9Choices(Choose("Small")).GetAttachmentNodes().First(n => n.Key == "node_attach").PosX, 9); // the part's own
    }

    [Fact]
    public void Disabled_transforms_are_hidden_with_and_without_a_switch()
    {
        var plain = Catalogue.ByName["b9Plain"];
        Assert.Equal(new[] { "Cap", "Rim" }, plain.B9HiddenTransforms.OrderBy(t => t, StringComparer.Ordinal).ToArray());
        Assert.NotNull(plain.B9State);
        var engine = Catalogue.ByName["b9Engine"];
        Assert.Contains("AlwaysHidden", engine.B9HiddenTransforms);
        Assert.Contains("SmallBell", engine.B9HiddenTransforms); // the default is Big
        Assert.DoesNotContain("BigBell", engine.B9HiddenTransforms);
        Assert.Contains("AlwaysHidden", engine.WithB9Choices(Choose("Small")).B9HiddenTransforms);
    }

    [Fact]
    public void Switch_in_flight_is_read_per_module()
    {
        Assert.True(Catalogue.ByName["b9Engine"].B9Modules[0].SwitchInFlight);
        var text = Text.Replace("switchInFlight = True", "switchInFlight = False");
        Assert.False(PartCatalogue.FromText(text).ByName["b9Engine"].B9Modules[0].SwitchInFlight);
    }

    [Fact]
    public void The_disable_transform_and_ui_group_modules_count_as_implemented()
    {
        Assert.Contains("ModuleB9DisableTransform", B9PartSwitch.ImplementedModules);
        Assert.Contains("ModuleB9AssignUiGroups", B9PartSwitch.ImplementedModules);
    }
}
