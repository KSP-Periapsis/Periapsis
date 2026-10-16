// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Scene;
using Periapsis.Data.Craft;
using Periapsis.Data.Config;
using Periapsis.Data.Parts;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Tests;

public class EditorAssemblyDraftCraftWriterTests
{
    private static AttachmentNode Node(string key, double px, double py, double pz, double dx, double dy, double dz)
    {
        Assert.True(AttachmentNode.TryParse(key, $"{px},{py},{pz},{dx},{dy},{dz}", out var node));
        return node;
    }

    private static PartCatalogue BuildTestCatalogue()
    {
        var configText = @"
PART
{
    name = structuralPart
    mass = 0.05
    title = Structural Part
    ATTACHMENT
    {
    }
}
PART
{
    name = decouplerPart
    mass = 0.1
    title = Decoupler
    MODULE
    {
        name = ModuleDecouple
    }
}
PART
{
    name = enginePart
    mass = 0.5
    title = Engine
    MODULE
    {
        name = ModuleEngines
    }
}
PART
{
    name = dockingPart
    mass = 0.2
    title = Docking Port
    MODULE
    {
        name = ModuleDockingNode
    }
}
PART
{
    name = clampPart
    mass = 0.3
    title = Launch Clamp
    MODULE
    {
        name = LaunchClamp
    }
}
";
        return PartCatalogue.FromText(configText);
    }

    [Fact]
    public void Write_null_draft_throws()
    {
        var catalogue = BuildTestCatalogue();
        Assert.Throws<ArgumentNullException>(() =>
            EditorAssemblyDraftCraftWriter.Write(null!, catalogue, "test"));
    }

    [Fact]
    public void Write_null_catalogue_throws()
    {
        var draft = new EditorAssemblyDraft();
        draft.PlaceRoot("structuralPart");
        Assert.Throws<ArgumentNullException>(() =>
            EditorAssemblyDraftCraftWriter.Write(draft, null!, "test"));
    }

    [Fact]
    public void Write_null_shipName_throws()
    {
        var draft = new EditorAssemblyDraft();
        var catalogue = BuildTestCatalogue();
        draft.PlaceRoot("structuralPart");
        Assert.Throws<ArgumentNullException>(() =>
            EditorAssemblyDraftCraftWriter.Write(draft, catalogue, null!));
    }

    [Fact]
    public void Write_empty_draft_throws()
    {
        var draft = new EditorAssemblyDraft();
        var catalogue = BuildTestCatalogue();
        Assert.Throws<ArgumentException>(() =>
            EditorAssemblyDraftCraftWriter.Write(draft, catalogue, "test"));
    }

    /// <summary>
    /// Block 2 acceptance: A one-entry draft (root only) produces a CraftDocument with one PART,
    /// header keys in the exact order listed, istg = -1, sqor = -1,
    /// sepI equal to istg (i.e. -1), dstg = 0 or 1 depending on whether the root part classifies as a decoupler.
    /// </summary>
    [Fact]
    public void Write_one_entry_root_only_produces_valid_craft()
    {
        var draft = new EditorAssemblyDraft();
        var catalogue = BuildTestCatalogue();
        var rootId = draft.PlaceRoot("structuralPart", massTonnes: 1.0);

        var doc = EditorAssemblyDraftCraftWriter.Write(draft, catalogue, "TestShip", "A test");

        // Check header
        Assert.NotEmpty(doc.HeaderPairs);
        var headerKeys = doc.HeaderPairs.Select(p => p.Key).ToList();
        Assert.Equal(new[] { "ship", "version", "description", "type", "size", "steamPublishedFileId",
            "persistentId", "rot", "missionFlag", "vesselType" }, headerKeys);

        // Check one PART
        Assert.Single(doc.Parts);
        var part = doc.Parts[0];

        // istg = -1 for unstaged
        Assert.Equal("-1", part.GetFirst("istg"));

        // sqor = -1 (not a stage-action module)
        Assert.Equal("-1", part.GetFirst("sqor"));

        // sepI = istg (both -1 for unstaged)
        Assert.Equal("-1", part.GetFirst("sepI"));

        // dstg = 0 (structural part is not a decoupler)
        Assert.Equal("0", part.GetFirst("dstg"));
    }

