// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;
using Periapsis.Data.Texture;
using Xunit.Abstractions;

namespace Periapsis.Data.Tests;

/// <summary>Plan 353: a part's <c>MODEL</c> texture lines replace the texture of the same name beside the model.</summary>
[Trait("Tier", "Install")]
public class PartTextureMap353Tests
{
    private readonly ITestOutputHelper _out;

    public PartTextureMap353Tests(ITestOutputHelper output) => _out = output;

    private static PartDefinition Parse(string text) => PartDefinition.Parse(text);

    [InstallFact]
    public void The_replacement_is_read_from_the_MODEL_block_that_names_the_model_and_keyed_by_stem()
    {
        var part = Parse("PART\n{\n name = p\n MODEL\n {\n  model = Squad/Parts/Misc/X/p\n  texture = hecsDiffuse.png, Squad/Parts/Command/probeCoreHex_v2/hecsDiffuse\n  texture = n, a\\b\\c\n }\n}\n");
        var map = PartTextureMap.Read(part, Path.Combine("C:", "GameData"));
        Assert.Equal(2, map.Count);
        Assert.Equal(Path.Combine("C:", "GameData", "Squad", "Parts", "Command", "probeCoreHex_v2", "hecsDiffuse"), map["HECSDIFFUSE"]);
        Assert.Equal(Path.Combine("C:", "GameData", "a", "b", "c"), map["n"]);
        // A part with a part-level model key has none (the MODEL block form is the only one that carries them).
        Assert.Empty(PartTextureMap.Read(Parse("PART\n{\n name = q\n model = Squad/Parts/q\n}\n"), "C:"));
    }

    [InstallFact]
    public void Resolve_prefers_the_replacement_over_a_file_of_the_same_name_beside_the_model_and_falls_back_to_beside()
    {
        var root = Path.Combine(Path.GetTempPath(), "periapsis-353-" + Guid.NewGuid().ToString("N"));
        var modelDir = Path.Combine(root, "Parts", "A");
        var otherDir = Path.Combine(root, "Parts", "B");
        Directory.CreateDirectory(modelDir);
        Directory.CreateDirectory(otherDir);
        try
        {
            File.WriteAllBytes(Path.Combine(modelDir, "tex.dds"), new byte[16]);
            File.WriteAllBytes(Path.Combine(otherDir, "tex.dds"), new byte[32]);
            File.WriteAllBytes(Path.Combine(modelDir, "other.dds"), new byte[8]);
            var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["tex"] = Path.Combine(otherDir, "tex") };
            Assert.Equal(Path.Combine(otherDir, "tex.dds"), PartTextureMap.Resolve(modelDir, "tex.png", map).ResolvedPath);
            Assert.Equal(Path.Combine(modelDir, "other.dds"), PartTextureMap.Resolve(modelDir, "other", map).ResolvedPath);
            Assert.Equal(Path.Combine(modelDir, "tex.dds"), PartTextureMap.Resolve(modelDir, "tex", null).ResolvedPath);
            // A replacement that is not there falls back to the file beside the model.
            var missing = new Dictionary<string, string> { ["tex"] = Path.Combine(otherDir, "nothing") };
            Assert.Equal(Path.Combine(modelDir, "tex.dds"), PartTextureMap.Resolve(modelDir, "tex", missing).ResolvedPath);
        }
        finally
        {
            File.Delete(Path.Combine(modelDir, "tex.dds"));
            File.Delete(Path.Combine(modelDir, "other.dds"));
            File.Delete(Path.Combine(otherDir, "tex.dds"));
            Directory.Delete(modelDir);
            Directory.Delete(otherDir);
            Directory.Delete(Path.Combine(root, "Parts"));
            Directory.Delete(root);
        }
    }

    /// <summary>Width and height of a DDS file (header bytes 12 to 20).</summary>
    private static (int Width, int Height) DdsSize(string path)
    {
        using var stream = File.OpenRead(path);
        var header = new byte[128];
        _ = stream.Read(header, 0, header.Length);
        return (BitConverter.ToInt32(header, 16), BitConverter.ToInt32(header, 12));
    }

    [InstallFact]
    public void Corpus_the_install_replacements_all_resolve_and_the_HECS2_gets_its_512_pixel_texture_not_the_16_pixel_placeholder()
    {
        var root = KspCorpus.InstallRoot;
        if (root == null) { _out.WriteLine("no install"); return; }
        var gameData = Path.Combine(root, "GameData");
        var (squad, _) = InstallCache.PartCatalogueFrom(Path.Combine(gameData, "Squad", "Parts"));
        var (expansion, _) = InstallCache.PartCatalogueFrom(Path.Combine(gameData, "SquadExpansion"));
        var parts = squad.Parts.Concat(expansion.Parts).ToList();

        var withLines = 0;
        var lines = 0;
        var resolved = 0;
        var replacedPlaceholder = new List<string>();
        foreach (var part in parts)
        {
            var map = PartTextureMap.Read(part, gameData);
            if (map.Count == 0)
                continue;
            withLines++;
            var modelPath = PartModelPathResolver.Resolve(part, gameData)?.Path;
            foreach (var (name, replacement) in map)
            {
                lines++;
                var found = TextureResolver.Resolve(Path.GetDirectoryName(replacement)!, Path.GetFileName(replacement));
                if (found.Success)
                    resolved++;
                var beside = modelPath is null ? null : TextureResolver.Resolve(Path.GetDirectoryName(modelPath)!, name);
                if (found.Success && beside is { Success: true } && found.ResolvedPath != beside.ResolvedPath
                    && new FileInfo(beside.ResolvedPath!).Length < new FileInfo(found.ResolvedPath!).Length / 10)
                    replacedPlaceholder.Add($"{part.Name}:{name}");
            }
        }
        _out.WriteLine($"parts with MODEL texture lines: {withLines}; lines: {lines}; replacements that resolve: {resolved}; placeholders replaced: {replacedPlaceholder.Count} ({string.Join(", ", replacedPlaceholder)})");
        Assert.True(lines > 0);
        Assert.Equal(lines, resolved);

        var hecs2 = parts.First(p => p.Name == "HECS2_ProbeCore");
        var hecsMap = PartTextureMap.Read(hecs2, gameData);
        var real = PartTextureMap.Resolve(Path.GetDirectoryName(PartModelPathResolver.Resolve(hecs2, gameData)!.Value.Path)!, "hecsDiffuse", hecsMap);
        Assert.True(real.Success);
        Assert.Equal((512, 512), DdsSize(real.ResolvedPath!));
        var placeholder = TextureResolver.Resolve(Path.GetDirectoryName(PartModelPathResolver.Resolve(hecs2, gameData)!.Value.Path)!, "hecsDiffuse");
        Assert.Equal((16, 16), DdsSize(placeholder.ResolvedPath!));
    }
}
