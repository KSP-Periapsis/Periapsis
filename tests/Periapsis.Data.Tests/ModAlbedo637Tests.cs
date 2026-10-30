// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Text.RegularExpressions;
using Periapsis.Data.Content;
using Periapsis.Data.Model;
using Periapsis.Data.Parts;
using Periapsis.Data.Texture;
using Xunit.Abstractions;

namespace Periapsis.Data.Tests;

/// <summary>
/// Plan 637: the first picture of plan 629's FuelTanksPlus stack was light blue, which looked like a normal map drawn as the albedo. It was the hover highlight (a cyan overlay on the part under the cursor),
/// not a texture. This test is the check that settled the texture side: for every material of every part of a third-party folder, the texture bound as the albedo (<c>_MainTex</c>) is the one the model
/// names, resolved through the part's overrides, and is not a normal-map file; the albedo of a stock part resolves as it did before the resolver.
/// </summary>
[Trait("Tier", "Install")]
public class ModAlbedo637Tests
{
    private static readonly Regex NormalName = new(@"(_n|_nrm|_nm|_normal|_bump|normal|bump)(map)?(\.|$)", RegexOptions.IgnoreCase);

    private readonly ITestOutputHelper _out;

    public ModAlbedo637Tests(ITestOutputHelper output) => _out = output;

    private static bool IsStock(PartDefinition p) =>
        p.SourceNode.SourceFile is { } s && (s.StartsWith("Squad/", StringComparison.OrdinalIgnoreCase) || s.StartsWith("SquadExpansion/", StringComparison.OrdinalIgnoreCase));

    [InstallFact]
    public void Every_albedo_of_a_third_party_part_is_the_texture_the_model_names_and_none_is_a_normal_map()
    {
        var real = KspCorpus.RealInstallRoot;
        if (real == null || !ModFolderReport.HasModFolders(Path.Combine(real, "GameData")))
            return;
        var gameData = Path.Combine(real, "GameData");
        var catalogue = PartCatalogue.FromDatabase(ConfigDatabase.ForInstall(real)).Catalogue;
        foreach (var group in catalogue.Parts.Where(p => !IsStock(p)).GroupBy(p => p.SourceNode.SourceFile!.Split('/')[0]))
        {
            int parts = 0, materials = 0, textured = 0, overridden = 0, changedByResolver = 0, normalLike = 0, bumpAsMain = 0;
            var examples = new List<string>();
            foreach (var part in group)
            {
                var resolution = PartModelPathResolver.Resolve(part, gameData);
                if (resolution is null || !File.Exists(resolution.Value.Path))
                    continue;
                parts++;
                var model = MuMeshExtractor.ExtractFile(resolution.Value.Path);
                var dir = Path.GetDirectoryName(resolution.Value.Path)!;
                var map = PartTextureMap.Read(part, gameData);
                foreach (var material in model.Materials)
                {
                    materials++;
                    var main = material.Properties.FirstOrDefault(p => p.Name == "_MainTex" && p.TextureIndex is not null);
                    if (main is null)
                        continue;
                    textured++;
                    var reference = model.TextureRefs[main.TextureIndex!.Value];
                    var before = PartTextureMap.Resolve(dir, reference, map);
                    var after = PartAssetResolver.ResolveTexture(dir, reference, map);
                    if (map.ContainsKey(Path.GetFileNameWithoutExtension(reference)))
                        overridden++;
                    if (!string.Equals(before.ResolvedPath, after.ResolvedPath, StringComparison.OrdinalIgnoreCase))
                    {
                        changedByResolver++;
                        examples.Add($"{part.Name}: {reference} {before.ResolvedPath} -> {after.ResolvedPath}");
                    }
                    if (after.ResolvedPath is { } path && NormalName.IsMatch(Path.GetFileName(path)))
                    {
                        normalLike++;
                        examples.Add($"{part.Name}: albedo {path} looks like a normal map");
                    }
                    // The albedo slot must not be the model's bump slot: a material whose _MainTex index equals its _BumpMap index would draw the normal map as colour.
                    if (material.Properties.FirstOrDefault(p => p.Name == "_BumpMap" && p.TextureIndex is not null)?.TextureIndex == main.TextureIndex)
                        bumpAsMain++;
                }
            }
            _out.WriteLine($"{group.Key}: {parts} parts, {materials} materials, {textured} with an albedo; albedo overridden by the part's texture lines {overridden}; albedo changed by the resolver {changedByResolver}; albedo file named like a normal map {normalLike}; albedo slot equal to the bump slot {bumpAsMain}");
            foreach (var e in examples.Take(10))
                _out.WriteLine("  " + e);
            Assert.Equal(0, changedByResolver);
            Assert.Equal(0, normalLike);
            Assert.Equal(0, bumpAsMain);
        }
    }

    /// <summary>The stock install's albedo resolution is the beside-the-model rule, as before the resolver (a stock model never takes the URL or file-name rules).</summary>
    [InstallFact]
    public void A_stock_albedo_resolves_as_before_the_resolver()
    {
        var root = KspCorpus.InstallRoot;
        if (root == null)
            return;
        var gameData = Path.Combine(root, "GameData");
        var catalogue = PartCatalogue.FromDatabase(ConfigDatabase.ForInstall(root)).Catalogue;
        int parts = 0, textured = 0, changed = 0;
        foreach (var part in catalogue.Parts)
        {
            var resolution = PartModelPathResolver.Resolve(part, gameData);
            if (resolution is null || !File.Exists(resolution.Value.Path))
                continue;
            parts++;
            var model = MuMeshExtractor.ExtractFile(resolution.Value.Path);
            var dir = Path.GetDirectoryName(resolution.Value.Path)!;
            var map = PartTextureMap.Read(part, gameData);
            foreach (var material in model.Materials)
            {
                if (material.Properties.FirstOrDefault(p => p.Name == "_MainTex" && p.TextureIndex is not null) is not { } main || main.TextureIndex < 0 || main.TextureIndex >= model.TextureRefs.Count)
                    continue;
                textured++;
                var reference = model.TextureRefs[main.TextureIndex!.Value];
                if (!string.Equals(PartTextureMap.Resolve(dir, reference, map).ResolvedPath, PartAssetResolver.ResolveTexture(dir, reference, map).ResolvedPath, StringComparison.OrdinalIgnoreCase))
                    changed++;
            }
        }
        _out.WriteLine($"stock: {parts} parts, {textured} albedo slots, {changed} changed by the resolver");
        Assert.Equal(0, changed);
    }
}
