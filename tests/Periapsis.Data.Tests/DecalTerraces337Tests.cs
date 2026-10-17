// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Scene;
using Xunit;

namespace Periapsis.Data.Tests;

/// <summary>Plan 337: a decal image whose byte 0 falls in 19 steps must not give a blend weight that climbs in steps.</summary>
public class DecalTerraces337Tests
{
    [Fact]
    public void Blend_weight_of_a_stepped_image_has_no_steep_ramp()
    {
        const int size = 256;
        var payload = new byte[size * size * 2];
        for (var y = 0; y < size; y++)
            for (var x = 0; x < size; x++)
            {
                var ring = (int)System.Math.Min(18, System.Math.Abs(x - size / 2) / 5);
                payload[2 * (y * size + x)] = (byte)(255 - 19 * (18 - ring) / 18 * 1 - (ring > 0 ? 0 : 0));
            }
        var map = new SceneMapAssetData("decal", "decal", size, size, 2, payload);
        var decal = new LaunchSiteDecalBinding(5, map, 1000.0, 0f, 0f, 1f, 0f, 0.0, 0.0, new DecalCombine(0.0, false, 0.0));
        // Along the image's first axis the largest weight change per metre is tiny: a one-level step (1/19) spreads over many texels.
        double prev = double.NaN, worst = 0;
        for (var m = -900; m <= 900; m++)
        {
            var lon = System.Math.PI / 2 - (0.0 + m / 600000.0);
            var w = decal.BlendWeight(0.0, lon);
            if (!double.IsNaN(prev)) worst = System.Math.Max(worst, System.Math.Abs(w - prev));
            prev = w;
        }
        Assert.True(worst < 0.01, $"largest weight change in one metre {worst}");
    }
}
