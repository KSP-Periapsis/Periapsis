// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Model;
using Periapsis.Sim.Presentation;
using Xunit.Abstractions;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 1542: the HG-20 relay antenna of the modded copy (<c>PERIAPSIS_MOD_CORPUS</c>) turns its arm on <c>localEulerAnglesRaw</c> channels, which the
/// clip sampler once ignored (the antenna sat folded when deployed). Its deploy clip must move the pivots between the two ends.
/// </summary>
public class DeployClipResolutionTests
{
    private readonly ITestOutputHelper _out;

    public DeployClipResolutionTests(ITestOutputHelper output) => _out = output;

    private static string? Hg20Model()
    {
        var root = Environment.GetEnvironmentVariable("PERIAPSIS_MOD_CORPUS");
        if (root is null)
            return null;
        var path = Path.Combine(root, "GameData", "ReStock", "Assets", "Communication", "restock-relay-radial-2.mu");
        return File.Exists(path) ? path : null;
    }

    [Fact]
    public void Hg20_deploy_clip_turns_the_lower_pivot_a_quarter_turn_about_y()
    {
        if (Hg20Model() is not { } path)
            return;
        var model = MuMeshExtractor.ExtractFile(path);
        var clip = model.Animations.Select(a => a.FindClip("Deploy")).First(c => c is not null)!;

        var stowed = ClipPose.SampleAll(clip, 0.0, null, out _);
        var deployed = ClipPose.SampleAll(clip, clip.Duration, null, out _);

        var (_, y0, _) = ClipPose.ToEulerDegrees(stowed["lower pivot"].Rotation);
        var (_, y1, _) = ClipPose.ToEulerDegrees(deployed["lower pivot"].Rotation);
        _out.WriteLine($"lower pivot yaw: stowed {y0:0.###}, deployed {y1:0.###}");
        Assert.Equal(0.0, y0, 3);
        Assert.Equal(-90.0, y1, 3);

        const string dish = "lower pivot/arm_radial/upper pivot/dish/emitter";
        Assert.Equal(0.14, deployed[dish].Position.X, 3);
    }

    [Fact]
    public void Hg20_arm_dish_turns_ninety_degrees_each_way()
    {
        if (Hg20Model() is not { } path)
            return;
        var model = MuMeshExtractor.ExtractFile(path);
        var clip = model.Animations.Select(a => a.FindClip("Deploy")).First(c => c is not null)!;

        const string dish = "lower pivot/arm_radial_reverse/upper pivot/dish";
        var (_, early, _) = ClipPose.ToEulerDegrees(ClipPose.SampleAll(clip, 2.017, null, out _)[dish].Rotation);
        var (_, late, _) = ClipPose.ToEulerDegrees(ClipPose.SampleAll(clip, 2.817, null, out _)[dish].Rotation);
        Assert.Equal(90.0, early, 3);
        Assert.Equal(-90.0, late, 3);
    }
}
