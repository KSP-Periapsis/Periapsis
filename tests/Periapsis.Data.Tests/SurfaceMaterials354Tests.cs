// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Model;
using Periapsis.Data.Scene;
using Periapsis.Data.Shaders;

namespace Periapsis.Data.Tests;

/// <summary>
/// Plan 354: placed-scenery materials are composited by the shader they name (<see cref="SceneryMaterialRules"/>), not drawn as solids. The island airfield's tower beacon (a
/// <c>MaskedTexture</c> flare) was a big red square and its decal was a solid patch. Rule tests need no install; the corpus tests return early without one.
/// </summary>
public class SurfaceMaterials354Tests
{
    private static MaterialData Material(string? shader, string name = "m", MaterialFamily family = MaterialFamily.Opaque, params MaterialProperty[] props) =>
        new(name, shader, props, family: family);

    private static MaterialProperty Scalar(string name, float value) => new(name, MaterialPropertyKind.Scalar, new[] { value });

    [Theory]
    [InlineData("KSP/Scenery/Decal/Blended", SceneryDraw.DecalBlend)]
    [InlineData("MaskedTexture", SceneryDraw.AlphaBlend)]
    [InlineData("KSP/Scenery/Decal/Multiply", SceneryDraw.Multiply)]
    [InlineData("KSP/Scenery/Diffuse Multiply", SceneryDraw.Opaque)]
    [InlineData("KSP/Scenery/Diffuse Multiply (Fixed UV)", SceneryDraw.Opaque)]
    [InlineData("KSP/Scenery/Bumped Specular", SceneryDraw.Opaque)]
    [InlineData("KSP/Scenery/Diffuse", SceneryDraw.Opaque)]
    [InlineData("Shader Forge/Monolith", SceneryDraw.Opaque)]
    public void TheShaderName_DecidesTheDrawMode(string shader, SceneryDraw expected) =>
        Assert.Equal(expected, SceneryMaterialRules.DrawOf(Material(shader, family: MuMeshExtractor.FamilyFromShaderName(shader))));

    [Fact]
    public void ADecalThatIsNotNamedDecal_IsStillADecal_AndANamedOneWithoutAShaderName_Stays()
    {
        Assert.Equal(SceneryDraw.DecalBlend, SceneryMaterialRules.DrawOf(Material("KSP/Scenery/Decal/Blended", name: "model_island_ap_exterior_v46_structures")));
        Assert.Equal(SceneryDraw.DecalBlend, SceneryMaterialRules.DrawOf(Material(null, name: "launchpad_decal")));
    }

    [Fact]
    public void AStrayCutoffValue_DoesNotMakeACutout()
    {
        var m = Material("KSP/Scenery/Bumped Specular", props: Scalar("_Cutoff", 0.48f));
        Assert.Equal(SceneryDraw.Opaque, SceneryMaterialRules.DrawOf(m));
        Assert.Equal(SceneryDraw.Cutout, SceneryMaterialRules.DrawOf(Material("KSP/Alpha/Cutoff Bumped", family: MaterialFamily.Cutout)));
    }

    [Theory]
    [InlineData(0f, SceneryDraw.Opaque)]
    [InlineData(1f, SceneryDraw.Cutout)]
    [InlineData(2f, SceneryDraw.AlphaBlend)]
    [InlineData(3f, SceneryDraw.AlphaBlend)]
    public void TheStandardShadersRenderingMode_Decides(float mode, SceneryDraw expected) =>
        Assert.Equal(expected, SceneryMaterialRules.DrawOf(Material("Standard", props: Scalar("_Mode", mode))));

    [Fact]
    public void TextureTiling_IsReadFromTheMaterial_AndDefaultsToIdentity()
    {
        var m = Material("KSP/Scenery/Specular", props: new MaterialProperty("_MainTex", MaterialPropertyKind.Texture, new[] { 6f, 6f, 0.25f, 0f }, 0));
        Assert.Equal((6f, 6f, 0.25f, 0f), SceneryMaterialRules.TilingOf(m, "_MainTex"));
        Assert.Equal((1f, 1f, 0f, 0f), SceneryMaterialRules.TilingOf(m, "_BumpMap"));
    }

