// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;

namespace Periapsis.Sim.Presentation;

using Math = System.Math;

/// <summary>
/// Plan 1490: draws the navball's colour map ourselves, at a resolution the player's screen can use. The install's own map is 512 x 256
/// (about 256 texels across the visible hemisphere) and shows blurred at any size beyond the design size.
/// </summary>
/// <remarks>
/// The map is equirectangular and drawn from the geometry of the ball, not from the install's picture: sky above the horizon, ground
/// below, a horizon line, a pitch ladder (a line every 10 degrees, long every 30, numbered at 30 and 60), heading ticks every 10 and
/// every 30 degrees on the horizon with the heading numbers below it and the cardinal letters above it, and a ring and cap on each
/// pole. Only the two base colours are an input (the head samples them from the install's map so the ball keeps the original's
/// look; <see cref="NavballPalette.Default"/> stands in for tests). Texture row 0 is the first row of the image, which the ball's
/// mesh reaches at v = 0; the sky pole is v = 1, the last row. Pure arithmetic: no engine types, one pass, run once.
/// </remarks>
public static class NavballTextureGenerator
{
    /// <summary>The width of the map the head asks for (twice its height).</summary>
    public const int DefaultWidth = 2048;

    /// <summary>
    /// Where a display-frame direction of the ball (the mesh's own coordinates: +Y the sky pole, +Z toward the viewer at the identity pose)
    /// falls in the map, as texture coordinates in 0..1. Measured from the mesh's own vertices (plan 1490, harness probe): u runs
    /// <c>atan2(x, -z)</c> over a full turn, v is the latitude over a half turn from the nadir pole (0) to the sky pole (1).
    /// </summary>
    public static (double U, double V) UvOfDirection(double x, double y, double z)
    {
        var length = Math.Sqrt(x * x + y * y + z * z);
        if (length < 1e-12)
            return (0.0, 0.5);
        var u = Math.Atan2(x, -z) / (2.0 * Math.PI);
        u -= Math.Floor(u);
        var v = 0.5 + Math.Asin(Math.Clamp(y / length, -1.0, 1.0)) / Math.PI;
        return (u, v);
    }

    /// <summary>Longitude of texture coordinate u, in degrees 0..360 (the heading ribbon is laid out along it).</summary>
    public static double LongitudeOfU(double u) => (u - Math.Floor(u)) * 360.0;

    /// <summary>The longitude (degrees) at which the ribbon prints heading <paramref name="headingDegrees"/>.</summary>
    public static double LongitudeOfHeading(double headingDegrees) => Norm(HeadingSign * headingDegrees + HeadingOffsetDegrees);

    /// <summary>Which way the heading grows along the longitude (+1 or -1), set by the harness comparison with the pose rule.</summary>
    public const double HeadingSign = -1.0;

    /// <summary>The longitude of heading 0, in degrees: the ball-local +Z axis, which is the frame-local north the pose rule turns to the reticle.</summary>
    public const double HeadingOffsetDegrees = 180.0;

    /// <summary>True when glyphs are laid right to left in the image, which is how they read from outside the ball (u grows to the viewer's left).</summary>
    public const bool MirrorText = true;

    private static double Norm(double degrees) => degrees - Math.Floor(degrees / 360.0) * 360.0;

    /// <summary>The map as RGBA8, <paramref name="width"/> x <paramref name="height"/> (width twice the height), row 0 first.</summary>
    public static byte[] Generate(int width, int height, NavballPalette palette)
    {
        if (width < 64 || height < 32)
            throw new ArgumentOutOfRangeException(nameof(width), "map too small");
        var canvas = new Canvas(width, height);
        canvas.FillBase(palette);
        DrawNorthMeridian(canvas, palette);
        DrawPitchLadder(canvas, palette);
        DrawHorizon(canvas, palette);
        DrawPoles(canvas, palette);
        return canvas.Pixels;
    }

    // ---------------------------------------------------------------- plan 1527: glyph distance field for the ball's shader

    /// <summary>The characters of the glyph field, in cell order (the ball shader's character indices are positions in this string).</summary>
    public const string GlyphChars = "0123456789NESW";

    /// <summary>One glyph cell in the field, texels. A glyph unit (the stroke font's x 0..1, y 0..2) is 40 texels; the cell holds 0.4 unit of margin on every side.</summary>
    public const int GlyphCellWidth = 72, GlyphCellHeight = 112;

    /// <summary>Margin around a glyph in a cell, glyph units.</summary>
    public const double GlyphMarginUnits = 0.4;

