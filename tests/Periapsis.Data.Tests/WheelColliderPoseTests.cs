// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.IO;
using System.Linq;
using Periapsis.Data.Config;
using Periapsis.Data.Model;
using Periapsis.Data.Parts;
using Xunit;
using Xunit.Abstractions;

namespace Periapsis.Data.Tests;

/// <summary>Plan 264: the wheel collider pose rule (moved from the two heads), against the stock small gear.</summary>
[Trait("Tier", "Install")]
public class WheelColliderPoseTests
{
    private readonly ITestOutputHelper _out;
    public WheelColliderPoseTests(ITestOutputHelper o) => _out = o;

    [InstallFact]
    public void Stock_small_gear_collider_object_gets_an_identity_pose_and_nothing_else_changes()
    {
        var root = KspCorpus.InstallRoot;
        if (root == null) { _out.WriteLine("no install"); return; }
        var dir = Path.Combine(root, "GameData", "Squad", "Parts", "Wheel", "LandingGear");
        var cfg = Path.Combine(dir, "GearSmall.cfg");
        var mu = Path.Combine(dir, "GearSmall.mu");
        if (!File.Exists(cfg) || !File.Exists(mu)) { _out.WriteLine("gear files not found"); return; }

        var def = PartDefinition.Parse(File.ReadAllText(cfg));
        var model = MuMeshExtractor.ExtractFile(mu);
        var original = model.RootObject!;

        // Written down by hand from the stock model: the root object "Small" has one child "WheelCollider" at (0.025, -0.9306, -0.3983)
        // with identity rotation and scale 1; below it "Small" (scale 0.9) holds the gear. The part names it by wheelColliderTransformName.
        var before = original.Children.Single(c => c.Name == "WheelCollider");
        Assert.Equal(-0.93057567f, before.Position[1], 5);
        Assert.Equal(0.025f, before.Position[0], 3);

        var neutral = WheelColliderPose.Neutralise(original, def);
        var after = neutral.Children.Single(c => c.Name == "WheelCollider");
        Assert.Equal(new float[] { 0f, 0f, 0f }, after.Position);
        Assert.Equal(new float[] { 0f, 0f, 0f, 1f }, after.Rotation);
        Assert.Equal(before.Scale, after.Scale);            // scale is left alone
        Assert.Same(before.Children[0], after.Children[0]); // what hangs below is shared and unchanged
        Assert.Equal(0.9f, after.Children[0].Scale[0], 5);
        // The input is never changed.
        Assert.Equal(-0.93057567f, before.Position[1], 5);
        Assert.NotSame(original, neutral);
    }

    [InstallFact]
    public void A_part_without_the_key_is_returned_unchanged()
    {
        var def = PartDefinition.Parse("PART\n{\n\tname = noWheel\n\tmodule = Part\n}\n");
        var node = new ObjectNode("a", new float[] { 1, 2, 3 }, new float[] { 0, 0, 0, 1 }, new float[] { 1, 1, 1 },
            System.Array.Empty<MeshData>(), System.Array.Empty<ObjectNode>());
        Assert.Same(node, WheelColliderPose.Neutralise(node, def));
    }
}
