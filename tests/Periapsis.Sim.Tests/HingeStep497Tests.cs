// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Linq;
using Periapsis.Sim.Aero;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 499: the body-frame view of a block list reads the bits the whole conversion gave, and the link motion map answers as the per-part dictionary did.</summary>
public sealed class HingeStep497Tests
{
    private static bool Same(double a, double b) => BitConverter.DoubleToInt64Bits(a) == BitConverter.DoubleToInt64Bits(b);

    [Theory]
    [InlineData(1)]
    [InlineData(33)]
    [InlineData(621)]
    public void The_body_frame_view_reads_the_bits_of_the_whole_conversion(int count)
    {
        var random = new Random(497 + count);
        var parts = Enumerable.Range(0, count).Select(i => new CraftAssemblyPart(
            "p" + i, "tank",
            new Pose(new Vec3(random.NextDouble() * 10, random.NextDouble() * 20, random.NextDouble() * 5),
                Quat.FromAxisAngle(new Vec3(random.NextDouble() - 0.5, random.NextDouble() - 0.5, random.NextDouble() - 0.5), random.NextDouble() * 6.0)),
            100.0 + i, i % 3)).ToList();
        var list = PartBlockList.From(parts);
        for (var round = 0; round < 3; round++)
        {
            var com = new Vec3(random.NextDouble(), random.NextDouble() * 3, random.NextDouble());
            var view = new BodyFramePartList(list, com);
            Assert.Equal(count, view.Count);
            var viewed = view.ToList();
            for (var i = 0; i < count; i++)
            {
                var part = list[i];
                var expected = CraftAssembly.AssemblyToBodyPose(new Pose(part.LocalPose.Position - com, part.LocalPose.Rotation));
                foreach (var got in new[] { view[i], viewed[i] })
                {
                    Assert.Equal(part.PartInstanceId, got.PartInstanceId);
                    Assert.Equal(part.Stage, got.Stage);
                    Assert.True(Same(expected.Position.X, got.LocalPose.Position.X) && Same(expected.Position.Y, got.LocalPose.Position.Y) && Same(expected.Position.Z, got.LocalPose.Position.Z));
                    Assert.True(Same(expected.Rotation.X, got.LocalPose.Rotation.X) && Same(expected.Rotation.Y, got.LocalPose.Rotation.Y)
                        && Same(expected.Rotation.Z, got.LocalPose.Rotation.Z) && Same(expected.Rotation.W, got.LocalPose.Rotation.W));
                }
            }
            // a part moved: the next list shares the other blocks and the view still reads the new pose
            var builder = new PartBlockList.Builder(list);
            builder[0] = builder[0] with { LocalPose = new Pose(new Vec3(1, 2, 3), Quat.Identity) };
            list = builder.Build();
        }
    }

    [Fact]
    public void The_link_motion_map_gives_the_first_moving_link_and_the_rest_as_outer()
    {
        var carried = LinkMotionMap.CarriedBy(new List<IReadOnlyList<string>> { new[] { "a", "b" }, new[] { "b", "c" }, new[] { "b" } });
        var m0 = new LinkMotion(new Vec3(1, 0, 0), Vec3.Zero, Vec3.Zero, 0.0);
        var m2 = new LinkMotion(new Vec3(0, 1, 0), Vec3.Zero, Vec3.Zero, 0.0);
        var map = new LinkMotionMap(carried, new LinkMotion?[] { m0, null, m2 });
        Assert.True(map.TryGetValue("a", out var a));
        Assert.Equal(m0, a);
        Assert.False(map.TryGetValue("c", out _));
        Assert.False(map.TryGetValue("zz", out _));
        Assert.True(map.TryGetValue("b", out var b));
        Assert.Equal(m0.AngularVelocity, b.AngularVelocity);
        Assert.Single(b.Outer!);
        Assert.Equal(m2.AngularVelocity, b.Outer![0].AngularVelocity);
        Assert.Equal(2, map.Count);
    }
}
