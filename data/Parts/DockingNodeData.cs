// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Geometry;
using Periapsis.Data.Model;

namespace Periapsis.Data.Parts;

/// <summary>A docking port's node in the part's own frame: where the mating face stands and the way it faces (unit, out of the part).</summary>
public readonly record struct DockingNode(Vec3d Position, Vec3d Axis);

/// <summary>
/// Where a docking port's node stands in the part's own frame (plan 1410, <b>[P]</b>). A docked pair meets at the two ports' docking nodes, so each node must be at the same point:
/// the nodes of the stock ports lie 0.15 to 0.63 m off the part origin, and joining the pair origin to origin buried the two ports by twice that. The inline port's node does not even face
/// along the part's +Y (it is a radial port in a stack segment). The node is read from the part's own data only: the stack node named by <c>ModuleDockingNode.referenceAttachNode</c> when the config
/// has one (position and direction as written), else the model transform <c>nodeTransformName</c> (default <c>dockingNode</c>): its position in the part frame and its forward (local +Z) turned
/// through the chain of rotations from the model root, as the transform's <c>forward</c> is.
/// </summary>
public static class DockingNodeData
{
    /// <summary>The model transform a <c>ModuleDockingNode</c> uses when it names none (<c>[P]</c>: the name every stock port's model carries).</summary>
    public const string DefaultTransformName = "dockingNode";

    /// <summary>True when the part has a <c>ModuleDockingNode</c>.</summary>
    public static bool IsDockingPart(PartDefinition part) => Module(part) is not null;

    private static Config.ConfigNode? Module(PartDefinition part)
    {
        foreach (var node in part.SourceNode.Nodes)
        {
            if (!string.Equals(node.Name, "MODULE", StringComparison.Ordinal))
                continue;
            var names = node.GetValues("name");
            if (names.Count > 0 && string.Equals(names[0].Trim(), "ModuleDockingNode", StringComparison.Ordinal))
                return node;
        }
        return null;
    }

    /// <summary>The node from the config alone: the stack node the module's <c>referenceAttachNode</c> names, or null when it names none or the part has no such node.</summary>
    public static DockingNode? FromConfig(PartDefinition part)
    {
        if (Module(part) is not { } module)
            return null;
        var refNames = module.GetValues("referenceAttachNode");
        if (refNames.Count == 0 || refNames[0].Trim().Length == 0)
            return null;
        var key = "node_stack_" + refNames[0].Trim();
        foreach (var n in part.GetAttachmentNodes())
        {
            if (!string.Equals(n.Key, key, StringComparison.Ordinal))
                continue;
            var axis = new Vec3d(n.DirX, n.DirY, n.DirZ);
            var len = System.Math.Sqrt(axis.X * axis.X + axis.Y * axis.Y + axis.Z * axis.Z);
            if (len < 1e-9)
                return null;
            return new DockingNode(new Vec3d(n.PosX, n.PosY, n.PosZ), new Vec3d(axis.X / len, axis.Y / len, axis.Z / len));
        }
        return null;
    }

    /// <summary>The node from the model's transform (<see cref="DefaultTransformName"/> or the module's <c>nodeTransformName</c>) at the part's model scale, or null when the model has none.</summary>
    public static DockingNode? FromModel(PartDefinition part, ModelExtract extract)
    {
        if (Module(part) is not { } module || extract.RootObject is null)
            return null;
        var named = module.GetValues("nodeTransformName");
        var name = named.Count > 0 && named[0].Trim().Length > 0 ? named[0].Trim() : DefaultTransformName;
        DockingNode? found = null;
        var (bx, by, bz) = PartModelBlockPosition.Read(part);

        // World transform of a node: position t, linear part A (rotation times scale, chained as Unity's TRS does), and the chain of rotations alone for forward.
        void Walk(ObjectNode node, double[] parentA, (double x, double y, double z) parentPos, (double x, double y, double z, double w) parentRot, bool isRoot)
        {
            var r = node.Rotation;
            var local = r.Length >= 4 ? ((double)r[0], (double)r[1], (double)r[2], (double)r[3]) : (0.0, 0.0, 0.0, 1.0);
            var rot = Multiply(parentRot, local);
            var p = node.Position;
            double Px(int i) => p.Length > i ? p[i] : 0.0;
            // The model root's own position is scene junk (the loader zeroes it); its rotation and scale are kept, as every reader of the model does.
            var pos = isRoot ? parentPos : Add(parentPos, Apply(parentA, (Px(0), Px(1), Px(2))));
            var s = node.Scale;
            double Sc(int i) => s.Length > i ? s[i] : 1.0;
            var a = MatMul(parentA, MatMul(RotationMatrix(local), new[] { Sc(0), 0, 0, 0, Sc(1), 0, 0, 0, Sc(2) }));
            if (found is null && string.Equals(node.Name, name, StringComparison.Ordinal))
            {
                var fwd = Rotate(rot, (0, 0, 1));
                var m = part.ModelScale;
                found = new DockingNode(new Vec3d(pos.x * m + bx, pos.y * m + by, pos.z * m + bz), new Vec3d(fwd.x, fwd.y, fwd.z));
            }
            foreach (var child in node.Children)
                Walk(child, a, pos, rot, false);
        }
        Walk(extract.RootObject, new double[] { 1, 0, 0, 0, 1, 0, 0, 0, 1 }, (0, 0, 0), (0, 0, 0, 1), true);
        return found;
    }

