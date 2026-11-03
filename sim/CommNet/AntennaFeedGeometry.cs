// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using Periapsis.Data.Config;
using Periapsis.Data.Model;
using Periapsis.Data.Parts;
using Periapsis.Data.Parts.Modules;
using Periapsis.Sim.Math;
using Periapsis.Sim.Presentation;

namespace Periapsis.Sim.CommNet;

/// <summary>A feed's ray in the part's own axes: the point and direction (unit) the published module casts from, its scale and ray length.</summary>
public readonly record struct FeedRayModel(Vec3 Position, Vec3 Direction, double Scale, double RayDistance);

/// <summary>A reflector's dish colliders in the part's own axes in the extended pose: triangles as flat vertex triples (three per triangle) and the range the reflector adds.</summary>
public sealed record DishModel(double AddedRange, IReadOnlyList<Vec3> Triangles);

/// <summary>What one part contributes to the feed rule: its feed ray and/or its dish colliders (null when it has none).</summary>
public sealed record AntennaFeedPartModel(FeedRayModel? Feed, DishModel? Dish);

/// <summary>A feed of a vessel in the assembly frame.</summary>
public readonly record struct FeedSource(string PartId, Vec3 Position, Vec3 Direction, double Scale, double RayDistance);

/// <summary>An extended reflector of a vessel in the assembly frame: its dish triangles (flat vertex triples) and added range.</summary>
public sealed record DishSource(string PartId, string Title, double AddedRange, IReadOnlyList<Vec3> Triangles);

/// <summary>The reflector a feed uses and the range it adds.</summary>
public readonly record struct FeedHit(string ReflectorPartId, string ReflectorTitle, double BonusMetres, double DistanceMetres);

/// <summary>
/// The antenna feed rule of Near Future Exploration (plan 1445, <b>[P]</b>; published source in <see cref="AntennaFeedModules"/>): a ray from <c>RayDistance</c> in front of the feed point back toward
/// it; the hit nearest the feed counts when it is a dish collider of an extended reflector, and the transmitter's power becomes base + <c>AddedRange</c> x <c>FeedScale</c>. Colliders of other parts are
/// not modelled (a part between the feed and the dish blocks the beam in the game, not here, <b>[H]</b> gap), and a retracted reflector is not a hit (its stowed collider is not modelled either).
/// The dish pose is the deploy clip sampled at its deployed end.
/// </summary>
public static class AntennaFeedGeometry
{
    /// <summary>
    /// The feed ray and dish colliders of a part read from its model (<paramref name="installRoot"/> locates the model); null when the part has neither module or its model does not resolve.
    /// Feed points and colliders are taken in the deployed pose of the part's deploy clip.
    /// </summary>
    public static AntennaFeedPartModel? Resolve(PartDefinition part, string installRoot)
    {
        ConfigNode? feedModule = null, reflectorModule = null;
        foreach (var node in part.SourceNode.Nodes)
        {
            if (!string.Equals(node.Name, "MODULE", StringComparison.Ordinal) || node.GetValues("name").Count == 0)
                continue;
            var name = node.GetValues("name")[0].Trim();
            if (name == AntennaFeedModules.FeedModuleName)
                feedModule ??= node;
            else if (name == AntennaFeedModules.ReflectorModuleName)
                reflectorModule ??= node;
        }
        if (feedModule is null && reflectorModule is null)
            return null;

        ModelExtract? extract = null;
        if (LadderData.ModelPathOf(part, installRoot) is { } path && File.Exists(path))
        {
            try
            {
                extract = ModelExtractCache.ExtractFile(path);
            }
            catch (Exception)
            {
                extract = null;
            }
        }
        var root = extract?.RootObject;
        FeedRayModel? feed = null;
        DishModel? dish = null;
        var poses = root is null ? new Dictionary<ObjectNode, (Vec3 P, Quat R, Vec3 S)>() : DeployedPoses(part, extract!, root);
        if (feedModule is not null)
        {
            var scale = AntennaFeedModules.FeedScaleOf(feedModule);
            var ray = AntennaFeedModules.RayDistanceOf(feedModule);
            var transformName = ModuleBehaviourRegistry.Text(feedModule, "FeedTransformName");
            if (transformName is not null && root is not null && FindChain(root, transformName, new List<ObjectNode>(), poses) is { } chain)
                feed = new FeedRayModel(ToPart(chain, Vec3.Zero, poses), Rotated(chain, new Vec3(0, 0, 1), poses).Normalized, scale, ray);
            else if (transformName is null)
            {
                var offset = Vector(ModuleBehaviourRegistry.Text(feedModule, "FeedOffset"));
                var direction = Vector(ModuleBehaviourRegistry.Text(feedModule, "FeedVector"));
                if (direction.SqrMagnitude > 1e-12)
                    feed = new FeedRayModel(offset, direction.Normalized, scale, ray);
            }
        }
        if (reflectorModule is not null && root is not null && ModuleBehaviourRegistry.Text(reflectorModule, "DishColliderName") is { } dishName)
        {
            var triangles = new List<Vec3>();
            CollectDish(root, new List<ObjectNode>(), dishName, poses, triangles);
            if (triangles.Count > 0)
                dish = new DishModel(AntennaFeedModules.AddedRangeOf(reflectorModule), triangles);
        }
        return feed is null && dish is null ? null : new AntennaFeedPartModel(feed, dish);
    }