    /// <summary>The field stores the signed distance to the stroke's edge over +-this many glyph units (0.5 at the edge, 1 inside, 0 outside).</summary>
    public const double GlyphFieldRangeUnits = 0.35;

    /// <summary>The stroke's half width in glyph units (the map text's half width in degrees over the degrees one unit spans).</summary>
    public const double GlyphStrokeHalfUnits = TextStrokeHalfDegrees / (TextHeightDegrees * 0.5);

    /// <summary>
    /// Plan 1527: the stroke font as a signed distance field, one cell per <see cref="GlyphChars"/> entry laid left to right, 8 bits a texel (row 0 is the top of
    /// the glyphs). The ball's shader reads it at any size and draws the numbers sharp by the field's value and the screen derivatives; nothing of a picture
    /// at one fixed size is sampled. Pure arithmetic, a few milliseconds.
    /// </summary>
    public static (byte[] Data, int Width, int Height) GenerateGlyphField()
    {
        var width = GlyphChars.Length * GlyphCellWidth;
        var height = GlyphCellHeight;
        var data = new byte[width * height];
        var perUnitX = GlyphCellWidth / (2.0 * GlyphMarginUnits + 1.0);
        var perUnitY = GlyphCellHeight / (2.0 * GlyphMarginUnits + 2.0);
        for (var c = 0; c < GlyphChars.Length; c++)
        {
            var strokes = Glyphs[GlyphChars[c]];
            for (var y = 0; y < GlyphCellHeight; y++)
            {
                var gy = (y + 0.5) / perUnitY - GlyphMarginUnits;
                for (var x = 0; x < GlyphCellWidth; x++)
                {
                    var gx = (x + 0.5) / perUnitX - GlyphMarginUnits;
                    var best = double.MaxValue;
                    foreach (var stroke in strokes)
                    {
                        for (var k = 0; k + 1 < stroke.Length; k++)
                            best = Math.Min(best, SegmentDistance(gx, gy, stroke[k], stroke[k + 1]));
                    }
                    var d = best - GlyphStrokeHalfUnits;
                    var v = Math.Clamp(0.5 - d / (2.0 * GlyphFieldRangeUnits), 0.0, 1.0);
                    data[y * width + c * GlyphCellWidth + x] = (byte)(v * 255.0 + 0.5);
                }
            }
        }
        return (data, width, height);
    }

    private static double SegmentDistance(double px, double py, (double X, double Y) a, (double X, double Y) b)
    {
        var dx = b.X - a.X;
        var dy = b.Y - a.Y;
        var len2 = dx * dx + dy * dy;
        var t = len2 < 1e-12 ? 0.0 : Math.Clamp(((px - a.X) * dx + (py - a.Y) * dy) / len2, 0.0, 1.0);
        var ex = px - a.X - t * dx;
        var ey = py - a.Y - t * dy;
        return Math.Sqrt(ex * ex + ey * ey);
    }

    // Geometry in degrees; one degree is Width/360 texels along u and Height/180 along v (equal for a 2:1 map).
    private const double HorizonHalfWidthDegrees = 0.55;
    private const double PitchLineHalfWidthDegrees = 0.3;
    private const double TextHeightDegrees = 5.4;
    private const double TextStrokeHalfDegrees = 0.4;
    // The ribbon's text keeps clear of the +-10 degree ladder lines: it spans 3.8 to 3.8 + TextHeightDegrees from the horizon.
    private const double RibbonGapDegrees = 3.8;

    /// <summary>Plan 1512: north is marked by a clear line from the horizon up to the pole along heading 000, in the north colour (no other heading line has it).</summary>
    private static void DrawNorthMeridian(Canvas c, NavballPalette p) =>
        c.Segment(LongitudeOfHeading(0), 0.0, LongitudeOfHeading(0), 88.0, NorthLineHalfWidthDegrees, p.North, 1f);

    private const double NorthLineHalfWidthDegrees = 0.45;

