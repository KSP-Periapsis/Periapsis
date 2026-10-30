// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.IO;
using System.Linq;
using Periapsis.Data.Parts;
using Periapsis.Sim.Aero;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Periapsis.Sim.Presentation;
using Xunit;
using Xunit.Abstractions;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 490: the editor attaches parts the way the original does (node sizes do not gate a mate, a part held upside down mates with the node that now faces the parent), a heat shield that
/// says <c>stagingEnabled = False</c> is not staged unless the player stages it, a part with no stored drag cube gets a ground box from its mesh, and a radial part's catalogue picture shows its outer side.
/// The node-legality and flipped-mate tests are in <c>EditorPlacementTests</c> and <c>AttachCompatibilityTests</c>.
/// </summary>
[Trait("Tier", "Install")]
public class EditorAttachParts490Tests
{
    private readonly ITestOutputHelper _out;

    public EditorAttachParts490Tests(ITestOutputHelper output) => _out = output;

    private static PartDefinition Part(string name, string body) =>
        PartDefinition.Parse($"PART\n{{\n name = {name}\n rescaleFactor = 1\n{body}\n}}\n");

    // ---- staging ------------------------------------------------------------------------------------------------------------

    [InstallFact]
    public void A_decoupler_that_says_stagingEnabled_False_is_not_staged_but_is_still_a_decoupler_offered_dimmed()
    {
        var shield = Part("shieldA", " MODULE\n {\n  name = ModuleDecouple\n  stagingEnabled = False\n }");
        var plain = Part("decouplerA", " MODULE\n {\n  name = ModuleDecouple\n }");
        Assert.False(PartStagingEligibility.HasStageAction(shield));
        Assert.False(PartStagingEligibility.IsStagedDecouplerOrClamp(shield));
        Assert.True(PartStagingEligibility.IsDecouplerOrClamp(shield));   // still jettisons from its part menu
        Assert.True(PartStagingEligibility.IsActionGroupCandidate(shield)); // offered dimmed, so the player can stage it
        Assert.True(PartStagingEligibility.HasStageAction(plain));
        Assert.True(PartStagingEligibility.IsStagedDecouplerOrClamp(plain));
    }

    [InstallFact]
    public void In_the_install_only_the_heat_shields_are_left_out_of_the_stage_list_among_the_decouplers()
    {
        var root = Periapsis.Data.Tests.KspCorpus.InstallRoot;
        if (root == null) { _out.WriteLine("no install"); return; }
        var catalogue = InstallCache.PartCatalogueFrom(Path.Combine(root, "GameData", "Squad", "Parts")).Catalogue;
        var decouplers = catalogue.Parts.Where(PartStagingEligibility.IsDecouplerOrClamp).ToList();
        var unstaged = decouplers.Where(d => !PartStagingEligibility.HasStageAction(d)).Select(d => d.JoinKey).OrderBy(n => n, System.StringComparer.Ordinal).ToArray();
        _out.WriteLine($"{unstaged.Length} of {decouplers.Count} decoupler parts are not staged by default: {string.Join(", ", unstaged)}");
        Assert.Contains("InflatableHeatShield", unstaged);
        Assert.All(unstaged, n => Assert.StartsWith(n.StartsWith("Inflatable") ? "Inflatable" : "HeatShield", n));
        Assert.True(decouplers.Count - unstaged.Length >= 10, "every other decoupler and clamp is still staged by default");

        // The shield still inflates by its own button, once, and has no staging of its own.
        var def = catalogue.ByName["InflatableHeatShield"];
        Assert.True(AnimateGenericDeploy.IsOneShot(def));
        Assert.False(PartStagingEligibility.HasStageAction(def));
    }

