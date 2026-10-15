// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using Godot;
using Periapsis.Data.Scene;

namespace Periapsis.GodotHead;

/// <summary>
/// Turns an entry of the install's texture catalogue (<see cref="BodyTextureCatalog"/>, the Unity asset files) into a Godot
/// <see cref="Image"/>. Moved out of <see cref="BodyNodes"/> in plan 267 so the UI's stage icon atlas reads the catalogue the same way.
/// The rows are in the order the asset stores them (Unity's, bottom row first); the caller flips if it needs the picture upright.
/// </summary>
public static class CatalogImages
{
    /// <summary>Unity <c>TextureFormat</c> values with a Godot mapping: 4 = RGBA32, 10 = DXT1, 12 = DXT5, 25 = BC7.</summary>
    private static bool HasMapping(int format) => format is 4 or 10 or 12 or 25;

    /// <summary>The image of <paramref name="entry"/>, or null (logged) when its format has no mapping or it does not decode.</summary>
    public static Image? Decode(BodyTextureCatalog catalog, TextureEntry entry, string name, Action<string> log)
    {
        // Only formats with a Godot mapping are decoded: decoding the others in software stalled the boot for minutes, so they are
        // skipped before the decode.
        if (!HasMapping(entry.TextureFormat))
        {
            log($"[Periapsis.Godot] body texture '{name}' format {entry.TextureFormat} has no Godot mapping; grey fallback");
            return null;
        }
        // BC7 goes to the GPU as block data. ReadDecoded would decode it in managed code (about a minute per texture in a
        // Debug build), and Godot's BPTC format takes the blocks as they are.
        if (entry.TextureFormat == 25)
        {
            var blocks = catalog.ReadPixelBytes(entry);
            if (blocks is null)
            {
                log($"[Periapsis.Godot] body texture '{name}' has no pixel data; grey fallback");
                return null;
            }
            return Image.CreateFromData(entry.Width, entry.Height, entry.MipCount > 1, Image.Format.BptcRgba, blocks);
        }

        var decoded = catalog.ReadDecoded(entry);
        if (decoded is null)
        {
            log($"[Periapsis.Godot] body texture '{name}' did not decode");
            return null;
        }

        Image? image = null;
        if (entry.TextureFormat == 4 && decoded.Format == DecodedFormat.RawBlockData)
        {
            // Uncompressed RGBA32 comes through as raw bytes, possibly followed by a mip chain: the base level is the first width x height x 4.
            var baseSize = decoded.Width * decoded.Height * 4;
            if (decoded.PixelData.Length >= baseSize)
            {
                var baseLevel = new byte[baseSize];
                Array.Copy(decoded.PixelData, baseLevel, baseSize);
                image = Image.CreateFromData(decoded.Width, decoded.Height, false, Image.Format.Rgba8, baseLevel);
            }
        }
        else if (decoded.Format == DecodedFormat.RGBA32)
            image = Image.CreateFromData(decoded.Width, decoded.Height, false, Image.Format.Rgba8, decoded.PixelData);
        else if (entry.TextureFormat == 10) // Unity TextureFormat.DXT1
            image = Image.CreateFromData(decoded.Width, decoded.Height, decoded.MipCount > 1, Image.Format.Dxt1, decoded.PixelData);
        else if (entry.TextureFormat == 12) // Unity TextureFormat.DXT5
            image = Image.CreateFromData(decoded.Width, decoded.Height, decoded.MipCount > 1, Image.Format.Dxt5, decoded.PixelData);

        if (image is null)
            log($"[Periapsis.Godot] body texture '{name}' format {entry.TextureFormat} has no Godot mapping; grey fallback");
        return image;
    }
}
