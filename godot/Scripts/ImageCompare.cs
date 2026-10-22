// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using Godot;

namespace Periapsis.GodotHead;

/// <summary>Plan 501 harness: how two pictures of the same view differ (the baked ground against the full shader).</summary>
public static class ImageCompare
{
    /// <summary>
    /// The mean absolute difference per channel (0 to 255), the 99th and 99.9th percentile of a pixel's largest channel difference and the share of pixels differing by more than 8. When
    /// <paramref name="amplifiedPath"/> is given, a picture of the differences times 16 is written there.
    /// </summary>
    public static Dictionary<string, object> Compare(string pathA, string pathB, string? amplifiedPath = null)
    {
        var a = Image.LoadFromFile(pathA);
        var b = Image.LoadFromFile(pathB);
        if (a is null || b is null || a.GetWidth() != b.GetWidth() || a.GetHeight() != b.GetHeight())
            return new Dictionary<string, object> { ["error"] = "pictures missing or of different sizes" };
        a.Convert(Image.Format.Rgb8);
        b.Convert(Image.Format.Rgb8);
        var da = a.GetData();
        var db = b.GetData();
        var pixels = da.Length / 3;
        var worst = new int[pixels];
        var amplified = new byte[da.Length];
        double sum = 0;
        var over = 0;
        for (var p = 0; p < pixels; p++)
        {
            var m = 0;
            for (var c = 0; c < 3; c++)
            {
                var d = Math.Abs(da[p * 3 + c] - db[p * 3 + c]);
                sum += d;
                m = Math.Max(m, d);
                amplified[p * 3 + c] = (byte)Math.Min(255, d * 16);
            }
            worst[p] = m;
            if (m > 8)
                over++;
        }
        if (amplifiedPath is not null)
            Image.CreateFromData(a.GetWidth(), a.GetHeight(), false, Image.Format.Rgb8, amplified).SavePng(amplifiedPath);
        // The five pixels that differ most: where, and both colours.
        var top = new List<string>();
        var order = new int[pixels];
        for (var p = 0; p < pixels; p++)
            order[p] = p;
        Array.Sort(order, (x, y) => worst[y].CompareTo(worst[x]));
        for (var k = 0; k < 5 && k < pixels; k++)
        {
            var p = order[k];
            top.Add($"({p % a.GetWidth()},{p / a.GetWidth()}) {da[p * 3]},{da[p * 3 + 1]},{da[p * 3 + 2]} vs {db[p * 3]},{db[p * 3 + 1]},{db[p * 3 + 2]}");
        }
        Array.Sort(worst);
        return new Dictionary<string, object>
        {
            ["meanAbsDiff"] = Math.Round(sum / (pixels * 3.0), 3),
            ["p99MaxChannel"] = worst[(int)(pixels * 0.99)],
            ["p999MaxChannel"] = worst[(int)(pixels * 0.999)],
            ["shareOver8"] = Math.Round(over / (double)pixels, 5),
            ["pixels"] = pixels,
            ["worstFive"] = top.ToArray(),
        };
    }
}
