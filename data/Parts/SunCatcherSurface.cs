// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.IO;
using Periapsis.Data.Config;
using Periapsis.Data.Model;

namespace Periapsis.Data.Parts;

/// <summary>
/// Plan 1695: where a solar panel's sun-catching surface is, in the part's model frame. The original casts the shade ray from the panel's <c>raycastTransformName</c> object
/// toward the sun, so a part mounted beside the panel (its bracket, its stowed base) does not shade it. The surface is that object's mesh box, sampled at the centres of a
/// 3 by 3 grid over its two largest sides; the tracking pivot is the object named by <c>pivotName</c>. Each point goes through every object's own scale, rotation and
/// translation up to the model root, as <see cref="PanelTransformFan"/> does for directions.
/// </summary>
public static class SunCatcherSurface
{
    /// <summary>Plan 1718: the outer sample points of the grid, as a share of the half side (the grid spans 0.9 of each side, the rays stay off the edge).</summary>
    public const double SampleSpread = 0.9;

    /// <summary>The module key naming the transform the shade ray starts from.</summary>
    public const string KeyRaycastTransformName = "raycastTransformName";

    /// <summary>The module key naming the tracking pivot.</summary>
    public const string KeyPivotName = "pivotName";

    /// <summary>The tracking pivot of a deployable panel with no <c>pivotName</c> (docs/21 section 6.1, [P]).</summary>
    public const string DefaultPivotName = "sunPivot";

    /// <summary>The surface's nine sample points and the pivot's origin, both in the model frame; the pivot is null when the model has no object of its name.</summary>
    public readonly record struct Surface(IReadOnlyList<(double X, double Y, double Z)> Samples, (double X, double Y, double Z)? Pivot);

    /// <summary>
    /// Plan 1703: a node's local transform at a pose other than its stored one, keyed by the node's path from the model root (the root is the empty path, its children
    /// <c>name</c>, their children <c>name/child</c>). The sim gives the poses a deploy clip sets (the panel's deployed end); the stored pose is the one the model file holds.
    /// </summary>
    public readonly record struct NodePose((double X, double Y, double Z) Position, (double X, double Y, double Z, double W) Rotation, (double X, double Y, double Z) Scale);

    /// <summary>The panel table with each panel's sun-catching surface filled in (the same table when none has one).</summary>
    public static IReadOnlyDictionary<string, SolarPanelEntry> WithSurfaces(IReadOnlyDictionary<string, SolarPanelEntry> table, IReadOnlyList<PartDefinition> parts, string installRoot,
        Func<PartDefinition, ModelExtract, IReadOnlyDictionary<string, NodePose>?>? deployedPosesOf = null)
    {
        Dictionary<string, SolarPanelEntry>? result = null;
        foreach (var part in parts)
        {
            if (!table.TryGetValue(part.JoinKey, out var entry) || Resolve(part, installRoot, deployedPosesOf) is not { } surface)
                continue;
            result ??= new Dictionary<string, SolarPanelEntry>(table, StringComparer.Ordinal);
            result[part.JoinKey] = entry with { SunSamples = surface.Samples, PivotPoint = surface.Pivot };
        }
        return result ?? table;
    }