    [InstallFact]
    public void The_auto_stager_leaves_a_heat_shield_out_and_does_not_pair_it_with_an_engine()
    {
        var root = Periapsis.Data.Tests.KspCorpus.InstallRoot;
        if (root == null) { _out.WriteLine("no install"); return; }
        var catalogue = InstallCache.PartCatalogueFrom(Path.Combine(root, "GameData", "Squad", "Parts")).Catalogue;
        var engine = catalogue.Parts.First(PartStagingEligibility.IsEngine);
        var shield = catalogue.ByName["InflatableHeatShield"];
        var staging = new EditorStaging(catalogue);
        var draft = new EditorAssemblyDraft();
        var shieldId = draft.PlaceRoot(shield.Name);
        var shieldNodes = shield.GetAttachmentNodes();
        var engineNodes = engine.GetAttachmentNodes();
        draft.Attach(shieldId, shieldNodes.First(n => n.Key == "node_stack_bottom"), engine.Name, engineNodes.First(n => AttachmentNode.IsStackKey(n.Key)));
        staging.AutoStagePrimaryParts(draft);
        var shieldEntry = draft.Entries.First(e => e.PartName == shield.Name);
        var engineEntry = draft.Entries.First(e => e.PartName == engine.Name);
        Assert.Null(shieldEntry.Stage);
        Assert.NotNull(engineEntry.Stage);
        Assert.Equal(1, draft.GetStages().Count(r => r.Members.Count > 0));
    }

    // ---- ground box from the mesh ---------------------------------------------------------------------------------------------

    [InstallFact]
    public void The_NERV_has_no_stored_cube_and_its_mesh_box_reaches_its_bottom_node()
    {
        var root = Periapsis.Data.Tests.KspCorpus.InstallRoot;
        if (root == null) { _out.WriteLine("no install"); return; }
        var catalogue = InstallCache.PartCatalogueFrom(Path.Combine(root, "GameData", "Squad", "Parts")).Catalogue;
        var cubes = VesselAeroSampler.ResolveByPartName(DragCubeSet.ParseFile(Path.Combine(root, "PartDatabase.cfg")));
        Assert.False(cubes.ContainsKey("nuclearEngine"), "the table has no cube for the NERV (procedural = True)");

        var boxes = PartMeshBounds.BuildForPartsWithoutCube(catalogue.Parts, key => cubes.ContainsKey(key), root);
        Assert.True(boxes.TryGetValue("nuclearEngine", out var box));
        var bottom = box!.Centre.Y - box.Extent.Y * 0.5;
        var def = catalogue.ByName["nuclearEngine"];
        var bottomNode = def.GetAttachmentNodes().First(n => n.Key == "node_stack_bottom");
        _out.WriteLine($"NERV mesh box bottom {bottom:F3} m, top {box.Centre.Y + box.Extent.Y * 0.5:F3} m, bottom node {bottomNode.PosY:F3} m");
        // The config puts the bottom node at -1.778 m; the bell is at or below it, and before this fix the part counted as a point at its origin (0 m).
        Assert.True(bottom <= bottomNode.PosY + 0.05, $"the box bottom {bottom} should reach the bottom node {bottomNode.PosY}");
        Assert.True(bottom > bottomNode.PosY - 1.0, "and not stray a metre past it");
    }

    [InstallFact]
    public void The_mesh_box_agrees_with_the_stored_cubes_of_the_parts_that_have_them()
    {
        var root = Periapsis.Data.Tests.KspCorpus.InstallRoot;
        if (root == null) { _out.WriteLine("no install"); return; }
        var catalogue = InstallCache.PartCatalogueFrom(Path.Combine(root, "GameData", "Squad", "Parts")).Catalogue;
        var cubes = VesselAeroSampler.ResolveByPartName(DragCubeSet.ParseFile(Path.Combine(root, "PartDatabase.cfg")));
        var sample = new[] { "fuelTank", "liquidEngine", "mk1pod_v2", "decoupler1-2", "liquidEngine2", "solidBooster1-1" };
        var rows = new System.Collections.Generic.List<string>();
        var agree = 0;
        var measured = 0;
        foreach (var name in sample)
        {
            if (!catalogue.ByName.TryGetValue(name, out var def) || !cubes.TryGetValue(def.JoinKey, out var stored) || stored.Cubes.Count == 0)
                continue;
            var made = PartMeshBounds.BuildForPartsWithoutCube(new[] { def }, _ => false, root);
            if (!made.TryGetValue(def.JoinKey, out var box))
                continue;
            measured++;
            var cube = stored.Cubes[0];
            var bottomStored = cube.Centre.Y - cube.Extent.Y * 0.5;
            var bottomMesh = box.Centre.Y - box.Extent.Y * 0.5;
            var ok = System.Math.Abs(bottomStored - bottomMesh) < 0.1 && System.Math.Abs(cube.Extent.Y - box.Extent.Y) < 0.15 * System.Math.Max(0.1, cube.Extent.Y);
            if (ok)
                agree++;
            rows.Add($"{name}: stored bottom {bottomStored:F3} height {cube.Extent.Y:F3}; mesh bottom {bottomMesh:F3} height {box.Extent.Y:F3}; {(ok ? "agree" : "DIFFER")}");
        }
        foreach (var row in rows)
            _out.WriteLine(row);
        Assert.True(measured >= 3, $"only {measured} sample parts could be measured");
        Assert.Equal(measured, agree);
    }

