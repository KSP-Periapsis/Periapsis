// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
#pragma warning disable CS8632
using System;
using System.Collections.Generic;
using UnityEngine;
using Periapsis.Data.Scene;
using Periapsis.Sim.Presentation;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Process-lifetime holder for staging icon atlas textures and category glyphs, loaded from
    /// the player's own install at runtime (plan 052 §B). Not a MonoBehaviour — static holder
    /// like <see cref="BodyTextureLoader"/> and <see cref="NavballAssets"/>.
    ///
    /// The stage atlas (<c>StageIconMapDefault</c>) is a 512×512 texture with 64 px cells, 8 per
    /// row. Cell rects are computed from the texture dimensions: cell (col, row) has origin
    /// (col·cellSize, height − (row+1)·cellSize) since Unity textures are bottom-up.
    ///
    /// Category glyphs are looked up in <c>sharedassets6.assets</c> only, never first-match-anywhere,
    /// because some glyph names also appear in other .assets files.
    /// </summary>
    public static class StageIconAtlas
    {
        private const string SharedAssets6 = "sharedassets6.assets";
        private const int AtlasCellsPerRow = 8;

        private static bool _attempted;
        private static bool _available;
        private static Texture2D _atlasTexture;
        private static Texture2D _backgroundTexture;
        private static Texture2D _borderTexture;
        private static Sprite _backgroundSprite;
        private static Sprite _borderSprite;
        private static int _cellSize;
        private static int _atlasWidth;
        private static int _atlasHeight;
        private static bool _warnedSize;

        private static readonly Dictionary<StageIconKind, Sprite> _iconSprites = new();
        private static readonly Dictionary<string, Sprite> _categoryGlyphs = new(StringComparer.Ordinal);

        // Cell indices per the plan's table (row-major from top-left).
        private static readonly Dictionary<StageIconKind, (int col, int row)> CellTable =
            new()
            {
                { StageIconKind.Unknown, (0, 0) },
                { StageIconKind.LiquidEngine, (1, 0) },
                { StageIconKind.SolidBooster, (2, 0) },
                { StageIconKind.DecouplerStack, (4, 0) },
                { StageIconKind.DecouplerRadial, (5, 0) },
                { StageIconKind.Parachute, (7, 0) },
            };

        // Category glyph names (lowercase, matching the texture names in sharedassets6).
        private static readonly string[] CategoryNames =
        {
            "pods", "fueltank", "engine", "cmdctrl", "structural", "coupling",
            "payload", "aerodynamics", "ground", "thermal", "electrical",
            "communication", "science", "cargo", "utility", "propulsion", "robotics",
        };

        /// <summary>True if the atlas and at least some glyphs loaded successfully.</summary>
        public static bool IsAvailable => _available;

        /// <summary>
        /// Load the atlas textures from the install. Idempotent — safe to call multiple times.
        /// </summary>
        public static void EnsureLoaded()
        {
            if (_attempted) return;

            // No catalogue yet is not a failure: leave _attempted unset so a later call retries
            // once the install has been scanned.
            var catalog = BodyTextureLoader.GetCatalog();
            if (catalog == null)
                return;
            _attempted = true;

            // Load the stage atlas
            var atlasEntry = catalog.FindFirstInFile("StageIconMapDefault", SharedAssets6);
            if (atlasEntry == null)
            {
                Debug.LogWarning("[Periapsis] StageIconAtlas: StageIconMapDefault not found in sharedassets6.");
                return;
            }

            _atlasTexture = BodyTextureLoader.TryLoadFromCatalog(atlasEntry);
            if (_atlasTexture == null)
            {
                Debug.LogWarning("[Periapsis] StageIconAtlas: failed to create atlas texture.");
                return;
            }

            _atlasWidth = _atlasTexture.width;
            _atlasHeight = _atlasTexture.height;
            _cellSize = _atlasWidth / AtlasCellsPerRow;

            if (_atlasWidth != 512 && !_warnedSize)
            {
                Debug.LogWarning($"[Periapsis] StageIconAtlas: atlas width is {_atlasWidth}, expected 512. Cell size = {_cellSize}.");
                _warnedSize = true;
            }

            // Load background and border
            _backgroundTexture = BodyTextureLoader.TryLoad("StagingIconBackground");
            _borderTexture = BodyTextureLoader.TryLoad("StagingIconBorder");
            _backgroundSprite = WholeTextureSprite(_backgroundTexture);
            _borderSprite = WholeTextureSprite(_borderTexture);

            // Slice icon sprites from the atlas
            foreach (var (kind, (col, row)) in CellTable)
            {
                var rect = CellRect(col, row);
                var sprite = Sprite.Create(_atlasTexture, rect, new Vector2(0.5f, 0.5f), 100f);
                _iconSprites[kind] = sprite;
            }

            // Load category glyphs from sharedassets6 only
            foreach (var catName in CategoryNames)
            {
                var entry = catalog.FindFirstInFile(catName, SharedAssets6);
                if (entry != null)
                {
                    var tex = BodyTextureLoader.TryLoadFromCatalog(entry);
                    if (tex != null)
                    {
                        _categoryGlyphs[catName] = Sprite.Create(tex,
                            new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
                    }
                }

                // Selected variant
                var selectedEntry = catalog.FindFirstInFile(catName + "_selected", SharedAssets6);
                if (selectedEntry != null)
                {
                    var tex = BodyTextureLoader.TryLoadFromCatalog(selectedEntry);
                    if (tex != null)
                    {
                        _categoryGlyphs[catName + "_selected"] = Sprite.Create(tex,
                            new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
                    }
                }
            }

            _available = true;
            Debug.Log($"[Periapsis] StageIconAtlas: loaded ({_iconSprites.Count} icons, {_categoryGlyphs.Count} glyphs).");
        }

        /// <summary>
        /// Forget the loaded atlas (textures are owned and destroyed by <see cref="BodyTextureLoader"/>);
        /// the next <see cref="EnsureLoaded"/> reloads from the current catalogue.
        /// </summary>
        public static void Reset()
        {
            _attempted = false;
            _available = false;
            _atlasTexture = null;
            _backgroundTexture = null;
            _borderTexture = null;
            _backgroundSprite = null;
            _borderSprite = null;
            _iconSprites.Clear();
            _categoryGlyphs.Clear();
        }

        /// <summary>
        /// Get the icon sprite for a stage icon kind. Returns null if not available.
        /// </summary>
        public static Sprite IconFor(StageIconKind kind)
        {
            _iconSprites.TryGetValue(kind, out var sprite);
            return sprite;
        }

        /// <summary>
        /// Get the category glyph sprite. <paramref name="selected"/> chooses the highlighted variant.
        /// Returns null if not available.
        /// </summary>
        public static Sprite CategoryGlyph(string category, bool selected)
        {
            var key = selected ? category + "_selected" : category;
            _categoryGlyphs.TryGetValue(key, out var sprite);
            // Fall back to unselected if selected not found
            if (sprite == null && selected)
                _categoryGlyphs.TryGetValue(category, out sprite);
            return sprite;
        }

        /// <summary>The background tile texture (rounded tile behind an icon).</summary>
        public static Texture2D Background => _backgroundTexture;

        /// <summary>The border frame texture (tintable white frame).</summary>
        public static Texture2D Border => _borderTexture;

        /// <summary>Sprite over the whole background texture, or null if it did not load.</summary>
        public static Sprite BackgroundSprite => _backgroundSprite;

        /// <summary>
        /// Sprite over the whole border texture, or null if it did not load. An <c>Image</c> must
        /// not be shown without it: a sprite-less Image draws a solid rectangle.
        /// </summary>
        public static Sprite BorderSprite => _borderSprite;

        private static Sprite WholeTextureSprite(Texture2D tex) =>
            tex == null
                ? null
                : Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);

        /// <summary>
        /// Compute the rect for a cell in the atlas. Textures are bottom-up in Unity, so
        /// row 0 is at the top of the image but the rect origin is at the bottom.
        /// </summary>
        private static Rect CellRect(int col, int row)
        {
            var x = col * _cellSize;
            var y = _atlasHeight - (row + 1) * _cellSize;
            return new Rect(x, y, _cellSize, _cellSize);
        }
    }
}
