// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using Periapsis.Sim.Physics;

namespace Periapsis.Sim.Save;

/// <summary>
/// The save form of an <see cref="EvaLadderHold"/> (plan 214): one value, <c>host=..,part=..,ladder=..,t=..,face=..</c>, escaped like
/// the docked names so a vessel name with a comma or an equals sign survives.
/// </summary>
public static class EvaLadderHoldCodec
{
    private const string HostKey = "host", PartKey = "part", LadderKey = "ladder", AxisKey = "t", FaceKey = "face";

    /// <summary>The save value of <paramref name="hold"/>.</summary>
    public static string Format(EvaLadderHold hold) => DockedNamesCodec.Format(new Dictionary<string, string>(StringComparer.Ordinal)
    {
        [HostKey] = hold.HostName,
        [PartKey] = hold.PartInstanceId,
        [LadderKey] = hold.LadderIndex.ToString(CultureInfo.InvariantCulture),
        [AxisKey] = hold.AxisPosition.ToString("R", CultureInfo.InvariantCulture),
        [FaceKey] = hold.Face.ToString(CultureInfo.InvariantCulture),
    });

    /// <summary>The hold a save value describes, or null when it is absent or incomplete.</summary>
    public static EvaLadderHold? Parse(string? raw)
    {
        if (DockedNamesCodec.Parse(raw) is not { } map
            || !map.TryGetValue(HostKey, out var host) || !map.TryGetValue(PartKey, out var part)
            || !map.TryGetValue(LadderKey, out var ladderRaw) || !map.TryGetValue(AxisKey, out var axisRaw)
            || !map.TryGetValue(FaceKey, out var faceRaw)
            || !int.TryParse(ladderRaw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var ladder)
            || !double.TryParse(axisRaw, NumberStyles.Float, CultureInfo.InvariantCulture, out var axis)
            || !int.TryParse(faceRaw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var face)
            || ladder < 0 || face < 0 || face > 3 || double.IsNaN(axis) || double.IsInfinity(axis))
            return null;
        return new EvaLadderHold(host, part, ladder, axis, face);
    }
}