    /// <summary>
    /// Block 2 acceptance: A 3-entry chain (root → decoupler part → engine part, engine assigned to
    /// a stage) produces dstg incrementing by 1 across the decoupler edge,
    /// sepI resetting to the decoupler's own istg at and below the decoupler,
    /// sqor equal to istg on the engine and -1 elsewhere.
    /// </summary>
    [Fact]
    public void Write_chain_with_decoupler_and_engine_computes_staging_correctly()
    {
        var draft = new EditorAssemblyDraft();
        var catalogue = BuildTestCatalogue();

        var rootId = draft.PlaceRoot("structuralPart", massTonnes: 1.0);
        var topNode = Node("node_stack_top", 0, 1, 0, 0, 1, 0);
        var bottomNode = Node("node_stack_bottom", 0, -1, 0, 0, -1, 0);

        var decouplerId = draft.Attach(rootId, topNode, "decouplerPart", bottomNode, childMassTonnes: 0.1);
        var engineId = draft.Attach(decouplerId, topNode, "enginePart", bottomNode, childMassTonnes: 0.5);

        // Add a stage and assign the engine to it
        draft.AddStage();
        draft.AssignStage(engineId, 0);

        var doc = EditorAssemblyDraftCraftWriter.Write(draft, catalogue, "StagedShip");
        Assert.Equal(3, doc.Parts.Count);

        // Root: dstg = 0 (not a decoupler)
        var rootPart = doc.Parts[0];
        Assert.Equal("0", rootPart.GetFirst("dstg"));
        Assert.Equal("-1", rootPart.GetFirst("istg"));
        Assert.Equal("-1", rootPart.GetFirst("sepI"));

        // Decoupler: dstg = 1 (parent not decoupler, child is)
        var decouplePart = doc.Parts[1];
        Assert.Equal("1", decouplePart.GetFirst("dstg"));
        Assert.Equal("-1", decouplePart.GetFirst("istg"));
        // sepI resets to decoupler's istg, which is -1
        Assert.Equal("-1", decouplePart.GetFirst("sepI"));
        // sqor = -1 (ModuleDecouple is in stage-action set, but istg = -1, so sqor = -1 per rule)
        Assert.Equal("-1", decouplePart.GetFirst("sqor"));

        // Engine: dstg = 2 (parent is decoupler, child is not), istg = 0 (staged), sepI = -1 (inherits from parent), sqor = 0
        var enginePart = doc.Parts[2];
        Assert.Equal("2", enginePart.GetFirst("dstg"));
        Assert.Equal("0", enginePart.GetFirst("istg"));
        Assert.Equal("-1", enginePart.GetFirst("sepI"));
        Assert.Equal("0", enginePart.GetFirst("sqor"));
    }

    /// <summary>
    /// Block 2 acceptance: A 3-member Radial group all emit symMethod = Radial and sym listing the other two members' part values.
    /// </summary>
    [Fact]
    public void Write_radial_symmetry_group_emits_symMethod_and_sym_correctly()
    {
        var draft = new EditorAssemblyDraft();
        var catalogue = BuildTestCatalogue();

        draft.ToolMethod = EditorSymmetryMethod.Radial;
        var rootId = draft.PlaceRoot("structuralPart", massTonnes: 1.0);

        var topNode = Node("node_stack_top", 0, 1, 0, 0, 1, 0);
        var bottomNode = Node("node_stack_bottom", 0, -1, 0, 0, -1, 0);

        var id1 = draft.Attach(rootId, topNode, "enginePart", bottomNode, childMassTonnes: 0.5);
        // Radially attached, not free-placed: free parts are left out of the file since 051.
        var srfRight = Node("node_attach", 1, 0, 0, 1, 0, 0);
        var srfLeft = Node("node_attach", -1, 0, 0, -1, 0, 0);
        var childSrf = Node("node_attach", 0, 0, 0, -1, 0, 0);
        var id2 = draft.Attach(rootId, srfRight, "enginePart", childSrf, childMassTonnes: 0.5);
        var id3 = draft.Attach(rootId, srfLeft, "enginePart", childSrf, childMassTonnes: 0.5);

        var groupId = draft.FormGroup(new[] { id1, id2, id3 }, EditorSymmetryMethod.Radial);

        var doc = EditorAssemblyDraftCraftWriter.Write(draft, catalogue, "SymmetricShip");
        Assert.Equal(4, doc.Parts.Count);

        // All three engine parts should have symMethod = Radial
        for (var i = 1; i <= 3; i++)
        {
            var part = doc.Parts[i];
            Assert.Equal("Radial", part.GetFirst("symMethod"));
        }

        // Each part should have exactly 2 sym lines (one for each other member)
        for (var i = 1; i <= 3; i++)
        {
            var symLines = doc.Parts[i].GetValues("sym");
            Assert.Equal(2, symLines.Count);
        }
    }

