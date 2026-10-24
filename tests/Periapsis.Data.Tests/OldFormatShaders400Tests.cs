// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Text.RegularExpressions;
using Periapsis.Data.Model;
using Periapsis.Data.Parts;
using Periapsis.Data.Shaders;
using Xunit;
using Xunit.Abstractions;

namespace Periapsis.Data.Tests;

/// <summary>Plan 400: an old-format material index resolves to the install's own shader, pinned against the shipped files.</summary>
public class OldFormatShaders400Tests
{
    private readonly ITestOutputHelper _out;
    public OldFormatShaders400Tests(ITestOutputHelper o) => _out = o;

    private static IEnumerable<(string File, ModelExtract Model)> Models(string root)
    {
        foreach (var f in Directory.GetFiles(Path.Combine(root, "GameData"), "*.mu", SearchOption.AllDirectories))
        {
            ModelExtract e;
            try { e = MuMeshExtractor.ExtractFile(f); } catch { continue; }
            yield return (f, e);
        }
    }

    [Theory]
    [InlineData(1, "KSP/Diffuse", MaterialFamily.Opaque)]
    [InlineData(2, "KSP/Specular", MaterialFamily.Opaque)]
    [InlineData(7, "KSP/Emissive/Bumped Specular", MaterialFamily.Opaque)]
    [InlineData(8, "KSP/Alpha/Cutoff", MaterialFamily.Cutout)]
    [InlineData(9, "KSP/Alpha/Cutoff Bumped", MaterialFamily.Cutout)]
    [InlineData(10, "KSP/Alpha/Translucent", MaterialFamily.Transparent)]
    [InlineData(11, "KSP/Alpha/Translucent Specular", MaterialFamily.Transparent)]
    [InlineData(12, "KSP/Alpha/Unlit Transparent", MaterialFamily.Transparent)]
    [InlineData(13, "KSP/Unlit", MaterialFamily.Unlit)]
    [InlineData(15, "KSP/Particles/Additive", MaterialFamily.Additive)]
    public void An_index_names_its_shader_and_the_family_follows_the_name(int index, string name, MaterialFamily family)
    {
        Assert.Equal(name, OldFormatShaders.NameOf(index));
        Assert.Equal(family, MuMeshExtractor.FamilyFromShaderName(OldFormatShaders.NameOf(index)));
    }

    [Fact]
    public void The_indices_of_the_layout_table_all_have_a_name_and_14_is_only_a_mod_pack_index()
    {
        // Plan 629: 14 never occurs in the stock install; one part pack's models use it (payload 40 bytes), so it has a name [H] and a layout.
        Assert.Equal(new[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15 }, OldFormatShaders.Indices.OrderBy(i => i).ToArray());
        Assert.Equal(MaterialFamily.Transparent, MuMeshExtractor.FamilyFromShaderName(OldFormatShaders.NameOf(14)));
    }

    /// <summary>Every old-format material's payload properties are declared by the named shader's own property sheet, in the install's compiled shaders.</summary>
    [Fact]
    public void Every_old_material_property_is_declared_by_the_shader_its_index_names()
    {
        var root = KspCorpus.InstallRoot;
        if (root == null) return;
        // type: 0 colour, 1 vector, 2 float, 3 range, 4 texture
        var sheets = new Dictionary<string, Dictionary<string, int>>();
        foreach (var (name, _, _, parsed) in ShaderBundleBuilder.ReadParsedShaders(root))
        {
            if (sheets.ContainsKey(name) || parsed["m_PropInfo"] is not TypeTreeStruct info || info["m_Props"] is not System.Collections.IList props) continue;
            var d = new Dictionary<string, int>();
            foreach (var p in props.OfType<TypeTreeStruct>()) d[p["m_Name"]!.ToString()!] = Convert.ToInt32(p["m_Type"]);
            sheets[name] = d;
        }
        int materials = 0, properties = 0;
        var perIndex = new SortedDictionary<int, int>();
        foreach (var (file, e) in Models(root))
            foreach (var m in e.Materials.Where(m => m.ShaderIndex is not null))
            {
                materials++;
                var shader = m.ResolvedShaderName!;
                Assert.True(sheets.TryGetValue(shader, out var sheet), $"{shader} (index {m.ShaderIndex}) is not a shader of the install");
                foreach (var p in m.Properties)
                {
                    properties++;
                    Assert.True(sheet!.TryGetValue(p.Name, out var type), $"{Path.GetFileName(file)} {m.Name}: {shader} declares no {p.Name}");
                    var ok = p.Kind switch
                    {
                        MaterialPropertyKind.Texture => type == 4,
                        MaterialPropertyKind.Color => type is 0 or 1,
                        _ => type is 2 or 3,
                    };
                    Assert.True(ok, $"{shader}.{p.Name}: kind {p.Kind} against declared type {type}");
                }
                perIndex[m.ShaderIndex!.Value] = perIndex.GetValueOrDefault(m.ShaderIndex.Value) + 1;
            }
        _out.WriteLine($"old-format materials {materials}, properties {properties}, all declared by the named shader; per index {string.Join(", ", perIndex.Select(kv => $"{kv.Key}:{kv.Value}"))}");
        Assert.Equal(371, materials);
    }