    /// <summary>
    /// The docking node of every part with a <c>ModuleDockingNode</c>, by <see cref="PartDefinition.Name"/>: from the config, else from the model under <paramref name="installRoot"/> (null: config only).
    /// A part whose node cannot be found is absent (its origin and +Y stand for it, as before plan 1410).
    /// </summary>
    public static IReadOnlyDictionary<string, DockingNode> BuildByPartName(IEnumerable<PartDefinition> parts, string? installRoot)
    {
        var result = new Dictionary<string, DockingNode>(StringComparer.Ordinal);
        foreach (var part in parts)
        {
            if (!IsDockingPart(part))
                continue;
            var node = FromConfig(part);
            if (node is null && !string.IsNullOrEmpty(installRoot) && LadderData.ModelPathOf(part, installRoot) is { } path && File.Exists(path))
            {
                try
                {
                    node = FromModel(part, ModelExtractCache.ExtractFile(path));
                }
                catch (Exception)
                {
                    node = null;
                }
            }
            if (node is { } n)
                result[part.Name] = n;
        }
        return result;
    }

    private static (double x, double y, double z) Add((double x, double y, double z) a, (double x, double y, double z) b) => (a.x + b.x, a.y + b.y, a.z + b.z);

    private static double[] RotationMatrix((double x, double y, double z, double w) q) => new[]
    {
        1 - 2 * (q.y * q.y + q.z * q.z), 2 * (q.x * q.y - q.z * q.w), 2 * (q.x * q.z + q.y * q.w),
        2 * (q.x * q.y + q.z * q.w), 1 - 2 * (q.x * q.x + q.z * q.z), 2 * (q.y * q.z - q.x * q.w),
        2 * (q.x * q.z - q.y * q.w), 2 * (q.y * q.z + q.x * q.w), 1 - 2 * (q.x * q.x + q.y * q.y),
    };

    private static double[] MatMul(double[] a, double[] b)
    {
        var c = new double[9];
        for (var i = 0; i < 3; i++)
            for (var j = 0; j < 3; j++)
                c[i * 3 + j] = a[i * 3] * b[j] + a[i * 3 + 1] * b[3 + j] + a[i * 3 + 2] * b[6 + j];
        return c;
    }

    private static (double x, double y, double z) Apply(double[] a, (double x, double y, double z) v) =>
        (a[0] * v.x + a[1] * v.y + a[2] * v.z, a[3] * v.x + a[4] * v.y + a[5] * v.z, a[6] * v.x + a[7] * v.y + a[8] * v.z);

    private static (double x, double y, double z, double w) Multiply((double x, double y, double z, double w) a, (double x, double y, double z, double w) b) =>
        (a.w * b.x + a.x * b.w + a.y * b.z - a.z * b.y,
         a.w * b.y - a.x * b.z + a.y * b.w + a.z * b.x,
         a.w * b.z + a.x * b.y - a.y * b.x + a.z * b.w,
         a.w * b.w - a.x * b.x - a.y * b.y - a.z * b.z);

    private static (double x, double y, double z) Rotate((double x, double y, double z, double w) q, (double x, double y, double z) v)
    {
        var tx = 2 * (q.y * v.z - q.z * v.y);
        var ty = 2 * (q.z * v.x - q.x * v.z);
        var tz = 2 * (q.x * v.y - q.y * v.x);
        return (v.x + q.w * tx + (q.y * tz - q.z * ty), v.y + q.w * ty + (q.z * tx - q.x * tz), v.z + q.w * tz + (q.x * ty - q.y * tx));
    }
}
