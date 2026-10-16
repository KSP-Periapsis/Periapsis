// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Model;
using Periapsis.Data.Scene;

namespace Periapsis.Data.Tests;

/// <summary>
/// Plan 320: the launch pad's base (deck plate, trench and ramp top, the raised concrete under them) was extracted with its meshes all along, but a material that carries a stray
/// <c>_Cutoff</c> value was drawn as an alpha cutout and most of the pad vanished. The shader a material names decides how it is drawn, so the extractor resolves its name.
/// Corpus-backed: returns early when no install is present.
/// </summary>
public class PadBase320Tests
{
    private static FacilitySiteSource? Open()
    {
        var root = KspCorpus.InstallRoot;
        return root == null ? null : FacilitySiteSource.Open(root);
    }

    private static IEnumerable<ObjectNode> Walk(ObjectNode node)
    {
        yield return node;
        foreach (var child in node.Children)
            foreach (var n in Walk(child))
                yield return n;
    }

    [Fact]
    public void LaunchPadBase_HasMeshesAndShadersThatDoNotCutPixels()
    {
        var source = Open();
        if (source == null) return;

        var pad = source.Catalogue.Nodes.Single(n => n.Name == "LaunchPad");
        var result = source.Extract(FacilitySelection.ChosenTierRef(pad, 3));
        var nodes = Walk(result.RootNode!).ToList();

        // The base: the deck plate with the raised concrete under it (and its trench), the approach under the crawlerway ramp, the ramp top.
        var expected = new (string Name, int MinVertices, string Shader)[]
        {
            ("obj_pad", 1274, "KSP/Scenery/Bumped Specular"),
            ("launchpad_shoulders", 390, "KSP/Scenery/Diffuse"),
            ("launchpad_ramps", 372, "KSP/Scenery/Diffuse"),
        };
        foreach (var (name, minVertices, shader) in expected)
        {
            var node = nodes.Single(n => n.Name == name && n.Meshes.Any(m => !m.IsCollision));
            Assert.True(node.IsActive, name);
            var visual = node.Meshes.Where(m => !m.IsCollision).ToList();
            Assert.True(visual.Sum(m => m.VertexCount) >= minVertices, $"{name}: {visual.Sum(m => m.VertexCount)} vertices");
            Assert.True(result.MaterialsByGoName.TryGetValue(name, out var materials) && materials.Length > 0, $"{name}: no materials");
            foreach (var m in materials!)
            {
                Assert.NotNull(m.Material.ShaderName);
                Assert.Equal(MaterialFamily.Opaque, m.Material.Family);
                Assert.Contains(m.Material.ShaderName!, new[] { shader, "KSP/Scenery/Diffuse", "KSP/Scenery/Bumped Specular", "KSP/Scenery/Specular" });
            }
        }

        // The deck plate's own material carries a _Cutoff value its shader never reads: that is what cut the base away.
        var deck = result.MaterialsByGoName["obj_pad"].Single();
        Assert.Contains(deck.Material.Properties, p => p.Name == "_Cutoff");
        Assert.Equal("KSP/Scenery/Bumped Specular", deck.Material.ShaderName);

        // The grate over the trench is a real cutout (an engine built-in shader, resolved from the install's built-in resources).
        var grate = result.MaterialsByGoName["Launch Pad Grate"].Single();
        Assert.Equal(MaterialFamily.Cutout, grate.Material.Family);
    }

    [Fact]
    public void EveryFacilityMaterial_ResolvesItsShaderName_AndOnlyCutoutShadersCut()
    {
        var source = Open();
        if (source == null) return;

        int materials = 0, named = 0, cutoutFamily = 0, withCutoffValue = 0, cutoffValueNotCutout = 0;
        foreach (var node in source.Catalogue.Nodes.Where(n => n.Tiers != null))
        {
            foreach (var tier in new[] { 1, 2, 3 })
            {
                var result = source.Extract(FacilitySelection.ChosenTierRef(node, tier));
                foreach (var (_, entries) in result.MaterialsByGoName)
                {
                    foreach (var e in entries)
                    {
                        materials++;
                        if (e.Material.ShaderName != null) named++;
                        var hasCutoff = e.Material.Properties.Any(p => p.Name == "_Cutoff");
                        if (hasCutoff) withCutoffValue++;
                        if (e.Material.Family == MaterialFamily.Cutout) cutoutFamily++;
                        if (hasCutoff && e.Material.Family != MaterialFamily.Cutout) cutoffValueNotCutout++;
                    }
                }
            }
        }

        Assert.True(materials > 1000, $"{materials} materials");
        Assert.Equal(materials, named); // every material's shader resolves to a named Shader object: no pointer is left unread
        Assert.True(cutoutFamily > 0);
        // Most materials that carry a _Cutoff value are not cutouts: reading the value instead of the shader cut every one of them.
        Assert.True(cutoffValueNotCutout > cutoutFamily, $"{cutoffValueNotCutout} _Cutoff materials are not cutouts against {cutoutFamily} that are ({withCutoffValue} carry the value)");
    }

    [Fact]
    public void ShaderObjectName_ReadsEveryPlayerFileShader()
    {
        var root = KspCorpus.InstallRoot;
        if (root == null) return;

        var identity = Periapsis.Data.Shaders.ShaderBundleBuilder.ReadPlayerShaderIdentity(root);
        int shaders = 0, named = 0;
        string? deckShader = null;
        foreach (var file in identity.ShaderFiles)
        {
            var sf = SerializedFile.Open(file);
            foreach (var o in sf.Objects)
            {
                if (sf.Types[o.TypeId].ClassId != Periapsis.Data.Shaders.ShaderBundleBuilder.ShaderClassId) continue;
                shaders++;
                var name = ShaderObjectName.Read(sf.ReadObjectBytes(o));
                if (!string.IsNullOrEmpty(name)) named++;
                if (Path.GetFileName(file) == "sharedassets0.assets" && o.PathId == 1911) deckShader = name;
            }
        }

        Assert.Equal(243, shaders);
        Assert.Equal(shaders, named);
        Assert.Equal("KSP/Scenery/Bumped Specular", deckShader);
    }

    [Fact]
    public void FamilyFromShaderName_ReadsTheEnginesCutoutFamily()
    {
        Assert.Equal(MaterialFamily.Cutout, Periapsis.Data.Model.MuMeshExtractor.FamilyFromShaderName("Legacy Shaders/Transparent/Cutout/Bumped Diffuse"));
        Assert.Equal(MaterialFamily.Cutout, Periapsis.Data.Model.MuMeshExtractor.FamilyFromShaderName("KSP/Alpha/Cutoff Bumped"));
        Assert.Equal(MaterialFamily.Opaque, Periapsis.Data.Model.MuMeshExtractor.FamilyFromShaderName("KSP/Scenery/Bumped Specular"));
        Assert.Equal(MaterialFamily.Transparent, Periapsis.Data.Model.MuMeshExtractor.FamilyFromShaderName("Legacy Shaders/Transparent/Diffuse"));
    }
}
