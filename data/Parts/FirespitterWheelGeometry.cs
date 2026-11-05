// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Model;
using Periapsis.Data.Parts.Modules;

namespace Periapsis.Data.Parts;

/// <summary>
/// Plan 1484: the numbers of a model's wheel collider that the wheel physics needs, in metres and the part's own frame: the radius, the suspension travel and the direction the suspension acts (<c>Down</c>, a unit
/// vector: the collider's own <c>-Y</c>, Unity's suspension direction, carried to the part frame).
/// </summary>
public sealed record WheelModelGeometry(double Radius, double SuspensionDistance, double DownX = 0.0, double DownY = -1.0, double DownZ = 0.0);

/// <summary>
/// Plan 1484: where a Firespitter wheel's radius, suspension travel and down direction come from. The wheel module finds a Unity wheel collider by name in the model (<c>wheelColliderName</c>) and uses what the model's
/// collider says unless the config overrides it; the model file stores the collider as the 76-byte payload of chunk tag 29 (80 with its tag; docs/02 section 8.8): mass, radius, suspension distance, centre (3), spring, damper,
/// target position, then the forward and the sideways friction (extremum slip and value, asymptote slip and value, stiffness each), 19 little-endian floats <b>[P]</b>: the biplane gear's read 0.1, 0.55, 0.055, centre 0, and
/// the two friction curves are Unity's own defaults (1, 20000, 2, 10000, 1), which is what fixes the order. The radius and travel are scaled by the part's model scale and the scale of the collider object's parents. The
/// down direction is the collider object's own <c>-Y</c> turned by the rotations of its parents and itself (the biplane gear's is the part's <c>-Z</c>: its model is authored with the leg hanging down <c>Z</c>, which is why a
/// wheel's down is not always the part's <c>-Y</c>). Read once per definition by <see cref="Resolve"/>, from the same model extraction cache the other model readers use.
/// </summary>
public static class FirespitterWheelGeometry
{
    /// <summary>The wheel collider chunk's tag in the model file.</summary>
    public const uint WheelColliderTag = 29;

    /// <summary>The payload size of the chunk (the 80-byte chunk without its 4-byte tag).</summary>
    public const int PayloadBytes = 76;

    /// <summary>
    /// Reads the wheel collider of every part of <paramref name="parts"/> that carries a Firespitter wheel and hands the geometry to the definition. A part whose model or collider cannot be read keeps none
    /// (its wheel then has the module's placeholder radius). Returns how many parts got numbers.
    /// </summary>
    public static int Resolve(IReadOnlyList<PartDefinition> parts, string installRoot)
    {
        Guard.ThrowIfNull(parts);
        if (string.IsNullOrEmpty(installRoot))
            return 0;
        var resolved = 0;
        foreach (var part in parts)
        {
            if (ColliderNameOf(part) is not { } colliderName || LadderData.ModelPathOf(part, installRoot) is not { } path || !File.Exists(path))
                continue;
            ModelExtract extract;
            try { extract = ModelExtractCache.ExtractFile(path); }
            catch (Exception) { continue; }
            if (extract.RootObject is not { } root || Find(root, colliderName, part.ModelScale) is not { } geometry)
                continue;
            part.SetWheelModelGeometry(geometry);
            resolved++;
        }
        return resolved;
    }

    private static string? ColliderNameOf(PartDefinition part)
    {
        foreach (var module in part.SourceNode.Nodes)
            if (string.Equals(module.Name, "MODULE", StringComparison.Ordinal) && module.GetValues(FsWheelDefinition.KeyColliderName) is { Count: > 0 } v && v[0].Trim() is { Length: > 0 } name)
                return name;
        return null;
    }

