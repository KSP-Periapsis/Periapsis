// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
#pragma warning disable CS8632
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Presentation;
using Periapsis.UnityIntegration.Ui;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Builds a row of icon tiles for one stage (plan 052 §A). Used by both <see cref="FlightHud"/>
    /// and <c>EditorStagingUI</c>. Each tile is: background + tinted icon + optional ×N badge +
    /// optional fuel bar + optional frame.
    ///
    /// The builder creates the tile GameObjects once and reuses them; per-frame updates only
    /// change colours and fill amounts.
    /// </summary>
    public class StageTileBuilder
    {
        // Palette (shared between FlightHud and EditorStagingUI)
        public static readonly Color NotFiredColour = new Color(0.45f, 0.45f, 0.45f);
        public static readonly Color BurningColour = new Color(1f, 0.55f, 0.1f);
        public static readonly Color FiredIdleColour = new Color(0.85f, 0.8f, 0.2f);
        public static readonly Color DryColour = new Color(0.8f, 0.4f, 0.4f);
        public static readonly Color NextStageColour = new Color(0f, 1f, 1f);
        public static readonly Color FrameDefaultColour = new Color(0.6f, 0.6f, 0.6f);
        public static readonly Color FrameNextColour = new Color(0f, 1f, 1f);

        public const float TileSize = 22f;
        public const float TileSpacing = 2f;
        public const float RowHeight = TileSize + 4f;

        private readonly List<TileViews> _tiles = new List<TileViews>();
        private readonly RectTransform _container;

        private struct TileViews
        {
            public RectTransform Root;
            public Image Background;
            public Image Icon;
            public TextMeshProUGUI Badge;
            public Image FuelBar;
            public Image Frame;
        }

        public StageTileBuilder(RectTransform container)
        {
            _container = container;
        }

        /// <summary>
        /// Ensure the tile list matches the icon groups. Reuses existing tiles; creates/destroys
        /// only on count change.
        /// </summary>
        public void SyncTileCount(int groupCount)
        {
            while (_tiles.Count > groupCount)
            {
                var last = _tiles[_tiles.Count - 1];
                Object.Destroy(last.Root.gameObject);
                _tiles.RemoveAt(_tiles.Count - 1);
            }

            while (_tiles.Count < groupCount)
            {
                _tiles.Add(CreateTile(_tiles.Count));
            }

            LayoutTiles();
        }

        /// <summary>
        /// Update one tile's visuals for the given icon group.
        /// </summary>
        public void UpdateTile(int index, StageIconGroup group, bool isNextStage, float fuelFraction)
        {
            if (index < 0 || index >= _tiles.Count)
                return;

            var views = _tiles[index];

            // Icon sprite from atlas
            var sprite = StageIconAtlas.IconFor(group.Kind);
            if (views.Icon != null)
            {
                views.Icon.sprite = sprite;
                views.Icon.color = TintFor(group.EngineState, group.ChuteState);
            }

            // Background
            if (views.Background != null)
                views.Background.color = new Color(0.15f, 0.15f, 0.15f, 0.85f);

            // Badge (×N for count > 1)
            if (views.Badge != null)
            {
                views.Badge.text = group.Count > 1 ? $"×{group.Count}" : "";
                views.Badge.gameObject.SetActive(group.Count > 1);
            }

            // Fuel bar (only for engine groups with fuel)
            bool showFuel = group.Kind == StageIconKind.LiquidEngine || group.Kind == StageIconKind.SolidBooster;
            if (views.FuelBar != null)
            {
                views.FuelBar.gameObject.SetActive(showFuel);
                if (showFuel)
                    SetHorizontalFill(views.FuelBar, fuelFraction);
            }

            // Frame
            if (views.Frame != null)
            {
                views.Frame.color = isNextStage ? FrameNextColour : FrameDefaultColour;
            }
        }

        /// <summary>
        /// Show a left-to-right fill by stretching the image's right anchor to the fraction. The
        /// image must be anchored from x = 0 with zero horizontal offsets. Used instead of
        /// <c>Image.Type.Filled</c>, which needs a sprite: on a sprite-less Image Unity ignores
        /// <c>fillAmount</c> and draws it full, so every fuel bar here stayed at 100 %.
        /// </summary>
        public static void SetHorizontalFill(Image image, float fraction)
        {
            var rt = image.rectTransform;
            rt.anchorMax = new Vector2(Mathf.Clamp01(fraction), rt.anchorMax.y);
        }

        private static Color TintFor(EngineIconState engineState, ChuteIconState chuteState)
        {
            // Engine state drives tint for engine/booster icons
            switch (engineState)
            {
                case EngineIconState.Burning: return BurningColour;
                case EngineIconState.FiredIdle: return FiredIdleColour;
                case EngineIconState.Dry: return DryColour;
                case EngineIconState.NotFired:
                default:
                    // Chute state drives tint for parachute icons
                    if (chuteState == ChuteIconState.Armed)
                        return FiredIdleColour;
                    if (chuteState == ChuteIconState.Open)
                        return Color.green;
                    if (chuteState == ChuteIconState.Cut)
                        return DryColour;
                    return NotFiredColour;
            }
        }

        private TileViews CreateTile(int index)
        {
            var root = new GameObject("Tile" + index);
            root.transform.SetParent(_container, false);
            var rootRect = root.AddComponent<RectTransform>();
            // Left-anchored: LayoutTiles offsets from the container's left edge. With Unity's
            // default centre anchor the first tile sat mid-container, ~110 px in from the left.
            rootRect.anchorMin = new Vector2(0f, 0.5f);
            rootRect.anchorMax = new Vector2(0f, 0.5f);
            rootRect.pivot = new Vector2(0f, 0.5f);
            rootRect.sizeDelta = new Vector2(TileSize, TileSize);

            // Background: the install's rounded tile when loaded, else a flat square.
            var bg = root.AddComponent<Image>();
            bg.sprite = StageIconAtlas.BackgroundSprite;
            bg.color = new Color(0.15f, 0.15f, 0.15f, 0.85f);
            bg.raycastTarget = false;

            // Icon
            var iconGo = new GameObject("Icon");
            iconGo.transform.SetParent(root.transform, false);
            var iconRect = iconGo.AddComponent<RectTransform>();
            iconRect.anchorMin = Vector2.zero;
            iconRect.anchorMax = Vector2.one;
            iconRect.offsetMin = new Vector2(2, 2);
            iconRect.offsetMax = new Vector2(-2, -2);
            var icon = iconGo.AddComponent<Image>();
            icon.color = NotFiredColour;
            icon.raycastTarget = false;

            // Badge (×N, top-right corner)
            var badgeGo = new GameObject("Badge");
            badgeGo.transform.SetParent(root.transform, false);
            var badgeRect = badgeGo.AddComponent<RectTransform>();
            badgeRect.anchorMin = new Vector2(0.5f, 0.5f);
            badgeRect.anchorMax = new Vector2(1f, 1f);
            badgeRect.offsetMin = Vector2.zero;
            badgeRect.offsetMax = Vector2.zero;
            var badge = badgeGo.AddComponent<TextMeshProUGUI>();
            badge.font = TMP_Settings.defaultFontAsset;
            badge.fontSize = UiTheme.FontTiny;
            badge.color = UiTheme.Text;
            badge.alignment = TextAlignmentOptions.BottomRight;
            badge.raycastTarget = false;
            badgeGo.SetActive(false);

            // Fuel bar (bottom strip)
            var fuelGo = new GameObject("Fuel");
            fuelGo.transform.SetParent(root.transform, false);
            var fuelRect = fuelGo.AddComponent<RectTransform>();
            fuelRect.anchorMin = new Vector2(0f, 0f);
            fuelRect.anchorMax = new Vector2(1f, 0f);
            fuelRect.pivot = new Vector2(0.5f, 0f);
            fuelRect.anchoredPosition = Vector2.zero;
            fuelRect.sizeDelta = new Vector2(0f, 2f);
            var fuelBar = fuelGo.AddComponent<Image>();
            fuelBar.color = new Color(0.2f, 0.8f, 0.2f);
            fuelBar.raycastTarget = false;

            // Frame (border around the tile)
            var frameGo = new GameObject("Frame");
            frameGo.transform.SetParent(root.transform, false);
            var frameRect = frameGo.AddComponent<RectTransform>();
            frameRect.anchorMin = Vector2.zero;
            frameRect.anchorMax = Vector2.one;
            frameRect.offsetMin = Vector2.zero;
            frameRect.offsetMax = Vector2.zero;
            // The frame covers the whole tile, so it must carry the border sprite: without one an
            // Image draws a solid rectangle, which hid every icon behind a grey box. No border
            // texture → no frame at all.
            var frame = frameGo.AddComponent<Image>();
            frame.sprite = StageIconAtlas.BorderSprite;
            frame.enabled = frame.sprite != null;
            frame.color = FrameDefaultColour;
            frame.raycastTarget = false;

            return new TileViews
            {
                Root = rootRect,
                Background = bg,
                Icon = icon,
                Badge = badge,
                FuelBar = fuelBar,
                Frame = frame,
            };
        }

        private void LayoutTiles()
        {
            for (int i = 0; i < _tiles.Count; i++)
            {
                var rect = _tiles[i].Root;
                rect.anchoredPosition = new Vector2(i * (TileSize + TileSpacing), 0f);
            }
        }
    }
}
