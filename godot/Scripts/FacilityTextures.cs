// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Linq;
using System.Collections.Concurrent;
using System.Collections.Generic;
using Godot;
using Periapsis.Data.Scene;

namespace Periapsis.GodotHead;

/// <summary>
/// Facility textures (plan 262): the install's own texture objects, decoded by the shared <see cref="FacilityTextureDecoder"/> and
/// handed to Godot as images. DXT1 and DXT5 blocks (with their mip chain) and uncompressed RGBA go in directly. A crunched
/// texture has no Godot loader: the shared decoder transcodes it to DXT blocks first (<see cref="CrunchDecoder"/>, plan 280; the ground blend masks are crunched).
/// </summary>
/// <remarks>
/// The pixels are the Unity head's own memory, rows bottom first, and they are given to Godot as stored. Nothing flips v: sampling is by index in both engines (v = 0 is
/// the first stored row), so stored order is already the right order (<see cref="TextureCache"/>, plan 278). Plan 262 flipped v here instead, which hung every facility
/// texture upside down.
/// </remarks>
public sealed class FacilityTextures
{
    private readonly string _dataDirectory;
    private readonly Action<string> _log;
    private readonly Dictionary<string, ImageTexture?> _cache = new(StringComparer.Ordinal);
    private readonly HashSet<string> _warned = new(StringComparer.Ordinal);
    // Plan 348: decodes that may be started off the main thread (Prepare) and are taken by Get; a Lazy, so a Get that arrives while one runs waits for it instead of decoding twice.
    private readonly ConcurrentDictionary<string, Lazy<DecodedTexture?>> _decoded = new(StringComparer.Ordinal);

    /// <summary>Count of distinct textures that could not be given to Godot (crunched or undecodable).</summary>
    public int Unavailable { get; private set; }

    public FacilityTextures(string dataDirectory, Action<string> log)
    {
        _dataDirectory = dataDirectory;
        _log = log;
    }

    /// <summary>
    /// Plan 348: decodes the texture now, on the calling thread (any thread: no engine object is touched), so the <see cref="Get"/> that follows on the main thread only builds the image.
    /// A big one (a 2048 x 2048 block-compressed suit texture) is seconds of work, which a crew figure's first appearance should not spend in a frame.
    /// </summary>
    public void Prepare(FacilityModelExtractor.TextureReference reference)
    {
        try
        {
            using var scope = PerfLog.Begin("texture-decode");
            _ = DecodedOf(reference);;
        }
        catch (Exception)
        {
            // Get reports it.
        }
    }

    private DecodedTexture? DecodedOf(FacilityModelExtractor.TextureReference reference)
    {
        var key = reference.SourceFilePath + "#" + reference.PPtr.PathId;
        return _decoded.GetOrAdd(key, _ => new Lazy<DecodedTexture?>(() => FacilityTextureDecoder.Decode(reference, _dataDirectory, expandCrunched: true))).Value;
    }

    /// <summary>The texture for a reference from an extraction, or null.</summary>
    public ImageTexture? Get(FacilityModelExtractor.TextureReference reference)
    {
        var key = reference.SourceFilePath + "#" + reference.PPtr.PathId;
        if (_cache.TryGetValue(key, out var cached))
            return cached;

        ImageTexture? texture = null;
        try
        {
            DecodedTexture? decoded;
            using (PerfLog.Begin("texture-decode-wait"))
                decoded = DecodedOf(reference);
            _decoded.TryRemove(key, out _);
            using var uploadScope = PerfLog.Begin("texture-upload");
            var name = FacilityTextureDecoder.TextureName(reference);
            if (decoded is null)
                Unavailable++;
            else
            {
                var image = ToImage(decoded);
                if (image is null)
                {
                    Unavailable++;
                    if (_warned.Add(key))
                        _log($"[Periapsis.Godot] facility texture '{name}' ({UnityTextureFormat.FormatName(decoded.SourceFormat)}) has no Godot loader; flat colour");
                }
                else
                {
                    DumpForDiagnostics(image, name, key);
                    texture = ImageTexture.CreateFromImage(image);
                    texture.ResourceName = name;
                }
            }
        }
        catch (Exception ex)
        {
            Unavailable++;
            if (_warned.Add(key))
                _log($"[Periapsis.Godot] facility texture {key} failed ({ex.GetType().Name}: {ex.Message}); flat colour");
        }
        _cache[key] = texture;
        return texture;
    }

