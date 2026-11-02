// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using Godot;
using Periapsis.Data.Scene;

namespace Periapsis.GodotHead.Ui;

/// <summary>
/// The tech node icons (plan 407): the install's own <c>RDicon_...</c> textures (all 62 distinct names the tree file lists are found by name in the install's texture objects, none missing; the nine
/// loose PNG files under <c>PartList/SimpleIcons</c> are not read), read at run time through the texture catalogue the way <see cref="CategoryGlyphs"/> reads the editor's glyphs. Nothing is copied out of
/// the install. A node whose icon is missing or undecodable gets null (logged once) and the tree draws a plain tile.
/// </summary>
public sealed class TechIcons
{
    private readonly BodyTextureCatalog? _catalog;
    private readonly Action<string> _log;
    private readonly Dictionary<string, ImageTexture?> _icons = new(StringComparer.Ordinal);

    private readonly string? _gameData;

    public TechIcons(BodyTextureCatalog? catalog, string? gameDataRoot, Action<string> log)
    {
        _catalog = catalog;
        _gameData = gameDataRoot;
        _log = log;
    }

    /// <summary>Plan 1393: an icon value a mod gives as a GameData URL (<c>Mod/UI/name</c>, no extension), read from the texture file beside the mod's configs.</summary>
    private ImageTexture? FromGameDataUrl(string url)
    {
        if (_gameData is null || url.Contains(".."))
            return null;
        var relative = url.Replace('\\', '/').TrimStart('/');
        foreach (var extension in new[] { ".png", ".dds", ".jpg", ".tga" })
        {
            var path = System.IO.Path.Combine(_gameData, relative + extension);
            if (!System.IO.File.Exists(path))
                continue;
            var image = Image.LoadFromFile(path);
            if (image is null || image.IsEmpty())
                continue;
            if (image.IsCompressed())
                image.Decompress();
            return ImageTexture.CreateFromImage(image);
        }
        return null;
    }

    /// <summary>How many distinct icons were asked for and found.</summary>
    public int Found { get; private set; }

    /// <summary>How many distinct icons were asked for and not found.</summary>
    public int Missing { get; private set; }

    /// <summary>The icon named in a node's <c>icon</c> key, upright, or null when the install has no such texture.</summary>
    public Texture2D? Get(string name)
    {
        if (string.IsNullOrEmpty(name))
            return null;
        if (_icons.TryGetValue(name, out var cached))
            return cached;
        ImageTexture? texture = null;
        if (_catalog?.FindFirst(name) is { } entry)
        {
            var image = CatalogImages.Decode(_catalog, entry, name, _log);
            if (image is not null)
            {
                if (image.IsCompressed())
                    image.Decompress();
                image.FlipY();
                texture = ImageTexture.CreateFromImage(image);
            }
        }
        texture ??= FromGameDataUrl(name);
        if (texture is null)
        {
            Missing++;
            _log($"[Periapsis.Godot] tech icon '{name}' is neither a stock icon nor a texture under GameData");
        }
        else
            Found++;
        _icons[name] = texture;
        return texture;
    }
}
