// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using Periapsis.Data.Craft;
using Periapsis.Data.Parts;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Xunit.Abstractions;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 303: the editor snapshot's centre of mass uses the same mass-point rule as flight assembly (part origin + CoMOffset through the part pose).</summary>
public class EditorComOffset303Tests
{
    private readonly ITestOutputHelper _out;
    public EditorComOffset303Tests(ITestOutputHelper o) => _out = o;

    private static AttachmentNode Node(string key)
    {
        Assert.True(AttachmentNode.TryParse(key, "0,0,0,0,-1,0", out var n));
        return n;
    }

    [Fact]
    public void Two_part_draft_centre_of_mass_is_hand_summed()
    {
        // Part "a": 1 t at the origin, no offset. Part "b": 3 t at (0, 2, 0) turned 90 degrees about Y (part +Z -> assembly +X), CoMOffset (0, 0, 0.8).
        // b's mass point = (0.8, 2, 0). By hand: CoM = (3*0.8, 3*2, 0) / 4 = (0.6, 1.5, 0). At origins it would be (0, 1.5, 0).
        var cat = new Dictionary<string, PartDefinition>
        {
            ["a"] = PartDefinition.Parse("PART\n{\n    name = a\n    mass = 1\n}"),
            ["b"] = PartDefinition.Parse("PART\n{\n    name = b\n    mass = 3\n    CoMOffset = 0, 0, 0.8\n}"),
        };
        var draft = new EditorAssemblyDraft();
        var root = draft.PlaceRoot("a", 1.0);
        draft.AttachAt(root, Node("node_stack_top"), "b", Node("node_stack_bottom"),
            new Pose(new Vec3(0, 2, 0), Quat.FromAxisAngle(Vec3.UnitY, System.Math.PI / 2)), 3.0);

        var withOffset = draft.Snapshot(cat).CentreOfMass;
        Assert.Equal(0.6, withOffset.X, 9);
        Assert.Equal(1.5, withOffset.Y, 9);
        Assert.Equal(0.0, withOffset.Z, 9);
        var atOrigins = draft.Snapshot().CentreOfMass;
        Assert.Equal(0.0, atOrigins.X, 9);
    }

    [Trait("Tier", "Install")]
    [InstallTheory]
    [InlineData("VAB", "Kerbal X")]
    [InlineData("SPH", "Aeris 4A")]
    public void Editor_centre_of_mass_equals_flight_centre_of_mass(string dir, string name)
    {
        var root = Periapsis.Data.Tests.KspCorpus.InstallRootRequired;
        var path = Path.Combine(root, "Ships", dir, name + ".craft");
        Assert.True(File.Exists(path), "missing in the install: " + path);
        var (cat, _) = InstallCache.PartCatalogueFrom(Path.Combine(root, "GameData"));
        var doc = CraftDocument.Parse(File.ReadAllText(path));

        var load = EditorAssemblyDraftCraftLoader.Load(doc, cat);
        var draft = Assert.IsType<EditorAssemblyDraftCraftLoader.LoadResult.Success>(load).Draft;
        var flight = CraftAssembly.Build(doc, cat).CentreOfMass; // dry masses on both sides: the draft entries carry dry mass
        // The hangar's draft is under the presentation root (plan 299), the flight's centre is in the file's frame: compare through the root.
        var editor = EditorFacilityFrame.RootOf(draft.Facility).Rotate(draft.Snapshot(cat.ByName).CentreOfMass);
        var origins = EditorFacilityFrame.RootOf(draft.Facility).Rotate(draft.Snapshot().CentreOfMass);
        var d = (editor - flight).Magnitude;
        _out.WriteLine(string.Format(CultureInfo.InvariantCulture, "{0}: editor vs flight {1:F6} m; editor at origins vs flight {2:F4} m", name, d, (origins - flight).Magnitude));
        Assert.True(d < 1e-3, $"{name}: editor CoM {d} m from flight CoM");
    }
}
