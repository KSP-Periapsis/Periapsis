// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Math;
using Periapsis.Sim.Presentation;

namespace Periapsis.Sim.Tests;

/// <summary>The generated navball map (plan 1490): the texture-coordinate rule against the ball mesh's own vertices, the heading layout against the pose rule, and the picture's structure.</summary>
public class NavballTextureGeneratorTests
{
    private const int W = 512;
    private const int H = 256;

    private static (byte R, byte G, byte B) Pixel(byte[] data, int x, int y)
    {
        var i = (y * W + x) * 4;
        return (data[i], data[i + 1], data[i + 2]);
    }

    private static double Distance((byte R, byte G, byte B) p, NavballTextureGenerator.Rgb c) =>
        System.Math.Max(System.Math.Abs(p.R / 255.0 - c.R), System.Math.Max(System.Math.Abs(p.G / 255.0 - c.G), System.Math.Abs(p.B / 255.0 - c.B)));

    [Theory]
    // Vertices of the ball mesh with their texture coordinates, read by the harness probe (plan 1490); display-frame mesh coordinates.
    [InlineData(0.981, 0.195, 0.0, 0.25, 0.5625)]
    [InlineData(-0.707, 0.707, 0.0, 0.75, 0.75)]
    [InlineData(-0.906, 0.383, -0.180, 0.7812, 0.625)]
    [InlineData(0.513, -0.383, 0.768, 0.4062, 0.375)]
    [InlineData(-0.545, 0.195, -0.815, 0.9063, 0.5625)]
    public void UvOfDirection_matches_mesh_vertices(double x, double y, double z, double u, double v)
    {
        var (gotU, gotV) = NavballTextureGenerator.UvOfDirection(x, y, z);
        // The probe printed three decimals of position and four of the coordinate.
        var du = System.Math.Abs(gotU - u);
        du = System.Math.Min(du, 1.0 - du);
        Assert.True(du < 0.003, $"u {gotU} vs {u}");
        Assert.True(System.Math.Abs(gotV - v) < 0.003, $"v {gotV} vs {v}");
    }

    [Fact]
    public void Heading_longitude_is_the_one_of_the_direction_the_pose_rule_calls_that_heading()
    {
        // Ball-local axes are the frame-local ones (east, up, north); the pose rule's heading of a direction is NavballPose.HeadingOf.
        for (var heading = 0; heading < 360; heading += 15)
        {
            var h = heading * System.Math.PI / 180.0;
            var local = new Vec3(System.Math.Sin(h), 0.0, System.Math.Cos(h));
            Assert.True(System.Math.Abs(NavballPose.HeadingOf(local) - heading) < 1e-6 || heading == 0);
            var (u, v) = NavballTextureGenerator.UvOfDirection(local.X, local.Y, local.Z);
            var lon = NavballTextureGenerator.LongitudeOfU(u);
            var expected = NavballTextureGenerator.LongitudeOfHeading(heading);
            var d = System.Math.Abs(lon - expected);
            Assert.True(System.Math.Min(d, 360.0 - d) < 1e-6, $"heading {heading}: lon {lon} vs {expected}");
            Assert.True(System.Math.Abs(v - 0.5) < 1e-9);
        }
    }

    [Fact]
    public void Map_has_sky_above_ground_below_and_the_requested_size()
    {
        var palette = NavballTextureGenerator.NavballPalette.Default;
        var data = NavballTextureGenerator.Generate(W, H, palette);
        Assert.Equal(W * H * 4, data.Length);
        // Row 0 is the nadir side: ground. Sky is the upper half of v, the later rows. Pick spots away from every line and number.
        var ground = 0;
        var sky = 0;
        for (var x = 0; x < W; x++)
        {
            ground += Distance(Pixel(data, x, H / 2 - 16), palette.Ground) < 0.02 ? 1 : 0;
            sky += Distance(Pixel(data, x, H / 2 + 16), palette.Sky) < 0.02 ? 1 : 0;
        }
        Assert.True(ground > W / 2, $"ground base visible in {ground} of {W} columns");
        Assert.True(sky > W / 2, $"sky base visible in {sky} of {W} columns");
    }

    [Fact]
    public void Horizon_is_a_full_width_line_and_poles_are_capped()
    {
        var palette = NavballTextureGenerator.NavballPalette.Default;
        var data = NavballTextureGenerator.Generate(W, H, palette);
        for (var x = 0; x < W; x += 7)
        {
            Assert.True(Distance(Pixel(data, x, H / 2), palette.Ink) < 0.25, $"horizon ink missing at column {x}");
            Assert.True(Distance(Pixel(data, x, H - 1), palette.Ink) < 0.05, "sky pole cap");
            Assert.True(Distance(Pixel(data, x, 0), palette.NadirMark) < 0.05, "nadir pole cap");
        }
    }

