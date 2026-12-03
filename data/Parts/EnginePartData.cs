// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using Periapsis.Data.Config;

namespace Periapsis.Data.Parts;

/// <summary>
/// Parsed ModuleJettison block (docs/18 §3). A part can carry multiple jettison modules
/// (e.g. the nuclear engine has two lateral panels).
/// </summary>
public sealed record JettisonSpec(
    string[] JettisonNames,
    string BottomNodeName,
    bool IsFairing);

/// <summary>
/// Parsed ModuleGimbal block (docs/18 §5). A part can carry multiple gimbal modules
/// (e.g. the twin-nozzle engine has one per nozzle).
/// </summary>
public sealed record GimbalSpec(
    string GimbalTransformName,
    double GimbalRangeDegrees,
    double? GimbalResponseSpeed,
    bool UseGimbalResponseSpeed,
    double? PitchRangeDegrees = null,
    double? YawRangeDegrees = null)
{
    /// <summary>Plan 2112: the pitch half-range, degrees: the config's <c>gimbalRangeXP</c>/<c>XN</c> when it names one (the larger), else <c>gimbalRange</c>. A part with a pitch-only nozzle (B9's F119: <c>gimbalRange = 0</c>, <c>gimbalRangeXP = 20</c>) has pitch and no yaw.</summary>
    public double PitchDegrees => PitchRangeDegrees ?? GimbalRangeDegrees;

    /// <summary>Plan 2112: the yaw half-range, degrees (<c>gimbalRangeYP</c>/<c>YN</c>, else <c>gimbalRange</c>).</summary>
    public double YawDegrees => YawRangeDegrees ?? GimbalRangeDegrees;
}

/// <summary>
/// Parse engine sub-module data (jettison/shroud and gimbal) from PART definitions.
/// </summary>
public static class EnginePartData
{
    /// <summary>
    /// Per-part gimbal data, keyed by <see cref="PartDefinition.JoinKey"/> so a caller can join against the
    /// parts a specific vessel is actually built from. A part with no active <c>ModuleGimbal</c> is absent
    /// from the result. A part may carry multiple gimbal modules (e.g. the twin-nozzle engine), and all are
    /// kept in the list (docs/18 §5.1) — the mount build needs per-nozzle arms.
    /// Parsing is done via <see cref="TryParseGimbal"/>, the single source of truth for ModuleGimbal
    /// extraction (docs/18 §5.3 — commented-out blocks are not active).
    /// </summary>
    public static IReadOnlyDictionary<string, IReadOnlyList<GimbalSpec>> BuildByPartName(
        IReadOnlyList<PartDefinition> parts)
    {
        Guard.ThrowIfNull(parts);

        var byName = new Dictionary<string, IReadOnlyList<GimbalSpec>>(StringComparer.Ordinal);

        foreach (var def in parts)
        {
            // Use TryParseGimbal as the single source of truth for ModuleGimbal parsing.
            if (TryParseGimbal(def, out var specs) && specs.Count > 0)
                byName[def.JoinKey] = specs;
        }

        return byName;
    }

    /// <summary>
    /// Parse all active ModuleJettison blocks from a part definition.
    /// Returns an empty list when no jettison modules are found.
    /// </summary>
    public static bool TryParseJettison(PartDefinition definition, out IReadOnlyList<JettisonSpec> specs)
    {
        Guard.ThrowIfNull(definition);
        var list = new List<JettisonSpec>();

        foreach (var child in definition.SourceNode.Nodes)
        {
            if (!string.Equals(child.Name, "MODULE", StringComparison.Ordinal))
                continue;

            var names = child.GetValues("name");
            if (names.Count == 0 || !string.Equals(names[0].Trim(), "ModuleJettison", StringComparison.Ordinal))
                continue;

            // jettisonName: comma-separated mesh object names
            var jettisonNameRaw = FirstOrNull(child, "jettisonName") ?? "";
            var jettisonNames = jettisonNameRaw
                .Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(s => s.Trim())
                .ToArray();

            // bottomNodeName
            var bottomNodeName = FirstOrNull(child, "bottomNodeName") ?? "";

            // isFairing: default true if absent
            var isFairing = true;
            var isFairingRaw = FirstOrNull(child, "isFairing");
            if (isFairingRaw is not null)
                isFairing = !string.Equals(isFairingRaw.Trim(), "false", StringComparison.OrdinalIgnoreCase);

            list.Add(new JettisonSpec(jettisonNames, bottomNodeName.Trim(), isFairing));
        }

        specs = list;
        return list.Count > 0;
    }