    private static void DrawHorizon(Canvas c, NavballPalette p)
    {
        c.Segment(0.0, 0.0, 360.0, 0.0, HorizonHalfWidthDegrees, p.Ink, 1f);
        for (var heading = 0; heading < 360; heading += 10)
        {
            var lon = LongitudeOfHeading(heading);
            var major = heading % 30 == 0;
            var tick = major ? 3.4 : 1.8;
            c.Segment(lon, 0.0, lon, tick, major ? 0.35 : 0.25, p.Ink, 1f);
            c.Segment(lon, 0.0, lon, -tick, major ? 0.35 : 0.25, p.Ink, 1f);
        }
        for (var heading = 0; heading < 360; heading += 30)
        {
            var lon = LongitudeOfHeading(heading);
            if (heading % 90 == 0)
            {
                var letter = heading == 0 ? 'N' : heading == 90 ? 'E' : heading == 180 ? 'S' : 'W';
                var ink = heading == 0 ? p.North : p.Ink;
                // The letter above the horizon.
                c.Text(letter.ToString(), lon, RibbonGapDegrees, TextHeightDegrees, ink);
            }
            else
            {
                c.Text(heading.ToString("000", System.Globalization.CultureInfo.InvariantCulture), lon, -RibbonGapDegrees - TextHeightDegrees, TextHeightDegrees, p.Ink);
            }
        }
        // The cardinal headings also carry their number below the horizon, so the ribbon reads as a ruler all round.
        for (var heading = 0; heading < 360; heading += 90)
            c.Text(heading.ToString("000", System.Globalization.CultureInfo.InvariantCulture), LongitudeOfHeading(heading), -RibbonGapDegrees - TextHeightDegrees, TextHeightDegrees, p.Ink);
    }

    private static void DrawPitchLadder(Canvas c, NavballPalette p)
    {
        for (var pitch = -80; pitch <= 80; pitch += 10)
        {
            if (pitch == 0)
                continue;
            var abs = Math.Abs(pitch);
            var major = abs % 30 == 0;
            var cos = Math.Cos(abs * Math.PI / 180.0);
            // A constant length on the sphere: the line is longer in the map toward the poles (capped so neighbours never touch).
            var half = Math.Min((major ? 9.0 : 5.0) / cos, 13.5);
            for (var heading = 0; heading < 360; heading += 30)
            {
                var lon = LongitudeOfHeading(heading);
                c.Segment(lon - half, pitch, lon + half, pitch, PitchLineHalfWidthDegrees * (major ? 1.5 : 1.0), p.Ink, 1f);
                // Plan 1512: the 60 ring is crowded (its lines are widest), so it carries every other number.
                if (abs >= 20 && abs <= 70 && (major || heading % 90 == 0) && (abs != 60 || heading % 60 == 0))
                {
                    // The number sits just above the line, widened by 1 / cos like everything on that row. Not on the +-10 lines: the ribbon's text is there.
                    c.Text(abs.ToString(System.Globalization.CultureInfo.InvariantCulture), lon, pitch + 0.9, TextHeightDegrees, p.Ink, 1.0 / cos);
                }
            }
        }
    }

    private static void DrawPoles(Canvas c, NavballPalette p)
    {
        foreach (var sign in new[] { 1.0, -1.0 })
        {
            // A ring at 84 degrees and a filled cap over the last 3: the pole, which the map stretches into a whole row, reads as one dot.
            c.Segment(0.0, sign * 84.0, 360.0, sign * 84.0, 0.5, p.Ink, 1f);
            c.FillCap(sign * 88.0, sign > 0 ? p.Ink : p.NadirMark);
        }
    }

    /// <summary>The colours the map is drawn in: the two bases (sampled from the install's own map by the head), the line ink and the north letter.</summary>
    public readonly record struct NavballPalette(Rgb Sky, Rgb Ground, Rgb Ink, Rgb North, Rgb NadirMark)
    {
        /// <summary>Stand-in colours (tests): the original's blue and brown, white ink, a red north.</summary>
        public static NavballPalette Default => new(new Rgb(0.28f, 0.69f, 0.80f), new Rgb(0.73f, 0.49f, 0.27f), new Rgb(1f, 1f, 1f), new Rgb(1f, 0.35f, 0.25f), new Rgb(0.95f, 0.85f, 0.7f));

        /// <summary>The palette for two sampled base colours.</summary>
        public static NavballPalette FromBases(Rgb sky, Rgb ground) => Default with { Sky = sky, Ground = ground };
    }

    /// <summary>A colour in 0..1.</summary>
    public readonly record struct Rgb(float R, float G, float B);

    // ---------------------------------------------------------------- raster

    private sealed class Canvas
    {
        private readonly int _w;
        private readonly int _h;
        public byte[] Pixels { get; }
        private readonly double _perDegree;

        public Canvas(int w, int h)
        {
            _w = w;
            _h = h;
            Pixels = new byte[w * h * 4];
            _perDegree = w / 360.0;
        }

