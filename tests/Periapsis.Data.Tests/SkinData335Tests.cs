// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Model;
using Xunit;
using Xunit.Abstractions;

namespace Periapsis.Data.Tests;

/// <summary>
/// Plan 335: a tag-9 mesh carries its skin (docs/02 section 8.12): the bone names, four (bone index, weight) pairs per vertex and one 4x4 bind pose per bone.
/// Corpus test (early-returns without an install): every skinned mesh of every model has a skin, every pair names a bone in range, the weights of a vertex sum to 1,
/// and the bind poses are affine (last row 0 0 0 1).
/// </summary>
[Trait("Tier", "Install")]
public class SkinData335Tests
{
    private readonly ITestOutputHelper _out;
    public SkinData335Tests(ITestOutputHelper o) => _out = o;

    [InstallFact]
    public void Every_skinned_mesh_has_in_range_bones_unit_weights_and_affine_bind_poses()
    {
        var root = KspCorpus.InstallRoot;
        if (root == null) { _out.WriteLine("no install"); return; }

        var files = Directory.GetFiles(Path.Combine(root, "GameData"), "*.mu", SearchOption.AllDirectories);
        var problems = new List<string>();
        var meshes = 0;
        var vertices = 0L;
        foreach (var f in files)
        {
            ModelExtract extract;
            try { extract = MuMeshExtractor.ExtractFile(f); }
            catch { continue; }
            if (extract.RootObject == null) continue;
            var stack = new Stack<ObjectNode>();
            stack.Push(extract.RootObject);
            while (stack.Count > 0)
            {
                var node = stack.Pop();
                foreach (var c in node.Children) stack.Push(c);
                foreach (var mesh in node.Meshes.Where(m => m.IsSkinned))
                {
                    meshes++;
                    var where = $"{Path.GetFileName(f)}:{node.Name}";
                    if (mesh.Skin is not { } skin) { problems.Add(where + ": no skin"); continue; }
                    if (skin.Weights.Length != mesh.VertexCount * 4 || skin.BoneIndices.Length != mesh.VertexCount * 4 || skin.BindPoses.Length != skin.BoneNames.Length * 16)
                    {
                        problems.Add(where + ": array sizes");
                        continue;
                    }
                    for (var v = 0; v < mesh.VertexCount; v++)
                    {
                        vertices++;
                        double sum = 0;
                        for (var k = 0; k < 4; k++)
                        {
                            var w = skin.Weights[v * 4 + k];
                            if (w < 0f || w > 1.0001f) problems.Add($"{where}: vertex {v} weight {w}");
                            if (w > 0f && (skin.BoneIndices[v * 4 + k] < 0 || skin.BoneIndices[v * 4 + k] >= skin.BoneNames.Length))
                                problems.Add($"{where}: vertex {v} bone {skin.BoneIndices[v * 4 + k]} of {skin.BoneNames.Length}");
                            sum += w;
                        }
                        if (System.Math.Abs(sum - 1.0) > 1e-3) { problems.Add($"{where}: vertex {v} weights sum {sum}"); break; }
                    }
                    for (var b = 0; b < skin.BoneNames.Length; b++)
                    {
                        var o = b * 16;
                        if (skin.BindPoses[o + 12] != 0f || skin.BindPoses[o + 13] != 0f || skin.BindPoses[o + 14] != 0f || skin.BindPoses[o + 15] != 1f)
                            problems.Add($"{where}: bone {b} bind pose is not affine");
                    }
                }
            }
        }
        _out.WriteLine($"{meshes} skinned meshes, {vertices} vertices, {problems.Count} problems");
        foreach (var p in problems.Take(20)) _out.WriteLine(p);
        Assert.True(meshes >= 29, $"expected the 29 skinned meshes of docs/02 section 8.12, found {meshes}");
        Assert.Empty(problems);
    }
}