    /// <summary>The nearest extended dish along a feed's ray and the range it adds, or null when none is in line (published rule; see the type comment for the gaps).</summary>
    public static FeedHit? Cast(FeedSource feed, IReadOnlyList<DishSource> dishes)
    {
        var direction = feed.Direction.Normalized;
        // The published ray starts RayDistance in front of the feed and runs back toward it: a hit at distance s from the feed.
        var origin = feed.Position + direction * feed.RayDistance;
        var towards = -direction;
        double best = double.PositiveInfinity;
        DishSource? hit = null;
        foreach (var dish in dishes)
        {
            if (string.Equals(dish.PartId, feed.PartId, StringComparison.Ordinal))
                continue; // the feed's own body is skipped
            var tris = dish.Triangles;
            for (var i = 0; i + 2 < tris.Count; i += 3)
            {
                if (RayTriangle(origin, towards, tris[i], tris[i + 1], tris[i + 2]) is { } t && t >= 0.0 && t <= feed.RayDistance)
                {
                    var s = feed.RayDistance - t;
                    if (s < best)
                    {
                        best = s;
                        hit = dish;
                    }
                }
            }
        }
        return hit is null ? null : new FeedHit(hit.PartId, hit.Title, AntennaFeedModules.Bonus(hit.AddedRange, feed.Scale), best);
    }

    // Moller-Trumbore, both faces; the distance along the (unit) direction, or null.
    internal static double? RayTriangle(Vec3 origin, Vec3 direction, Vec3 a, Vec3 b, Vec3 c)
    {
        var e1 = b - a;
        var e2 = c - a;
        var p = Vec3.Cross(direction, e2);
        var det = Vec3.Dot(e1, p);
        if (System.Math.Abs(det) < 1e-14)
            return null;
        var inv = 1.0 / det;
        var tv = origin - a;
        var u = Vec3.Dot(tv, p) * inv;
        if (u < 0.0 || u > 1.0)
            return null;
        var q = Vec3.Cross(tv, e1);
        var v = Vec3.Dot(direction, q) * inv;
        if (v < 0.0 || u + v > 1.0)
            return null;
        var t = Vec3.Dot(e2, q) * inv;
        return t >= 0.0 ? t : null;
    }