        public void FillBase(NavballPalette p)
        {
            for (var y = 0; y < _h; y++)
            {
                var sky = y >= _h / 2;
                var c = sky ? p.Sky : p.Ground;
                var b = (byte)Math.Clamp((int)(c.B * 255f + 0.5f), 0, 255);
                var g = (byte)Math.Clamp((int)(c.G * 255f + 0.5f), 0, 255);
                var r = (byte)Math.Clamp((int)(c.R * 255f + 0.5f), 0, 255);
                for (var x = 0; x < _w; x++)
                {
                    var i = (y * _w + x) * 4;
                    Pixels[i] = r;
                    Pixels[i + 1] = g;
                    Pixels[i + 2] = b;
                    Pixels[i + 3] = 255;
                }
            }
        }

        private double X(double lonDegrees) => lonDegrees * _perDegree;

        private double Y(double latDegrees) => (0.5 + latDegrees / 180.0) * _h;

        /// <summary>A line from (lon, lat) to (lon, lat), half widths in degrees, anti-aliased; x wraps round the seam.</summary>
        public void Segment(double lon0, double lat0, double lon1, double lat1, double halfWidthDegrees, Rgb ink, float alpha) =>
            Raster(X(lon0), Y(lat0), X(lon1), Y(lat1), halfWidthDegrees * _perDegree, ink, alpha);

        private void Raster(double ax, double ay, double bx, double by, double half, Rgb ink, float alpha)
        {
            var pad = half + 1.0;
            var x0 = (int)Math.Floor(Math.Min(ax, bx) - pad);
            var x1 = (int)Math.Ceiling(Math.Max(ax, bx) + pad);
            var y0 = Math.Max(0, (int)Math.Floor(Math.Min(ay, by) - pad));
            var y1 = Math.Min(_h - 1, (int)Math.Ceiling(Math.Max(ay, by) + pad));
            var dx = bx - ax;
            var dy = by - ay;
            var len2 = dx * dx + dy * dy;
            for (var y = y0; y <= y1; y++)
            {
                for (var x = x0; x <= x1; x++)
                {
                    var px = x + 0.5 - ax;
                    var py = y + 0.5 - ay;
                    var t = len2 < 1e-12 ? 0.0 : Math.Clamp((px * dx + py * dy) / len2, 0.0, 1.0);
                    var ex = px - t * dx;
                    var ey = py - t * dy;
                    var d = Math.Sqrt(ex * ex + ey * ey);
                    var coverage = (float)Math.Clamp(half + 0.5 - d, 0.0, 1.0);
                    if (coverage > 0f)
                        Blend(x, y, ink, coverage * alpha);
                }
            }
        }

        private void Blend(int x, int y, Rgb ink, float a)
        {
            x %= _w;
            if (x < 0)
                x += _w;
            var i = (y * _w + x) * 4;
            Pixels[i] = (byte)(Pixels[i] + (ink.R * 255f - Pixels[i]) * a + 0.5f);
            Pixels[i + 1] = (byte)(Pixels[i + 1] + (ink.G * 255f - Pixels[i + 1]) * a + 0.5f);
            Pixels[i + 2] = (byte)(Pixels[i + 2] + (ink.B * 255f - Pixels[i + 2]) * a + 0.5f);
        }

        /// <summary>Fills every row beyond <paramref name="latDegrees"/> toward its pole.</summary>
        public void FillCap(double latDegrees, Rgb ink)
        {
            var edge = Y(latDegrees);
            for (var y = 0; y < _h; y++)
            {
                var inside = latDegrees > 0 ? y + 0.5 - edge : edge - (y + 0.5);
                var coverage = (float)Math.Clamp(inside + 0.5, 0.0, 1.0);
                if (coverage <= 0f)
                    continue;
                for (var x = 0; x < _w; x++)
                    Blend(x, y, ink, coverage);
            }
        }