    /// <summary>
    /// Round-trip: document.ToConfigString() produces text that CraftDocument.Parse(...) re-parses
    /// into an equal structure (same header pairs, same parts, same per-part pairs).
    /// </summary>
    [Fact]
    public void Write_round_trip_parses_back_with_same_structure()
    {
        var draft = new EditorAssemblyDraft();
        var catalogue = BuildTestCatalogue();

        var rootId = draft.PlaceRoot("structuralPart", massTonnes: 1.0);
        var topNode = Node("node_stack_top", 0, 1, 0, 0, 1, 0);
        var bottomNode = Node("node_stack_bottom", 0, -1, 0, 0, -1, 0);

        var tankId = draft.Attach(rootId, topNode, "decouplerPart", bottomNode, childMassTonnes: 0.1);
        var engineId = draft.Attach(tankId, topNode, "enginePart", bottomNode, childMassTonnes: 0.5);

        draft.AddStage();
        draft.AssignStage(engineId, 0);

        var doc = EditorAssemblyDraftCraftWriter.Write(draft, catalogue, "RoundTripShip", "Test");

        // Convert to string and re-parse
        var text = doc.ToConfigString();
        var reparsed = CraftDocument.Parse(text);

        // Check header count and keys
        Assert.Equal(doc.HeaderPairs.Count, reparsed.HeaderPairs.Count);
        for (var i = 0; i < doc.HeaderPairs.Count; i++)
        {
            Assert.Equal(doc.HeaderPairs[i].Key, reparsed.HeaderPairs[i].Key);
            Assert.Equal(doc.HeaderPairs[i].Value, reparsed.HeaderPairs[i].Value);
        }

        // Check part count
        Assert.Equal(doc.Parts.Count, reparsed.Parts.Count);

        // Check per-part pairs match (at least istg, dstg, sepI, sqor, symMethod, attm should match)
        var keysToCheck = new[] { "istg", "dstg", "sepI", "sqor", "symMethod", "attm" };
        for (var i = 0; i < doc.Parts.Count; i++)
        {
            foreach (var key in keysToCheck)
            {
                var original = doc.Parts[i].GetFirst(key);
                var roundtripped = reparsed.Parts[i].GetFirst(key);
                Assert.Equal(original, roundtripped);
            }
        }
    }

    /// <summary>
    /// Test with multiple linked children and verify they all round-trip.
    /// </summary>
    [Fact]
    public void Write_part_with_multiple_link_children_round_trips_all_of_them()
    {
        var draft = new EditorAssemblyDraft();
        var catalogue = BuildTestCatalogue();

        var rootId = draft.PlaceRoot("structuralPart", massTonnes: 1.0);
        var topNode = Node("node_stack_top", 0, 1, 0, 0, 1, 0);
        var sideNode = Node("node_attach", 1, 0, 0, 1, 0, 0);
        var bottomNode = Node("node_stack_bottom", 0, -1, 0, 0, -1, 0);

        var child1 = draft.Attach(rootId, topNode, "enginePart", bottomNode, childMassTonnes: 0.5);
        var child2 = draft.Attach(rootId, sideNode, "enginePart", sideNode, childMassTonnes: 0.5);

        var doc = EditorAssemblyDraftCraftWriter.Write(draft, catalogue, "MultiChildShip");

        // Root part should have 2 link lines
        var rootPart = doc.Parts[0];
        var links = rootPart.Links;
        Assert.Equal(2, links.Count);

        // Round-trip and verify
        var text = doc.ToConfigString();
        var reparsed = CraftDocument.Parse(text);
        var reparsedrootPart = reparsed.Parts[0];
        var reparsedLinks = reparsedrootPart.Links;
        Assert.Equal(2, reparsedLinks.Count);
    }

    /// <summary>
    /// Test empty missionFlag value survives round-trip.
    /// </summary>
    [Fact]
    public void Write_empty_missionFlag_survives_round_trip()
    {
        var draft = new EditorAssemblyDraft();
        var catalogue = BuildTestCatalogue();
        draft.PlaceRoot("structuralPart", massTonnes: 1.0);

        var doc = EditorAssemblyDraftCraftWriter.Write(draft, catalogue, "TestShip");
        var text = doc.ToConfigString();
        var reparsed = CraftDocument.Parse(text);

        var missionFlag = reparsed.GetHeader("missionFlag");
        Assert.Equal("", missionFlag);
    }

