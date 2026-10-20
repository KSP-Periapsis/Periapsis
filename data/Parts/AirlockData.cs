// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Model;

namespace Periapsis.Data.Parts;

/// <summary>
/// A part's hatch (plan 362): where a person steps out, in the part's body frame (the frame of <see cref="LadderBoxSpec"/>), and the way out. <see cref="Outward"/> is a unit vector.
/// </summary>
public sealed record PartAirlock(string PartName, string ObjectName, LadderVector Position, LadderVector Outward);

/// <summary>
/// The hatch of a crewed part, read from its model: the object whose Unity tag is <c>Airlock</c> (33 of them in 12 models, <c>docs/02</c> §5.1; the part configs carry no
/// <c>airlockName</c>). A model with several (a cabin, a cockpit with a roof hatch) uses the one named <c>airlock</c> (any case) when there is one, else the first in tree order. The object's
/// own +Z points into the cabin (checked on every stock pod, cockpit and lander can: each airlock sits on the hull side with +Z toward the part's middle), so the way out is -Z.
/// </summary>
public static class AirlockData
{
    /// <summary>The Unity tag string of a hatch object (a byte-matched data literal).</summary>
    public const string TagName = "Airlock";

    /// <summary>The object name that wins when a model has several hatches (a byte-matched data literal, any case).</summary>
    public const string PreferredObjectName = "airlock";

    /// <summary>The hatch of every part whose model has one, keyed by <see cref="PartDefinition.JoinKey"/>. A part whose model is missing or unreadable is absent.</summary>
    public static IReadOnlyDictionary<string, PartAirlock> BuildByPartName(IReadOnlyList<PartDefinition> parts, string installRoot)
    {
        Guard.ThrowIfNull(parts);
        var result = new Dictionary<string, PartAirlock>(StringComparer.Ordinal);
        var extracts = new Dictionary<string, ModelExtract?>(StringComparer.Ordinal);
        foreach (var part in parts)
        {
            var path = LadderData.ModelPathOf(part, installRoot);
            if (path is null || !File.Exists(path))
                continue;
            if (!extracts.TryGetValue(path, out var extract))
            {
                try { extract = ModelExtractCache.ExtractFile(path); }
                catch { extract = null; }
                extracts[path] = extract;
            }
            if (extract is null)
                continue;
            if (FromModel(extract, part.ModelScale, part.JoinKey) is { } airlock)
                result[part.JoinKey] = airlock;
        }
        return result;
    }

    /// <summary>The model's hatch in the part body frame, or null when no object carries the tag.</summary>
    public static PartAirlock? FromModel(ModelExtract extract, double modelScale, string partName)
    {
        Guard.ThrowIfNull(extract);
        if (extract.RootObject is not { } root)
            return null;
        PartAirlock? first = null;
        PartAirlock? preferred = null;
        Walk(root, (0, 0, 0, 1), (0, 0, 0), (1, 1, 1), modelScale, partName, true, ref first, ref preferred);
        return preferred ?? first;
    }

    private static void Walk(
        ObjectNode node,
        (double x, double y, double z, double w) parentRot,
        (double x, double y, double z) parentPos,
        (double x, double y, double z) parentScale,
        double modelScale,
        string partName,
        bool isRoot,
        ref PartAirlock? first,
        ref PartAirlock? preferred)
    {
        var rot = Multiply(parentRot, node.Rotation.Length >= 4 ? (node.Rotation[0], node.Rotation[1], node.Rotation[2], node.Rotation[3]) : (0, 0, 0, 1));
        // The model root's own position is scene junk and the loader zeroes it (as the ladders and the RCS data do); rotation and scale are kept.
        var local = (x: At(node.Position, 0) * parentScale.x, y: At(node.Position, 1) * parentScale.y, z: At(node.Position, 2) * parentScale.z);
        var rotated = Rotate(parentRot, local);
        var pos = isRoot ? parentPos : (parentPos.x + rotated.x, parentPos.y + rotated.y, parentPos.z + rotated.z);
        var scale = (x: parentScale.x * At(node.Scale, 0, 1), y: parentScale.y * At(node.Scale, 1, 1), z: parentScale.z * At(node.Scale, 2, 1));

        if (string.Equals(node.GameObjectTag, TagName, StringComparison.Ordinal))
        {
            var outward = Rotate(rot, (0, 0, -1));
            var found = new PartAirlock(partName, node.Name, ToBody(pos, modelScale), ToBody(outward, 1));
            first ??= found;
            if (preferred is null && string.Equals(node.Name, PreferredObjectName, StringComparison.OrdinalIgnoreCase))
                preferred = found;
        }

        foreach (var child in node.Children)
            Walk(child, rot, pos, scale, modelScale, partName, false, ref first, ref preferred);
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

    /// <summary>Model (assembly) frame to the part body frame (plan 281), as <see cref="LadderData"/> does: <c>(x, y, z)</c> to <c>(-x, -z, y)</c>; scaled.</summary>
    private static LadderVector ToBody((double x, double y, double z) v, double scale) =>
        new(-v.x * scale, -v.z * scale, v.y * scale);
}
