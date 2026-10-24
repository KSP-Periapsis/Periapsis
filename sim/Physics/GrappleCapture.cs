// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using Periapsis.Data.Parts;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Physics;

/// <summary>
/// What a grabbing unit (<c>ModuleGrappleNode</c>) asks of a touch before it latches (plan 606): the three numbers the part config
/// carries. Both stock units say <c>captureRange = 0.1</c>, <c>captureMinFwdDot = 0.733</c>, <c>captureMaxRvel = 1</c> (read from the install, not assumed).
/// </summary>
/// <param name="CaptureRangeMetres">How near (m) the claw's face must be to what it grabs. A box contact (the hulls touching) is inside it.</param>
/// <param name="MinForwardDot">How squarely the claw must face what it grabs: the dot of its open axis and the direction to the contact.</param>
/// <param name="MaxRelativeSpeed">The fastest closing speed (m/s) it can latch at; faster, the units bounce apart.</param>
public readonly record struct GrappleSpec(double CaptureRangeMetres, double MinForwardDot, double MaxRelativeSpeed)
{
    /// <summary>The stock values, used only when a unit's config names none of the three keys.</summary>
    public static readonly GrappleSpec Stock = new(0.1, 0.733, 1.0);
}

/// <summary>Grabbing-unit capture rules (plan 606): the config values, the latch test, and which edge of a latched pair a release cuts.</summary>
public static class GrappleCapture
{
    /// <summary>Config keys of the three capture numbers (byte-matched data literals).</summary>
    public const string RangeKey = "captureRange", ForwardDotKey = "captureMinFwdDot", RelativeSpeedKey = "captureMaxRvel";

    /// <summary>
    /// The docked-name record a unit that holds the ground carries instead of a vessel name. It rides with the other docked names, so a split keeps it
    /// with the claw and a save writes it; a vessel name never starts with this character pair.
    /// </summary>
    public const string SurfaceMarker = "@surface";

    /// <summary>The unit's open axis in the part frame: +Y, as a docking port's (the unit's mount node faces -Y).  <c>[H]</c>: not read from the model's node transform.</summary>
    public static readonly Vec3 OutAxisInPart = Vec3.UnitY;

    /// <summary>The capture numbers of a grabbing-unit part, or null when the part is no grabbing unit.</summary>
    public static GrappleSpec? SpecOf(PartDefinition def)
    {
        if (!AnimateGenericDeploy.IsGrapple(def))
            return null;
        foreach (var node in def.SourceNode.Nodes)
        {
            if (!string.Equals(node.Name, "MODULE", StringComparison.Ordinal))
                continue;
            var names = node.GetValues("name");
            if (names.Count == 0 || !string.Equals(names[0].Trim(), "ModuleGrappleNode", StringComparison.Ordinal))
                continue;
            var stock = GrappleSpec.Stock;
            return new GrappleSpec(
                Read(node, RangeKey, stock.CaptureRangeMetres),
                Read(node, ForwardDotKey, stock.MinForwardDot),
                Read(node, RelativeSpeedKey, stock.MaxRelativeSpeed));
        }
        return null;
    }

    private static double Read(Periapsis.Data.Config.ConfigNode node, string key, double fallback)
    {
        var values = node.GetValues(key);
        return values.Count > 0
            && double.TryParse(values[0].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var v)
            && !double.IsNaN(v) && !double.IsInfinity(v)
            ? v
            : fallback;
    }

    /// <summary>
    /// The latch test for a touch: the unit is armed, the claw faces the contact squarely enough and the closing speed is low enough.
    /// <paramref name="gapMetres"/> is how far the claw's face is from what it touches (0 or negative: the hulls overlap or touch).
    /// </summary>
    public static bool CanLatch(in GrappleSpec spec, bool armed, double gapMetres, double forwardDot, double closingSpeed) =>
        armed
        && gapMetres <= spec.CaptureRangeMetres
        && forwardDot >= spec.MinForwardDot
        && closingSpeed <= spec.MaxRelativeSpeed;

    /// <summary>The unit's open axis in the world frame, given its part pose and the vessel's attitude (assembly frame through the body frame, as the docking ports do).</summary>
    public static Vec3 WorldOut(in CraftAssemblyPart claw, Quat attitude)
    {
        var assemblyOut = claw.LocalPose.Rotation.Rotate(OutAxisInPart);
        var body = CraftAssembly.AssemblyToBodyPosition(assemblyOut);
        return body.SqrMagnitude < 1e-18 ? Vec3.UnitZ : attitude.Rotate(body.Normalized);
    }

    /// <summary>
    /// The part whose parent edge is the latch of this claw (what Release cuts), or null when the claw holds nothing: the claw and the part it
    /// holds both carry a docked-name record and one is the other's parent. A unit that holds the ground has the surface marker and no partner.
    /// </summary>
    public static string? LatchCutId(IReadOnlyList<CraftAssemblyPart>? parts, IReadOnlyDictionary<string, string>? dockedNames, string clawId)
    {
        if (parts is null || dockedNames is null || !dockedNames.ContainsKey(clawId)
            || string.Equals(dockedNames[clawId], SurfaceMarker, StringComparison.Ordinal))
            return null;
        foreach (var p in parts)
        {
            if (string.Equals(p.PartInstanceId, clawId, StringComparison.Ordinal))
            {
                if (p.ParentInstanceId is { } parent && IsLatchRecord(dockedNames, parent))
                    return clawId;
                break;
            }
        }
        foreach (var p in parts)
        {
            if (string.Equals(p.ParentInstanceId, clawId, StringComparison.Ordinal) && IsLatchRecord(dockedNames, p.PartInstanceId))
                return p.PartInstanceId;
        }
        return null;
    }

    /// <summary>True when the unit holds the ground (its surface marker is on record).</summary>
    public static bool HoldsSurface(IReadOnlyDictionary<string, string>? dockedNames, string clawId) =>
        dockedNames is not null && dockedNames.TryGetValue(clawId, out var n) && string.Equals(n, SurfaceMarker, StringComparison.Ordinal);

    private static bool IsLatchRecord(IReadOnlyDictionary<string, string> dockedNames, string id) =>
        dockedNames.TryGetValue(id, out var n) && !string.Equals(n, SurfaceMarker, StringComparison.Ordinal);
}
