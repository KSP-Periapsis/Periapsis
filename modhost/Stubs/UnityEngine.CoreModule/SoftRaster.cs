// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;

namespace UnityEngine
{
    /// <summary>
    /// Plan 1644: a small software rasteriser for the immediate drawing mods do into a render texture (RasterPropMonitor's screens: a clear, then its
    /// text meshes drawn with its font material). Only what that path needs: <see cref="GL.Clear"/> fills, <see cref="Graphics.DrawMeshNow"/> draws a
    /// mesh's triangles in the pixel matrix (<see cref="GL.LoadPixelMatrix(float, float, float, float)"/>; none: the vertices are pixels), each pixel
    /// the material's main texture at the interpolated uv (nearest texel) times the vertex colour and the material's colour, blended over by its alpha.
    /// No depth, no other shaders, no model matrix [H: the screen path draws flat in pixel space]. Row 0 of the pixels is the bottom (the engine's
    /// texture convention).
    /// </summary>
    public static class SoftRaster
    {
        /// <summary>The material of the last <see cref="Material.SetPass"/>.</summary>
        public static Material Material { get; set; }

        /// <summary>The pixel matrix as (left, right, bottom, top), or null.</summary>
        public static (float L, float R, float B, float T)? PixelMatrix { get; set; }

        /// <summary>Triangles drawn since the process started (for checks).</summary>
        public static long Triangles { get; private set; }

        /// <summary>Fills the texture's pixels with the colour.</summary>
        public static void Fill(RenderTexture rt, Color c)
        {
            var px = rt.PeriapsisPixels;
            var v = (Color32)c;
            for (var i = 0; i < px.Length; i++)
                px[i] = v;
            rt.PeriapsisVersion++;
        }

        /// <summary>Draws the mesh into the active render texture (nothing when none is active).</summary>
        /// <summary>Meshes handed to <see cref="DrawMesh"/> since the process started, and how many had no active render texture (for checks).</summary>
        public static long Meshes { get; private set; }

        public static long MeshesWithoutTarget { get; private set; }

        public static void DrawMesh(Mesh mesh)
        {
            Meshes++;
            if (RenderTexture.active == null)
                MeshesWithoutTarget++;
            if (mesh == null || RenderTexture.active is not { } rt || rt.width <= 0 || rt.height <= 0)
                return;
            var verts = mesh.vertices;
            var tris = mesh.triangles;
            var uv = mesh.uv;
            var cols = mesh.colors32;
            var tex = Material?.mainTexture as Texture2D;
            var tint = Material != null && Material.HasProperty("_Color") ? Material.color : new Color(1f, 1f, 1f, 1f);
            var px = rt.PeriapsisPixels;
            int w = rt.width, h = rt.height;
            var m = PixelMatrix ?? (0f, w, 0f, h);
            float Sx(float x) => (x - m.L) / (m.R - m.L) * w;
            float Sy(float y) => (y - m.B) / (m.T - m.B) * h;
            for (var t = 0; t + 2 < tris.Length; t += 3)
            {
                int i0 = tris[t], i1 = tris[t + 1], i2 = tris[t + 2];
                if (i0 >= verts.Length || i1 >= verts.Length || i2 >= verts.Length)
                    continue;
                float x0 = Sx(verts[i0].x), y0 = Sy(verts[i0].y), x1 = Sx(verts[i1].x), y1 = Sy(verts[i1].y), x2 = Sx(verts[i2].x), y2 = Sy(verts[i2].y);
                var area = (x1 - x0) * (y2 - y0) - (x2 - x0) * (y1 - y0);
                if (Math.Abs(area) < 1e-9f)
                    continue;
                Triangles++;
                var minX = Math.Max(0, (int)Math.Floor(Math.Min(x0, Math.Min(x1, x2))));
                var maxX = Math.Min(w - 1, (int)Math.Ceiling(Math.Max(x0, Math.Max(x1, x2))));
                var minY = Math.Max(0, (int)Math.Floor(Math.Min(y0, Math.Min(y1, y2))));
                var maxY = Math.Min(h - 1, (int)Math.Ceiling(Math.Max(y0, Math.Max(y1, y2))));
                for (var y = minY; y <= maxY; y++)
                    for (var x = minX; x <= maxX; x++)
                    {
                        float cx = x + 0.5f, cy = y + 0.5f;
                        var b0 = ((x1 - cx) * (y2 - cy) - (x2 - cx) * (y1 - cy)) / area;
                        var b1 = ((x2 - cx) * (y0 - cy) - (x0 - cx) * (y2 - cy)) / area;
                        var b2 = 1f - b0 - b1;
                        if (b0 < 0f || b1 < 0f || b2 < 0f)
                            continue;
                        var c = tint;
                        if (tex != null && uv.Length == verts.Length)
                        {
                            var u = b0 * uv[i0].x + b1 * uv[i1].x + b2 * uv[i2].x;
                            var v = b0 * uv[i0].y + b1 * uv[i1].y + b2 * uv[i2].y;
                            var s = tex.GetPixel(Math.Clamp((int)(u * tex.width), 0, Math.Max(0, tex.width - 1)), Math.Clamp((int)(v * tex.height), 0, Math.Max(0, tex.height - 1)));
                            c = new Color(c.r * s.r, c.g * s.g, c.b * s.b, c.a * s.a);
                        }
                        if (cols.Length == verts.Length)
                        {
                            Color k0 = cols[i0], k1 = cols[i1], k2 = cols[i2];
                            c = new Color(c.r * (b0 * k0.r + b1 * k1.r + b2 * k2.r), c.g * (b0 * k0.g + b1 * k1.g + b2 * k2.g),
                                c.b * (b0 * k0.b + b1 * k1.b + b2 * k2.b), c.a * (b0 * k0.a + b1 * k1.a + b2 * k2.a));
                        }
                        if (c.a <= 0f)
                            continue;
                        var i = y * w + x;
                        Color d = px[i];
                        var a = Math.Min(1f, c.a);
                        px[i] = new Color(c.r * a + d.r * (1 - a), c.g * a + d.g * (1 - a), c.b * a + d.b * (1 - a), Math.Max(d.a, a));
                    }
            }
            rt.PeriapsisVersion++;
        }