    private static Vec3 Vector(string? text)
    {
        if (text is null)
            return Vec3.Zero;
        var parts = text.Split(',', StringSplitOptions.TrimEntries);
        if (parts.Length < 3)
            return Vec3.Zero;
        return double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var x) && double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var y)
            && double.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out var z) ? new Vec3(x, y, z) : Vec3.Zero;
    }

    /// <summary>Each animated node's local pose at the deploy clip's deployed end (nodes the clip does not drive are absent: their own pose stands).</summary>
    private static Dictionary<ObjectNode, (Vec3 P, Quat R, Vec3 S)> DeployedPoses(PartDefinition part, ModelExtract extract, ObjectNode root)
    {
        var result = new Dictionary<ObjectNode, (Vec3, Quat, Vec3)>();
        if (!DeployAnimationData.TryParse(part, out var parsed) || parsed is not { } spec)
            return result;
        AnimationClip? clip = null;
        ModelAnimation? owner = null;
        foreach (var animation in extract.Animations)
            if (animation.FindClip(spec.ClipName) is { } found)
            {
                clip = found;
                owner = animation;
                break;
            }
        if (clip is null || owner is null)
            return result;
        var tree = new ObjectNodeClipTree();
        var anchor = !string.IsNullOrEmpty(spec.AnchorTransformName)
            ? ClipTargets.FindDeep(tree, root, spec.AnchorTransformName)
            : ClipTargets.ResolveOwner(tree, root, owner.OwnerPath);
        if (anchor is null)
            return result;
        var targets = new Dictionary<string, ObjectNode>(StringComparer.Ordinal);
        var rest = new Dictionary<string, ClipTransformPose>(StringComparer.Ordinal);
        foreach (var curve in clip.Curves)
        {
            if (curve.Kind != AnimationCurveKind.Transform || curve.Keys.Count == 0 || targets.ContainsKey(curve.TargetPath))
                continue;
            if (ClipTargets.ResolveCurveTarget(tree, root, anchor, curve.TargetPath) is not { } node)
                continue;
            targets[curve.TargetPath] = node;
            rest[curve.TargetPath] = new ClipTransformPose(Position(node), Rotation(node), Scale(node));
        }
        var end = ClipPose.SampleAll(clip, ClipTargets.ClipTime(spec.DeployedPosition, 1.0, clip.Duration), rest, out _);
        foreach (var (path, node) in targets)
            if (end.TryGetValue(path, out var pose))
                result[node] = (pose.Position, pose.Rotation, pose.Scale);
        return result;
    }

    private static Vec3 Position(ObjectNode n) => new(n.Position[0], n.Position[1], n.Position[2]);

    private static Quat Rotation(ObjectNode n) => n.Rotation.Length >= 4 ? new Quat(n.Rotation[0], n.Rotation[1], n.Rotation[2], n.Rotation[3]) : Quat.Identity;

    private static Vec3 Scale(ObjectNode n) => n.Scale.Length >= 3 ? new Vec3(n.Scale[0], n.Scale[1], n.Scale[2]) : new Vec3(1, 1, 1);

    private static (Vec3 P, Quat R, Vec3 S) PoseOf(ObjectNode n, Dictionary<ObjectNode, (Vec3 P, Quat R, Vec3 S)> poses) =>
        poses.TryGetValue(n, out var pose) ? pose : (Position(n), Rotation(n), Scale(n));

    // The chain from the root to the first node named <name> (depth first), or null.
    private static List<ObjectNode>? FindChain(ObjectNode node, string name, List<ObjectNode> stack, Dictionary<ObjectNode, (Vec3 P, Quat R, Vec3 S)> poses)
    {
        stack.Add(node);
        if (string.Equals(node.Name, name, StringComparison.Ordinal))
            return new List<ObjectNode>(stack);
        foreach (var child in node.Children)
            if (FindChain(child, name, stack, poses) is { } found)
                return found;
        stack.RemoveAt(stack.Count - 1);
        return null;
    }

    // A point of the deepest node of <chain> in the part's axes. The model root's own position is the editor's placement and is not applied (its rotation and scale are).
    private static Vec3 ToPart(List<ObjectNode> chain, Vec3 local, Dictionary<ObjectNode, (Vec3 P, Quat R, Vec3 S)> poses)
    {
        var v = local;
        for (var i = chain.Count - 1; i >= 0; i--)
        {
            var (p, r, s) = PoseOf(chain[i], poses);
            v = r.Rotate(new Vec3(v.X * s.X, v.Y * s.Y, v.Z * s.Z));
            if (i > 0)
                v += p;
        }
        return v;
    }

    private static Vec3 Rotated(List<ObjectNode> chain, Vec3 dir, Dictionary<ObjectNode, (Vec3 P, Quat R, Vec3 S)> poses)
    {
        var v = dir;
        for (var i = chain.Count - 1; i >= 0; i--)
            v = PoseOf(chain[i], poses).R.Rotate(v);
        return v;
    }

    private static void CollectDish(ObjectNode node, List<ObjectNode> stack, string name, Dictionary<ObjectNode, (Vec3 P, Quat R, Vec3 S)> poses, List<Vec3> triangles)
    {
        stack.Add(node);
        if (string.Equals(node.Name, name, StringComparison.Ordinal))
        {
            var meshes = node.Meshes.Where(m => m.IsCollision).ToList();
            if (meshes.Count == 0)
                meshes = node.Meshes.ToList();
            foreach (var mesh in meshes)
            {
                var vertices = new Vec3[mesh.Positions.Length / 3];
                for (var i = 0; i < vertices.Length; i++)
                    vertices[i] = ToPart(stack, new Vec3(mesh.Positions[3 * i], mesh.Positions[3 * i + 1], mesh.Positions[3 * i + 2]), poses);
                foreach (var submesh in mesh.Submeshes)
                    for (var i = 0; i + 2 < submesh.Indices.Length; i += 3)
                    {
                        int a = submesh.Indices[i], b = submesh.Indices[i + 1], c = submesh.Indices[i + 2];
                        if (a < vertices.Length && b < vertices.Length && c < vertices.Length)
                        {
                            triangles.Add(vertices[a]);
                            triangles.Add(vertices[b]);
                            triangles.Add(vertices[c]);
                        }
                    }
            }
        }
        foreach (var child in node.Children)
            CollectDish(child, stack, name, poses, triangles);
        stack.RemoveAt(stack.Count - 1);
    }
}
