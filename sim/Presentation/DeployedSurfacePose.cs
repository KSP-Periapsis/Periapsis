// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using Periapsis.Data.Model;
using Periapsis.Data.Parts;
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Presentation;

/// <summary>
/// Plan 1703: the poses of a deployable panel's model nodes at its deployed end. The head draws a deployed panel from its deploy clip (<see cref="ClipPose"/> at the clip's
/// duration, <see cref="ClipTargets.ClipTime"/> for a fully deployed panel) with the sun tracking on top; the model file holds the stored pose, which is not that place.
/// A panel's sun-catching surface (<see cref="SunCatcherSurface"/>) is read at these poses, so the shade casts from where the panel is drawn.
/// </summary>
public static class DeployedSurfacePose
{
    /// <summary>The node poses at the deployed end of the part's deploy clip, by path from the model root; null when the part has no deploy clip or no model.</summary>
    public static IReadOnlyDictionary<string, SunCatcherSurface.NodePose>? Of(PartDefinition part, ModelExtract extract)
    {
        if (!DeployAnimationData.TryParse(part, out var spec) || spec is not { } deploy || extract.RootObject is not { } root)
            return null;
        ModelAnimation? owner = null;
        AnimationClip? clip = null;
        foreach (var animation in extract.Animations)
        {
            clip = animation.FindClip(deploy.ClipName);
            if (clip is not null)
            {
                owner = animation;
                break;
            }
        }
        if (clip is null || owner is null)
            return null;

        // The stored pose of every node (what a component the clip does not drive keeps), by path.
        var rest = new Dictionary<string, ClipTransformPose>(StringComparer.Ordinal);
        CollectRest(root, string.Empty, rest);
        // The clip's paths are relative to its owner, which the head resolves from the model root (the owner path's first name is the root's).
        var prefix = OwnerPrefix(owner.OwnerPath, root.Name);
        var sampled = ClipPose.SampleAll(clip, clip.Duration, rest, out _);
        var result = new Dictionary<string, SunCatcherSurface.NodePose>(sampled.Count, StringComparer.Ordinal);
        foreach (var (path, pose) in sampled)
        {
            var key = prefix.Length == 0 ? path : path.Length == 0 ? prefix : prefix + "/" + path;
            result[key] = new SunCatcherSurface.NodePose(
                (pose.Position.X, pose.Position.Y, pose.Position.Z),
                (pose.Rotation.X, pose.Rotation.Y, pose.Rotation.Z, pose.Rotation.W),
                (pose.Scale.X, pose.Scale.Y, pose.Scale.Z));
        }
        return result;
    }

    private static void CollectRest(ObjectNode node, string path, Dictionary<string, ClipTransformPose> rest)
    {
        rest[path] = new ClipTransformPose(
            Position(node.Position, Vec3.Zero),
            Rotation(node.Rotation),
            Position(node.Scale, new Vec3(1, 1, 1)));
        foreach (var child in node.Children)
            CollectRest(child, path.Length == 0 ? child.Name : path + "/" + child.Name, rest);
    }

    private static Vec3 Position(float[] v, Vec3 fallback) =>
        v.Length >= 3 ? new Vec3(v[0], v[1], v[2]) : fallback;

    private static Quat Rotation(float[] v) =>
        v.Length >= 4 ? new Quat(v[0], v[1], v[2], v[3]) : Quat.Identity;

    /// <summary>The owner's path below the model root (the owner path names the root first); empty when the owner is the root or the path names another root.</summary>
    private static string OwnerPrefix(string? ownerPath, string rootName)
    {
        if (string.IsNullOrEmpty(ownerPath))
            return string.Empty;
        var segments = ownerPath.Split('/');
        if (segments.Length < 2 || !string.Equals(segments[0], rootName, StringComparison.Ordinal))
            return string.Empty;
        return string.Join("/", segments, 1, segments.Length - 1);
    }
}