        /// <summary>Textures blitted by <see cref="DrawTexture"/> since the process started (for checks).</summary>
        public static long Blits { get; private set; }

        /// <summary>
        /// Plan 1647: <see cref="Graphics.DrawTexture(Rect, Texture)"/> into the active render texture: the rectangle in the pixel matrix (y up, as the
        /// meshes), the source region in uv (0..1), nearest texel, times the tint, blended by alpha. A texture with no readable pixels draws nothing [H:
        /// the screen backgrounds are drawn flat, rectangle bottom = texture bottom].
        /// </summary>
        public static void DrawTexture(Rect rect, Texture texture, Rect source, Color tint)
        {
            if (texture == null || RenderTexture.active is not { } rt || rt.width <= 0 || rt.height <= 0 || texture.width <= 0 || texture.height <= 0)
                return;
            Func<int, int, Color> sample;
            if (texture is Texture2D t2)
            {
                if (!t2.PeriapsisHasPixels)
                    return; // a texture the host could not read (a named empty one) draws nothing, not white
                sample = t2.GetPixel;
            }
            else if (texture is RenderTexture src && !ReferenceEquals(src, rt))
            {
                var sp = src.PeriapsisPixels;
                sample = (x, y) => sp[y * src.width + x];
            }
            else
                return;
            Blits++;
            var px = rt.PeriapsisPixels;
            int w = rt.width, h = rt.height, tw = texture.width, th = texture.height;
            var m = PixelMatrix ?? (0f, w, 0f, h);
            float x0 = (rect.xMin - m.L) / (m.R - m.L) * w, x1 = (rect.xMax - m.L) / (m.R - m.L) * w;
            float y0 = (rect.yMin - m.B) / (m.T - m.B) * h, y1 = (rect.yMax - m.B) / (m.T - m.B) * h;
            if (Math.Abs(x1 - x0) < 1e-6f || Math.Abs(y1 - y0) < 1e-6f)
                return;
            var minX = Math.Max(0, (int)Math.Floor(Math.Min(x0, x1)));
            var maxX = Math.Min(w - 1, (int)Math.Ceiling(Math.Max(x0, x1)) - 1);
            var minY = Math.Max(0, (int)Math.Floor(Math.Min(y0, y1)));
            var maxY = Math.Min(h - 1, (int)Math.Ceiling(Math.Max(y0, y1)) - 1);
            for (var y = minY; y <= maxY; y++)
            {
                var fv = (y + 0.5f - y0) / (y1 - y0);
                var ty = Math.Clamp((int)((source.yMin + fv * source.height) * th), 0, th - 1);
                for (var x = minX; x <= maxX; x++)
                {
                    var fu = (x + 0.5f - x0) / (x1 - x0);
                    var tx = Math.Clamp((int)((source.xMin + fu * source.width) * tw), 0, tw - 1);
                    var s = sample(tx, ty);
                    var c = new Color(s.r * tint.r, s.g * tint.g, s.b * tint.b, s.a * tint.a);
                    if (c.a <= 0f)
                        continue;
                    var i = y * w + x;
                    Color d = px[i];
                    var a = Math.Min(1f, c.a);
                    px[i] = new Color(c.r * a + d.r * (1 - a), c.g * a + d.g * (1 - a), c.b * a + d.b * (1 - a), Math.Max(d.a, a));
                }
            }
            rt.PeriapsisVersion++;
        }
    }

    public partial class RenderTexture
    {
        private Color32[] _pixels;

        /// <summary>Plan 1644: the texture's pixels (allocated on first use, transparent black), row 0 at the bottom.</summary>
        public Color32[] PeriapsisPixels => _pixels != null && _pixels.Length == width * height ? _pixels : _pixels = new Color32[Math.Max(0, width * height)];

        /// <summary>Plan 1644: bumped whenever something is drawn into it.</summary>
        public int PeriapsisVersion { get; set; }
    }
}
