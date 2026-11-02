// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Config;
using Periapsis.Data.Model;
using Periapsis.Data.Parts.Modules;

namespace Periapsis.Data.Parts;

/// <summary>
/// The panel transforms of a curved solar panel (plan 1397, <b>[P]</b>). The mod's published code (MIT), https://github.com/post-kerbin-mining-corporation/NearFutureSolar/blob/master/Source/ModuleCurvedSolarPanel.cs,
/// read as text on 2026-11-02, finds the transforms with <c>part.FindModelTransforms(PanelTransformName)</c> and for each takes the cosine of the angle between the transform's <b>forward</b> (local +Z) and the
/// direction to the sun, clamped to 0..1, times <c>TotalEnergyRate / count</c>. This reads those transforms from the part's model: every object of that name, its forward carried through the chain of
/// rotations from the model root (the root's own included), in the model (assembly) frame, as <c>PartAxisToBody</c>'s input for a fixed panel.
/// </summary>
public static class CurvedSolarPanelFan
{
    /// <summary>The forwards of the part's panel transforms (model frame), or null when it has no curved panel module, names no transform, or the model has none.</summary>
    public static IReadOnlyList<(double X, double Y, double Z)>? Resolve(PartDefinition part, string installRoot)
    {
        string? transformName = null;
        foreach (var node in part.SourceNode.Nodes)
        {
            if (!string.Equals(node.Name, "MODULE", StringComparison.Ordinal))
                continue;
            var names = node.GetValues("name");
            if (names.Count == 0 || !string.Equals(names[0], CurvedSolarPanelBehaviour.ModuleName, StringComparison.Ordinal))
                continue;
            var t = ModuleBehaviourRegistry.Text(node, "PanelTransformName");
            if (!string.IsNullOrEmpty(t))
            {
                transformName = t;
                break;
            }
        }
        if (transformName is null || LadderData.ModelPathOf(part, installRoot) is not { } path || !File.Exists(path))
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
        if (extract.RootObject is null)
            return null;
        var found = new List<(double, double, double)>();
        Collect(extract.RootObject, transformName, (0, 0, 0, 1), found);
        return found.Count > 0 ? found : null;
    }

    /// <summary>The solar table with the fan of each curved panel filled in (the same table when none has one).</summary>
    public static IReadOnlyDictionary<string, SolarPanelEntry> WithFans(IReadOnlyDictionary<string, SolarPanelEntry> table, IReadOnlyList<PartDefinition> parts, string installRoot)
    {
        Dictionary<string, SolarPanelEntry>? result = null;
        foreach (var part in parts)
        {
            if (!table.TryGetValue(part.JoinKey, out var entry) || Resolve(part, installRoot) is not { } fan)
                continue;
            result ??= new Dictionary<string, SolarPanelEntry>(table, StringComparer.Ordinal);
            result[part.JoinKey] = entry with { PanelForwards = fan };
        }
        return result ?? table;
    }

    private static void Collect(ObjectNode node, string name, (double x, double y, double z, double w) parent, List<(double, double, double)> found)
    {
        var r = node.Rotation;
        var local = r.Length >= 4 ? ((double)r[0], (double)r[1], (double)r[2], (double)r[3]) : (0.0, 0.0, 0.0, 1.0);
        var q = Multiply(parent, local);
        if (string.Equals(node.Name, name, StringComparison.Ordinal))
            found.Add(Rotate(q, (0, 0, 1)));
        foreach (var child in node.Children)
            Collect(child, name, q, found);
    }

    private static (double x, double y, double z, double w) Multiply((double x, double y, double z, double w) a, (double x, double y, double z, double w) b) => (
        a.w * b.x + a.x * b.w + a.y * b.z - a.z * b.y,
        a.w * b.y - a.x * b.z + a.y * b.w + a.z * b.x,
        a.w * b.z + a.x * b.y - a.y * b.x + a.z * b.w,
        a.w * b.w - a.x * b.x - a.y * b.y - a.z * b.z);

    private static (double, double, double) Rotate((double x, double y, double z, double w) q, (double x, double y, double z) v)
    {
        var tx = 2 * (q.y * v.z - q.z * v.y);
        var ty = 2 * (q.z * v.x - q.x * v.z);
        var tz = 2 * (q.x * v.y - q.y * v.x);
        return (v.x + q.w * tx + (q.y * tz - q.z * ty), v.y + q.w * ty + (q.z * tx - q.x * tz), v.z + q.w * tz + (q.x * ty - q.y * tx));
    }
}
