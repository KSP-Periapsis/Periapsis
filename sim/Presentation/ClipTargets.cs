// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using Periapsis.Data.Model;
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Presentation;

/// <summary>
/// A head's view of a built model tree, just enough for <see cref="ClipTargets"/> to walk it by name (plan 265). Each head
/// implements it over its own node type (a Unity transform, a Godot node), and the tests over the parsed <see cref="ObjectNode"/>
/// tree, so the resolution rule is one piece of code for all of them.
/// </summary>
public interface IClipTree<TNode> where TNode : class
{
    /// <summary>The node's name, as the model file gave it.</summary>
    string NameOf(TNode node);

    /// <summary>The number of children.</summary>
    int ChildCount(TNode node);

    /// <summary>The child at <paramref name="index"/>.</summary>
    TNode ChildAt(TNode node, int index);
}

/// <summary>The parsed model tree as an <see cref="IClipTree{TNode}"/>.</summary>
public sealed class ObjectNodeClipTree : IClipTree<ObjectNode>
{
    public string NameOf(ObjectNode node) => node.Name;
    public int ChildCount(ObjectNode node) => node.Children.Count;
    public ObjectNode ChildAt(ObjectNode node, int index) => node.Children[index];
}

/// <summary>
/// Which node of a part model a deploy clip curve drives, and how a deploy fraction maps onto clip time (plan 265, docs/21 section 3).
/// Moved out of the Unity presenter so the Unity and Godot heads resolve the same transforms: the rules are the presenter's
/// own, unchanged, over an <see cref="IClipTree{TNode}"/>.
/// </summary>
public static class ClipTargets
{
    /// <summary>
    /// Resolve the chunk owner's hierarchy path (root name first) inside the clone. The clone root may or may not be the model's
    /// root object, so both are tried; the last resort is the owner's leaf name, then the clone root.
    /// </summary>
    public static TNode ResolveOwner<TNode, TTree>(TTree tree, TNode cloneRoot, string? ownerPath)
        where TNode : class where TTree : IClipTree<TNode>
    {
        if (string.IsNullOrEmpty(ownerPath))
            return cloneRoot;
        var slash = ownerPath.IndexOf('/');
        var rootName = slash < 0 ? ownerPath : ownerPath.Substring(0, slash);
        var rest = slash < 0 ? "" : ownerPath.Substring(slash + 1);

        var hit = ResolveTarget(tree, cloneRoot, rest);
        if (hit != null && (rest.Length > 0 || tree.NameOf(cloneRoot) == rootName || tree.NameOf(cloneRoot).StartsWith(rootName, StringComparison.Ordinal)))
            return hit;
        var modelRoot = FindDeep(tree, cloneRoot, rootName);
        if (modelRoot != null)
        {
            hit = ResolveTarget(tree, modelRoot, rest);
            if (hit != null)
                return hit;
        }
        return FindDeepByLeaf(tree, cloneRoot, ownerPath) ?? cloneRoot;
    }

    /// <summary>Walk a slash-separated path of child names down from <paramref name="anchor"/>; null when a step is missing.</summary>
    public static TNode? ResolveTarget<TNode, TTree>(TTree tree, TNode anchor, string? path)
        where TNode : class where TTree : IClipTree<TNode>
    {
        if (string.IsNullOrEmpty(path))
            return anchor;
        var current = anchor;
        foreach (var part in path.Split('/'))
        {
            if (part.Length == 0)
                continue;
            TNode? child = null;
            var count = tree.ChildCount(current);
            for (var c = 0; c < count; c++)
            {
                var candidate = tree.ChildAt(current, c);
                if (tree.NameOf(candidate) == part)
                {
                    child = candidate;
                    break;
                }
            }
            if (child == null)
                return null;
            current = child;
        }
        return current;
    }

    /// <summary>The first node under (or at) <paramref name="root"/> with this name, depth first.</summary>
    public static TNode? FindDeep<TNode, TTree>(TTree tree, TNode? root, string? name)
        where TNode : class where TTree : IClipTree<TNode>
    {
        if (root == null || string.IsNullOrEmpty(name))
            return null;
        if (tree.NameOf(root) == name)
            return root;
        var count = tree.ChildCount(root);
        for (var i = 0; i < count; i++)
        {
            var hit = FindDeep(tree, tree.ChildAt(root, i), name);
            if (hit != null)
                return hit;
        }
        return null;
    }

    /// <summary>The first node under <paramref name="root"/> named like the last segment of <paramref name="path"/>.</summary>
    public static TNode? FindDeepByLeaf<TNode, TTree>(TTree tree, TNode root, string path)
        where TNode : class where TTree : IClipTree<TNode>
    {
        var slash = path.LastIndexOf('/');
        var leaf = slash >= 0 ? path.Substring(slash + 1) : path;
        return string.IsNullOrEmpty(leaf) ? null : FindDeep(tree, root, leaf);
    }

    /// <summary>
    /// The node a clip curve path drives: strict under the anchor, with the leaf-name fallback for the docs/21 section 3.4 exceptions
    /// (targets that are siblings of the anchor), searched from the part root.
    /// </summary>
    public static TNode? ResolveCurveTarget<TNode, TTree>(TTree tree, TNode partRoot, TNode anchor, string path)
        where TNode : class where TTree : IClipTree<TNode>
        => ResolveTarget(tree, anchor, path) ?? FindDeepByLeaf(tree, partRoot, path);

    /// <summary>
    /// Clip time for a deploy fraction. <paramref name="deployedPosition"/> 1 means the clip runs stowed to deployed; 0 reverses it
    /// (a clip named for stowing, docs/21 section 3.3). The fraction is clamped to [0, 1].
    /// </summary>
    public static double ClipTime(double deployedPosition, double fraction, double clipDuration)
    {
        var f = fraction < 0.0 ? 0.0 : fraction > 1.0 ? 1.0 : fraction;
        return deployedPosition >= 0.5 ? f * clipDuration : (1.0 - f) * clipDuration;
    }

    /// <summary>
    /// The stroke of one target: its clip position at the deployed end minus the stowed end (parent space), the direction a strut
    /// slides on deploy. <paramref name="atClipStart"/> and <paramref name="atClipEnd"/> are its sampled positions at clip time 0 and
    /// at the clip's duration.
    /// </summary>
    public static Vec3 Stroke(Vec3 atClipStart, Vec3 atClipEnd, double deployedPosition)
    {
        var d = atClipEnd - atClipStart;
        return deployedPosition >= 0.5 ? d : -d;
    }
}