    /// <summary>The same surface in both forms carries the same values and the shader the index names (the strongest evidence: values equal to the third decimal).</summary>
    [Theory]
    [InlineData("navSphere2", 2, "_SpecColor")]
    [InlineData("Nacelles", 6, "_SpecColor")]
    [InlineData("CamSat", 7, "_EmissiveColor")]
    [InlineData("ProgradeVector", 12, "_Color")]
    [InlineData("RetrogradeVector", 12, "_Color")]
    [InlineData("NormalVector", 12, "_Color")]
    public void A_surface_in_both_forms_has_the_named_shader_and_equal_values(string material, int index, string property)
    {
        var root = KspCorpus.InstallRoot;
        if (root == null) return;
        var olds = new List<float[]>();
        var named = new List<float[]>();
        foreach (var (_, e) in Models(root))
            foreach (var m in e.Materials.Where(m => m.Name == material))
            {
                var p = m.Properties.FirstOrDefault(x => x.Name == property && x.Floats is not null);
                if (p is null) continue;
                if (m.ShaderIndex == index) olds.Add(p.Floats!);
                else if (m.ShaderName == OldFormatShaders.NameOf(index)) named.Add(p.Floats!);
            }
        Assert.NotEmpty(olds);
        Assert.NotEmpty(named);
        Assert.Contains(olds, o => named.Any(n => n.Length == o.Length && n.Zip(o, (a, b) => Math.Abs(a - b) < 2e-3f).All(x => x)));
    }

    /// <summary>Index 11: the specular colour is grey in 6 of 6 under the corrected layout; the old reading (colour one word early) was grey in 3 of 6.</summary>
    [Fact]
    public void Index_11_reads_a_grey_specular_colour_in_every_material()
    {
        var root = KspCorpus.InstallRoot;
        if (root == null) return;
        int n = 0;
        foreach (var (_, e) in Models(root))
            foreach (var m in e.Materials.Where(m => m.ShaderIndex == 11))
            {
                n++;
                var c = m.Properties.First(p => p.Name == "_SpecColor").Floats!;
                Assert.True(Math.Abs(c[0] - c[1]) < 1e-4f && Math.Abs(c[1] - c[2]) < 1e-4f, $"{m.Name}: ({c[0]}, {c[1]}, {c[2]})");
                Assert.InRange(c[3], 0f, 1f);
            }
        Assert.Equal(6, n);
    }

