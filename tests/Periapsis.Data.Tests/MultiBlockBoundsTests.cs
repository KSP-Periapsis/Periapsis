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
        var growChecked = 0;
        var inactiveBlocks = 0;
        var notes = new List<string>();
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
            // The first block's own box is the old one at the block's scale and position (the old code ignored the scale line: the plates' 0.5 to 2 are why EnginePlate1p5/3/4/5 gave 4 of the
            // 16 "box shrank" readings of a plain before/after comparison, with no fault in the new box). A turned first block is compared by notes only (none in the install now).
            if (placement.RotationDegrees == (0, 0, 0))
            {
                growChecked++;
                var scale = new[] { placement.Scale.X, placement.Scale.Y, placement.Scale.Z };
                var shift = new[] { placement.Position.X, placement.Position.Y, placement.Position.Z };
                for (var i = 0; i < 3; i++)
                {
                    var firstLo = lo(before, i) * scale[i] + shift[i];
                    var firstHi = hi(before, i) * scale[i] + shift[i];
                    Assert.True(lo(after, i) <= firstLo + 1e-4 && hi(after, i) >= firstHi - 1e-4, $"{def.JoinKey}: the box does not cover the first block's own box on axis {i}: {lo(after, i):F3}..{hi(after, i):F3} vs {firstLo:F3}..{firstHi:F3}");
                }
            }
            else
                notes.Add($"{def.JoinKey}: first-block cover check skipped, the first block is turned {placement.RotationDegrees}");
            foreach (var block in extras)
            {
                var extract = InstallCache.MuExtract(block.Path);
                if (extract.RootObject is null)
                    continue;
                if (active is not null && !active(extract.RootObject.Name))
                {
                    inactiveBlocks++; // a variant that is not the default's: its object is not in the default box by design
                    continue;
                }
                if (placement.RotationDegrees != (0, 0, 0) || block.RotationDegrees != (0, 0, 0))
                {
                    notes.Add($"{def.JoinKey}: block '{block.Reference}' not checked vertex by vertex, turned {block.RotationDegrees} (first block {placement.RotationDegrees})");
                    continue;
                }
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
        foreach (var note in notes)
            _out.WriteLine(note);
        _out.WriteLine($"{parts} parts with later blocks, {blocks} later blocks: box-only-grows checked on {growChecked} parts, {checkedBlocks} blocks checked vertex by vertex, {inactiveBlocks} not in the default variant, {notes.Count} skipped notes");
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