    [InstallFact]
    public void Every_engine_has_a_ground_box_that_reaches_the_bottom_of_its_mesh()
    {
        var root = Periapsis.Data.Tests.KspCorpus.InstallRoot;
        if (root == null) { _out.WriteLine("no install"); return; }
        var catalogue = InstallCache.PartCatalogueFrom(Path.Combine(root, "GameData", "Squad", "Parts")).Catalogue;
        var cubes = VesselAeroSampler.ResolveByPartName(DragCubeSet.ParseFile(Path.Combine(root, "PartDatabase.cfg")));
        var engines = catalogue.Parts.Where(PartStagingEligibility.IsEngine).ToList();
        var meshBoxes = PartMeshBounds.BuildForPartsWithoutCube(engines, _ => false, root);
        var short_ = new System.Collections.Generic.List<string>();
        var missing = new System.Collections.Generic.List<string>();
        var checkedCount = 0;

        // The table the session builds: the first stored cube of each part, then the mesh boxes merged in (a part with none, or one whose cube stops short of the mesh, takes its mesh box).
        var extents = new System.Collections.Generic.Dictionary<string, DragCube>(System.StringComparer.Ordinal);
        foreach (var pair in cubes)
        {
            if (pair.Value.Cubes.Count > 0)
                extents[pair.Key] = pair.Value.Cubes[0];
        }
        var replaced = new System.Collections.Generic.List<string>();
        foreach (var engine in engines)
        {
            if (extents.TryGetValue(engine.JoinKey, out var before) && meshBoxes.TryGetValue(engine.JoinKey, out var madeBox)
                && before.Centre.Y - before.Extent.Y * 0.5 - (madeBox.Centre.Y - madeBox.Extent.Y * 0.5) > PartMeshBounds.StaleBottomMetres)
                replaced.Add(engine.JoinKey);
        }
        _out.WriteLine("stored cubes that stop short of the mesh: " + string.Join(", ", replaced));
        // Plan 514: the Poodle (liquidEngine2-2_v2) is a double bell by default and its box no longer takes the single-bell variant's extended bell, so its stored cube is no longer stale.
        Assert.Equal(new[] { "liquidEngine2_v2", "liquidEngine_v2" }, replaced.OrderBy(n => n, System.StringComparer.Ordinal).ToArray());
        PartMeshBounds.MergeInto(extents, meshBoxes);

        foreach (var engine in engines)
        {
            if (!meshBoxes.TryGetValue(engine.JoinKey, out var mesh))
            {
                missing.Add(engine.JoinKey);
                continue;
            }
            var collider = extents[engine.JoinKey];
            checkedCount++;
            var colliderBottom = collider.Centre.Y - collider.Extent.Y * 0.5;
            var meshBottom = mesh.Centre.Y - mesh.Extent.Y * 0.5;
            var gap = colliderBottom - meshBottom; // positive: the collider is shorter than the drawn engine
            _out.WriteLine($"{engine.JoinKey}: collider bottom {colliderBottom:F3}, mesh bottom {meshBottom:F3}, gap {gap:F3}{(cubes.ContainsKey(engine.JoinKey) ? "" : " (no stored cube: mesh box)")}");
            if (gap > 0.1)
                short_.Add($"{engine.JoinKey} {gap:F2} m");
        }
        _out.WriteLine($"{checkedCount} of {engines.Count} engines checked; no model for: {string.Join(", ", missing)}");
        Assert.True(checkedCount > 30);
        Assert.True(short_.Count == 0, "engines whose collider stops short of the mesh: " + string.Join(", ", short_));
    }

