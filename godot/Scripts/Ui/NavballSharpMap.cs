// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Threading.Tasks;
using Godot;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead.Ui;

/// <summary>
/// Plan 1490, reworked by plan 1527: what the navball draws itself, made once per process. Plan 1527 moved the lines, degree marks and numbers
/// into the ball's shader (analytic, resolution independent); this holds the palette and the stroke font's glyph distance field the shader reads for
/// the numbers. The two base colours are read from the install's map so the ball keeps the original's look; nothing else of that picture is used.
/// The field is built on a worker thread; the texture is created on the main thread when the view asks and the image is ready.
/// </summary>
public sealed class NavballSharpMap
{
    private readonly Task<Image?> _image;
    private ImageTexture? _texture;

    /// <summary>How long the worker took to draw the glyph field (the harness reports it; nothing waits for it).</summary>
    public double GenerateMilliseconds { get; private set; }

    /// <summary>The base colours the map was drawn with (the sky then the ground), for the harness.</summary>
    public (Color Sky, Color Ground) Bases { get; }

    /// <summary>Starts drawing. <paramref name="original"/> is the install's 2:1 map or null (stand-in colours).</summary>
    public NavballSharpMap(ImageTexture? original, Vector2 zenithUv)
    {
        // Plan 1527: the ball's lines, marks and numbers are drawn by its shader; what is built here is the glyph distance field the numbers read.
        var palette = NavballTextureGenerator.NavballPalette.Default;
        if (original?.GetImage() is { } image)
        {
            if (image.IsCompressed())
                image.Decompress();
            var w = image.GetWidth();
            var h = image.GetHeight();
            const int band = 8;
            var zenithFirst = Mathf.Clamp((int)(zenithUv.Y * h), 0, h - 1) >= h / 2;
            var sky = Mean(image, w, zenithFirst ? h - band : 0, zenithFirst ? h : band);
            var ground = Mean(image, w, zenithFirst ? 0 : h - band, zenithFirst ? band : h);
            palette = NavballTextureGenerator.NavballPalette.FromBases(
                new NavballTextureGenerator.Rgb(sky.R, sky.G, sky.B), new NavballTextureGenerator.Rgb(ground.R, ground.G, ground.B));
        }
        Palette = palette;
        Bases = (new Color(palette.Sky.R, palette.Sky.G, palette.Sky.B), new Color(palette.Ground.R, palette.Ground.G, palette.Ground.B));
        _image = Task.Run(() =>
        {
            try
            {
                var clock = System.Diagnostics.Stopwatch.StartNew();
                var (data, w, h) = NavballTextureGenerator.GenerateGlyphField();
                var field = Image.CreateFromData(w, h, false, Image.Format.R8, data);
                GenerateMilliseconds = clock.Elapsed.TotalMilliseconds;
                return (Image?)field;
            }
            catch (Exception ex)
            {
                GD.PushWarning("[Periapsis.Godot] navball: the glyph field failed: " + ex.Message);
                return null;
            }
        });
    }

    /// <summary>The colours the ball's shader draws with (the two bases sampled from the install's map, the ink, the north and the nadir mark).</summary>
    public NavballTextureGenerator.NavballPalette Palette { get; }

    private static Color Mean(Image image, int w, int y0, int y1)
    {
        double r = 0, g = 0, b = 0;
        var n = 0;
        for (var y = y0; y < y1; y++)
        {
            for (var x = 0; x < w; x++)
            {
                var c = image.GetPixel(x, y);
                r += c.R;
                g += c.G;
                b += c.B;
                n++;
            }
        }
        return new Color((float)(r / n), (float)(g / n), (float)(b / n));
    }

    /// <summary>The texture once it is drawn (created here on first use, on the main thread), or null while the worker is still at it.</summary>
    public ImageTexture? TryGetTexture()
    {
        if (_texture is not null)
            return _texture;
        if (!_image.IsCompleted)
            return null;
        if (_image.Result is { } image)
            _texture = ImageTexture.CreateFromImage(image);
        return _texture;
    }

    /// <summary>True once the worker has finished, whether or not it produced a map.</summary>
    public bool IsReady => _image.IsCompleted;

    /// <summary>The generated image (a copy of nothing: the harness only reads it), or null while unfinished.</summary>
    public Image? Image => _image.IsCompleted ? _image.Result : null;
}