    /// <summary>The surface of the part's solar panel module (its raycast transform, else its tracking pivot's subtree), or null when the model has no object of that name.</summary>
    /// <param name="part">The solar panel part.</param>
    /// <param name="installRoot">The reference install.</param>
    /// <param name="deployedPosesOf">Plan 1703: the poses of the model's nodes when the panel is deployed (its deploy clip at the deployed end), by path; null (or no poses): the stored pose.</param>
    public static Surface? Resolve(PartDefinition part, string installRoot, Func<PartDefinition, ModelExtract, IReadOnlyDictionary<string, NodePose>?>? deployedPosesOf = null)
    {
        ConfigNode? module = null;
        foreach (var node in part.SourceNode.Nodes)
        {
            if (!string.Equals(node.Name, SolarPanelData.ModuleNodeName, StringComparison.Ordinal))
                continue;
            var names = node.GetValues("name");
            if (names.Count > 0 && (string.Equals(names[0], SolarPanelData.ModuleNameDeployable, StringComparison.Ordinal)
                || string.Equals(names[0], SolarPanelData.ModuleNameFixed, StringComparison.Ordinal)))
            {
                module = node;
                break;
            }
        }
        if (module is null)
            return null;
        var pivotValues = module.GetValues(KeyPivotName);
        var pivotName = pivotValues.Count > 0 && pivotValues[0].Trim() is { Length: > 0 } given ? given : DefaultPivotName;
        // A module that names no raycast transform casts from its tracking pivot's subtree: the stock deployable panels name none [P, docs/22 section 3.1], and under
        // their sunPivot are the panel faces (and the clamp that holds them), while the base is a sibling outside it. Plan 1695 owner: the bracket and the base are not the panel.
        var raycast = module.GetValues(KeyRaycastTransformName);
        var raycastName = raycast.Count > 0 && raycast[0].Trim() is { Length: > 0 } named ? named : pivotName;

        if (LadderData.ModelPathOf(part, installRoot) is not { } path || !File.Exists(path))
            return null;
        ModelExtract extract;
        try
        {
            extract = ModelExtractCache.ExtractFile(path);
        }
        catch
        {
            return null;
        }
        if (extract.RootObject is not { } root)
            return null;

        // Plan 1703: the deployed pose when the caller has one (the clip at its end), else the stored pose the file gives.
        var poses = deployedPosesOf?.Invoke(part, extract);
        var target = Chain(root, raycastName);
        if (target is null)
            return null;
        var points = new List<double[]>();
        GatherVertices(target[^1], PathOf(target, target.Count - 1), points, poses);
        var samples = SampleGrid(points);
        if (samples is null)
            return null;

        // The grid is in the target's frame: take it up the target's chain to the model root.
        var toRoot = new List<(double X, double Y, double Z)>(samples.Count);
        foreach (var s in samples)
            toRoot.Add(ToRoot(target, s, poses));

        var pivotChain = Chain(root, pivotName);
        (double X, double Y, double Z)? pivot = pivotChain is null ? null : ToRoot(pivotChain, (0, 0, 0), poses);
        return new Surface(toRoot, pivot);
    }

    /// <summary>The chain of objects from the root down to the first object of this name, root first; null when there is none.</summary>
    private static List<ObjectNode>? Chain(ObjectNode node, string name)
    {
        if (string.Equals(node.Name, name, StringComparison.Ordinal))
            return new List<ObjectNode> { node };
        foreach (var child in node.Children)
        {
            if (Chain(child, name) is { } below)
            {
                below.Insert(0, node);
                return below;
            }
        }
        return null;
    }

    /// <summary>The path of the chain's object at <paramref name="k"/> from the model root (the root itself is the empty path).</summary>
    private static string PathOf(List<ObjectNode> chain, int k)
    {
        var names = new List<string>(k);
        for (var i = 1; i <= k; i++)
            names.Add(chain[i].Name);
        return string.Join("/", names);
    }

    private static string JoinPath(string prefix, string name) => prefix.Length == 0 ? name : prefix + "/" + name;

    /// <summary>Every vertex under <paramref name="target"/> (at path <paramref name="targetPath"/>), in the target's own frame.</summary>
    private static void GatherVertices(ObjectNode target, string targetPath, List<double[]> points, IReadOnlyDictionary<string, NodePose>? poses)
    {
        foreach (var mesh in target.Meshes)
            AddMesh(mesh, new List<(ObjectNode Node, string Path)>(), points, poses);
        var stack = new List<(ObjectNode Node, string Path)>();
        foreach (var child in target.Children)
            GatherBelow(child, JoinPath(targetPath, child.Name), stack, points, poses);
    }

    /// <summary>The vertices under <paramref name="node"/> (at <paramref name="path"/>); <paramref name="stack"/> holds the objects from the target's child down to its parent.</summary>
    private static void GatherBelow(ObjectNode node, string path, List<(ObjectNode Node, string Path)> stack, List<double[]> points, IReadOnlyDictionary<string, NodePose>? poses)
    {
        stack.Add((node, path));
        foreach (var mesh in node.Meshes)
            AddMesh(mesh, stack, points, poses);
        foreach (var child in node.Children)
            GatherBelow(child, JoinPath(path, child.Name), stack, points, poses);
        stack.RemoveAt(stack.Count - 1);
    }

    private static void AddMesh(MeshData mesh, List<(ObjectNode Node, string Path)> stack, List<double[]> points, IReadOnlyDictionary<string, NodePose>? poses)
    {
        var v = mesh.Positions;
        for (var i = 0; i + 2 < v.Length; i += 3)
        {
            var p = ((double)v[i], (double)v[i + 1], (double)v[i + 2]);
            // From the mesh's own object up to the target's child (the first in the stack): the target's frame.
            for (var k = stack.Count - 1; k >= 0; k--)
                p = Apply(stack[k].Node, stack[k].Path, p, poses);
            points.Add(new[] { p.Item1, p.Item2, p.Item3 });
        }
    }

