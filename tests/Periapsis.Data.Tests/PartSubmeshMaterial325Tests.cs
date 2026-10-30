// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Model;
using Periapsis.Data.Parts;
using Xunit;
using Xunit.Abstractions;

namespace Periapsis.Data.Tests;

/// <summary>Plan 325: a skinned mesh's own material list is used (the drills were drawn with material 0, the dust particle material).</summary>
[Trait("Tier", "Install")]
public class PartSubmeshMaterial325Tests
{
    private readonly ITestOutputHelper _out;
    public PartSubmeshMaterial325Tests(ITestOutputHelper o) => _out = o;

    private static MeshData Mesh(int[]? own) =>
        new(new float[9], new[] { new SubmeshData(new[] { 0, 1, 2 }) }, materialIndices: own);

    [InstallFact]
    public void The_object_list_wins_then_the_mesh_own_list_then_zero()
    {
        Assert.Equal(5, PartMaterialRules.SubmeshMaterial(new[] { 1, 5 }, Mesh(new[] { 2 }), 1, 0));
        Assert.Equal(2, PartMaterialRules.SubmeshMaterial(null, Mesh(new[] { 2 }), 0, 0));
        Assert.Equal(0, PartMaterialRules.SubmeshMaterial(null, Mesh(null), 0, 0));
    }

    [InstallFact]
    public void Corpus_census_before_and_after()
    {
        var root = KspCorpus.InstallRoot;
        if (root == null) return;
        int total = 0, nonOpaqueBefore = 0, nonOpaqueAfter = 0, changed = 0;
        foreach (var f in Directory.GetFiles(Path.Combine(root, "GameData"), "*.mu", SearchOption.AllDirectories))
        {
            ModelExtract e;
            try { e = MuMeshExtractor.ExtractFile(f); } catch { continue; }
            if (e.RootObject == null) continue;
            var stack = new Stack<ObjectNode>();
            stack.Push(e.RootObject);
            while (stack.Count > 0)
            {
                var n = stack.Pop();
                foreach (var c in n.Children) stack.Push(c);
                var cursor = 0;
                foreach (var md in n.Meshes)
                {
                    if (!md.IsCollision)
                        for (var k = 0; k < md.Submeshes.Count; k++)
                        {
                            total++;
                            var oldIdx = n.MaterialIndices is not null && cursor + k < n.MaterialIndices.Count ? n.MaterialIndices[cursor + k] : 0;
                            var newIdx = PartMaterialRules.SubmeshMaterial(n.MaterialIndices, md, cursor, k);
                            Mode(e, oldIdx, out var oldMode);
                            var nm = Mode(e, newIdx, out var newMode);
                            if (oldMode != PartSurfaceMode.Opaque) nonOpaqueBefore++;
                            if (newMode != PartSurfaceMode.Opaque) nonOpaqueAfter++;
                            if (oldIdx != newIdx && oldMode != newMode)
                            {
                                changed++;
                                _out.WriteLine($"CHANGED {f.Substring(root.Length)} {n.Name}: {oldMode} -> {newMode}");
                            }
                            // Every non-opaque, non-unlit surface comes from a family that says so.
                            if (nm != null && newMode is not (PartSurfaceMode.Opaque or PartSurfaceMode.Unlit))
                                Assert.True(nm.Family is MaterialFamily.Cutout or MaterialFamily.Transparent or MaterialFamily.Additive or MaterialFamily.DepthMask);
                        }
                    cursor += md.Submeshes.Count;
                }
            }
        }
        _out.WriteLine($"SUBMESHES {total}; non-opaque before {nonOpaqueBefore}, after {nonOpaqueAfter}; mode changed {changed}");
    }

    private static MaterialData? Mode(ModelExtract e, int idx, out PartSurfaceMode mode)
    {
        if (idx < 0 || idx >= e.Materials.Count) { mode = PartSurfaceMode.Opaque; return null; }
        mode = PartMaterialRules.Describe(e.Materials[idx]).Mode;
        return e.Materials[idx];
    }
}