    /// <summary>
    /// §12.6.2.8: sepI resets at the part that IS the anchor (decoupler or launch
    /// clamp), not at whatever is attached below one. A clamp's child must inherit
    /// the clamp's own sepI, not get reset itself.
    /// </summary>
    [Fact]
    public void Write_launch_clamp_resets_own_sepI_not_its_childs()
    {
        var draft = new EditorAssemblyDraft();
        var catalogue = BuildTestCatalogue();

        var rootId = draft.PlaceRoot("structuralPart", massTonnes: 1.0);
        var topNode = Node("node_stack_top", 0, 1, 0, 0, 1, 0);
        var bottomNode = Node("node_stack_bottom", 0, -1, 0, 0, -1, 0);

        var clampId = draft.Attach(rootId, topNode, "clampPart", bottomNode, childMassTonnes: 0.3);
        var childId = draft.Attach(clampId, topNode, "structuralPart", bottomNode, childMassTonnes: 0.1);

        draft.AddStage();
        draft.AssignStage(clampId, 0);

        var doc = EditorAssemblyDraftCraftWriter.Write(draft, catalogue, "ClampShip");

        var clampPart = doc.Parts[1];
        var childPart = doc.Parts[2];

        // Clamp anchors on itself: sepI == its own istg (0).
        Assert.Equal("0", clampPart.GetFirst("sepI"));
        // The clamp's child inherits the clamp's sepI — it is not itself a reset point.
        Assert.Equal("0", childPart.GetFirst("sepI"));
    }

    /// <summary>
    /// §12.6.2.7: sidx is contiguous 0..k *within* one (file, istg) group, not a
    /// file-wide counter — a later stage's groups must restart at 0.
    /// </summary>
    [Fact]
    public void Write_sidx_restarts_at_zero_per_stage()
    {
        var draft = new EditorAssemblyDraft();
        var catalogue = BuildTestCatalogue();

        var rootId = draft.PlaceRoot("structuralPart", massTonnes: 1.0);
        var topNode = Node("node_stack_top", 0, 1, 0, 0, 1, 0);
        var sideNode = Node("node_attach", 1, 0, 0, 1, 0, 0);
        var otherSideNode = Node("node_attach", -1, 0, 0, -1, 0, 0);
        var bottomNode = Node("node_stack_bottom", 0, -1, 0, 0, -1, 0);

        // Stage 1 (higher istg, fires first): two independent (ungrouped) engines.
        var engineA = draft.Attach(rootId, topNode, "enginePart", bottomNode, childMassTonnes: 0.5);
        var engineB = draft.Attach(rootId, sideNode, "enginePart", sideNode, childMassTonnes: 0.5);

        // Stage 0 (fires last): one more independent engine.
        var engineC = draft.Attach(rootId, otherSideNode, "enginePart", otherSideNode, childMassTonnes: 0.5);

        draft.AddStage(); // stage 0
        draft.AddStage(); // stage 1
        draft.AssignStage(engineA, 1);
        draft.AssignStage(engineB, 1);
        draft.AssignStage(engineC, 0);

        var doc = EditorAssemblyDraftCraftWriter.Write(draft, catalogue, "SidxShip");

        var partById = new Dictionary<string, CraftPart>();
        var entryIds = new[] { rootId, engineA, engineB, engineC };
        for (var i = 0; i < entryIds.Length; i++)
            partById[entryIds[i]] = doc.Parts[i];

        var sidxA = partById[engineA].GetFirst("sidx");
        var sidxB = partById[engineB].GetFirst("sidx");
        var sidxC = partById[engineC].GetFirst("sidx");

        // Two independent (ungrouped) engines in the same stage must get distinct
        // indices, not collapse onto the same one.
        Assert.NotEqual(sidxA, sidxB);
        Assert.Contains(sidxA, new[] { "0", "1" });
        Assert.Contains(sidxB, new[] { "0", "1" });

        // Stage 0's single engine restarts numbering at 0 — it must not continue
        // from stage 1's counter.
        Assert.Equal("0", sidxC);
    }

