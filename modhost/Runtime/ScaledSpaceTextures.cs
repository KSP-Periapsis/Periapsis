// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Periapsis.Data.Bundles;
using Periapsis.Data.Content;
using Periapsis.Data.Scene;
using UnityEngine;

namespace Periapsis.ModHost.Native;

/// <summary>
/// Plan 1798: a stock body's scaled-space colour map, read from the install's texture catalogue (the name <see cref="BodyTextureNames"/> gives the body's
/// diffuse map), as a stand-in texture with pixels. A mod reads a body's map through the scaled renderer of the body (SCANsat's visual map:
/// "GetVisualMapTexturesForBody returned a null material"); the stand-in body had none. The map is the largest mip no wider than
/// <see cref="MaxWidth"/> (the colour maps of the head are 2048 wide too), so a 8192 x 4096 map decodes a sixteenth of its blocks. The catalogue index is
/// built on a worker once; a body's map is decoded once and kept.
/// </summary>
public static class ScaledSpaceTextures
{
    /// <summary>The widest level decoded (the head's colour maps are 2048 wide).</summary>
    public const int MaxWidth = 2048;

    private static readonly object Gate = new();
    private static string? _directory;
    private static Task<BodyTextureCatalog?>? _catalog;
    // Plan 1811: keyed by the install's data folder too, so a null made for one install (a plugin copy that holds no textures) is not handed to another.
    private static readonly Dictionary<(string Directory, string Body), Texture2D?> Made = new();

    /// <summary>Starts the catalogue index for <paramref name="installRoot"/> on a worker (nothing when the install has no data folder).</summary>
    public static void Preload(string installRoot)
    {
        try
        {
            Catalog(installRoot);
        }
        catch (ArgumentException)
        {
            // An install root with no data folder: the bodies keep no scaled texture.
        }
    }

    /// <summary>Plan 2099: true when <see cref="For"/> would look for a colour map of that body in the install (the work is a decode of a large texture, not a lookup).</summary>
    public static bool Covers(string bodyName, string? installRoot) =>
        installRoot is not null && StockBodyConfigGenerator.BodyIdByName.TryGetValue(bodyName, out var id) && BodyTextureNames.TryGet(id, out _);

    /// <summary>The scaled-space colour map of a stock body (the first diffuse name the install has), or null (no name, no entry, or no pixels).</summary>
    public static Texture2D? For(string bodyName, string? installRoot)
    {
        if (installRoot is null || !StockBodyConfigGenerator.BodyIdByName.TryGetValue(bodyName, out var id) || !BodyTextureNames.TryGet(id, out var names))
            return null;
        var key = (InstallLayout.DataDirectory(installRoot), bodyName);
        lock (Gate)
        {
            if (Made.TryGetValue(key, out var known))
                return known;
        }
        Texture2D? made = null;
        try
        {
            var catalog = Catalog(installRoot).GetAwaiter().GetResult();
            foreach (var name in names.Diffuse)
            {
                var entry = catalog?.FindFirst(name);
                if (entry is null || catalog is null || Level(catalog, entry) is not { } level)
                    continue;
                var colours = new Color32[level.Width * level.Height];
                for (var i = 0; i < colours.Length; i++)
                    colours[i] = new Color32(level.Rgba[4 * i], level.Rgba[4 * i + 1], level.Rgba[4 * i + 2], level.Rgba[4 * i + 3]);
                made = new Texture2D(level.Width, level.Height, TextureFormat.RGBA32, false) { name = name };
                made.SetPixels32(colours);
                made.Apply();
                break;
            }
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.IO.IOException)
        {
            made = null; // an unreadable install file: the body keeps no scaled texture
        }
        lock (Gate)
            Made[key] = made;
        return made;
    }

    private readonly record struct Decoded(byte[] Rgba, int Width, int Height);

    /// <summary>
    /// The largest mip no wider than <see cref="MaxWidth"/> as RGBA32 rows in the stored order (the order a Unity texture holds them in), or the base
    /// level when the mip chain is not where its format says, or null when the format does not decode.
    /// </summary>
    private static Decoded? Level(BodyTextureCatalog catalog, TextureEntry entry)
    {
        var raw = catalog.ReadPixelBytes(entry);
        if (raw is null)
            return null;
        var format = entry.TextureFormat;
        var level = 0;
        var mips = Math.Max(1, entry.MipCount);
        while (level + 1 < mips && (entry.Width >> level) > MaxWidth)
            level++;
        var offset = 0L;
        for (var i = 0; i < level; i++)
            offset += LevelBytes(format, Math.Max(1, entry.Width >> i), Math.Max(1, entry.Height >> i));
        var width = Math.Max(1, entry.Width >> level);
        var height = Math.Max(1, entry.Height >> level);
        var size = LevelBytes(format, width, height);
        if (size < 0 || offset + size > raw.Length)
        {
            level = 0;
            width = entry.Width;
            height = entry.Height;
            offset = 0;
            size = raw.Length;
        }
        var slice = new byte[size];
        Array.Copy(raw, offset, slice, 0, size);
        byte[]? rgba = format == UnityTextureFormat.BC7
            ? BlockDecoders.DecodeBC7(slice, width, height)
            : BundleTextures.Pixels(slice, width, height, format);
        return rgba is null ? null : new Decoded(rgba, width, height);
    }

    /// <summary>The bytes one level of a Unity texture takes in its format, or -1 for a format this reader does not size.</summary>
    private static long LevelBytes(int format, int width, int height)
    {
        long blocksWide = (width + 3) / 4, blocksHigh = (height + 3) / 4;
        return format switch
        {
            1 => (long)width * height,            // Alpha8
            3 => 3L * width * height,             // RGB24
            4 or 5 or 14 => 4L * width * height,  // RGBA32, ARGB32, BGRA32
            10 => 8 * blocksWide * blocksHigh,    // DXT1
            12 or 25 => 16 * blocksWide * blocksHigh, // DXT5, BC7
            _ => -1,
        };
    }

    private static Task<BodyTextureCatalog?> Catalog(string installRoot)
    {
        var directory = InstallLayout.DataDirectory(installRoot);
        lock (Gate)
        {
            if (_catalog is null || !string.Equals(_directory, directory, StringComparison.OrdinalIgnoreCase))
            {
                _directory = directory;
                _catalog = Task.Run(() =>
                {
                    try
                    {
                        return BodyTextureCatalog.Build(directory);
                    }
                    catch (Exception)
                    {
                        return null;
                    }
                });
            }
            return _catalog;
        }
    }
}
