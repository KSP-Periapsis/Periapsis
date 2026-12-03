// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.IO.Compression;

// Plan 1650: the PNG reader of the stand-in image conversion (plan 1625, written from the public PNG specification), copied so the data-layer mod
// project needs no stand-in assembly. Rows as stored (top first), RGBA out. Kept in the stand-in's oblivious nullable context, as copied.
#nullable disable
namespace Periapsis.ModHost.Native.Bodies
{
    internal static class PngImage
    {
        private static readonly byte[] Signature = { 137, 80, 78, 71, 13, 10, 26, 10 };

        public static (int W, int H, byte[] Rgba)? Decode(byte[] d)
        {
            if (d.Length < 8 || !d.AsSpan(0, 8).SequenceEqual(Signature))
                return null;
            int w = 0, h = 0, depth = 0, colour = 0, interlace = 0;
            byte[] palette = null, alpha = null;
            var idat = new MemoryStream();
            var p = 8;
            while (p + 8 <= d.Length)
            {
                var len = d[p] << 24 | d[p + 1] << 16 | d[p + 2] << 8 | d[p + 3];
                var type = System.Text.Encoding.ASCII.GetString(d, p + 4, 4);
                var body = p + 8;
                if (len < 0 || body + len > d.Length)
                    return null;
                switch (type)
                {
                    case "IHDR":
                        w = d[body] << 24 | d[body + 1] << 16 | d[body + 2] << 8 | d[body + 3];
                        h = d[body + 4] << 24 | d[body + 5] << 16 | d[body + 6] << 8 | d[body + 7];
                        depth = d[body + 8];
                        colour = d[body + 9];
                        interlace = d[body + 12];
                        break;
                    case "PLTE":
                        palette = d.AsSpan(body, len).ToArray();
                        break;
                    case "tRNS":
                        alpha = d.AsSpan(body, len).ToArray();
                        break;
                    case "IDAT":
                        idat.Write(d, body, len);
                        break;
                }
                if (type == "IEND")
                    break;
                p = body + len + 4;
            }
            // Plan 1647: 1-, 2- and 4-bit grey and palette images too (RasterPropMonitor's screen fonts are 4-bit palette images), unpacked to a byte
            // per pixel after the row filters, which work on whole bytes (filter distance 1 below 8 bits).
            var packed = depth is 1 or 2 or 4 && colour is 0 or 3;
            if (w <= 0 || h <= 0 || depth != 8 && !packed || interlace != 0)
                return null;
            var channels = colour switch { 0 => 1, 2 => 3, 3 => 1, 4 => 2, 6 => 4, _ => 0 };
            if (channels == 0 || colour == 3 && palette == null)
                return null;
            if (packed)
                return DecodePacked(idat, w, h, depth, colour, palette, alpha);
            byte[] raw;
            try
            {
                idat.Position = 0;
                using var z = new ZLibStream(idat, CompressionMode.Decompress);
                using var o = new MemoryStream();
                z.CopyTo(o);
                raw = o.ToArray();
            }
            catch (InvalidDataException)
            {
                return null;
            }
            var stride = w * channels;
            if (raw.Length < h * (stride + 1))
                return null;
            var rows = new byte[h * stride];
            var prev = new byte[stride];
            for (var y = 0; y < h; y++)
            {
                var filter = raw[y * (stride + 1)];
                var src = y * (stride + 1) + 1;
                var cur = rows.AsSpan(y * stride, stride);
                for (var i = 0; i < stride; i++)
                {
                    int a = i >= channels ? cur[i - channels] : 0, b = prev[i], c = i >= channels ? prev[i - channels] : 0;
                    var x = raw[src + i];
                    cur[i] = filter switch
                    {
                        0 => x,
                        1 => (byte)(x + a),
                        2 => (byte)(x + b),
                        3 => (byte)(x + (a + b) / 2),
                        4 => (byte)(x + Paeth(a, b, c)),
                        _ => x,
                    };
                }
                cur.CopyTo(prev);
            }
            var rgba = new byte[w * h * 4];
            for (var i = 0; i < w * h; i++)
            {
                var s = i * channels;
                byte r, g, bl, al = 255;
                switch (colour)
                {
                    case 0: r = g = bl = rows[s]; break;
                    case 4: r = g = bl = rows[s]; al = rows[s + 1]; break;
                    case 2: r = rows[s]; g = rows[s + 1]; bl = rows[s + 2]; break;
                    case 3:
                    {
                        var k = rows[s];
                        if (3 * k + 2 >= palette.Length)
                            return null;
                        r = palette[3 * k];
                        g = palette[3 * k + 1];
                        bl = palette[3 * k + 2];
                        if (alpha != null && k < alpha.Length)
                            al = alpha[k];
                        break;
                    }
                    default: r = rows[s]; g = rows[s + 1]; bl = rows[s + 2]; al = rows[s + 3]; break;
                }
                rgba[4 * i] = r;
                rgba[4 * i + 1] = g;
                rgba[4 * i + 2] = bl;
                rgba[4 * i + 3] = al;
            }
            return (w, h, rgba);
        }

