// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;

namespace Periapsis.Data.Scene;

/// <summary>
/// Plan 602: the per-body time-warp altitude limits, read from each body's <c>CelestialBody</c> object in
/// <c>sharedassets9.assets</c> (<c>docs/16</c> section 9.4). An <c>int32</c> 8 followed by eight non-decreasing <c>float32</c> altitudes (metres above
/// sea level) starting at 0 and ending at 1000 m or more; the array is located by those properties, not by an offset (it moves with the
/// body's curve arrays), and exactly one position per body satisfies them (17 of 17 bodies). Entry <c>i</c> is the altitude from which
/// the <c>i</c>-th rate of the rails ladder (1, 5, 10, 50, 100, 1000, 10000, 100000) is allowed <c>[P]</c>.
/// </summary>
public static class BodyWarpLimitsReader
{
    /// <summary>The eight altitudes for each body (key: the body's name as <see cref="CelestialBodyReader"/> reports it).</summary>
    public static IReadOnlyDictionary<string, double[]> ReadLimits(SerializedFile sf)
    {
        Guard.ThrowIfNull(sf);
        var result = new Dictionary<string, double[]>(StringComparer.Ordinal);
        var b = sf.RawBytes;
        foreach (var body in CelestialBodyReader.EnumerateBodyObjects(sf))
        {
            int cs = body.CustomDataStart;
            int len = (int)(body.ObjectEnd - cs);
            double[]? found = null;
            int hits = 0;
            for (int off = 0; off + 4 + 32 <= len; off += 4)
            {
                if (BitConverter.ToInt32(b, cs + off) != 8)
                    continue;
                var v = new double[8];
                bool ok = true;
                for (int k = 0; k < 8 && ok; k++)
                {
                    float f = BitConverter.ToSingle(b, cs + off + 4 + 4 * k);
                    if (!float.IsFinite(f) || (k > 0 && f < v[k - 1]))
                        ok = false;
                    v[k] = f;
                }
                if (!ok || v[0] != 0.0 || v[7] < 1000.0)
                    continue;
                hits++;
                found ??= v;
            }
            if (hits == 1 && found is not null)
                result[body.Name] = found;
        }
        return result;
    }
}
