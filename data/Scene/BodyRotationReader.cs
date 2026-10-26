// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;

namespace Periapsis.Data.Scene;

/// <summary>
/// Plan 347: the stored rotation period of each body, read from the body's <c>CelestialBody</c> object in
/// <c>sharedassets9.assets</c> (<c>docs/15</c> §11). The field is a <c>double</c> of seconds that follows a
/// 4-byte value 1, 624 bytes after the stored round 100,000 that every body carries (the first of the two body-scale
/// constants at +364/+368) in the 11 bodies whose object is 1,248 or 1,252 bytes, and at a body-specific place in the
/// six larger objects (curve arrays shift it). So the reader scans forward
/// from that anchor for the first <c>[int 1][double in 50 .. 1e8]</c> pair; <c>docs/15</c> §11 records the check
/// over all 17 bodies. Four bodies store 100 (a placeholder, not a period) and one stores the home body's value
/// (<see cref="ReadStoredPeriods"/> reports them as read; <see cref="IsPlaceholder"/> names the rule).
/// </summary>
public static class BodyRotationReader
{
    /// <summary>The stored value of the four bodies that carry a placeholder instead of a period (<c>docs/15</c> §11).</summary>
    public const double PlaceholderSeconds = 100.0;

    private const double Anchor = 100000.0;

    /// <summary>
    /// Plan 667 (<c>docs/15</c> §11.2a-b): the stored period with the two per-body flags beside it.
    /// <paramref name="Synchronous"/> is the int32 bool at rotation+100 (7 of 17 bodies): the body turns once per orbit and the stored
    /// period is ignored. <paramref name="StoredIsSolarDay"/> is the bool at rotation+24 (the home body only): the stored value is a solar day.
    /// </summary>
    public readonly record struct BodyRotation(double StoredSeconds, bool Synchronous, bool StoredIsSolarDay);

    /// <summary>The stored period and flags of each body (key: the body's name as <see cref="CelestialBodyReader"/> reports it).</summary>
    public static IReadOnlyDictionary<string, BodyRotation> ReadRotations(SerializedFile sf)
    {
        Guard.ThrowIfNull(sf);
        var result = new Dictionary<string, BodyRotation>(StringComparer.Ordinal);
        var b = sf.RawBytes;
        foreach (var body in CelestialBodyReader.EnumerateBodyObjects(sf))
        {
            int cs = body.CustomDataStart;
            int len = (int)(body.ObjectEnd - cs);
            int o = FindRotationOffset(b, cs, len);
            if (o < 0 || o + 104 > len)
                continue;
            result[body.Name] = new BodyRotation(
                BitConverter.ToDouble(b, cs + o),
                BitConverter.ToInt32(b, cs + o + 100) != 0,
                BitConverter.ToInt32(b, cs + o + 24) != 0);
        }
        return result;
    }

    private static int FindRotationOffset(byte[] b, int cs, int len)
    {
        int anchor = -1;
        for (int o = 300; o + 8 <= len && o <= 420; o += 4)
        {
            if (BitConverter.ToDouble(b, cs + o) == Anchor)
            {
                anchor = o;
                break;
            }
        }
        if (anchor < 0)
            return -1;
        for (int o = anchor + 300; o + 8 <= len; o += 4)
        {
            if (BitConverter.ToInt32(b, cs + o - 4) != 1)
                continue;
            var v = BitConverter.ToDouble(b, cs + o);
            if (v >= 50.0 && v <= 1e8 && !double.IsNaN(v))
                return o;
        }
        return -1;
    }

    /// <summary>The value read for each body (key: the body's name as <see cref="CelestialBodyReader"/> reports it), in seconds.</summary>
    public static IReadOnlyDictionary<string, double> ReadStoredPeriods(SerializedFile sf)
    {
        Guard.ThrowIfNull(sf);
        var result = new Dictionary<string, double>(StringComparer.Ordinal);
        var b = sf.RawBytes;
        foreach (var body in CelestialBodyReader.EnumerateBodyObjects(sf))
        {
            int cs = body.CustomDataStart;
            int len = (int)(body.ObjectEnd - cs);
            int anchor = -1;
            for (int o = 300; o + 8 <= len && o <= 420; o += 4)
            {
                if (BitConverter.ToDouble(b, cs + o) == Anchor)
                {
                    anchor = o;
                    break;
                }
            }
            if (anchor < 0)
                continue;
            for (int o = anchor + 300; o + 8 <= len; o += 4)
            {
                if (BitConverter.ToInt32(b, cs + o - 4) != 1)
                    continue;
                var v = BitConverter.ToDouble(b, cs + o);
                if (v >= 50.0 && v <= 1e8 && !double.IsNaN(v))
                {
                    result[body.Name] = v;
                    break;
                }
            }
        }
        return result;
    }

    /// <summary>
    /// True when the stored value is not a period: the placeholder (100 s). The one other known case, a body that stores the
    /// home body's day (<c>docs/15</c> §11: the second ocean-bearing body), is decided by the caller from the orbit.
    /// </summary>
    public static bool IsPlaceholder(double storedSeconds) => Math.Abs(storedSeconds - PlaceholderSeconds) < 1e-9;
}