    [Fact]
    public void BlendSummary_ClassifiesTheEnginesFactors()
    {
        Assert.True(new ShaderBlendSummary(5, 10, 0, true).IsAlphaOverlay);
        Assert.False(new ShaderBlendSummary(5, 10, 1, false).IsAlphaOverlay);
        Assert.True(new ShaderBlendSummary(0, 3, 0, true).IsMultiply);
        Assert.True(new ShaderBlendSummary(1, 1, 0, true).IsAdditive);
    }

    /// <summary>
    /// The rule is a name rule (cheap at run time); this pins it to the shaders' own render state. Over every shader a placed object's material names that the player files carry, a shader
    /// that blends by alpha in the transparent queue is exactly what the rule calls a decal or alpha blend, a product blend is a multiply, an additive blend is additive.
    /// </summary>
    [Fact]
    public void TheRule_AgreesWithTheShadersOwnBlendState_OverEveryPlacedObjectsShader()
    {
        if (KspCorpus.InstallRoot is not { } root || SurfaceObjectSource.Open(root) is not { } source)
            return;
        var materials = new Dictionary<string, MaterialData>(StringComparer.Ordinal);
        foreach (var record in source.Records)
        {
            foreach (var entries in source.Extract(record).MaterialsByGoName.Values)
            {
                foreach (var e in entries.Where(e => e.Material.ShaderName is not null))
                    materials.TryAdd(e.Material.ShaderName!, e.Material);
            }
        }
        Assert.True(materials.Count >= 15, $"{materials.Count} shader names");
        var states = ShaderBundleBuilder.ReadParsedShaders(root)
            .GroupBy(s => s.Name).ToDictionary(g => g.Key, g => ShaderBlendSummary.Read(g.First().Parsed));
        var checkedShaders = 0;
        var notInPlayerFiles = new List<string>();
        foreach (var (name, material) in materials)
        {
            if (!states.TryGetValue(name, out var state) || state is not { } s)
            {
                notInPlayerFiles.Add(name); // the engine's own built-in shaders (Standard, Legacy) live outside the player files
                continue;
            }
            checkedShaders++;
            var draw = SceneryMaterialRules.DrawOf(material);
            var overlay = draw is SceneryDraw.DecalBlend or SceneryDraw.AlphaBlend;
            Assert.True(s.IsAlphaOverlay == overlay, $"{name}: blend {s.SrcBlend}>{s.DstBlend}, transparent queue {s.TransparentQueue}; rule says {draw}");
            Assert.True(s.IsMultiply == (draw == SceneryDraw.Multiply), $"{name}: multiply blend {s.IsMultiply}; rule says {draw}");
            if (s.IsAdditive)
                Assert.Equal(SceneryDraw.Additive, draw);
        }
        Assert.True(checkedShaders >= 10, $"only {checkedShaders} of {materials.Count} shaders had a state to check; not in the player files: {string.Join(", ", notInPlayerFiles)}");
    }

    /// <summary>The island's tower beacon and the mobile pads' lamps are <c>MaskedTexture</c> flares: all of them are alpha blends now, none a solid.</summary>
    [Fact]
    public void TheFlares_AreAlphaBlended_AndTheIslandDecalIsADecal()
    {
        if (KspCorpus.InstallRoot is not { } root || SurfaceObjectSource.Open(root) is not { } source)
            return;
        var flares = 0;
        var decals = 0;
        foreach (var record in source.Records.Where(r => r.Name == "IslandAirfield" || r.Name.EndsWith("_Launch_Site", StringComparison.Ordinal)))
        {
            foreach (var entries in source.Extract(record).MaterialsByGoName.Values)
            {
                foreach (var e in entries)
                {
                    var draw = SceneryMaterialRules.DrawOf(e.Material);
                    if (e.Material.ShaderName == "MaskedTexture")
                    {
                        flares++;
                        Assert.Equal(SceneryDraw.AlphaBlend, draw);
                    }
                    if (e.Material.ShaderName == "KSP/Scenery/Decal/Blended")
                    {
                        decals++;
                        Assert.Equal(SceneryDraw.DecalBlend, draw);
                    }
                }
            }
        }
        Assert.True(flares >= 9, $"{flares} flares");
        Assert.True(decals >= 2, $"{decals} decals");
    }
}
