// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using System.IO;
using System.Linq;
using Godot;
using Periapsis.Sim.Math;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead;

/// <summary>
/// Plan 2094 harness: <c>PERIAPSIS_SKY_TRACE=&lt;file&gt;</c> writes one line per rendered frame of the numbers the sky is drawn from (the camera's near and far, the height over the
/// focus body, the sky brightness, the star exposure, the sun level, the ambient energy, the haze globals, which shells are visible), so a flicker shows as a value that jumps.
/// </summary>
internal static class SkyTrace
{
    private static readonly string? Path_ = System.Environment.GetEnvironmentVariable("PERIAPSIS_SKY_TRACE");
    private static StreamWriter? _writer;
    private static int _frame;
    private static Image? _previous;

    /// <summary><c>PERIAPSIS_SKY_TRACE_SHOTS=208,209</c> saves the picture the viewport shows at those frames next to the trace.</summary>
    private static readonly System.Collections.Generic.HashSet<int> ShotFrames = new(
        (System.Environment.GetEnvironmentVariable("PERIAPSIS_SKY_TRACE_SHOTS") ?? "").Split(',', System.StringSplitOptions.RemoveEmptyEntries | System.StringSplitOptions.TrimEntries)
            .Select(s => int.TryParse(s, out var n) ? n : -1));

