// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Config;
using Periapsis.Data.Craft;
using Periapsis.Data.Parts;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Xunit;
using Xunit.Abstractions;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 237: a fuel line or strut carries where it reaches (<c>PARTDATA</c> <c>pos</c>/<c>rot</c>/<c>dir</c>,
/// docs/01 §12.6.5) through the data layer, the assembly, the editor draft and its writer.
/// </summary>
[Trait("Tier", "Install")]
public class LinkedMesh237Tests
{
    private readonly ITestOutputHelper _output;

    public LinkedMesh237Tests(ITestOutputHelper output) => _output = output;

    private const string Catalogue = """
        PART
        {
            name = structuralPart
            mass = 0.05
            node_stack_top = 0, 1, 0, 0, 1, 0, 1
            node_stack_bottom = 0, -1, 0, 0, -1, 0, 1
        }
        PART
        {
            name = fuelLine
            mass = 0.01
            node_attach = 0, 0, 0, 1, 0, 0
            MODULE
            {
                name = CModuleLinkedMesh
                lineObjName = obj_line
                targetAnchorName = obj_targetAnchor
                anchorCapName = obj_anchorCap
                targetCapName = obj_targetCap
            }
            MODULE
            {
                name = CModuleFuelLine
            }
        }
        """;

    private const string Craft = """
        ship = Lines
        version = 1.12.5
        type = VAB
        PART
        {
            part = structuralPart_200
            pos = 0,0,0
            rot = 0,0,0,1
            link = fuelLine_400
            link = structuralPart_500
        }
        PART
        {
            part = fuelLine_400
            pos = -0.224,-0.054,0.081
            rot = 0,0.5,0,0.866
            srfN = srfAttach,structuralPart_200
            PARTDATA
            {
                tgt = 200
                pos = -0.224,-0.054,0.081
                rot = 0,0.5,0,0.866
                dir = -0.917,-0.222,0.331
            }
        }
        PART
        {
            part = structuralPart_500
            pos = 1,0,0
            rot = 0,0,0,1
            srfN = srfAttach,structuralPart_200
            PARTDATA
            {
                pos = 1,2,3
            }
        }
        """;

    [InstallFact]
    public void Craft_part_and_assembly_carry_pos_rot_dir_of_a_linked_mesh_part_only()
    {
        var catalogue = PartCatalogue.FromText(Catalogue);
        var doc = CraftDocument.Parse(ConfigParser.Parse(Craft).File!);
        var line = doc.Parts[1];
        Assert.Equal(new[] { -0.224, -0.054, 0.081 }, line.LinkedMeshPosition);
        Assert.Equal(new[] { 0.0, 0.5, 0.0, 0.866 }, line.LinkedMeshRotation);
        Assert.Equal(new[] { -0.917, -0.222, 0.331 }, line.LinkedMeshDirection);
        Assert.Null(doc.Parts[0].LinkedMeshPosition);

        var asm = CraftAssembly.Build(doc, catalogue);
        var linked = asm.Parts[1].LinkedMesh;
        Assert.NotNull(linked);
        Assert.True(System.Math.Abs(linked.Value.Position.X + 0.224) < 1e-9);
        Assert.True(System.Math.Abs(linked.Value.Rotation.W - 0.866) < 1e-9);
        Assert.True(System.Math.Abs(linked.Value.Direction.Z - 0.331) < 1e-9);
        Assert.Null(asm.Parts[0].LinkedMesh);
        // A PARTDATA pos on a part whose definition has no CModuleLinkedMesh is not a linked mesh.
        Assert.Null(asm.Parts[2].LinkedMesh);
    }

    [InstallFact]
    public void Draft_load_and_write_keep_pos_rot_dir_identically()
    {
        var catalogue = PartCatalogue.FromText(Catalogue);
        var doc = CraftDocument.Parse(ConfigParser.Parse(Craft).File!);

        var result = EditorAssemblyDraftCraftLoader.Load(doc, catalogue);
        var failure = result as EditorAssemblyDraftCraftLoader.LoadResult.Failure;
        Assert.True(failure is null, failure is null ? "" : string.Join("; ", failure.Problems));
        var draft = ((EditorAssemblyDraftCraftLoader.LoadResult.Success)result).Draft;
        var lineEntry = draft.Entries.Single(e => e.PartName == "fuelLine");
        Assert.NotNull(lineEntry.LinkedMesh);
        Assert.NotNull(draft.Snapshot().Parts.Single(p => p.PartName == "fuelLine").LinkedMesh);

        var written = EditorAssemblyDraftCraftWriter.Write(draft, catalogue, "Lines");
        var reparsed = CraftDocument.Parse(ConfigParser.Parse(written.ToConfigString()).File!);
        var writtenLine = reparsed.Parts.Single(p => p.GetPartName() == "fuelLine");
        Assert.Equal(doc.Parts[1].LinkedMeshPosition, writtenLine.LinkedMeshPosition);
        Assert.Equal(doc.Parts[1].LinkedMeshRotation, writtenLine.LinkedMeshRotation);
        Assert.Equal(doc.Parts[1].LinkedMeshDirection, writtenLine.LinkedMeshDirection);
        var rootValue = reparsed.Parts[0].PartValue;
        Assert.Equal(rootValue.Substring(rootValue.LastIndexOf('_') + 1), writtenLine.FuelLineTarget);
    }

    [InstallFact]
    public void A_line_not_yet_linked_in_the_editor_has_no_linked_mesh()
    {
        var catalogue = PartCatalogue.FromText(Catalogue);
        var draft = new EditorAssemblyDraft();
        draft.PlaceRoot("fuelLine", massTonnes: 0.01);

        var written = EditorAssemblyDraftCraftWriter.Write(draft, catalogue, "Lines");

        Assert.Null(written.Parts[0].LinkedMeshPosition);
        Assert.Null(draft.Snapshot().Parts[0].LinkedMesh);
    }

    [InstallFact]
    public void Corpus_every_stock_linked_part_has_pos_rot_dir_and_dir_is_pos_normalised()
    {
        var installRoot = Periapsis.Data.Tests.KspCorpus.InstallRoot;
        if (installRoot == null)
            return;
        var (catalogue, _) = InstallCache.PartCatalogueFrom(Path.Combine(installRoot, "GameData"));

        var files = new List<string>();
        foreach (var facility in new[] { "VAB", "SPH" })
        {
            var dir = Path.Combine(installRoot, "Ships", facility);
            if (Directory.Exists(dir))
                files.AddRange(Directory.EnumerateFiles(dir, "*.craft").OrderBy(f => f, StringComparer.Ordinal));
        }
        Assert.NotEmpty(files);

        int linkedParts = 0, withPos = 0, withRot = 0, withDir = 0, dirMatchesPos = 0, posOnUnlinked = 0;
        int plusXAlongDir = 0, minusXAlongDir = 0, yawOnly = 0;
        foreach (var file in files)
        {
            var doc = CraftDocument.Parse(ConfigParser.ParseFile(file).File!);
            foreach (var part in doc.Parts)
            {
                catalogue.TryGet(part.GetPartName(), out var def);
                if (!LinkedMeshData.HasLinkedMesh(def))
                {
                    if (part.LinkedMeshPosition is not null)
                        posOnUnlinked++;
                    continue;
                }

                linkedParts++;
                var pos = part.LinkedMeshPosition;
                var rot = part.LinkedMeshRotation;
                var dir = part.LinkedMeshDirection;
                if (pos is not null) withPos++;
                if (rot is not null) withRot++;
                if (dir is not null) withDir++;
                if (pos is null || dir is null || rot is null)
                    continue;
                var p = new Vec3(pos[0], pos[1], pos[2]);
                var d = new Vec3(dir[0], dir[1], dir[2]);
                // A zero-length strut (pos about 0) carries dir 0 or noise: nothing to compare.
                if (p.Magnitude < 1e-3 || (p / p.Magnitude - d).Magnitude < 1e-2)
                    dirMatchesPos++;
                var x = new Quat(rot[0], rot[1], rot[2], rot[3]).Rotate(new Vec3(1, 0, 0));
                var dot = x.X * d.X + x.Y * d.Y + x.Z * d.Z;
                if (dot > 0.9) plusXAlongDir++;
                else if (dot < -0.9) minusXAlongDir++;
                // rot is the target anchor's yaw about the part's own +Y: it keeps +Y and turns +X to the horizontal part of -dir.
                var q = new Quat(rot[0], rot[1], rot[2], rot[3]).Rotate(new Vec3(0, 1, 0));
                if (System.Math.Abs(q.Y - 1) < 1e-3) yawOnly++;
            }
        }

        _output.WriteLine($"linked parts {linkedParts}; pos {withPos}; rot {withRot}; dir {withDir}; dir==pos normalised or pos~0 {dirMatchesPos}; "
            + $"rot*+X along dir {plusXAlongDir}; rot*+X against dir {minusXAlongDir}; rot keeps +Y {yawOnly}; PARTDATA pos on unlinked parts {posOnUnlinked} (of {files.Count} craft)");
        Assert.True(linkedParts > 0);
        Assert.Equal(linkedParts, withPos);
        Assert.Equal(linkedParts, withRot);
        Assert.Equal(linkedParts, withDir);
        Assert.Equal(linkedParts, dirMatchesPos);
    }
}