    /// <summary>Plan 354 diagnostic: <c>PERIAPSIS_FACILITY_TEXDUMP=&lt;folder&gt;</c> writes every facility texture as a PNG (name, size, source id) so a wrong picture can be looked at.</summary>
    private static void DumpForDiagnostics(Image image, string name, string key)
    {
        if (System.Environment.GetEnvironmentVariable("PERIAPSIS_FACILITY_TEXDUMP") is not { Length: > 0 } folder)
            return;
        try
        {
            var copy = (Image)image.Duplicate();
            if (copy.IsCompressed())
                copy.Decompress();
            copy.Convert(Image.Format.Rgba8);
            System.IO.Directory.CreateDirectory(folder);
            var safe = string.Concat((name ?? "tex").Select(c => char.IsLetterOrDigit(c) || c is '_' or '-' ? c : '_'));
            var file = System.IO.Path.Combine(folder, $"{safe}_{key.Split('#').Last()}_{copy.GetWidth()}x{copy.GetHeight()}");
            copy.SavePng(file + ".png");
            // The alpha channel alone as grey (plan 480: a decal is drawn by its alpha, and a picture composited over a colour hides what the channel holds).
            if (safe.Contains("decal", StringComparison.OrdinalIgnoreCase) || safe.Contains("dirt", StringComparison.OrdinalIgnoreCase) || safe.Contains("occlusion", StringComparison.OrdinalIgnoreCase))
            {
                var alpha = (Image)copy.Duplicate();
                for (var y = 0; y < alpha.GetHeight(); y++)
                    for (var x = 0; x < alpha.GetWidth(); x++)
                    {
                        var a = alpha.GetPixel(x, y).A;
                        alpha.SetPixel(x, y, new Color(a, a, a, 1f));
                    }
                alpha.SavePng(file + "-alpha.png");
                var rgb = (Image)copy.Duplicate();
                for (var y = 0; y < rgb.GetHeight(); y++)
                    for (var x = 0; x < rgb.GetWidth(); x++)
                    {
                        var c = rgb.GetPixel(x, y);
                        rgb.SetPixel(x, y, new Color(c.R, c.G, c.B, 1f));
                    }
                rgb.SavePng(file + "-rgb.png");
            }
        }
        catch (Exception)
        {
            // Diagnostic only.
        }
    }

    private static Image? ToImage(DecodedTexture decoded)
    {
        var w = decoded.Width;
        var h = decoded.Height;
        if (decoded.Format == DecodedFormat.RGBA32)
            return Image.CreateFromData(w, h, false, Image.Format.Rgba8, decoded.PixelData);

        Image.Format format;
        switch (decoded.SourceFormat)
        {
            case UnityTextureFormat.DXT1:
                format = Image.Format.Dxt1;
                break;
            case UnityTextureFormat.DXT5:
                format = Image.Format.Dxt5;
                break;
            case UnityTextureFormat.RGBA32:
                return Image.CreateFromData(w, h, false, Image.Format.Rgba8, Truncate(decoded.PixelData, w * h * 4));
            case UnityTextureFormat.RGB24:
                return Image.CreateFromData(w, h, false, Image.Format.Rgb8, Truncate(decoded.PixelData, w * h * 3));
            case UnityTextureFormat.BGRA32:
                {
                    var pixels = Truncate(decoded.PixelData, w * h * 4);
                    for (var i = 0; i + 3 < pixels.Length; i += 4)
                        (pixels[i], pixels[i + 2]) = (pixels[i + 2], pixels[i]);
                    return Image.CreateFromData(w, h, false, Image.Format.Rgba8, pixels);
                }
            default:
                return null;
        }

        // Block data: the full mip chain when the payload is exactly that size, else the base level alone.
        var withMips = BlockDataSize(w, h, true, format == Image.Format.Dxt1 ? 8 : 16);
        if (decoded.PixelData.Length == withMips)
            return Image.CreateFromData(w, h, true, format, decoded.PixelData);
        var baseSize = BlockDataSize(w, h, false, format == Image.Format.Dxt1 ? 8 : 16);
        return decoded.PixelData.Length >= baseSize
            ? Image.CreateFromData(w, h, false, format, Truncate(decoded.PixelData, baseSize))
            : null;
    }

    /// <summary>Bytes of a 4x4-block compressed image: one level, or the whole chain down to 1x1 (levels under 4 px still take a block).</summary>
    private static int BlockDataSize(int width, int height, bool mips, int blockBytes)
    {
        var total = 0;
        while (true)
        {
            total += Math.Max(1, (width + 3) / 4) * Math.Max(1, (height + 3) / 4) * blockBytes;
            if (!mips || (width == 1 && height == 1))
                return total;
            width = Math.Max(1, width / 2);
            height = Math.Max(1, height / 2);
        }
    }

    private static byte[] Truncate(byte[] data, int length)
    {
        if (data.Length == length)
            return data;
        var copy = new byte[length];
        Array.Copy(data, copy, Math.Min(length, data.Length));
        return copy;
    }
}
