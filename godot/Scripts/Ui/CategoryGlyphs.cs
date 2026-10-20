// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using Godot;
using Periapsis.Data.Scene;
using Periapsis.Data.Texture;

namespace Periapsis.GodotHead.Ui;

/// <summary>
/// The category glyphs of the part catalogue's icon bar (plan 317): the install's own glyph textures (<c>pods</c>, <c>engine</c>, ... and their <c>_selected</c> variants in
/// <c>sharedassets6.assets</c>), read at run time through the texture catalogue the way the Unity head's <c>StageIconAtlas.CategoryGlyph</c> does. Nothing is copied out of the
/// install. A category whose glyph is missing or undecodable gets null: the bar shows the category's initial instead.
/// </summary>
public sealed class CategoryGlyphs
{
    private const string File = "sharedassets6.assets";
    private readonly Dictionary<string, ImageTexture?> _glyphs = new(StringComparer.Ordinal);
    private readonly BodyTextureCatalog? _catalog;
    private readonly Action<string> _log;

    public CategoryGlyphs(BodyTextureCatalog? catalog, Action<string> log)
    {
        _catalog = catalog;
        _log = log;
    }

    /// <summary>The glyph key of a catalogue category (the texture's name in the install).</summary>
    public static string KeyOf(string category) => category switch
    {
        "Pods" => "pods",
        "FuelTank" => "fueltank",
        "Engine" => "engine",
        "Control" => "cmdctrl",
        "Structural" => "structural",
        "Coupling" => "coupling",
        "Payload" => "payload",
        "Aero" => "aerodynamics",
        "Ground" => "ground",
        "Thermal" => "thermal",
        "Electrical" => "electrical",
        "Communication" => "communication",
        "Science" => "science",
        "Cargo" => "cargo",
        "Utility" => "utility",
        "Robotics" => "robotics",
        _ => category.ToLowerInvariant(),
    };

    /// <summary>The glyph of a category, or null when the install has none for it. The selected variant is the brighter artwork; it falls back to the plain one.</summary>
    public Texture2D? Get(string category, bool selected)
    {
        var key = KeyOf(category);
        return (selected ? Load(key + "_selected") : null) ?? Load(key);
    }

    private ImageTexture? Load(string name)
    {
        if (_glyphs.TryGetValue(name, out var cached))
            return cached;
        ImageTexture? texture = null;
        if (_catalog?.FindFirstInFile(name, File) is { } entry)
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
        _glyphs[name] = texture;
        return texture;
    }
}