    /// <summary>
    /// Parse all active ModuleGimbal blocks from a part definition.
    /// Returns an empty list when no gimbal modules are found.
    /// The config parser strips commented-out lines, so commented-out MODULE blocks
    /// do not appear in SourceNode.Nodes (docs/18 §5.3).
    /// </summary>
    public static bool TryParseGimbal(PartDefinition definition, out IReadOnlyList<GimbalSpec> specs)
    {
        Guard.ThrowIfNull(definition);
        var list = new List<GimbalSpec>();

        foreach (var child in definition.SourceNode.Nodes)
        {
            if (!string.Equals(child.Name, "MODULE", StringComparison.Ordinal))
                continue;

            var names = child.GetValues("name");
            if (names.Count == 0 || !string.Equals(names[0].Trim(), "ModuleGimbal", StringComparison.Ordinal))
                continue;

            // gimbalTransformName
            var transformName = FirstOrNull(child, "gimbalTransformName") ?? "";

            // gimbalRange (uniform cone half-angle in degrees)
            if (!TryGetDouble(child, "gimbalRange", out var range))
                range = 0;

            // gimbalResponseSpeed (newer parts only)
            double? responseSpeed = null;
            if (TryGetDouble(child, "gimbalResponseSpeed", out var rs))
                responseSpeed = rs;

            // useGimbalResponseSpeed
            var useResponseSpeed = false;
            var useRaw = FirstOrNull(child, "useGimbalResponseSpeed");
            if (useRaw is not null)
                useResponseSpeed = string.Equals(useRaw.Trim(), "true", StringComparison.OrdinalIgnoreCase);

            // Plan 2112: per-direction ranges (gimbalRangeXP/XN for pitch, YP/YN for yaw): the larger of a pair when one is named, else the uniform range, as the part window's
            // range text reads them (PartInfoLines). GimbalRangeDegrees stays the widest of the two (the cone).
            var px = System.Math.Max(TryGetDouble(child, "gimbalRangeXP", out var xp) ? xp : 0, TryGetDouble(child, "gimbalRangeXN", out var xn) ? xn : 0);
            var py = System.Math.Max(TryGetDouble(child, "gimbalRangeYP", out var yp) ? yp : 0, TryGetDouble(child, "gimbalRangeYN", out var yn) ? yn : 0);
            var pitchRange = px > 0 ? px : range;
            var yawRange = py > 0 ? py : range;
            list.Add(new GimbalSpec(transformName.Trim(), System.Math.Max(pitchRange, yawRange), responseSpeed, useResponseSpeed,
                System.Math.Abs(pitchRange - range) < 1e-12 && System.Math.Abs(yawRange - range) < 1e-12 ? null : pitchRange,
                System.Math.Abs(pitchRange - range) < 1e-12 && System.Math.Abs(yawRange - range) < 1e-12 ? null : yawRange));
        }

        specs = list;
        return list.Count > 0;
    }

    private static string? FirstOrNull(ConfigNode node, string key)
    {
        var v = node.GetValues(key);
        return v.Count > 0 ? v[0] : null;
    }

    private static bool TryGetDouble(ConfigNode node, string key, out double value)
    {
        value = 0;
        var vals = node.GetValues(key);
        return vals.Count > 0
               && double.TryParse(vals[0], NumberStyles.Float, CultureInfo.InvariantCulture, out value);
    }
}