    /// <summary>
    /// Test that unstaged parts all have istg = -1 and sqor = -1.
    /// </summary>
    [Fact]
    public void Write_unstaged_parts_have_correct_istg_and_sqor()
    {
        var draft = new EditorAssemblyDraft();
        var catalogue = BuildTestCatalogue();

        var rootId = draft.PlaceRoot("structuralPart", massTonnes: 1.0);
        var topNode = Node("node_stack_top", 0, 1, 0, 0, 1, 0);
        var bottomNode = Node("node_stack_bottom", 0, -1, 0, 0, -1, 0);

        // Add an engine but don't stage it
        draft.Attach(rootId, topNode, "enginePart", bottomNode, childMassTonnes: 0.5);

        var doc = EditorAssemblyDraftCraftWriter.Write(draft, catalogue, "UnstagedShip");

        foreach (var part in doc.Parts)
        {
            var istg = part.GetFirst("istg");
            var sqor = part.GetFirst("sqor");
            Assert.Equal("-1", istg);
            Assert.Equal("-1", sqor);
        }
    }

    /// <summary>
    /// Rotations are written RAW — the writer performs no handedness or basis conversion.
    ///
    /// <para>The draft's <c>AssemblyPose.Rotation</c> is a straight copy of the hangar's Unity
    /// <c>Transform.rotation</c>, and the assembly frame IS that hangar frame: a stock
    /// <c>.craft</c> stacks along assembly +Y with <c>rot = 0,0,0,1</c> on every upright stack
    /// part, exactly what an unrotated hangar Transform produces. A <c>Quat.ToUnityHandedness()</c>
    /// once sat here and made editor-written files disagree with stock ones for any non-identity
    /// rotation; the actual defect it was chasing was on the render side
    /// (<c>PartVesselRenderer.ToUnityPartRotation</c>).</para>
    /// </summary>
    [Fact]
    public void Write_emits_assembly_rotations_verbatim()
    {
        var draft = new EditorAssemblyDraft();
        var catalogue = BuildTestCatalogue();

        var rotated = Quat.FromAxisAngle(new Vec3(0.3, 1, 0.1).Normalized, 0.8);
        draft.PlaceRoot("structuralPart", new Pose(new Vec3(0, 10, 0), rotated), massTonnes: 1.0);

        var doc = EditorAssemblyDraftCraftWriter.Write(draft, catalogue, "RotShip");

        var written = doc.Parts[0].Rotation;
        Assert.NotNull(written);
        Assert.Equal(rotated.X, written![0], precision: 6);
        Assert.Equal(rotated.Y, written[1], precision: 6);
        Assert.Equal(rotated.Z, written[2], precision: 6);
        Assert.Equal(rotated.W, written[3], precision: 6);
    }

    /// <summary>
    /// The render rule, stated as algebra so it cannot drift again:
    /// the Unity <c>localRotation</c> a part clone needs is <c>B ⊗ q</c> (a composition —
    /// the part model's own +Y is the stack axis, so the model frame must be carried by the
    /// assembly→body rotation B, not merely relabelled by it), and the renderer obtains it from
    /// the sim's conjugated body rotation by right-multiplying with B:
    /// <c>(B q B⁻¹) ⊗ B = B ⊗ q</c>.
    ///
    /// <para>Note the consequence that pins the bug: for <c>q = identity</c> the answer is B,
    /// NOT identity. Any identity-in/identity-out mapping (every conjugation, including
    /// <c>Quat.ToUnityHandedness()</c>) leaves an unrotated part with its model +Y along
    /// root-local +Y — a lateral axis — so it renders lying on its side inside a stack that is
    /// itself correctly vertical.</para>
    /// </summary>
    [Theory]
    [InlineData(0.0)]
    [InlineData(0.8)]
    [InlineData(2.5)]
    public void Render_rotation_rule_is_composition_with_the_assembly_to_body_basis(double angle)
    {
        var b = CraftAssembly.AssemblyToBodyBasis;
        var q = angle == 0.0
            ? Quat.Identity
            : Quat.FromAxisAngle(new Vec3(0.3, 1, 0.1).Normalized, angle);

        // Plan 281: the sim's body rotation is the craft as built (the file's turn mirrored in X); the left-handed Unity display takes that mirror back
        // before it right-multiplies with B, so the model's rotation is still B (x) q.
        var rendered = (CraftAssembly.MirrorRotation(CraftAssembly.AssemblyToBodyOrientation(q)) * b).Normalized;
        var expected = (b * q).Normalized;

        Assert.Equal(expected.X, rendered.X, precision: 9);
        Assert.Equal(expected.Y, rendered.Y, precision: 9);
        Assert.Equal(expected.Z, rendered.Z, precision: 9);
        Assert.Equal(expected.W, rendered.W, precision: 9);

        // The model's +Y (stack axis in the hangar) must land on the body/root-local stack
        // axis +Z for an unrotated part — the property the old conjugation-only path lost.
        if (angle == 0.0)
        {
            var stack = rendered.Rotate(Vec3.UnitY);
            Assert.Equal(0, stack.X, precision: 9);
            Assert.Equal(0, stack.Y, precision: 9);
            Assert.Equal(1, stack.Z, precision: 9);
        }
    }

