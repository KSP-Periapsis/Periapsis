// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.IO;
using Godot;

namespace Periapsis.GodotHead.Ui;

/// <summary>
/// The logos of the agencies that issue contracts (plan 426): the install's <c>Squad/Agencies</c> pictures (<c>logoURL</c> of <c>Agents.cfg</c>, a path under <c>GameData</c> without the extension), read at run time
/// from the install through <see cref="FlagLibrary.GameDataDirectory"/> and never copied. A logo that cannot be read is logged once and shown as nothing.
/// </summary>
public static class AgencyLogos
{
    private static readonly string[] Extensions = { ".dds", ".png", ".tga", ".jpg" };

    private static readonly Dictionary<string, ImageTexture?> Cache = new(StringComparer.OrdinalIgnoreCase);

    private static string? _cachedFor;

    /// <summary>How many logos have been read so far (for the harness).</summary>
    public static int Loaded { get; private set; }

    /// <summary>The picture of the agency whose <c>logoURL</c> is <paramref name="url"/>, or null when there is none or it cannot be read.</summary>
    public static ImageTexture? Texture(string? url)
    {
        if (string.IsNullOrWhiteSpace(url) || FlagLibrary.GameDataDirectory is not { } gameData)
            return null;
        if (!string.Equals(_cachedFor, gameData, StringComparison.OrdinalIgnoreCase))
        {
            Cache.Clear();
            _cachedFor = gameData;
        }
        var key = url.Trim();
        if (Cache.TryGetValue(key, out var cached))
            return cached;
        ImageTexture? texture = null;
        foreach (var extension in Extensions)
        {
            var path = Path.Combine(gameData, key.Replace('/', Path.DirectorySeparatorChar) + extension);
            if (!File.Exists(path))
                continue;
            try
            {
                // A DDS goes through the buffer loader (the one the part textures use); the file loader does not take every extension.
                Image? image;
                if (extension == ".dds")
                {
                    image = new Image();
                    if (image.LoadDdsFromBuffer(File.ReadAllBytes(path)) != Error.Ok)
                        image = null;
                    else
                    {
                        // Plan 480: the install's DDS files hold the bottom row first (Unity's order, see TextureCache); a UI picture is top first, so it is flipped (a compressed image cannot be, so it is decompressed first,
                        // as the tech icons are). Left alone every agency logo drew upside down.
                        if (image.IsCompressed())
                            image.Decompress();
                        image.FlipY();
                    }
                }
                else
                {
                    image = Image.LoadFromFile(path);
                }
                if (image is not null && image.GetWidth() > 0)
                {
                    texture = ImageTexture.CreateFromImage(image);
                    Loaded++;
                    // Diagnostic: PERIAPSIS_AGENCY_LOGO_DUMP=<folder> writes each loaded logo as the window draws it (the owner checks the orientation).
                    if (System.Environment.GetEnvironmentVariable("PERIAPSIS_AGENCY_LOGO_DUMP") is { Length: > 0 } dump)
                    {
                        Directory.CreateDirectory(dump);
                        var copy = (Image)image.Duplicate();
                        if (copy.IsCompressed())
                            copy.Decompress();
                        copy.SavePng(Path.Combine(dump, Path.GetFileName(key) + ".png"));
                    }
                }
                else
                {
                    GD.PushWarning($"[Periapsis.Godot] agency logo '{key}' ({Path.GetFileName(path)}) did not decode");
                }
            }
            catch (Exception ex)
            {
                GD.PushWarning($"[Periapsis.Godot] agency logo '{key}' failed to load ({ex.Message})");
            }
            break;
        }
        Cache[key] = texture;
        return texture;
    }
}