    [Fact]
    public void The_surface_reads_specular_and_roughness_from_the_properties()
    {
        var m = new MaterialData("m", "KSP/Specular", new[]
        {
            new MaterialProperty("_SpecColor", MaterialPropertyKind.Color, new[] { 0.6f, 0.6f, 0.6f, 1f }),
            new MaterialProperty("_Shininess", MaterialPropertyKind.Scalar, new[] { 0.4f }),
        }, null, MaterialFamily.Opaque);
        var s = PartMaterialRules.Describe(m);
        Assert.Equal(0.6f, s.SpecularStrength!.Value, 4);
        // exponent 128 * 0.4 = 51.2, alpha = sqrt(2 / 53.2) = 0.1939
        Assert.Equal(0.1939f, s.Roughness!.Value, 3);
        // a glossier material is smoother
        var glossy = PartMaterialRules.Describe(new MaterialData("g", "KSP/Specular", new[]
        {
            new MaterialProperty("_SpecColor", MaterialPropertyKind.Color, new[] { 1f, 1f, 1f, 1f }),
            new MaterialProperty("_Shininess", MaterialPropertyKind.Scalar, new[] { 1f }),
        }, null, MaterialFamily.Opaque));
        Assert.True(glossy.Roughness < s.Roughness);
        // no names, no highlight
        Assert.Null(PartMaterialRules.Describe(new MaterialData("d", "KSP/Diffuse", Array.Empty<MaterialProperty>(), null, MaterialFamily.Opaque)).Roughness);
    }

    /// <summary>The census: how many materials, models and part configs resolve through an old index, and what changed their drawing family.</summary>
    [Fact]
    public void Census_of_old_format_materials_models_and_parts()
    {
        var root = KspCorpus.InstallRoot;
        if (root == null) return;
        int models = 0, withOld = 0, materials = 0, oldMaterials = 0, familyChanged = 0, specular = 0;
        var oldModels = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (file, e) in Models(root))
        {
            models++;
            var any = false;
            foreach (var m in e.Materials)
            {
                materials++;
                if (m.ShaderIndex is null) continue;
                any = true;
                oldMaterials++;
                // the family the old table gave before plan 400: 12 was Unlit
                if (m.ShaderIndex == 12 && m.Family != MaterialFamily.Unlit) familyChanged++;
                if (PartMaterialRules.Describe(m).Roughness is not null) specular++;
            }
            if (any) { withOld++; oldModels.Add(Path.GetFullPath(file)); }
        }
        // part configs: PART blocks name their model by `mesh = x.mu` (beside the cfg, default model.mu) or a MODEL { model = path } node
        int parts = 0, partsOld = 0;
        var gameData = Path.Combine(root, "GameData");
        var meshLine = new Regex(@"^\s*mesh\s*=\s*(\S+)", RegexOptions.Multiline);
        var modelLine = new Regex(@"^\s*model\s*=\s*(\S+)", RegexOptions.Multiline);
        foreach (var cfg in Directory.GetFiles(gameData, "*.cfg", SearchOption.AllDirectories))
        {
            string text;
            try { text = File.ReadAllText(cfg); } catch { continue; }
            if (!Regex.IsMatch(text, @"^\s*PART\s*$", RegexOptions.Multiline) || !Regex.IsMatch(text, @"^\s*name\s*=", RegexOptions.Multiline)) continue;
            var dir = Path.GetDirectoryName(cfg)!;
            var candidates = new List<string>();
            foreach (Match mm in meshLine.Matches(text)) candidates.Add(Path.Combine(dir, mm.Groups[1].Value));
            foreach (Match mm in modelLine.Matches(text)) candidates.Add(Path.Combine(gameData, mm.Groups[1].Value.Replace('/', Path.DirectorySeparatorChar) + ".mu"));
            var resolved = candidates.Select(p => Path.GetFullPath(p)).Where(File.Exists).ToList();
            if (resolved.Count == 0 && File.Exists(Path.Combine(dir, "model.mu"))) resolved.Add(Path.GetFullPath(Path.Combine(dir, "model.mu")));
            if (resolved.Count == 0) continue;
            parts++;
            if (resolved.Any(oldModels.Contains)) partsOld++;
        }
        _out.WriteLine($"models {models}; with an old-format material {withOld}; materials {materials}, old-format {oldMaterials}; old-format with a specular colour and shininess {specular}; family changed (index 12 Unlit to Transparent) {familyChanged}; part configs with a model {parts}, of them using a model with an old-format material {partsOld}");
        Assert.Equal(260, withOld);
        Assert.Equal(371, oldMaterials);
    }
}
