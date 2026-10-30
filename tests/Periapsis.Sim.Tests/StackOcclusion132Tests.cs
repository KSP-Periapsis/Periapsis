// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.IO;
using Periapsis.Data.Craft;
using Periapsis.Data.Parts;
using Periapsis.Sim.Aero;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Xunit.Abstractions;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 132: a stack contact reduces the face the part's attach node points along, even when the node sits at the part's
/// origin. Stock <c>Ariane 5</c> read from the install (corpus-guarded).
/// </summary>
[Trait("Tier", "Install")]
public class StackOcclusion132Tests
{
    private readonly ITestOutputHelper _out;
    public StackOcclusion132Tests(ITestOutputHelper o) => _out = o;

    private static readonly string[] FaceNames = { "+X", "-X", "+Y", "-Y", "+Z", "-Z" };

    private sealed class Loaded
    {
        public IReadOnlyList<CraftAssemblyPart> Parts = null!;
        public VesselDragOcclusion Occlusion = null!;
        public IReadOnlyDictionary<string, PartDefinition> Defs = null!;
        public IReadOnlyDictionary<string, PartDragCubes> Cubes = null!;
    }

    private Loaded? Load(string craftName)
    {
        var root = Periapsis.Data.Tests.KspCorpus.InstallRoot;
        if (root == null) { _out.WriteLine("no install"); return null; }
        var craftPath = Path.Combine(root, "Ships", "VAB", craftName + ".craft");
        var partDatabase = Path.Combine(root, "PartDatabase.cfg");
        if (!File.Exists(craftPath) || !File.Exists(partDatabase)) { _out.WriteLine("no craft or PartDatabase"); return null; }
        var gameData = Path.Combine(root, "GameData");
        var (catalogue, _) = InstallCache.PartCatalogueFrom(gameData);
        var densities = Periapsis.Sim.Config.ResourceDefinitionConfig.DensitiesKgPerUnitFromDirectory(gameData);
        var assembly = CraftAssembly.Build(CraftDocument.Parse(File.ReadAllText(craftPath)), catalogue, densities);
        var cubes = VesselAeroSampler.ResolveByPartName(DragCubeSet.ParseFile(partDatabase));
        var wings = LiftingSurfaceData.Build(catalogue.Parts).Entries.ToDictionary(e => e.PartName, System.StringComparer.Ordinal);
        return new Loaded
        {
            Parts = assembly.Parts,
            Defs = catalogue.ByName,
            Cubes = cubes,
            Occlusion = DragOcclusion.Compute(assembly.Parts, catalogue.ByName, cubes, VesselAeroSampler.DefaultDragCubeLabel, wings),
        };
    }

    private void PrintTable(Loaded s)
    {
        var byId = s.Parts.ToDictionary(p => p.PartInstanceId);
        foreach (var p in s.Parts.OrderByDescending(p => p.LocalPose.Position.Y))
        {
            if (!s.Occlusion.CubeLabels.TryGetValue(p.PartInstanceId, out var label)) continue;
            var cube = s.Cubes[p.PartName].ByLabel[label];
            s.Occlusion.FaceAreaReductions.TryGetValue(p.PartInstanceId, out var red);
            var cells = string.Join(" ", Enumerable.Range(0, 6).Select(i =>
                $"{FaceNames[i]} {(red?[i] ?? 0):F2}/{cube.Faces[i].Area:F2}"));
            _out.WriteLine($"y {p.LocalPose.Position.Y,6:F2} {p.PartName,-22} reduced/raw: {cells}");
            var up = p.LocalPose.Rotation.Rotate(Vec3.UnitY);
            var nodes = s.Defs.TryGetValue(p.PartName, out var def)
                ? string.Join("; ", def.GetAttachmentNodes().Where(n => n.Key.StartsWith("node_stack")).Select(n => $"{n.Key.Replace("node_stack_", "")} y{n.PosY:F2} dir{n.DirY:F0}"))
                : "";
            _out.WriteLine($"      axis(+Y) -> world ({up.X:F0},{up.Y:F0},{up.Z:F0}); nodes: {nodes}");
            foreach (var l in p.AttachLinks ?? System.Array.Empty<CraftAttachLink>())
                if (byId.TryGetValue(l.OtherInstanceId, out var o) && string.CompareOrdinal(p.PartInstanceId, o.PartInstanceId) < 0)
                    _out.WriteLine($"      link {l.NodeKey}{(l.IsSurface ? " (srf)" : "")} -> {o.PartName} y {o.LocalPose.Position.Y:F2}");
        }
    }

    [InstallFact]
    public void Corpus_Ariane_the_Poodle_top_face_is_reduced_by_its_contact_with_the_flat_tank()
    {
        var s = Load("Ariane 5");
        if (s == null) return;
        PrintTable(s);

        var poodle = s.Parts.Single(p => p.PartName == "liquidEngine2-2_v2");
        var flat = s.Parts.Single(p => p.PartName == "fuelTankSmallFlat");
        var label = s.Occlusion.CubeLabels[poodle.PartInstanceId];
        var flatLabel = s.Occlusion.CubeLabels[flat.PartInstanceId];
        var contact = System.Math.Min(s.Cubes[poodle.PartName].ByLabel[label].Faces[2].Area,
            s.Cubes[flat.PartName].ByLabel[flatLabel].Faces[3].Area);
        Assert.True(contact > 0.1);
        Assert.True(s.Occlusion.FaceAreaReductions.TryGetValue(poodle.PartInstanceId, out var red));
        Assert.True(System.Math.Abs(red![2] - contact) < 1e-6, $"Poodle +Y reduced {red[2]:F3}, contact {contact:F3}");
        // Before the fix the flat tank (origin 0.18 m below the Poodle's top node at 0|0|0) read as "below" the Poodle: the
        // Poodle's +Y got 0 and its -Y got the flat tank's 1.21 on top of the decoupler's 4.85 (6.07 on a 4.85 face), while the
        // flat tank's +Y got 2.43 on a 1.21 face and its -Y got 0.
        Assert.True(System.Math.Abs(red[3] - 4.85) < 0.01, $"Poodle -Y reduced {red[3]:F3}, the decoupler contact is 4.85");
        Assert.True(s.Occlusion.FaceAreaReductions.TryGetValue(flat.PartInstanceId, out var flatRed));
        Assert.True(System.Math.Abs(flatRed![2] - contact) < 1e-6, $"flat tank +Y reduced {flatRed[2]:F3}");
        Assert.True(System.Math.Abs(flatRed[3] - contact) < 1e-6, $"flat tank -Y reduced {flatRed[3]:F3}");
    }
}
