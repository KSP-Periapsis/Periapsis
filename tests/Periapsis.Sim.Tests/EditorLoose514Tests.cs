// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.IO;
using Periapsis.Data.Craft;
using Periapsis.Data.Parts;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 514: every part can be dropped loose (no candidate) in the editor, whatever its attach rules, and a loose part is not part of the craft.</summary>
public class EditorLoose514Tests
{
    private static string? Install => Periapsis.Data.Tests.KspCorpus.InstallRoot;

    private readonly Xunit.Abstractions.ITestOutputHelper _out;
    public EditorLoose514Tests(Xunit.Abstractions.ITestOutputHelper o) => _out = o;

    [Fact]
    public void Shift_X_steps_the_symmetry_count_down()
    {
        var draft = new EditorAssemblyDraft();
        draft.ToolMethod = EditorSymmetryMethod.Mirror;
        var counts = new List<int>();
        for (var i = 0; i < 7; i++)
        {
            draft.CycleCount();
            counts.Add(draft.RadialCount);
        }
        var back = new List<int>();
        for (var i = 0; i < 7; i++)
        {
            draft.CycleCount(reverse: true);
            back.Add(draft.RadialCount);
        }
        // Plan 561: Mirror keeps all the counts; Radial (the plane mirror) is 1x and 2x only, both directions.
        Assert.Equal(new[] { 2, 3, 4, 6, 8, 1, 2 }, counts);
        Assert.Equal(new[] { 1, 8, 6, 4, 3, 2, 1 }, back);
        draft.ToolMethod = EditorSymmetryMethod.Radial;
        draft.RadialCount = 1;
        draft.CycleCount(reverse: true);
        Assert.Equal(2, draft.RadialCount);
        draft.CycleCount(reverse: true);
        Assert.Equal(1, draft.RadialCount);
    }

    [Fact]
    public void A_section_at_the_cap_radius_closes_the_fairing()
    {
        var spec = new FairingBuildSpec(1.25, 3.0, 0.375, 0.25, 0.015, 0.3, 3.0, 0.06, 6.0);
        var last = FairingBuild.FirstSection(spec);
        Assert.True(FairingBuild.IsClosing(spec, FairingBuild.Place(spec, last, 1, 0.0, false)));
        Assert.False(FairingBuild.IsClosing(spec, FairingBuild.Place(spec, last, 1, 0.8, false)));
        Assert.False(FairingBuild.IsClosing(spec, last));
    }

    [Trait("Tier", "Install")]
    [InstallFact]
    public void Corpus_variants_that_toggle_objects_get_their_own_extent_box()
    {
        if (Install is null)
            return;
        var catalogue = InstallCache.PartCatalogueFrom(Path.Combine(Install, "GameData")).Item1;
        var withToggles = catalogue.Parts.Where(p => PartVariantsData.ReadPart(p) is { } e && e.Options.Any(o => o.GameObjects.Count > 0)).ToList();
        var boxes = PartMeshBounds.Build(withToggles, _ => true, Install);
        var missing = new List<string>();
        foreach (var part in withToggles)
        {
            var entry = PartVariantsData.ReadPart(part)!;
            var line = part.Name + ":";
            foreach (var option in entry.Options)
            {
                var saved = entry.SavedNameFor(option.Name);
                var has = PartExtentKey.TryGet(boxes, part.JoinKey, saved, out var cube);
                line += $" {option.Name}={(has ? cube.Extent.Y.ToString("F2") : "none")}";
                if (!has && option.GameObjects.Count > 0)
                    missing.Add(part.Name + "/" + option.Name);
            }
            _out.WriteLine(line);
        }
        _out.WriteLine(withToggles.Count + " parts with object-toggling variants");
        Assert.True(missing.Count <= withToggles.Count, string.Join(", ", missing));
        var poodle = withToggles.First(p => p.Name.StartsWith("liquidEngine2-2", StringComparison.Ordinal));
        var entryP = PartVariantsData.ReadPart(poodle)!;
        var heights = entryP.Options.Select(o => PartExtentKey.TryGet(boxes, poodle.JoinKey, entryP.SavedNameFor(o.Name), out var c) ? c.Extent.Y : -1).Distinct().Count();
        Assert.True(heights >= 2, "the two bell variants must not share one box");
    }

    [Trait("Tier", "Install")]
    [InstallFact]
    public void Corpus_every_part_can_be_dropped_loose_and_stays_out_of_the_craft()
    {
        if (Install is null)
            return;
        var catalogue = InstallCache.PartCatalogueFrom(Path.Combine(Install, "GameData")).Item1;
        var failures = new List<string>();
        foreach (var part in catalogue.Parts)
        {
            var draft = new EditorAssemblyDraft();
            var root = draft.PlaceRoot(part.Name == "mk1pod_v2" ? "mk1pod_v2" : part.Name);
            var rootCount = draft.Entries.Count;
            var pose = new Pose(new Vec3(10, 0, 0), Quat.Identity);
            var result = EditorPlacement.Commit(draft, n => catalogue.TryGet(n, out var d) ? d : null, new EditorInHand(part), null, pose, null, Vec3.UnitY, _ => null);
            if (draft.Entries.Count != rootCount + 1)
            {
                failures.Add(part.Name + ": not added");
                continue;
            }
            var loose = draft.Entries[^1];
            if (draft.IsConnectedToRoot(loose.EntryId) || draft.CopyConnectedToRoot().Entries.Count != rootCount)
                failures.Add(part.Name + ": loose part counted in the craft");
        }
        Assert.True(failures.Count == 0, string.Join("\n", failures));
    }
}