    /// <summary>
    /// The centres of a 3 by 3 grid over the two largest sides of the points' box (in the target's frame), the thinnest side at its middle; null for an empty or flat box.
    /// </summary>
    private static List<(double X, double Y, double Z)>? SampleGrid(List<double[]> points)
    {
        if (points.Count == 0)
            return null;
        var min = new[] { double.MaxValue, double.MaxValue, double.MaxValue };
        var max = new[] { double.MinValue, double.MinValue, double.MinValue };
        foreach (var p in points)
            for (var a = 0; a < 3; a++)
            {
                if (p[a] < min[a]) min[a] = p[a];
                if (p[a] > max[a]) max[a] = p[a];
            }
        var size = new[] { max[0] - min[0], max[1] - min[1], max[2] - min[2] };
        var order = new[] { 0, 1, 2 };
        Array.Sort(order, (a, b) => size[b].CompareTo(size[a]));
        var u = order[0];
        var v = order[1];
        var w = order[2];
        if (size[v] <= 1e-9)
            return null;
        var mid = new[] { (min[0] + max[0]) * 0.5, (min[1] + max[1]) * 0.5, (min[2] + max[2]) * 0.5 };
        // Plan 1718: spread over the face, not clustered in its middle. Three cells over a side reach only two thirds of it (the centres at -1/3 and +1/3 of the
        // side), so an edge-on panel cast from a strip inside its edges. The outer points sit at SampleSpread of the half side (0.9 of the side across).
        double[] offsets = { -SampleSpread, 0.0, SampleSpread };
        var result = new List<(double X, double Y, double Z)>(9);
        foreach (var fu in offsets)
            foreach (var fv in offsets)
            {
                var q = new[] { mid[0], mid[1], mid[2] };
                q[u] = mid[u] + fu * size[u] * 0.5;
                q[v] = mid[v] + fv * size[v] * 0.5;
                result.Add((q[0], q[1], q[2]));
            }
        return result;
    }

    /// <summary>A point in the frame of the chain's last object, taken up to the root (the chain is root first).</summary>
    private static (double X, double Y, double Z) ToRoot(List<ObjectNode> chain, (double X, double Y, double Z) p, IReadOnlyDictionary<string, NodePose>? poses)
    {
        for (var k = chain.Count - 1; k >= 0; k--)
            p = Apply(chain[k], PathOf(chain, k), p, poses);
        return p;
    }

    /// <summary>One object's transform: a point in its own frame taken to its parent's frame (scale, then rotation, then translation). A pose given for its path replaces the stored one.</summary>
    private static (double X, double Y, double Z) Apply(ObjectNode node, string path, (double X, double Y, double Z) p, IReadOnlyDictionary<string, NodePose>? poses)
    {
        if (poses is not null && poses.TryGetValue(path, out var pose))
        {
            var (px, py, pz) = Rotate(pose.Rotation, (p.X * pose.Scale.X, p.Y * pose.Scale.Y, p.Z * pose.Scale.Z));
            return (px + pose.Position.X, py + pose.Position.Y, pz + pose.Position.Z);
        }
        var s = node.Scale.Length >= 3 ? node.Scale : new float[] { 1f, 1f, 1f };
        var r = node.Rotation.Length >= 4 ? node.Rotation : new float[] { 0f, 0f, 0f, 1f };
        var t = node.Position.Length >= 3 ? node.Position : new float[] { 0f, 0f, 0f };
        var (rx, ry, rz) = Rotate(((double)r[0], (double)r[1], (double)r[2], (double)r[3]), (p.X * s[0], p.Y * s[1], p.Z * s[2]));
        return (rx + t[0], ry + t[1], rz + t[2]);
    }

    private static (double, double, double) Rotate((double x, double y, double z, double w) q, (double x, double y, double z) v)
    {
        var tx = 2 * (q.y * v.z - q.z * v.y);
        var ty = 2 * (q.z * v.x - q.x * v.z);
        var tz = 2 * (q.x * v.y - q.y * v.x);
        return (v.x + q.w * tx + (q.y * tz - q.z * ty), v.y + q.w * ty + (q.z * tx - q.x * tz), v.z + q.w * tz + (q.x * ty - q.y * tx));
    }
}