        /// <summary>
        /// A stroke-font string centred on longitude <paramref name="lonCentre"/>, its baseline at latitude <paramref name="baseLat"/>, glyphs
        /// <paramref name="heightDegrees"/> tall. <paramref name="stretch"/> widens it along u (the map is wider than the sphere toward the poles).
        /// </summary>
        public void Text(string text, double lonCentre, double baseLat, double heightDegrees, Rgb ink, double stretch = 1.0)
        {
            var glyphWidth = heightDegrees * 0.5 * stretch;
            var advance = glyphWidth * 1.35;
            var total = advance * (text.Length - 1) + glyphWidth;
            var sign = MirrorText ? -1.0 : 1.0;
            var half = TextStrokeHalfDegrees * heightDegrees / TextHeightDegrees * _perDegree;
            for (var i = 0; i < text.Length; i++)
            {
                if (!Glyphs.TryGetValue(text[i], out var strokes))
                    continue;
                // Left edge of this glyph along the reading direction, from the string's left end.
                var offset = -total / 2.0 + i * advance;
                foreach (var stroke in strokes)
                {
                    for (var k = 0; k + 1 < stroke.Length; k++)
                    {
                        var (ax, ay) = Place(stroke[k], offset, glyphWidth, lonCentre, baseLat, heightDegrees, sign);
                        var (bx, by) = Place(stroke[k + 1], offset, glyphWidth, lonCentre, baseLat, heightDegrees, sign);
                        Raster(ax, ay, bx, by, half, ink, 1f);
                    }
                }
            }
        }

        private (double X, double Y) Place((double X, double Y) g, double offset, double glyphWidth, double lonCentre, double baseLat, double heightDegrees, double sign)
        {
            var lon = lonCentre + sign * (offset + g.X * glyphWidth);
            var lat = baseLat + (2.0 - g.Y) * 0.5 * heightDegrees;
            return (X(lon), Y(lat));
        }
    }

    // ---------------------------------------------------------------- glyphs (our own strokes; x in 0..1, y in 0..2 from the top)

    private static (double X, double Y)[] P(params double[] xy)
    {
        var points = new (double X, double Y)[xy.Length / 2];
        for (var i = 0; i < points.Length; i++)
            points[i] = (xy[i * 2], xy[i * 2 + 1]);
        return points;
    }

    private static readonly Dictionary<char, (double X, double Y)[][]> Glyphs = new()
    {
        ['0'] = new[] { P(0.2, 0, 0.8, 0, 1, 0.2, 1, 1.8, 0.8, 2, 0.2, 2, 0, 1.8, 0, 0.2, 0.2, 0) },
        ['1'] = new[] { P(0.15, 0.45, 0.6, 0, 0.6, 2) },
        ['2'] = new[] { P(0, 0.25, 0.25, 0, 0.75, 0, 1, 0.25, 1, 0.75, 0, 2, 1, 2) },
        ['3'] = new[] { P(0, 0.2, 0.2, 0, 0.8, 0, 1, 0.2, 1, 0.8, 0.8, 1, 0.35, 1), P(0.8, 1, 1, 1.2, 1, 1.8, 0.8, 2, 0.2, 2, 0, 1.8) },
        ['4'] = new[] { P(0.75, 2, 0.75, 0, 0, 1.4, 1, 1.4) },
        ['5'] = new[] { P(1, 0, 0.1, 0, 0, 0.95, 0.7, 0.85, 1, 1.1, 1, 1.8, 0.8, 2, 0.2, 2, 0, 1.8) },
        ['6'] = new[] { P(0.95, 0.15, 0.7, 0, 0.25, 0, 0, 0.3, 0, 1.8, 0.2, 2, 0.8, 2, 1, 1.8, 1, 1.25, 0.8, 1.05, 0.2, 1.05, 0, 1.25) },
        ['7'] = new[] { P(0, 0, 1, 0, 0.35, 2) },
        ['8'] = new[] { P(0.2, 0, 0.8, 0, 1, 0.2, 1, 0.8, 0.8, 1, 0.2, 1, 0, 0.8, 0, 0.2, 0.2, 0), P(0.2, 1, 0, 1.2, 0, 1.8, 0.2, 2, 0.8, 2, 1, 1.8, 1, 1.2, 0.8, 1) },
        ['9'] = new[] { P(0.05, 1.85, 0.3, 2, 0.75, 2, 1, 1.7, 1, 0.2, 0.8, 0, 0.2, 0, 0, 0.2, 0, 0.75, 0.2, 0.95, 0.8, 0.95, 1, 0.75) },
        ['N'] = new[] { P(0, 2, 0, 0, 1, 2, 1, 0) },
        ['E'] = new[] { P(1, 0, 0, 0, 0, 2, 1, 2), P(0, 1, 0.8, 1) },
        ['S'] = new[] { P(1, 0.25, 0.8, 0, 0.2, 0, 0, 0.25, 0, 0.8, 0.2, 1, 0.8, 1, 1, 1.2, 1, 1.75, 0.8, 2, 0.2, 2, 0, 1.75) },
        ['W'] = new[] { P(0, 0, 0.25, 2, 0.5, 0.7, 0.75, 2, 1, 0) },
    };
}