    [InstallFact]
    public void The_part_model_data_the_session_takes_carries_the_boxes_of_the_NERV_and_the_stale_engines()
    {
        var root = Periapsis.Data.Tests.KspCorpus.InstallRoot;
        if (root == null) { _out.WriteLine("no install"); return; }
        var catalogue = InstallCache.PartCatalogueFrom(Path.Combine(root, "GameData", "Squad", "Parts")).Catalogue;
        var cubes = DragCubeSet.ParseFile(Path.Combine(root, "PartDatabase.cfg"));
        var models = PartModelData.Build(catalogue.Parts, root, parallel: false, PartModelData.MeshBoxWanted(cubes));
        Assert.NotNull(models.MeshBoxes);
        foreach (var name in new[] { "nuclearEngine", "liquidEngine_v2", "liquidEngine2_v2", "liquidEngine2-2_v2" })
            Assert.True(models.MeshBoxes!.ContainsKey(name.Replace('.', '_')), name + " must have a mesh box");

        // Merged the way the session does it: the NERV's bottom is where the mesh ends, and the Poodle's cube no longer stops 1.2 m short.
        var extents = new System.Collections.Generic.Dictionary<string, DragCube>(System.StringComparer.Ordinal);
        foreach (var pair in VesselAeroSampler.ResolveByPartName(cubes))
            extents[pair.Key] = pair.Value.Cubes[0];
        var set = PartMeshBounds.MergeInto(extents, models.MeshBoxes!);
        _out.WriteLine($"{set} boxes set of {models.MeshBoxes!.Count} mesh boxes");
        Assert.True(extents["nuclearEngine"].Centre.Y - extents["nuclearEngine"].Extent.Y * 0.5 < -1.7);
        // Plan 514: the Poodle's default variant is the double bell (bottom node -1.5 m); the -2.68 m extended bell belongs to the single-bell variant, under its own key.
        var poodle = extents["liquidEngine2-2_v2"];
        var poodleBottom = poodle.Centre.Y - poodle.Extent.Y * 0.5;
        Assert.True(poodleBottom < -1.45 && poodleBottom > -2.2, $"the Poodle's default (double bell) box must reach its bottom node (-1.5 m), was {poodleBottom:F2}");
        Assert.True(models.MeshBoxes!.TryGetValue(PartExtentKey.Of("liquidEngine2-2_v2", "SingleBell"), out var single), "the single-bell variant has its own box");
        Assert.True(single!.Centre.Y - single.Extent.Y * 0.5 < -2.6, "the single-bell Poodle's box must reach its mesh bottom (-2.68 m)");
    }

    // ---- preview of a radial part -----------------------------------------------------------------------------------------------

    [InstallFact]
    public void A_radial_part_shows_the_side_away_from_its_surface_node()
    {
        var chute = Part("chuteA", " node_attach = 0,0,0,1,0,0");
        // The mesh lies along +X of the node (a chute, a sensor): the outer side is +X.
        var along = PartPreviewRules.OutwardDirection(chute, new Vec3(0.3, 0, 0), new Vec3(0.5, 0.4, 0.4));
        Assert.NotNull(along);
        Assert.Equal(1.0, along!.Value.X, 9);
        // The mesh lies against the node's direction (a decoupler, a panel on a bracket): the outer side is -X.
        var against = PartPreviewRules.OutwardDirection(chute, new Vec3(-0.3, 0, 0), new Vec3(0.5, 0.4, 0.4));
        Assert.NotNull(against);
        Assert.Equal(-1.0, against!.Value.X, 9);
        // A flat plate (a wing, a panel), a part with no surface node and a strut have no outer side to show.
        Assert.Null(PartPreviewRules.OutwardDirection(chute, new Vec3(0.3, 0, 0), new Vec3(1.2, 0.05, 1.0)));
        Assert.Null(PartPreviewRules.OutwardDirection(Part("tankB", " node_stack_top = 0,1,0,0,1,0,1"), Vec3.Zero, new Vec3(1, 2, 1)));
        Assert.Null(PartPreviewRules.OutwardDirection(Part("strutB", " node_attach = 0,0,0,1,0,0\n MODULE\n {\n  name = CModuleLinkedMesh\n }"), new Vec3(0.3, 0, 0), new Vec3(0.5, 0.4, 0.4)));
    }
}
