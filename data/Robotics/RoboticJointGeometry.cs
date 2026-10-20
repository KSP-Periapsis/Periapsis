// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Periapsis.Data.Model;
using Periapsis.Data.Parts;

namespace Periapsis.Data.Robotics;

/// <summary>A point or direction in a part's own frame (the model's Unity-authored axes, metres) for the robotic joint geometry.</summary>
public readonly record struct RoboticVector(double X, double Y, double Z)
{
    public double Length => Math.Sqrt(X * X + Y * Y + Z * Z);

    public static RoboticVector operator +(RoboticVector a, RoboticVector b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);

    public static RoboticVector operator -(RoboticVector a, RoboticVector b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);

    public static RoboticVector operator *(RoboticVector a, double k) => new(a.X * k, a.Y * k, a.Z * k);

    public static double Dot(RoboticVector a, RoboticVector b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;

    public static RoboticVector Cross(RoboticVector a, RoboticVector b) => new(a.Y * b.Z - a.Z * b.Y, a.Z * b.X - a.X * b.Z, a.X * b.Y - a.Y * b.X);

    public RoboticVector Normalized() => Length > 1e-12 ? this * (1.0 / Length) : this;
}

/// <summary>An axis-aligned box in a part's own frame.</summary>
public readonly record struct RoboticBox(RoboticVector Min, RoboticVector Max)
{
    /// <summary>The distance from <paramref name="p"/> to the box (0 inside).</summary>
    public double DistanceTo(RoboticVector p)
    {
        var dx = Math.Max(Math.Max(Min.X - p.X, 0.0), p.X - Max.X);
        var dy = Math.Max(Math.Max(Min.Y - p.Y, 0.0), p.Y - Max.Y);
        var dz = Math.Max(Math.Max(Min.Z - p.Z, 0.0), p.Z - Max.Z);
        return Math.Sqrt(dx * dx + dy * dy + dz * dz);
    }
}

/// <summary>Where a servo's joint axis came from.</summary>
public enum RoboticAxisSource
{
    /// <summary>The config's <c>mainAxis</c> (hinge_01, the rotation servos, the rotors, the pistons).</summary>
    Config,

    /// <summary>The config gave none: the axis normal to the two stack nodes' directions (<c>hinge_03*</c>, <c>hinge_04</c>, whose nodes lie in one plane) <c>[P]</c>.</summary>
    NodeGeometry,

    /// <summary>Neither: the part's Y axis (the stack axis).</summary>
    Default,
}

/// <summary>
/// The geometry of one servo's joint, read from its model (plan 432, robotics step 1; docs/39): where the moving side pivots, the axis, and the boxes of the moving and the fixed meshes. All in the part's own
/// frame (the model's Unity axes, metres). The model is authored at the config's default target, so every pose the sim computes is the rotation or slide by (coordinate - <see cref="RoboticServoSpec.DefaultTarget"/>) from
/// the authored one <c>[P]</c> (checked on the three drag-cube hinges: node positions and cube extents agree).
/// </summary>
public sealed class RoboticJointGeometry
{
    public string PartName { get; init; } = string.Empty;

    /// <summary>The joint's origin: the world position of the object named by <see cref="RoboticServoSpec.ServoTransformName"/> in the part frame (<c>TopJoint</c>).</summary>
    public RoboticVector Pivot { get; init; }

    /// <summary>The unit axis: a positive coordinate turns the moving side right-handed about it (an angular servo) or slides it along it (a piston). The sign is <c>[P]</c> for a node-derived axis, <c>[H]</c> for a configured one (roadmap observation).</summary>
    public RoboticVector Axis { get; init; }

    public RoboticAxisSource AxisSource { get; init; }

    /// <summary>The boxes of every mesh under the servo transform (the moving side) and under the base transform (the fixed side), collision meshes included.</summary>
    public IReadOnlyList<RoboticBox> MovingBoxes { get; init; } = Array.Empty<RoboticBox>();

    public IReadOnlyList<RoboticBox> BaseBoxes { get; init; } = Array.Empty<RoboticBox>();

    /// <summary>The positions of the objects <c>servoSrfMeshNames</c> names that were found (the piston's <c>capTransform</c> is a point, the colliders are boxes too), and the names that were not.</summary>
    public IReadOnlyList<RoboticVector> NamedPoints { get; init; } = Array.Empty<RoboticVector>();

    public IReadOnlyList<string> MissingNames { get; init; } = Array.Empty<string>();

    /// <summary>How far <paramref name="p"/> (a part's origin in this part's frame) is from the moving side and from the fixed side, metres.</summary>
    public (double Moving, double Fixed) Distances(RoboticVector p)
    {
        var moving = double.MaxValue;
        foreach (var b in MovingBoxes)
            moving = Math.Min(moving, b.DistanceTo(p));
        foreach (var n in NamedPoints)
            moving = Math.Min(moving, (n - p).Length);
        var fixedSide = double.MaxValue;
        foreach (var b in BaseBoxes)
            fixedSide = Math.Min(fixedSide, b.DistanceTo(p));
        return (moving, fixedSide);
    }

    /// <summary>The geometry of every servo part of <paramref name="parts"/> whose model could be read, keyed by <see cref="PartDefinition.JoinKey"/>.</summary>
    public static IReadOnlyDictionary<string, RoboticJointGeometry> BuildByPartName(IReadOnlyList<PartDefinition> parts, string installRoot)
    {
        Guard.ThrowIfNull(parts);
        var result = new Dictionary<string, RoboticJointGeometry>(StringComparer.Ordinal);
        var gameData = Path.Combine(installRoot, "GameData");
        foreach (var part in parts)
        {
            if (part.Robotics?.Servo is not { } spec)
                continue;
            var resolved = PartModelPathResolver.Resolve(part, gameData);
            if (resolved is null || !File.Exists(resolved.Value.Path))
                continue;
            ModelExtract extract;
            try { extract = ModelExtractCache.ExtractFile(resolved.Value.Path); }
            catch (Exception) { continue; }
            if (FromModel(extract, part, spec) is { } geometry)
                result[part.JoinKey] = geometry;
        }
        return result;
    }

    /// <summary>The geometry of a servo from its extracted model, or null when the model has no object named by the servo transform.</summary>
    public static RoboticJointGeometry? FromModel(ModelExtract extract, PartDefinition part, RoboticServoSpec spec)
    {
        Guard.ThrowIfNull(extract);
        if (extract.RootObject is not { } root || spec.ServoTransformName is not { Length: > 0 } servoName)
            return null;
        var scale = part.ModelScale;
        var moving = new List<RoboticBox>();
        var fixedSide = new List<RoboticBox>();
        var named = new List<RoboticVector>();
        var found = new HashSet<string>(StringComparer.Ordinal);
        RoboticVector? pivot = null;
        Walk(root, root, (0, 0, 0, 1), (0, 0, 0), (1, 1, 1), scale, spec, servoName, false, false, moving, fixedSide, named, found, ref pivot);
        if (pivot is null)
            return null;

        var missing = new List<string>();
        foreach (var n in spec.ServoSrfMeshNames)
        {
            if (!found.Contains(n))
                missing.Add(n);
        }

        var source = RoboticAxisSource.Default;
        RoboticVector axis;
        if (spec.MainAxis is "X" or "Y" or "Z")
        {
            axis = spec.MainAxis == "X" ? new RoboticVector(1, 0, 0) : spec.MainAxis == "Y" ? new RoboticVector(0, 1, 0) : new RoboticVector(0, 0, 1);
            source = RoboticAxisSource.Config;
        }
        else
        {
            axis = new RoboticVector(0, 1, 0);
            if (StackDirection(part, "node_stack_bottom") is { } bottom && StackDirection(part, "node_stack_top") is { } top)
            {
                var cross = RoboticVector.Cross(bottom, top);
                if (cross.Length > 0.5)
                {
                    axis = cross.Normalized();
                    source = RoboticAxisSource.NodeGeometry;
                }
            }
        }
        return new RoboticJointGeometry
        {
            PartName = part.JoinKey,
            Pivot = pivot.Value,
            Axis = axis,
            AxisSource = source,
            MovingBoxes = moving,
            BaseBoxes = fixedSide,
            NamedPoints = named,
            MissingNames = missing,
        };
    }

    private static RoboticVector? StackDirection(PartDefinition part, string key)
    {
        foreach (var node in part.GetAttachmentNodes())
        {
            if (string.Equals(node.Key, key, StringComparison.Ordinal))
                return new RoboticVector(node.DirX, node.DirY, node.DirZ).Normalized();
        }
        return null;
    }

    private static void Walk(
        ObjectNode node,
        ObjectNode root,
        (double x, double y, double z, double w) parentRot,
        (double x, double y, double z) parentPos,
        (double x, double y, double z) parentScale,
        double modelScale,
        RoboticServoSpec spec,
        string servoName,
        bool underServo,
        bool underBase,
        List<RoboticBox> moving,
        List<RoboticBox> fixedSide,
        List<RoboticVector> named,
        HashSet<string> found,
        ref RoboticVector? pivot)
    {
        var isRoot = ReferenceEquals(node, root);
        var rot = Multiply(parentRot, node.Rotation.Length >= 4 ? (node.Rotation[0], node.Rotation[1], node.Rotation[2], node.Rotation[3]) : (0, 0, 0, 1));
        var local = (x: At(node.Position, 0) * parentScale.x, y: At(node.Position, 1) * parentScale.y, z: At(node.Position, 2) * parentScale.z);
        var rotated = Rotate(parentRot, local);
        // The model root's own position is scene junk and the loader zeroes it (as the ladders, hatches and RCS data do).
        (double x, double y, double z) pos = isRoot ? parentPos : (parentPos.x + rotated.x, parentPos.y + rotated.y, parentPos.z + rotated.z);
        var scale = (x: parentScale.x * At(node.Scale, 0, 1), y: parentScale.y * At(node.Scale, 1, 1), z: parentScale.z * At(node.Scale, 2, 1));

        if (string.Equals(node.Name, servoName, StringComparison.Ordinal))
        {
            underServo = true;
            pivot ??= new RoboticVector(pos.x * modelScale, pos.y * modelScale, pos.z * modelScale);
        }
        else if (spec.BaseTransformName is { } baseName && string.Equals(node.Name, baseName, StringComparison.Ordinal))
        {
            underBase = true;
        }

        if (spec.ServoSrfMeshNames.Contains(node.Name))
        {
            found.Add(node.Name);
            named.Add(new RoboticVector(pos.x * modelScale, pos.y * modelScale, pos.z * modelScale));
        }

        foreach (var mesh in node.Meshes)
        {
            var box = BoxOf(mesh, rot, pos, scale, modelScale);
            if (box is null)
                continue;
            if (underServo)
                moving.Add(box.Value);
            else if (underBase)
                fixedSide.Add(box.Value);
        }

        foreach (var child in node.Children)
            Walk(child, root, rot, pos, scale, modelScale, spec, servoName, underServo, underBase, moving, fixedSide, named, found, ref pivot);
    }

    private static RoboticBox? BoxOf(MeshData mesh, (double x, double y, double z, double w) rot, (double x, double y, double z) pos, (double x, double y, double z) scale, double modelScale)
    {
        var p = mesh.Positions;
        if (p.Length < 3)
            return null;
        double minX = double.MaxValue, minY = double.MaxValue, minZ = double.MaxValue, maxX = double.MinValue, maxY = double.MinValue, maxZ = double.MinValue;
        for (var i = 0; i + 2 < p.Length; i += 3)
        {
            var v = Rotate(rot, (p[i] * scale.x, p[i + 1] * scale.y, p[i + 2] * scale.z));
            var x = (pos.x + v.x) * modelScale;
            var y = (pos.y + v.y) * modelScale;
            var z = (pos.z + v.z) * modelScale;
            minX = Math.Min(minX, x); maxX = Math.Max(maxX, x);
            minY = Math.Min(minY, y); maxY = Math.Max(maxY, y);
            minZ = Math.Min(minZ, z); maxZ = Math.Max(maxZ, z);
        }
        return new RoboticBox(new RoboticVector(minX, minY, minZ), new RoboticVector(maxX, maxY, maxZ));
    }

    private static double At(float[] v, int i, double fallback = 0) => v.Length > i ? v[i] : fallback;

    private static (double x, double y, double z, double w) Multiply(
        (double x, double y, double z, double w) a, (double x, double y, double z, double w) b) =>
        (a.w * b.x + a.x * b.w + a.y * b.z - a.z * b.y,
         a.w * b.y - a.x * b.z + a.y * b.w + a.z * b.x,
         a.w * b.z + a.x * b.y - a.y * b.x + a.z * b.w,
         a.w * b.w - a.x * b.x - a.y * b.y - a.z * b.z);

    private static (double x, double y, double z) Rotate((double x, double y, double z, double w) q, (double x, double y, double z) v)
    {
        var t = (x: 2 * (q.y * v.z - q.z * v.y), y: 2 * (q.z * v.x - q.x * v.z), z: 2 * (q.x * v.y - q.y * v.x));
        return (v.x + q.w * t.x + (q.y * t.z - q.z * t.y),
                v.y + q.w * t.y + (q.z * t.x - q.x * t.z),
                v.z + q.w * t.z + (q.x * t.y - q.y * t.x));
    }
}
