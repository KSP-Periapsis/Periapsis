// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Text;

namespace Periapsis.ModHost.Native;

/// <summary>
/// Plan 2035: a DDS texture file (DXT1 or DXT5, the base level only) read as RGBA. Mods ship their button pictures as DDS (Wildblue's
/// Kerbal Actuators' VTOL button); the GameDatabase texture of such a file had no pixels, so the rail drew an empty button.
/// The block decoding is the bundle reader's (<see cref="Periapsis.Data.Bundles.BundleTextures"/>); DDS rows are stored top first.
/// </summary>
internal static class DdsTextureFile
{
    /// <summary>The header size of a DDS file (the magic and the 124-byte header); the block data starts after it.</summary>
    private const int HeaderBytes = 128;

    /// <summary>Width, height and rows bottom first (the stand-in texture's order), or null for a file that is not a DXT1 or DXT5 DDS.</summary>
    public static (int Width, int Height, byte[] Rgba)? Decode(byte[] d)
    {
        if (d.Length < HeaderBytes || d[0] != (byte)'D' || d[1] != (byte)'D' || d[2] != (byte)'S' || d[3] != (byte)' ')
            return null;
        var height = BitConverter.ToInt32(d, 12);
        var width = BitConverter.ToInt32(d, 16);
        var fourCc = Encoding.ASCII.GetString(d, 84, 4);
        var format = fourCc switch
        {
            "DXT1" => 10, // TextureFormat.DXT1
            "DXT5" => 12, // TextureFormat.DXT5
            _ => -1,
        };
        if (format < 0 || width <= 0 || height <= 0)
            return null;
        try
        {
            var rgba = Periapsis.Data.Bundles.BundleTextures.Pixels(d[HeaderBytes..], width, height, format);
            if (rgba is null)
                return null;
            var stride = width * 4;
            var flipped = new byte[rgba.Length];
            for (var y = 0; y < height; y++)
                Buffer.BlockCopy(rgba, y * stride, flipped, (height - 1 - y) * stride, stride);
            return (width, height, flipped);
        }
        catch (Exception e) when (e is ArgumentException or IndexOutOfRangeException)
        {
            return null; // a file cut short of its blocks
        }
    }
}