    /// <summary>Where a node is, in the camera's own axes (metres): the vessel's root should hold still, the body's centre moves by the speed times the frame time.</summary>
    private static string Rel(Camera3D camera, Node3D? node)
    {
        if (node is null)
            return "-,-,-";
        var d = camera.GlobalBasis.Inverse() * (node.GlobalPosition - camera.GlobalPosition);
        return d.X.ToString("F4", CultureInfo.InvariantCulture) + "," + d.Y.ToString("F4", CultureInfo.InvariantCulture) + "," + d.Z.ToString("F4", CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// <c>PERIAPSIS_SKY_SWEEP=dist|yaw|pitch</c>: moves the flight camera's orbit a little every frame (distance 10 to 300 m on a log scale and back, yaw one turn, pitch -50 to 80 degrees and back), 400 frames,
    /// the other two at 30 m, yaw 0 and pitch 15, so the trace shows which camera setting the sky's numbers follow.
    /// </summary>
    private static void Sweep(Camera3D camera)
    {
        var mode = System.Environment.GetEnvironmentVariable("PERIAPSIS_SKY_SWEEP");
        if (string.IsNullOrEmpty(mode) || camera is not OrbitCamera oc || _frame < 60)
            return;
        var t = ((_frame - 60) % 400) / 400.0;
        var tri = t < 0.5 ? t * 2 : 2 - t * 2;
        oc.Distance = 30; oc.YawDegrees = 0; oc.PitchDegrees = 15;
        if (mode == "dist")
            oc.Distance = 10 * System.Math.Pow(30, tri);
        else if (mode == "yaw")
            oc.YawDegrees = t * 360;
        else if (mode == "pitch")
            oc.PitchDegrees = -50 + 130 * tri;
    }

    private const int GridX = 8, GridY = 6;
    private static StreamWriter? _diffWriter;
    private static byte[]? _g1, _g2;
    private static int _gw, _gh;

    /// <summary>
    /// <c>PERIAPSIS_SKY_TRACE_DIFF=1</c> (with the trace on): per frame, the mean absolute colour difference (0..255) of each cell of an 8 x 6 grid of the picture to the frame before (d1) and to two frames before (d2),
    /// into <c>&lt;trace&gt;.diff.csv</c>. A flicker is a cell whose d1 is large while d2 is small (the picture goes there and back).
    /// </summary>
    private static void RegionDiff(Image image)
    {
        if (System.Environment.GetEnvironmentVariable("PERIAPSIS_SKY_TRACE_DIFF") != "1")
            return;
        var img = image;
        if (img.GetFormat() != Image.Format.Rgb8)
        {
            img = (Image)image.Duplicate();
            img.Convert(Image.Format.Rgb8);
        }
        var data = img.GetData();
        var w = img.GetWidth();
        var h = img.GetHeight();
        if (_diffWriter is null)
        {
            _diffWriter = new StreamWriter(Path_ + ".diff.csv") { AutoFlush = true };
            var cols = string.Join(",", Enumerable.Range(0, GridX * GridY).Select(i => "c" + i));
            _diffWriter.WriteLine("frame,kind," + cols);
        }
        if (_g1 is not null && _gw == w && _gh == h)
        {
            WriteDiff("d1", data, _g1, w, h);
            if (_g2 is not null)
            {
                WriteDiff("d2", data, _g2, w, h);
                WriteOscillation(data, _g1, _g2, w, h);
            }
        }
        else
        {
            _g1 = null; _g2 = null;
        }
        _g2 = _g1;
        _g1 = data;
        _gw = w; _gh = h;
    }

    /// <summary>Per grid cell, the number of pixels that went away from the frame before by over 20 (of 255) and are back within 10 of the frame two before: a pixel that flips and flips back.</summary>
    private static void WriteOscillation(byte[] cur, byte[] prev, byte[] prev2, int w, int h)
    {
        var count = new int[GridX * GridY];
        var mask = ShotFrames.Contains(_frame) ? Image.CreateEmpty(w, h, false, Image.Format.Rgb8) : null;
        for (var y = 0; y < h; y++)
        {
            var cy = y * GridY / h;
            for (var x = 0; x < w; x++)
            {
                var i = (y * w + x) * 3;
                int d1 = 0, d2 = 0;
                for (var k = 0; k < 3; k++)
                {
                    d1 = System.Math.Max(d1, System.Math.Abs(cur[i + k] - prev[i + k]));
                    d2 = System.Math.Max(d2, System.Math.Abs(cur[i + k] - prev2[i + k]));
                }
                var flip = d1 > 20 && d2 < 10;
                if (flip)
                    count[cy * GridX + x * GridX / w]++;
                mask?.SetPixel(x, y, flip ? new Color(1, 0, 0) : new Color(cur[i] / 600f, cur[i + 1] / 600f, cur[i + 2] / 600f));
            }
        }
        mask?.SavePng(System.IO.Path.Combine(System.IO.Path.GetDirectoryName(Path_)!, $"sky-osc-{_frame}.png"));
        _diffWriter!.WriteLine(_frame + ",osc," + string.Join(",", count));
    }

    private static void WriteDiff(string kind, byte[] a, byte[] b, int w, int h)
    {
        var sum = new double[GridX * GridY];
        var cnt = new int[GridX * GridY];
        for (var y = 0; y < h; y += 2)
        {
            var cy = y * GridY / h;
            for (var x = 0; x < w; x += 2)
            {
                var i = (y * w + x) * 3;
                var d = System.Math.Abs(a[i] - b[i]) + System.Math.Abs(a[i + 1] - b[i + 1]) + System.Math.Abs(a[i + 2] - b[i + 2]);
                var c = cy * GridX + x * GridX / w;
                sum[c] += d / 3.0;
                cnt[c]++;
            }
        }
        _diffWriter!.WriteLine(_frame + "," + kind + "," + string.Join(",", sum.Select((s, i) => (s / System.Math.Max(cnt[i], 1)).ToString("F3", CultureInfo.InvariantCulture))));
    }

    private static string F2(double v) => v.ToString("F4", CultureInfo.InvariantCulture);

    public static void Write(AtmosphereNodes atmosphere, Camera3D camera, Vec3? craftFromCentre, RenderFrameSnapshot frame, (bool GlobeVisible, int Chunks, bool TerrainVisible) surface, Node3D? vesselRoot = null, Node3D? bodyRoot = null)
    {
        if (string.IsNullOrEmpty(Path_))
            return;
        Sweep(camera);
        if (_writer is null)
        {
            _writer = new StreamWriter(Path_) { AutoFlush = true };
            _writer.WriteLine("p0r,p0g,p0b,p1r,p1g,p1b,p2r,p2g,p2b,p3r,p3g,p3b,frame,focusBody,craftDist,near,far,zenith,starExp,sunLevel,ambient,starMul,hazeBody,hazeK0,hazeScaleH,hazeAlt,hazeSpace,hazeOpac10km,shells,sunDisc,camPosLen,hazeR,hazeG,hazeB,fwdX,fwdY,fwdZ,upX,upY,upZ,g0,g1,g2,g3,g4,g5,g6,g7,globe,chunks,terrain,usec,vx,vy,vz,bx,by,bz");
        }
        // The drawn picture of the frame before (the viewport's texture is the last finished render): the mean colour of a few sky patches, top to horizon.
        var pixels = "";
        var grid = ",-,-,-,-,-,-,-,-";
        var image = camera.GetViewport().GetTexture()?.GetImage();
        if (image is not null && ShotFrames.Contains(_frame))
        {
            image.SavePng(System.IO.Path.Combine(System.IO.Path.GetDirectoryName(Path_)!, $"sky-frame-{_frame}.png"));
            if (_previous is not null && _previous.GetSize() == image.GetSize())
            {
                // The difference to the frame before, 8 times amplified: what moved between two frames.
                var diff = Image.CreateEmpty(image.GetWidth(), image.GetHeight(), false, Image.Format.Rgb8);
                for (var y = 0; y < image.GetHeight(); y++)
                    for (var x = 0; x < image.GetWidth(); x++)
                    {
                        var a = image.GetPixel(x, y);
                        var b = _previous.GetPixel(x, y);
                        diff.SetPixel(x, y, new Color(Mathf.Min(Mathf.Abs(a.R - b.R) * 8f, 1f), Mathf.Min(Mathf.Abs(a.G - b.G) * 8f, 1f), Mathf.Min(Mathf.Abs(a.B - b.B) * 8f, 1f)));
                    }
                diff.SavePng(System.IO.Path.Combine(System.IO.Path.GetDirectoryName(Path_)!, $"sky-diff-{_frame}.png"));
            }
        }
        if (image is not null)
            RegionDiff(image);
        var keepPrevious = ShotFrames.Contains(_frame + 1);
        if (image is not null && image.GetWidth() > 16)
        {
            var w = image.GetWidth();
            var hgt = image.GetHeight();
            // Two patches of sky that no flight panel covers at 1152 x 648 (the flight HUD changes its own numbers every frame: sampling it measured the panels): the mean colour of each.
            foreach (var (x0, x1, y0, y1) in new[] { (0.53, 0.64, 0.01, 0.17), (0.35, 0.43, 0.185, 0.30), (0.88, 0.97, 0.03, 0.12), (0.01, 0.12, 0.03, 0.10) })
            {
                double r = 0, g = 0, b = 0;
                var n = 0;
                for (var y = (int)(hgt * y0); y < (int)(hgt * y1); y += 3)
                    for (var x = (int)(w * x0); x < (int)(w * x1); x += 3)
                    {
                        var px = image.GetPixel(x, y);
                        r += px.R; g += px.G; b += px.B; n++;
                    }
                pixels += "," + F2(r / n) + "," + F2(g / n) + "," + F2(b / n);
            }
        }
        _previous = keepPrevious ? image : null;
        var (ambient, starMul) = atmosphere.EnvironmentNumbers;
        var h = atmosphere.LastHaze;
        string F(double v) => v.ToString("G7", CultureInfo.InvariantCulture);
        _writer.Write(pixels.TrimStart(',') + ",");
        _writer.WriteLine(string.Join(",",
            _frame++, atmosphere.HazeBodyId, craftFromCentre is { } c ? c.Magnitude.ToString("F4", CultureInfo.InvariantCulture) : "-", F(camera.Near), F(camera.Far),
            F(atmosphere.ZenithBrightness), F(atmosphere.StarExposure), F(atmosphere.SunLevel), F(ambient), F(starMul),
            atmosphere.HazeBodyId, h is { } p ? F(p.A.X) : "-", h is { } p2 ? F(p2.A.Y) : "-", h is { } p3 ? F(p3.A.Z) : "-", h is { } p4 ? F(p4.B.Z) : "-",
            F(atmosphere.HazeOpacityAt10Km), atmosphere.VisibleShellBits(), F(atmosphere.SunDiscAngularRadius), F(camera.GlobalPosition.Length()),
            h is { } c1 ? F(c1.Colour.X) : "-", h is { } c2 ? F(c2.Colour.Y) : "-", h is { } c3 ? F(c3.Colour.Z) : "-",
            F(-camera.GlobalBasis.Z.X), F(-camera.GlobalBasis.Z.Y), F(-camera.GlobalBasis.Z.Z),
            h is { } u ? F(u.UpWorld.X) : "-", h is { } u2 ? F(u2.UpWorld.Y) : "-", h is { } u3 ? F(u3.UpWorld.Z) : "-") + grid + $",{(surface.GlobeVisible ? 1 : 0)},{surface.Chunks},{(surface.TerrainVisible ? 1 : 0)},{Time.GetTicksUsec()},{Rel(camera, vesselRoot)},{Rel(camera, bodyRoot)}");
    }
}