    // 038c: Craft type round-trip

    [Fact]
    public void Write_records_VAB_type()
    {
        var draft = new EditorAssemblyDraft(EditorFacility.VAB);
        draft.PlaceRoot("core", massTonnes: 1.0);

        var doc = EditorAssemblyDraftCraftWriter.Write(draft, BuildTestCatalogue(), "Test");

        Assert.NotNull(doc.Type);
        Assert.Equal("VAB", doc.Type);
    }

    [Fact]
    public void Write_records_SPH_type()
    {
        var draft = new EditorAssemblyDraft(EditorFacility.SPH);
        draft.PlaceRoot("core", massTonnes: 1.0);

        var doc = EditorAssemblyDraftCraftWriter.Write(draft, BuildTestCatalogue(), "Test");

        Assert.NotNull(doc.Type);
        Assert.Equal("SPH", doc.Type);
    }

    [Fact]
    public void Write_explicit_type_parameter_overrides_facility()
    {
        var draft = new EditorAssemblyDraft(EditorFacility.VAB);
        draft.PlaceRoot("core", massTonnes: 1.0);

        // Explicitly pass SPH type even though draft is VAB
        var doc = EditorAssemblyDraftCraftWriter.Write(draft, BuildTestCatalogue(), "Test", "", "SPH");

        Assert.NotNull(doc.Type);
        Assert.Equal("SPH", doc.Type);
    }

    /// <summary>
    /// 051: <c>attN</c> is written the stock way, <c>&lt;own node&gt;,&lt;other part&gt;</c>, on both
    /// parts of a stack contact. Node ids are short (<c>top</c>), as in the reference files.
    /// </summary>
    [Fact]
    public void Write_stack_contact_lists_own_node_on_both_parts()
    {
        var draft = new EditorAssemblyDraft();
        var rootId = draft.PlaceRoot("structuralPart", massTonnes: 1.0);
        var topNode = Node("node_stack_top", 0, 1, 0, 0, 1, 0);
        var bottomNode = Node("node_stack_bottom", 0, -1, 0, 0, -1, 0);
        draft.Attach(rootId, topNode, "enginePart", bottomNode, childMassTonnes: 0.5);

        var doc = EditorAssemblyDraftCraftWriter.Write(draft, BuildTestCatalogue(), "TestVessel");

        var root = doc.Parts[0];
        var engine = doc.Parts[1];
        Assert.Equal(new[] { $"top,{engine.PartValue}" }, root.GetValues("attN"));
        Assert.Equal(new[] { $"bottom,{root.PartValue}" }, engine.GetValues("attN"));
    }

    /// <summary>
    /// 051: <c>size</c> is the assembly's bounding box over the parts' drag-cube extents, not the
    /// old <c>1,1,1</c> stub. Two 1.25 m cubes stacked 2 m apart span 1.25 x 3.25 x 1.25.
    /// </summary>
    [Fact]
    public void Write_size_is_bounds_of_part_drag_cube_extents()
    {
        var catalogue = PartCatalogue.FromText(@"
PART
{
    name = box
    mass = 1
    node_stack_top = 0,1,0, 0,1,0, 1
    node_stack_bottom = 0,-1,0, 0,-1,0, 1
    DRAG_CUBE
    {
        cube = Default, 1,1,1, 1,1,1, 1,1,1, 1,1,1, 1,1,1, 1,1,1, 0,0,0, 1.25,1.25,1.25
    }
}
");
        var draft = new EditorAssemblyDraft();
        var rootId = draft.PlaceRoot("box", massTonnes: 1.0);
        draft.Attach(rootId, Node("node_stack_top", 0, 1, 0, 0, 1, 0),
            "box", Node("node_stack_bottom", 0, -1, 0, 0, -1, 0), childMassTonnes: 1.0);

        var doc = EditorAssemblyDraftCraftWriter.Write(draft, catalogue, "Boxes");

        var size = doc.Size!.Split(',').Select(v => double.Parse(v, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
        Assert.Equal(1.25, size[0], 6);
        Assert.Equal(3.25, size[1], 6);
        Assert.Equal(1.25, size[2], 6);
    }
}