    /// <summary>The geometry of the collider object called <paramref name="name"/> in the tree under <paramref name="root"/> (depth first), or null when there is none or it carries no wheel collider chunk.</summary>
    public static WheelModelGeometry? Find(ObjectNode root, string name, double modelScale)
    {
        // The root's own transform is not part of the part's frame (as for the other model readers), so a child starts from the identity and the model scale alone.
        foreach (var child in root.Children)
            if (Walk(child, name, modelScale <= 0.0 ? 1.0 : modelScale, (0.0, 0.0, 0.0, 1.0)) is { } found)
                return found;
        return null;
    }

    private static WheelModelGeometry? Walk(ObjectNode node, string name, double parentScale, (double X, double Y, double Z, double W) parentRotation)
    {
        var scale = parentScale * Largest(node.Scale);
        var rotation = Multiply(parentRotation, node.Rotation is { Length: >= 4 } r ? Normalise((r[0], r[1], r[2], r[3])) : (0.0, 0.0, 0.0, 1.0));
        if (string.Equals(node.Name, name, StringComparison.Ordinal))
        {
            foreach (var chunk in node.RawChunks)
                if (chunk.Tag == WheelColliderTag && chunk.Payload.Length >= PayloadBytes && Decode(chunk.Payload, scale) is { } geometry)
                {
                    var down = Rotate(rotation, (0.0, -1.0, 0.0));
                    return geometry with { DownX = down.X, DownY = down.Y, DownZ = down.Z };
                }
            return null;
        }
        foreach (var child in node.Children)
            if (Walk(child, name, scale, rotation) is { } found)
                return found;
        return null;
    }

    /// <summary>The radius and suspension distance of a wheel collider payload, times <paramref name="scale"/> (null when they are not finite or not positive).</summary>
    public static WheelModelGeometry? Decode(byte[] payload, double scale)
    {
        var radius = BitConverter.ToSingle(payload, 4) * scale;
        var travel = BitConverter.ToSingle(payload, 8) * scale;
        if (!double.IsFinite(radius) || radius <= 0.0 || !double.IsFinite(travel) || travel < 0.0)
            return null;
        return new WheelModelGeometry(radius, travel);
    }

    private static double Largest(float[] scale)
    {
        if (scale is not { Length: >= 3 })
            return 1.0;
        var m = Math.Max(Math.Abs(scale[0]), Math.Max(Math.Abs(scale[1]), Math.Abs(scale[2])));
        return m > 0.0 ? m : 1.0;
    }

    private static (double X, double Y, double Z, double W) Normalise((double X, double Y, double Z, double W) q)
    {
        var n = Math.Sqrt(q.X * q.X + q.Y * q.Y + q.Z * q.Z + q.W * q.W);
        return n > 1e-12 ? (q.X / n, q.Y / n, q.Z / n, q.W / n) : (0.0, 0.0, 0.0, 1.0);
    }

    // Hamilton product a * b (b first, then a: a child's rotation in the part frame is its parent's times its own).
    private static (double X, double Y, double Z, double W) Multiply((double X, double Y, double Z, double W) a, (double X, double Y, double Z, double W) b) =>
        (a.W * b.X + a.X * b.W + a.Y * b.Z - a.Z * b.Y,
         a.W * b.Y - a.X * b.Z + a.Y * b.W + a.Z * b.X,
         a.W * b.Z + a.X * b.Y - a.Y * b.X + a.Z * b.W,
         a.W * b.W - a.X * b.X - a.Y * b.Y - a.Z * b.Z);

    private static (double X, double Y, double Z) Rotate((double X, double Y, double Z, double W) q, (double X, double Y, double Z) v)
    {
        // v' = v + 2w (u x v) + 2 u x (u x v), u the vector part
        var cx = q.Y * v.Z - q.Z * v.Y;
        var cy = q.Z * v.X - q.X * v.Z;
        var cz = q.X * v.Y - q.Y * v.X;
        var dx = q.Y * cz - q.Z * cy;
        var dy = q.Z * cx - q.X * cz;
        var dz = q.X * cy - q.Y * cx;
        return (v.X + 2.0 * (q.W * cx + dx), v.Y + 2.0 * (q.W * cy + dy), v.Z + 2.0 * (q.W * cz + dz));
    }
}