    [Fact]
    public void Pitch_lines_sit_every_ten_degrees()
    {
        var palette = NavballTextureGenerator.NavballPalette.Default;
        var data = NavballTextureGenerator.Generate(W, H, palette);
        // On the north meridian (heading 0) there is a ladder line at each multiple of 10 degrees up to 80 and none at 15.
        var x = (int)(NavballTextureGenerator.LongitudeOfHeading(0) / 360.0 * W);
        for (var pitch = -80; pitch <= 80; pitch += 10)
        {
            if (pitch == 0)
                continue;
            var row = (int)((0.5 + pitch / 180.0) * H);
            var best = double.MaxValue;
            for (var dy = -1; dy <= 1; dy++)
                best = System.Math.Min(best, Distance(Pixel(data, x + 2, row + dy), palette.Ink));
            Assert.True(best < 0.45,$"pitch {pitch}: no line ink near row {row}");
        }
    }

    [Fact]
    public void Generation_is_deterministic_and_numbers_leave_ink_below_the_horizon()
    {
        var palette = NavballTextureGenerator.NavballPalette.Default;
        var a = NavballTextureGenerator.Generate(W, H, palette);
        var b = NavballTextureGenerator.Generate(W, H, palette);
        Assert.Equal(a, b);
        // The heading numbers lie just under the horizon: a band of rows with several separate ink runs along it.
        var band = H / 2 - 9;
        var runs = 0;
        var inInk = false;
        for (var x = 0; x < W; x++)
        {
            var ink = Distance(Pixel(a, x, band), palette.Ink) < 0.3;
            if (ink && !inInk)
                runs++;
            inInk = ink;
        }
        Assert.True(runs >= 12, $"{runs} strokes along the heading numbers");
    }

    [Fact]
    public void Small_sizes_are_refused()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => NavballTextureGenerator.Generate(32, 16, NavballTextureGenerator.NavballPalette.Default));
    }
}

/// <summary>Plan 1527: the glyph distance field the ball's shader reads for its numbers.</summary>
public class NavballGlyphFieldTests
{
    [Fact]
    public void Field_has_one_cell_per_character_and_is_deterministic()
    {
        var (a, w, h) = NavballTextureGenerator.GenerateGlyphField();
        var (b, _, _) = NavballTextureGenerator.GenerateGlyphField();
        Assert.Equal(NavballTextureGenerator.GlyphChars.Length * NavballTextureGenerator.GlyphCellWidth, w);
        Assert.Equal(NavballTextureGenerator.GlyphCellHeight, h);
        Assert.Equal(w * h, a.Length);
        Assert.Equal(a, b);
    }

    [Fact]
    public void Stroke_is_inside_the_edge_value_and_the_margin_is_outside()
    {
        var (data, w, _) = NavballTextureGenerator.GenerateGlyphField();
        // Glyph unit to texel: 40 per unit, the margin 0.4 unit. '1' has a vertical stroke at x = 0.6 from y 0 to 2: its middle is inside (above 0.5), the cell's corner is outside (0).
        var one = NavballTextureGenerator.GlyphChars.IndexOf('1');
        var x = one * NavballTextureGenerator.GlyphCellWidth + (int)((0.6 + 0.4) * 40.0);
        var y = (int)((1.0 + 0.4) * 40.0);
        Assert.True(data[y * w + x] > 160, $"stroke centre value {data[y * w + x]}");
        Assert.Equal(0, data[0 * w + one * NavballTextureGenerator.GlyphCellWidth]);
        // The edge of the stroke (0.6 + the half width) reads the edge value, about half.
        var edgeX = one * NavballTextureGenerator.GlyphCellWidth + (int)((0.6 + NavballTextureGenerator.GlyphStrokeHalfUnits + 0.4) * 40.0);
        Assert.InRange((int)data[y * w + edgeX], 100, 156);
    }
}

public class NavballNorthLineTests
{
    [Fact]
    public void North_meridian_is_drawn_in_the_north_colour_and_no_other_heading_has_it()
    {
        const int w = 512, h = 256;
        var p = NavballTextureGenerator.NavballPalette.Default;
        var data = NavballTextureGenerator.Generate(w, h, p);
        bool IsNorth(double heading, double pitch)
        {
            var x = (int)(NavballTextureGenerator.LongitudeOfHeading(heading) / 360.0 * w);
            var y = (int)((pitch + 90.0) / 180.0 * h);
            for (var dx = -1; dx <= 1; dx++)
            {
                var i = (y * w + x + dx) * 4;
                // Red-ish: well above the sky's red and below the sky's and the white ink's green.
                if (data[i] / 255.0 > 0.55 && data[i + 1] / 255.0 < 0.55)
                    return true;
            }
            return false;
        }
        Assert.True(IsNorth(0, 15) || IsNorth(0, 25) || IsNorth(0, 35) || IsNorth(0, 45) || IsNorth(0, 65));
        Assert.False(IsNorth(90, 45) || IsNorth(90, 55));
        Assert.False(IsNorth(180, 45));
    }
}