        private static (int W, int H, byte[] Rgba)? DecodePacked(MemoryStream idat, int w, int h, int depth, int colour, byte[] palette, byte[] alpha)
        {
            byte[] raw;
            try
            {
                idat.Position = 0;
                using var z = new ZLibStream(idat, CompressionMode.Decompress);
                using var o = new MemoryStream();
                z.CopyTo(o);
                raw = o.ToArray();
            }
            catch (InvalidDataException)
            {
                return null;
            }
            var stride = (w * depth + 7) / 8;
            if (raw.Length < h * (stride + 1))
                return null;
            var prev = new byte[stride];
            var cur = new byte[stride];
            var rgba = new byte[w * h * 4];
            var max = (1 << depth) - 1;
            for (var y = 0; y < h; y++)
            {
                var filter = raw[y * (stride + 1)];
                var src = y * (stride + 1) + 1;
                for (var i = 0; i < stride; i++)
                {
                    int a = i >= 1 ? cur[i - 1] : 0, b = prev[i], c = i >= 1 ? prev[i - 1] : 0;
                    var x = raw[src + i];
                    cur[i] = filter switch
                    {
                        1 => (byte)(x + a),
                        2 => (byte)(x + b),
                        3 => (byte)(x + (a + b) / 2),
                        4 => (byte)(x + Paeth(a, b, c)),
                        _ => x,
                    };
                }
                for (var x = 0; x < w; x++)
                {
                    var bit = x * depth;
                    var k = (cur[bit >> 3] >> (8 - depth - (bit & 7))) & max;
                    byte r, g, bl, al = 255;
                    if (colour == 0)
                    {
                        r = g = bl = (byte)(k * 255 / max);
                        if (alpha is { Length: >= 2 } && (alpha[0] << 8 | alpha[1]) == k)
                            al = 0;
                    }
                    else
                    {
                        if (3 * k + 2 >= palette.Length)
                            return null;
                        r = palette[3 * k];
                        g = palette[3 * k + 1];
                        bl = palette[3 * k + 2];
                        if (alpha != null && k < alpha.Length)
                            al = alpha[k];
                    }
                    var o = 4 * (y * w + x);
                    rgba[o] = r;
                    rgba[o + 1] = g;
                    rgba[o + 2] = bl;
                    rgba[o + 3] = al;
                }
                (prev, cur) = (cur, prev);
            }
            return (w, h, rgba);
        }

        private static int Paeth(int a, int b, int c)
        {
            var p = a + b - c;
            int pa = Math.Abs(p - a), pb = Math.Abs(p - b), pc = Math.Abs(p - c);
            return pa <= pb && pa <= pc ? a : pb <= pc ? b : c;
        }

    }
}
