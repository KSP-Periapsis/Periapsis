// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Config;
using Periapsis.Data.Content;
using Periapsis.Data.Parts;
using Xunit;

namespace Periapsis.Data.Tests;

/// <summary>Plan 1388: what a modded install needs from the config layer: the stock module set before patches, no-break-space indentation, an unclosed node, comma name lists.</summary>
public sealed class ModConfigTolerance
{
    private static string Temp(params (string Path, string Text)[] files)
    {
        var root = Path.Combine(Path.GetTempPath(), "periapsis-1388-" + Guid.NewGuid().ToString("N"));
        foreach (var (path, text) in files)
        {
            var full = Path.Combine(root, path);
            Directory.CreateDirectory(Path.GetDirectoryName(full)!);
            File.WriteAllText(full, text);
        }
        return root;
    }

    [Fact]
    public void A_plugin_module_patched_onto_a_stock_part_is_not_known()
    {
        var root = Temp(
            ("Squad/Parts/a.cfg", "PART { name = stockA\n MODULE { name = ModuleEngines } }"),
            ("ModX/Parts/b.cfg", "PART { name = modB\n MODULE { name = ModuleHeatPlugin } }"),
            ("ModX/Patch.cfg", "@PART[stockA] { MODULE { name = ModuleHeatPlugin } }"));
        try
        {
            var (cat, errors) = PartCatalogue.FromDatabase(ConfigDatabase.Build(root));
            Assert.Empty(errors);
            Assert.True(cat.Modules.IsKnown("ModuleEngines"));
            Assert.False(cat.Modules.IsKnown("ModuleHeatPlugin"));
            var unsupported = Assert.Single(cat.Modules.Unsupported);
            Assert.Equal(new[] { "modB", "stockA" }, unsupported.Parts);
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public void No_break_space_indentation_and_an_unclosed_node_parse()
    {
        var text = "Localization\n{\n  it-it\n  {\n    #LOC_x = y\n  }\n}\n@PART[p]\n{\n  @NODE\n  {\n    @name = n\n  ]\n!MODULE[M] {}\n}\n";
        var result = ConfigParser.Parse(text);
        Assert.True(result.Success);
        Assert.NotNull(result.File);
        var loc = Assert.Single(result.File!.Nodes, n => n.Name == "Localization");
        Assert.Single(loc.Nodes, n => n.Name == "it-it");
    }

    [Fact]
    public void A_comma_separated_name_list_matches_each_name()
    {
        var root = Temp(
            ("Squad/Parts/a.cfg", "PART { name = aaa\n x = 1 }\nPART { name = bbb\n x = 1 }\nPART { name = ccc-1\n x = 1 }\nPART { name = ddd\n x = 1 }"),
            ("ModX/Patch.cfg", "@PART[aaa,ccc-*,bbb] { @x = 2 }"));
        try
        {
            var db = ConfigDatabase.Build(root);
            var xs = db.TopLevel("PART").ToDictionary(n => n.Node.GetValues("name")[0], n => n.Node.GetValues("x")[0]);
            Assert.Equal("2", xs["aaa"]);
            Assert.Equal("2", xs["bbb"]);
            Assert.Equal("2", xs["ccc-1"]);
            Assert.Equal("1", xs["ddd"]);
        }
        finally { Directory.Delete(root, true); }
    }
}
