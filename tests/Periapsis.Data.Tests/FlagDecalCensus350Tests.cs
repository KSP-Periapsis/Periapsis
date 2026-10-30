// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Model;
using Periapsis.Data.Parts;
using Xunit;
using Xunit.Abstractions;

namespace Periapsis.Data.Tests;

/// <summary>
/// Plan 350 (docs/31): over every part of the install whose config carries a <c>FlagDecal</c> module, does the part's model hold an object of the name
/// <c>textureQuadName</c> gives, with a mesh in it (the decal the head paints)? Counts are pinned with their denominators.
/// </summary>
[Trait("Tier", "Install")]
public class FlagDecalCensus350Tests
{
    private readonly ITestOutputHelper _out;

    public FlagDecalCensus350Tests(ITestOutputHelper output) => _out = output;

    private static bool HasMesh(ObjectNode node) => node.Meshes.Count > 0 || node.Children.Any(HasMesh);

    private static bool FindQuad(ObjectNode node, string quad)
    {
        if (string.Equals(node.Name, quad, StringComparison.OrdinalIgnoreCase) && HasMesh(node))
            return true;
        return node.Children.Any(child => FindQuad(child, quad));
    }

    [InstallFact]
    public void Install_EveryFlagDecalQuadIsAMeshObjectOfItsPartModel()
    {
        var install = KspCorpus.InstallRoot;
        if (install is null)
            return;
        var gameData = Path.Combine(install, "GameData");
        var catalogue = InstallCache.PartCatalogueFrom(gameData).Catalogue;
        var withModule = 0;
        var withModel = 0;
        var quadsFound = 0;
        var quadsTotal = 0;
        var missing = new List<string>();
        foreach (var part in catalogue.Parts)
        {
            if (FlagDecalData.ReadPart(part) is not { } decal)
                continue;
            withModule++;
            var path = PartModelPathResolver.Resolve(part, gameData)?.Path;
            if (path is null || !File.Exists(path))
                continue;
            withModel++;
            var model = MuMeshExtractor.ExtractFile(path);
            foreach (var quad in decal.QuadNames)
            {
                quadsTotal++;
                if (model.RootObject is { } root && FindQuad(root, quad))
                    quadsFound++;
                else
                    missing.Add(part.Name + ":" + quad);
            }
        }
        _out.WriteLine($"parts with a FlagDecal module {withModule}; with a model file {withModel}; quads {quadsFound} of {quadsTotal} found as mesh objects; missing: {string.Join(", ", missing)}");
        // Measured 2026-10-18: 31 parts carry the module, 26 of them have a model file (the others are a person outside and the planted flag, built by the game's code). Plan 405: 35, because the
        // catalogue now keeps the base game's person parts (four of them carry the module) rather than the expansion's one-module fragments of the same names (docs/33 section 9.5). 25 of the 27
        // quad names are mesh objects of their model; the two engines below name a transform their model does not have, so the original draws no decal on them either.
        Assert.Equal(35, withModule);
        Assert.Equal(26, withModel);
        Assert.Equal(27, quadsTotal);
        Assert.Equal(25, quadsFound);
        Assert.Equal(new[] { "Size2LFB_v2:FlagTransform", "Size3AdvancedEngine:FlagTransform" }, missing.OrderBy(m => m, StringComparer.Ordinal).ToArray());
    }
}
