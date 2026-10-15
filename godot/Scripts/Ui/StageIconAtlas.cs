// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using Godot;
using Periapsis.Data.Scene;
using Periapsis.Data.Texture;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead.Ui;

/// <summary>
/// The install's stage icon atlas (<c>StageIconMapDefault</c> in <c>sharedassets6.assets</c>), read at run time through the texture catalogue
/// the way the Unity <c>StageIconAtlas</c> does (plan 267) and cut into one <see cref="AtlasTexture"/> per <see cref="StageIconKind"/> by the shared
/// cell table <see cref="StageIconCells"/>. Nothing is copied out of the install. The asset stores its rows bottom first, so the picture is
/// flipped once after loading; cell rows then count from the top.
/// </summary>
public sealed class StageIconAtlas
{
    private readonly Dictionary<StageIconKind, AtlasTexture> _icons = new();

    /// <summary>The whole atlas picture, upright, or null when it did not load (logged). The harness saves it to look at.</summary>
    public Image? Picture { get; }

    /// <summary>Loads the atlas from <paramref name="catalog"/>.</summary>
    public StageIconAtlas(BodyTextureCatalog? catalog, Action<string> log)
    {
        var entry = catalog?.FindFirstInFile(StageIconCells.AtlasName, StageIconCells.AtlasFile);
        if (catalog is null || entry is null)
        {
            log($"[Periapsis.Godot] stage icon atlas '{StageIconCells.AtlasName}' not found in {StageIconCells.AtlasFile}");
            return;
        }
        var image = CatalogImages.Decode(catalog, entry, StageIconCells.AtlasName, log);
        if (image is null)
            return;
        if (image.IsCompressed())
            image.Decompress();
        image.FlipY();
        Picture = image;
        var texture = ImageTexture.CreateFromImage(image);
        var cell = StageIconCells.CellSize(image.GetWidth());
        foreach (StageIconKind kind in Enum.GetValues<StageIconKind>())
        {
            if (!StageIconCells.TryGetCell((int)kind, out var column, out var row))
                continue;
            _icons[kind] = new AtlasTexture { Atlas = texture, Region = new Rect2(column * cell, row * cell, cell, cell) };
        }
        log($"[Periapsis.Godot] stage icon atlas: {image.GetWidth()}x{image.GetHeight()}, {_icons.Count} icons");
    }

    /// <summary>The icon of a kind, or null when the atlas did not load.</summary>
    public Texture2D? IconFor(StageIconKind kind) => _icons.TryGetValue(kind, out var icon) ? icon : null;
}
