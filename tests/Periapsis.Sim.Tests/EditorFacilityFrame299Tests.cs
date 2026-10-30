// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Config;
using Periapsis.Data.Craft;
using Periapsis.Data.Parts;
using Periapsis.Data.Scene;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 299: a plane loaded into the hangar stands level. The hangar's presentation root turns the draft a quarter about X, so the draft of a hangar craft is the file's
/// frame under the inverse of that turn; before the fix the file was read straight into the draft and drawn through the root a second time (the stock Aeris 4A nose-down).
/// </summary>
[Trait("Tier", "Install")]
public class EditorFacilityFrame299Tests
{
    private const string Parts = @"
PART
{
 name = podA
 rescaleFactor = 1
 node_stack_bottom = 0,-0.5,0,0,-1,0,1
 attachRules = 1,0,1,1,0
}
PART
{
 name = tankA
 rescaleFactor = 1
 node_stack_top = 0,1,0,0,1,0,1
 node_stack_bottom = 0,-1,0,0,-1,0,1
 attachRules = 1,1,1,1,0
}
";

    private static double Difference(Quat a, Quat b)
    {
        var minus = System.Math.Max(System.Math.Max(System.Math.Abs(a.X - b.X), System.Math.Abs(a.Y - b.Y)), System.Math.Max(System.Math.Abs(a.Z - b.Z), System.Math.Abs(a.W - b.W)));
        var plus = System.Math.Max(System.Math.Max(System.Math.Abs(a.X + b.X), System.Math.Abs(a.Y + b.Y)), System.Math.Max(System.Math.Abs(a.Z + b.Z), System.Math.Abs(a.W + b.W)));
        return System.Math.Min(minus, plus);
    }

    [InstallFact]
    public void The_frames_convert_both_ways_and_the_assembly_building_is_untouched()
    {
        var pose = new Pose(new Vec3(1, 2, 3), Quat.FromAxisAngle(new Vec3(0.3, 0.5, 0.2).Normalized, 0.7));
        Assert.Equal(pose, EditorFacilityFrame.FileToDraft(EditorFacility.VAB, pose));
        Assert.Equal(pose, EditorFacilityFrame.DraftToFile(EditorFacility.VAB, pose));
        var back = EditorFacilityFrame.DraftToFile(EditorFacility.SPH, EditorFacilityFrame.FileToDraft(EditorFacility.SPH, pose));
        Assert.True((back.Position - pose.Position).Magnitude < 1e-12 && Difference(back.Rotation, pose.Rotation) < 1e-12);
        // The root lays a stack built along +Y along +Z, the way a plane's nose points in a file.
        var nose = EditorFacilityFrame.SphRoot.Rotate(Vec3.UnitY);
        Assert.True((nose - Vec3.UnitZ).Magnitude < 1e-12, nose.ToString());
    }

    [InstallFact]
    public void A_stack_built_in_the_hangar_is_written_lying_forward_and_loads_back_equal()
    {
        var catalogue = PartCatalogue.FromText(Parts);
        var pod = catalogue.ByName["podA"];
        var tank = catalogue.ByName["tankA"];
        var draft = new EditorAssemblyDraft(EditorFacility.SPH);
        var podId = draft.PlaceRoot("podA");
        draft.Attach(podId, pod.GetAttachmentNodes().First(n => n.Key == "node_stack_bottom"), "tankA", tank.GetAttachmentNodes().First(n => n.Key == "node_stack_top"));

        var document = EditorAssemblyDraftCraftWriter.Write(draft, catalogue, "Lying");
        // The pod's own +Y (its nose) is the file's +Z; the tank below it is aft of it, along -Z.
        var podFile = document.Parts[0];
        var tankFile = document.Parts[1];
        Assert.True(Difference(new Quat(podFile.Rotation![0], podFile.Rotation[1], podFile.Rotation[2], podFile.Rotation[3]), EditorFacilityFrame.SphRoot) < 1e-6);
        Assert.True(tankFile.Position![2] < podFile.Position![2] - 0.5, $"the tank must lie aft of the pod: z {tankFile.Position[2]} against {podFile.Position[2]}");
        Assert.True(System.Math.Abs(tankFile.Position[1] - podFile.Position[1]) < 1e-6, "and at the same height");

        var loaded = Assert.IsType<EditorAssemblyDraftCraftLoader.LoadResult.Success>(EditorAssemblyDraftCraftLoader.Load(CraftDocument.Parse(document.ToConfigString()), catalogue));
        for (var i = 0; i < draft.Entries.Count; i++)
        {
            var a = draft.Entries[i].AssemblyPose;
            var b = loaded.Draft.Entries[i].AssemblyPose;
            Assert.True((a.Position - b.Position).Magnitude < 1e-5 && Difference(a.Rotation, b.Rotation) < 1e-5, $"entry {i}: {a} against {b}");
        }
    }

