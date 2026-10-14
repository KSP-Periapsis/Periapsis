// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Config;

namespace Periapsis.Data.Tests;

public class ConfigParserTests
{
    [Fact]
    public void Parses_simple_node_and_pairs()
    {
        var text = "PART\r\n{\r\n\tname = foo\r\n\tmass = 0.075\r\n}\r\n";
        var result = ConfigParser.Parse(text);
        Assert.True(result.Success, string.Join("; ", result.Diagnostics));
        var file = result.File!;
        Assert.Single(file.Elements);
        var part = Assert.IsType<ConfigNode>(file.Elements[0]);
        Assert.Equal("PART", part.Name);
        Assert.Equal(2, part.Children.Count);
        Assert.Equal("foo", Assert.IsType<ConfigPair>(part.Children[0]).Value);
        Assert.Equal("0.075", Assert.IsType<ConfigPair>(part.Children[1]).Value);
    }

    [Fact]
    public void Strips_bom()
    {
        var text = "\uFEFFkey = value\n";
        var result = ConfigParser.Parse(text);
        Assert.True(result.Success);
        Assert.Equal("value", Assert.IsType<ConfigPair>(result.File!.Elements[0]).Value);
    }

    [Fact]
    public void Strips_utf8_bom_bytes()
    {
        var bytes = new byte[] { 0xEF, 0xBB, 0xBF }
            .Concat(System.Text.Encoding.UTF8.GetBytes("a = b\n"))
            .ToArray();
        var result = ConfigParser.Parse(bytes);
        Assert.True(result.Success);
        Assert.Equal("b", Assert.IsType<ConfigPair>(result.File!.Elements[0]).Value);
    }

    [Fact]
    public void Comment_stripping_precedes_kv_split()
    {
        var text = "title = #autoLOC_500442 //#autoLOC_500442 = LV-T45 \"Swivel\"\n";
        var result = ConfigParser.Parse(text);
        Assert.True(result.Success);
        var pair = Assert.IsType<ConfigPair>(result.File!.Elements[0]);
        Assert.Equal("title", pair.Key);
        Assert.Equal("#autoLOC_500442", pair.Value);
    }

    [Fact]
    public void Empty_values_are_present_empty_strings()
    {
        var text = "landedAt = \nflag = \n";
        var result = ConfigParser.Parse(text);
        Assert.True(result.Success);
        Assert.Equal(2, result.File!.Elements.Count);
        Assert.Equal("", Assert.IsType<ConfigPair>(result.File.Elements[0]).Value);
        Assert.Equal("", Assert.IsType<ConfigPair>(result.File.Elements[1]).Value);
    }

    [Fact]
    public void Duplicate_keys_preserve_order()
    {
        var text = "curve\n{\n\tkey = 0 320\n\tkey = 1 250\n\tkey = 6 0.001\n}\n";
        var result = ConfigParser.Parse(text);
        Assert.True(result.Success);
        var node = Assert.IsType<ConfigNode>(result.File!.Elements[0]);
        var values = node.GetValues("key");
        Assert.Equal(new[] { "0 320", "1 250", "6 0.001" }, values);
    }

    [Fact]
    public void File_scope_pairs_allowed()
    {
        var text = "ship = My Ship\nversion = 1.12\nPART\n{\n\tpart = foo_1\n}\n";
        var result = ConfigParser.Parse(text);
        Assert.True(result.Success, string.Join("; ", result.Diagnostics));
        Assert.Equal(3, result.File!.Elements.Count);
        Assert.IsType<ConfigPair>(result.File.Elements[0]);
        Assert.IsType<ConfigPair>(result.File.Elements[1]);
        Assert.IsType<ConfigNode>(result.File.Elements[2]);
    }

    [Fact]
    public void Braces_as_tokens_same_line_as_name()
    {
        var text = "\tMODEL {\n\t\tmodel = Squad/Parts/x\n\t}\n";
        var result = ConfigParser.Parse(text);
        Assert.True(result.Success, string.Join("; ", result.Diagnostics));
        var model = Assert.IsType<ConfigNode>(result.File!.Elements[0]);
        Assert.Equal("MODEL", model.Name);
        Assert.Single(model.Children);
    }

    [Fact]
    public void Multiple_closing_braces_on_same_line()
    {
        // Two nested nodes closed on one line: } }
        var text = "A\n{\n\tB\n\t{\n\t\tx = 1\n\t} }\n";
        var result = ConfigParser.Parse(text);
        Assert.True(result.Success, string.Join("; ", result.Diagnostics));
        var a = Assert.IsType<ConfigNode>(result.File!.Elements[0]);
        Assert.Equal("A", a.Name);
        var b = Assert.IsType<ConfigNode>(a.Children[0]);
        Assert.Equal("B", b.Name);
        Assert.Equal("1", Assert.IsType<ConfigPair>(b.Children[0]).Value);
    }

    [Fact]
    public void Surplus_closing_brace_at_file_scope_is_warning_not_error()
    {
        var text = "GAME\n{\n\tversion = 1\n}\n}\n";
        var result = ConfigParser.Parse(text);
        Assert.True(result.Success, string.Join("; ", result.Diagnostics));
        Assert.True(result.HasWarnings);
        Assert.Contains(result.Diagnostics, d => d.Severity == ConfigDiagnosticSeverity.Warning && d.Message.Contains("Surplus"));
        Assert.Single(result.File!.Elements);
    }

