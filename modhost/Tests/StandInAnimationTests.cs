// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.ModHost.Native.Engine;
using UnityEngine;

namespace Periapsis.ModHost.Native.Tests;

/// <summary>
/// Plan 1988: the legacy animation stand-in poses a non-looping clip's last frame before it stops (the state used to be disabled before its end was
/// sampled, so the pose stopped one tick short of the clip end). The wrap modes follow the script reference: Once stops and rewinds, ClampForever holds.
/// </summary>
[Collection("NativeWorld")]
public sealed class StandInAnimationTests
{
    /// <summary>A one-second clip played on a player with <paramref name="mode"/>; the list collects the times the host's pose was given.</summary>
    private static (Animation Anim, List<double> Poses) Player(WrapMode mode)
    {
        var poses = new List<double>();
        var anim = new GameObject("anim").AddComponent<Animation>();
        anim.wrapMode = mode;
        anim.AddClip(new AnimationClip { length = 1f, Pose = t => poses.Add(t) }, "run");
        anim.Play("run");
        return (anim, poses);
    }

    private static void Tick(Animation anim, int ticks)
    {
        for (var i = 0; i < ticks; i++)
            ((IEngineTickable)anim).EngineTick(0.25f);
    }

    [Fact]
    public void A_once_clip_poses_its_last_frame_before_it_stops()
    {
        var (anim, poses) = Player(WrapMode.Once);
        Tick(anim, 4); // 0.25, 0.5, 0.75, 1.0: the fourth tick reaches the end
        Assert.Equal(4, poses.Count);
        Assert.Equal(1.0, poses[^1], 6);
        Assert.False(anim.IsPlaying("run"));
        Assert.Equal(0f, anim["run"]!.time, 6); // rewound

        Tick(anim, 3); // stopped: no more poses
        Assert.Equal(4, poses.Count);
    }

    [Fact]
    public void A_once_clip_that_has_not_reached_its_end_keeps_playing()
    {
        var (anim, poses) = Player(WrapMode.Once);
        Tick(anim, 3);
        Assert.Equal(3, poses.Count);
        Assert.Equal(0.75, poses[^1], 6);
        Assert.True(anim.IsPlaying("run"));
    }

    [Fact]
    public void A_clamp_forever_clip_holds_its_last_frame_and_keeps_playing()
    {
        var (anim, poses) = Player(WrapMode.ClampForever);
        Tick(anim, 6);
        Assert.Equal(6, poses.Count);
        Assert.Equal(1.0, poses[^1], 6);
        Assert.Equal(1.0, poses[4], 6);
        Assert.True(anim.IsPlaying("run"));
    }
}
