// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.IO;
using Godot;
using Periapsis.Data.Texture;

namespace Periapsis.GodotHead;

/// <summary>
/// Model textures through Godot's runtime image loaders: DDS, PNG, TGA (engine loaders) and MBM (a 20-byte header over raw
/// RGBA32 rows, as the Unity head reads it). One <see cref="ImageTexture"/> per resolved file. A reference that does not
/// resolve, or a file that does not decode, is logged once and gives an untextured fallback.
/// </summary>
public sealed class TextureCache
{
    private readonly Dictionary<string, ImageTexture?> _byPath = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _warned = new(StringComparer.Ordinal);
    private readonly Action<string> _log;

    public TextureCache(Action<string> log) => _log = log;

    /// <summary>Resolves <paramref name="reference"/> beside <paramref name="directory"/> (TextureResolver rules), then loads it.</summary>
    public ImageTexture? Get(string directory, string reference)
    {
        var resolved = TextureResolver.Resolve(directory, reference);
        if (!resolved.Success || resolved.ResolvedPath is null)
        {
            WarnOnce("unresolved|" + directory + "|" + reference, $"texture '{reference}' not found beside '{directory}'; untextured");
            return null;
        }
        return Load(resolved.ResolvedPath);
    }

    /// <summary>Loads one texture file. Cached per path; a failure is cached as null and logged once.</summary>
    public ImageTexture? Load(string path)
    {
        if (_byPath.TryGetValue(path, out var cached))
            return cached;

        ImageTexture? texture = null;
        try
        {
            var image = Decode(path);
            if (image is null)
                WarnOnce("undecoded|" + path, $"texture '{Path.GetFileName(path)}' has no runtime loader here; untextured");
            else
                texture = ImageTexture.CreateFromImage(image);
        }
        catch (Exception ex)
        {
            WarnOnce("error|" + path, $"texture '{Path.GetFileName(path)}' failed to load ({ex.GetType().Name}: {ex.Message}); untextured");
        }

        _byPath[path] = texture;
        return texture;
    }

    private static Image? Decode(string path)
    {
        var ext = Path.GetExtension(path).ToLowerInvariant();
        switch (ext)
        {
            case ".png":
                return LoadWith(path, (image, bytes) => image.LoadPngFromBuffer(bytes));
            case ".dds":
                return LoadWith(path, (image, bytes) => image.LoadDdsFromBuffer(bytes));
            case ".tga":
                return LoadWith(path, (image, bytes) => image.LoadTgaFromBuffer(bytes));
            case ".mbm":
                return DecodeMbm(File.ReadAllBytes(path));
            default:
                return null;
        }
    }

    /// <summary>Runs one of Godot's instance-style buffer loaders on a fresh <see cref="Image"/>; null unless it returns OK.</summary>
    private static Image? LoadWith(string path, Func<Image, byte[], Error> load)
    {
        var image = new Image();
        var error = load(image, File.ReadAllBytes(path));
        return error == Error.Ok ? image : null;
    }

    /// <summary>
    /// MBM: length-prefixed "KSP" magic (03 'K' 'S' 'P'), then int32 width, height, format and bpp (20 bytes), then width·height·4
    /// bytes of RGBA32, rows top to bottom. Same checks as the Unity <c>TextureLoader.LoadMBM</c>.
    /// </summary>
    private static Image? DecodeMbm(byte[] bytes)
    {
        if (bytes.Length < 20 || bytes[0] != 0x03 || bytes[1] != (byte)'K' || bytes[2] != (byte)'S' || bytes[3] != (byte)'P')
            return null;
        var width = BitConverter.ToInt32(bytes, 4);
        var height = BitConverter.ToInt32(bytes, 8);
        var bpp = BitConverter.ToInt32(bytes, 16);
        if (width <= 0 || height <= 0 || bpp != 32)
            return null;
        var size = checked(width * height * 4);
        if (bytes.Length < 20 + size)
            return null;
        var pixels = new byte[size];
        Array.Copy(bytes, 20, pixels, 0, size);
        return Image.CreateFromData(width, height, false, Image.Format.Rgba8, pixels);
    }

    private void WarnOnce(string key, string message)
    {
        if (_warned.Add(key))
            _log("[Periapsis.Godot] " + message);
    }
}
