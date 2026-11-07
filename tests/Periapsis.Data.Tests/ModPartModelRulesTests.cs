// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;
using Periapsis.Mod.ReStock;

namespace Periapsis.Data.Tests;

/// <summary>
/// The rules that decide what a third-party part model shows (plan 1472): which file a part with no model key uses, and which object a depth-mask module names. Synthetic folders in a
/// temp directory, so they run without an install.
/// </summary>
public class ModPartModelRulesTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "periapsis-modrules-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

    private PartDefinition WritePart(string folder, string body, params string[] files)
    {
        var dir = Path.Combine(_root, "GameData", "Pack", folder);
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "part.cfg"), "PART\n{\n    name = test_" + folder + "\n    module = Part\n" + body + "\n}\n");
        foreach (var file in files)
            File.WriteAllBytes(Path.Combine(dir, file), new byte[] { 1 });
        var (catalogue, _) = PartCatalogue.FromDirectory(Path.Combine(_root, "GameData"));
        Assert.True(catalogue.TryGet("test_" + folder, out var part));
        return part!;
    }

    [Fact]
    public void A_part_with_no_model_key_uses_the_one_model_file_beside_its_config()
    {
        // The Firespitter oblong multi-tank: no mesh, model or MODEL key, one .mu in the folder that is not called model.mu.
        var part = WritePart("OneMu", "", "FSoblongFuselage.mu");
        var resolved = PartModelPathResolver.Resolve(part, Path.Combine(_root, "GameData"));
        Assert.NotNull(resolved);
        Assert.Equal(PartModelSource.SingleMuFallback, resolved!.Value.Source);
        Assert.EndsWith("FSoblongFuselage.mu", resolved.Value.Path);
    }

    [Fact]
    public void A_part_with_no_model_key_prefers_a_file_called_model()
    {
        var part = WritePart("WithModel", "", "model.mu", "other.mu");
        var resolved = PartModelPathResolver.Resolve(part, Path.Combine(_root, "GameData"));
        Assert.NotNull(resolved);
        Assert.Equal(PartModelSource.Named, resolved!.Value.Source);
        Assert.EndsWith("model.mu", resolved.Value.Path);
    }

    [Fact]
    public void A_part_with_no_model_key_and_several_unnamed_models_has_none()
    {
        var part = WritePart("Many", "", "a.mu", "b.mu");
        Assert.Null(PartModelPathResolver.Resolve(part, Path.Combine(_root, "GameData")));
    }

    [Fact]
    public void A_part_with_no_model_key_and_no_model_file_has_none()
    {
        var part = WritePart("None", "");
        Assert.Null(PartModelPathResolver.Resolve(part, Path.Combine(_root, "GameData")));
    }

    [Fact]
    public void The_depth_mask_module_names_the_object_that_is_not_drawn()
    {
        var part = WritePart("Intake", "    MODULE\n    {\n        name = ModuleRestockDepthMask\n        maskTransform = fanintake_mask\n    }\n", "model.mu");
        Assert.Equal(new[] { "fanintake_mask" }, DepthMaskData.MaskTransforms(part));
    }

    [Fact]
    public void A_part_without_the_depth_mask_module_names_none()
    {
        var part = WritePart("Plain", "    MODULE\n    {\n        name = ModuleEngines\n        maskTransform = not_a_mask\n    }\n", "model.mu");
        Assert.Empty(DepthMaskData.MaskTransforms(part));
    }
}