    [Fact]
    public void Nested_depth_nine_supported()
    {
        // Build N0 { N1 { ... N8 { k = v } } }
        var open = string.Concat(Enumerable.Range(0, 9).Select(i => $"N{i}\n{{\n"));
        var close = string.Concat(Enumerable.Repeat("}\n", 9));
        var text = open + "k = v\n" + close;
        var result = ConfigParser.Parse(text);
        Assert.True(result.Success, string.Join("; ", result.Diagnostics));

        ConfigElement el = result.File!.Elements[0];
        for (var i = 0; i < 9; i++)
        {
            var node = Assert.IsType<ConfigNode>(el);
            Assert.Equal($"N{i}", node.Name);
            el = node.Children[0];
        }
        Assert.Equal("v", Assert.IsType<ConfigPair>(el).Value);
    }

    [Fact]
    public void Hash_keys_and_hyphen_node_names()
    {
        var text = "Localization\n{\n\ten-us\n\t{\n\t\t#autoLOC_1 = Hello\n\t}\n}\n";
        var result = ConfigParser.Parse(text);
        Assert.True(result.Success, string.Join("; ", result.Diagnostics));
        var loc = Assert.IsType<ConfigNode>(result.File!.Elements[0]);
        var en = Assert.IsType<ConfigNode>(loc.Children[0]);
        Assert.Equal("en-us", en.Name);
        var pair = Assert.IsType<ConfigPair>(en.Children[0]);
        Assert.Equal("#autoLOC_1", pair.Key);
        Assert.Equal("Hello", pair.Value);
    }

    [Fact]
    public void Preserves_internal_tabs_in_values()
    {
        var text = "proxy = 0, 0, 0,\t0.06, 0.01, 0.06\n";
        var result = ConfigParser.Parse(text);
        Assert.True(result.Success);
        var v = Assert.IsType<ConfigPair>(result.File!.Elements[0]).Value;
        Assert.Contains('\t', v);
    }

    [Fact]
    public void Indentation_is_not_structural()
    {
        // Child at column zero while parent is open
        var text = "PARENT\n{\nCHILD\n{\nx = 1\n}\n}\n";
        var result = ConfigParser.Parse(text);
        Assert.True(result.Success, string.Join("; ", result.Diagnostics));
        var parent = Assert.IsType<ConfigNode>(result.File!.Elements[0]);
        var child = Assert.IsType<ConfigNode>(parent.Children[0]);
        Assert.Equal("CHILD", child.Name);
    }

    [Fact]
    public void Empty_key_line_is_tolerated_with_warning()
    {
        // Stock RotorEngine_02 ships a lone `==` line.
        var text = "RESOURCE\n{\nname = LiquidFuel\n==\n}\n";
        var result = ConfigParser.Parse(text);
        Assert.True(result.Success, string.Join("; ", result.Diagnostics));
        Assert.True(result.HasWarnings);
        var node = Assert.IsType<ConfigNode>(result.File!.Elements[0]);
        Assert.Contains(node.Pairs, p => p.Key == "" && p.Value == "=");
    }

    [Fact]
    public void Bare_token_without_brace_is_tolerated_with_warning()
    {
        // Stock liquidEngineMainsail_v2 has orphaned `fxOriginalOffset`.
        var text = "MODULE\n{\nname = ModuleEngines\nfxOriginalOffset\nmaxThrust = 1500\n}\n";
        var result = ConfigParser.Parse(text);
        Assert.True(result.Success, string.Join("; ", result.Diagnostics));
        Assert.True(result.HasWarnings);
        var node = Assert.IsType<ConfigNode>(result.File!.Elements[0]);
        Assert.Equal(2, node.Pairs.Count());
        Assert.Equal("1500", node.GetValues("maxThrust").Single());
    }

    [Fact]
    public void Trailing_comma_after_node_is_tolerated()
    {
        // Stock CometDefs uses `},` between sibling nodes.
        var text = "ROOT\n{\nA\n{\nx = 1\n},\nB\n{\ny = 2\n}\n}\n";
        var result = ConfigParser.Parse(text);
        Assert.True(result.Success, string.Join("; ", result.Diagnostics));
        var root = Assert.IsType<ConfigNode>(result.File!.Elements[0]);
        Assert.Equal(2, root.Nodes.Count());
        Assert.Equal("A", root.Nodes.First().Name);
        Assert.Equal("B", root.Nodes.Skip(1).First().Name);
    }

    [Fact]
    public void Keys_may_contain_double_slash_url_substrings()
    {
        // Modded saves use full assembly identity strings as LoaderInfo keys.
        var text =
            "System.Buffers v4.0.3.0 @SrcCode: https://github.com/dotnet/corefx = True\n";
        var result = ConfigParser.Parse(text);
        Assert.True(result.Success, string.Join("; ", result.Diagnostics));
        var pair = Assert.IsType<ConfigPair>(result.File!.Elements[0]);
        Assert.Contains("https://", pair.Key, StringComparison.Ordinal);
        Assert.Equal("True", pair.Value);
    }

    [Fact]
    public void Node_name_with_trailing_line_comment()
    {
        var text = "ionTailColors// Colors list\n{\n\tchanceWeight = 25\n}\n";
        var result = ConfigParser.Parse(text);
        Assert.True(result.Success, string.Join("; ", result.Diagnostics));
        Assert.Equal("ionTailColors", Assert.IsType<ConfigNode>(result.File!.Elements[0]).Name);
    }
}
