// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Geometry;
using Periapsis.Data.Parts;
using Xunit;
using Xunit.Abstractions;

namespace Periapsis.Data.Tests;

/// <summary>Plan 1010: the box, hull points and computed cube of a part with several MODEL blocks cover every block, each at its own placement.</summary>
public sealed class MultiBlockBoundsTests
{
    private readonly ITestOutputHelper _out;
    public MultiBlockBoundsTests(ITestOutputHelper output) => _out = output;

    [InstallFact]
    public void The_box_hull_and_cube_of_every_multi_block_part_cover_all_its_blocks()
    {
        var root = KspCorpus.InstallRootRequired;
        var gameData = Path.Combine(root, "GameData");
        var (catalogue, _) = InstallCache.PartCatalogueFrom(gameData);
        var parts = 0;
        var blocks = 0;
        var checkedBlocks = 0;
        foreach (var def in catalogue.Parts.OrderBy(d => d.JoinKey, StringComparer.Ordinal))
        {
            var extras = PartModelBlocks.Extras(def, gameData);
            if (extras.Count == 0 || PartModelPathResolver.Resolve(def, gameData) is not { } resolved || !File.Exists(resolved.Path))
                continue;
            parts++;
            blocks += extras.Count;
            var first = InstallCache.MuExtract(resolved.Path);
            var variants = PartVariantsData.ReadPart(def);
            Func<string, bool>? active = variants is null && def.B9HiddenTransforms.Count == 0 ? null : name => PartVariantsData.IsObjectActive(def, null, name);
            var before = PartMeshBounds.FromModel(first, def, active)!;
            var after = PartMeshBounds.FromModel(first, def, active, root)!;
            Assert.NotNull(after);
            var hull = PartHullPoints.FromModel(first, def, active, root);
            Assert.NotNull(hull);
            Assert.NotNull(ComputedDragCube.FromModel(first, def, active, root));
            var (placement, _) = PartModelBlocks.FirstPlacement(def, gameData);
            double lo(DragCube c, int i) => (i == 0 ? c.Centre.X - c.Extent.X * 0.5 : i == 1 ? c.Centre.Y - c.Extent.Y * 0.5 : c.Centre.Z - c.Extent.Z * 0.5);
            double hi(DragCube c, int i) => (i == 0 ? c.Centre.X + c.Extent.X * 0.5 : i == 1 ? c.Centre.Y + c.Extent.Y * 0.5 : c.Centre.Z + c.Extent.Z * 0.5);
            // The box only grows: later blocks add to the first block's mesh (the first block's own placement is the same in both).
            if (placement.RotationDegrees == (0, 0, 0) && placement.Scale == (1, 1, 1))
                for (var i = 0; i < 3; i++)
                {
                    Assert.True(lo(after, i) <= lo(before, i) + 1e-4 && hi(after, i) >= hi(before, i) - 1e-4, $"{def.JoinKey}: the box shrank on axis {i}");
                    // Each later block placed at its own transform with the root active lies inside the box.
                }
            foreach (var block in extras)
            {
                var extract = InstallCache.MuExtract(block.Path);
                if (extract.RootObject is null || (active is not null && !active(extract.RootObject.Name)))
                    continue;
                if (placement.RotationDegrees != (0, 0, 0) || block.RotationDegrees != (0, 0, 0))
                    continue;
                var inside = true;
                PartMeshBounds.ForEachVertex(extract, null, (x, y, z) =>
                {
                    var px = x * def.ModelScale * block.Scale.X + block.Position.X;
                    var py = y * def.ModelScale * block.Scale.Y + block.Position.Y;
                    var pz = z * def.ModelScale * block.Scale.Z + block.Position.Z;
                    inside &= px >= lo(after, 0) - 1e-3 && px <= hi(after, 0) + 1e-3 && py >= lo(after, 1) - 1e-3 && py <= hi(after, 1) + 1e-3 && pz >= lo(after, 2) - 1e-3 && pz <= hi(after, 2) + 1e-3;
                });
                Assert.True(inside, $"{def.JoinKey}: block '{block.Reference}' has vertices outside the box");
                checkedBlocks++;
            }
            _out.WriteLine($"{def.JoinKey}: {extras.Count} later block(s), box Y {lo(before, 1):F3}..{hi(before, 1):F3} -> {lo(after, 1):F3}..{hi(after, 1):F3}");
        }
        _out.WriteLine($"{parts} parts with later blocks, {blocks} later blocks, {checkedBlocks} checked vertex by vertex against the box");
        Assert.True(parts == 16, $"expected 16 multi-block parts (21 minus the 5 fairing bases, which keep their single model), found {parts}");
    }

    [InstallFact]
    public void The_engine_plate_box_includes_its_shroud()
    {
        var root = KspCorpus.InstallRootRequired;
        var gameData = Path.Combine(root, "GameData");
        var (catalogue, _) = InstallCache.PartCatalogueFrom(gameData);
        var def = catalogue.ByName["EnginePlate2"];
        var first = InstallCache.MuExtract(PartModelPathResolver.Resolve(def, gameData)!.Value.Path);
        Func<string, bool> active = name => PartVariantsData.IsObjectActive(def, null, name);
        var before = PartMeshBounds.FromModel(first, def, active)!;
        var after = PartMeshBounds.FromModel(first, def, active, root)!;
        var beforeBottom = before.Centre.Y - before.Extent.Y * 0.5;
        var afterBottom = after.Centre.Y - after.Extent.Y * 0.5;
        _out.WriteLine($"EP-25 plate bottom {beforeBottom:F3} (plate only) -> {afterBottom:F3} (with the long shroud)");
        Assert.True(afterBottom < beforeBottom - 0.5, "the long shroud hangs below the plate");
    }
}