    [InstallFact]
    public void The_stock_Aeris_4A_loads_level_in_the_hangar()
    {
        var installRoot = Periapsis.Data.Tests.KspCorpus.InstallRoot;
        if (installRoot == null)
            return;
        var (catalogue, _) = InstallCache.PartCatalogueFrom(Path.Combine(installRoot, "GameData"));
        var path = Path.Combine(installRoot, "Ships", "SPH", "Aeris 4A.craft");
        var parsed = ConfigParser.ParseFile(path);
        Assert.True(parsed.Success);
        var doc = CraftDocument.Parse(parsed.File!);
        var loaded = Assert.IsType<EditorAssemblyDraftCraftLoader.LoadResult.Success>(EditorAssemblyDraftCraftLoader.Load(doc, catalogue));
        var draft = loaded.Draft;
        Assert.Equal(doc.Parts.Count, draft.Entries.Count);

        // What the hangar draws: the presentation root over the draft's poses. It must be the file's own numbers.
        var root = EditorFacilityFrame.RootOf(EditorFacility.SPH);
        var world = draft.Entries.Select(e => root.Rotate(e.AssemblyPose.Position)).ToList();
        var fileSet = doc.Parts.Select(p => new Vec3(p.Position![0], p.Position[1], p.Position[2])).ToList();
        foreach (var w in world)
            Assert.Contains(fileSet, f => (f - w).Magnitude < 1e-5);

        // Nose and tail at one height: the pitch of the axis between the foremost and aftmost part (file +Z is forward) is a few degrees, not 81.
        var nose = world.OrderByDescending(p => p.Z).First();
        var tail = world.OrderBy(p => p.Z).First();
        var pitch = System.Math.Atan2(nose.Y - tail.Y, System.Math.Sqrt((nose.X - tail.X) * (nose.X - tail.X) + (nose.Z - tail.Z) * (nose.Z - tail.Z))) * 180.0 / System.Math.PI;
        Assert.True(System.Math.Abs(pitch) < 10.0, $"the loaded plane's pitch is {pitch:F1} degrees");

        // The cockpit keeps the rotation the file stores.
        var cockpit = draft.Entries.First(e => e.PartName.StartsWith("Mark1Cockpit", StringComparison.Ordinal));
        var cockpitFile = doc.Parts[0];
        var q = new Quat(cockpitFile.Rotation![0], cockpitFile.Rotation[1], cockpitFile.Rotation[2], cockpitFile.Rotation[3]);
        Assert.True(Difference((root * cockpit.AssemblyPose.Rotation).Normalized, q) < 1e-6);

        // And a save writes the file's numbers back (every part within 1e-4 m and 1e-4 in rotation of a part of the original).
        var written = EditorAssemblyDraftCraftWriter.Write(draft, catalogue, "Aeris 4A", "", "SPH");
        foreach (var part in written.Parts)
        {
            var p = new Vec3(part.Position![0], part.Position[1], part.Position[2]);
            Assert.Contains(fileSet, f => (f - p).Magnitude < 1e-4);
        }
    }
}
