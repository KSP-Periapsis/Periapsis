// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using Periapsis.Data.Model;
using Periapsis.Sim.Math;
using Periapsis.Sim.Presentation;
using UnityEngine;

namespace Periapsis.ModHost.Native;

/// <summary>
/// Plan 1983: a model clip as the host reads it from the part's .mu file (our model reader, the same one the heads use): its name and length, the
/// object its animation chunk is carried by (<see cref="ModelAnimation.OwnerPath"/>), and its curves.
/// </summary>
public sealed record ModelClip(string Name, double Seconds, string OwnerPath, Periapsis.Data.Model.AnimationClip? Curves);

/// <summary>
/// Plan 1983: the model clips a DLL plays on the stand-in model. A clip's transform curves are sampled by the shared clip sampler (<see cref="ClipPose"/>,
/// the one the Unity-free heads use) and applied to the stand-in's own transforms, so a part whose arm a clip moves (DMagic's seismic hammer) has the arm
/// where the clip puts it. The targets are resolved by the shared resolver (<see cref="ClipTargets"/>), once, when the part is built.
/// </summary>
internal static class ModelClipPlayer
{
    /// <summary>Binds <paramref name="target"/>'s <see cref="AnimationClip.Pose"/> to the model's transforms for <paramref name="clip"/>; nothing when the clip drives no transform.</summary>
    public static void Bind(Transform model, ModelClip clip, UnityEngine.AnimationClip target)
    {
        if (model == null || clip.Curves is not { } data || data.Curves.Count == 0)
            return;
        var tree = new TransformClipTree();
        var anchor = string.IsNullOrEmpty(clip.OwnerPath)
            ? (model.childCount > 0 ? model.GetChild(0) : model)
            : ClipTargets.ResolveOwner(tree, model, clip.OwnerPath);
        var targets = new Dictionary<string, Transform>(StringComparer.Ordinal);
        var rest = new Dictionary<string, ClipTransformPose>(StringComparer.Ordinal);
        foreach (var curve in data.Curves)
        {
            if (curve.Kind != AnimationCurveKind.Transform || targets.ContainsKey(curve.TargetPath))
                continue;
            if (ClipTargets.ResolveCurveTarget(tree, model, anchor, curve.TargetPath) is not { } t)
                continue;
            targets[curve.TargetPath] = t;
            // The rest pose is the stand-in's at build time: a channel the clip does not drive keeps it, as the engine's clip does.
            rest[curve.TargetPath] = new ClipTransformPose(
                new Vec3(t.localPosition.x, t.localPosition.y, t.localPosition.z),
                new Quat(t.localRotation.x, t.localRotation.y, t.localRotation.z, t.localRotation.w),
                new Vec3(t.localScale.x, t.localScale.y, t.localScale.z));
        }
        if (targets.Count == 0)
            return;
        target.Pose = seconds =>
        {
            foreach (var (path, pose) in ClipPose.SampleAll(data, seconds, rest, out _))
                if (targets.TryGetValue(path, out var t))
                {
                    t.localPosition = new Vector3((float)pose.Position.X, (float)pose.Position.Y, (float)pose.Position.Z);
                    t.localRotation = new Quaternion((float)pose.Rotation.X, (float)pose.Rotation.Y, (float)pose.Rotation.Z, (float)pose.Rotation.W);
                    t.localScale = new Vector3((float)pose.Scale.X, (float)pose.Scale.Y, (float)pose.Scale.Z);
                }
        };
    }

    /// <summary>The stand-in transform tree as the shared resolver walks it (by object name).</summary>
    private sealed class TransformClipTree : IClipTree<Transform>
    {
        public string NameOf(Transform node) => node.name;
        public int ChildCount(Transform node) => node.childCount;
        public Transform ChildAt(Transform node, int index) => node.GetChild(index);
    }
}
