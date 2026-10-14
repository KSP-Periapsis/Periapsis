// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using UnityEngine;

namespace Periapsis.UnityIntegration.Ui
{
    /// <summary>
    /// Shared visual tokens for every player-facing uGUI surface.
    /// All values are our choice [H]; change in one place, every surface follows.
    /// </summary>
    public static partial class UiTheme
    {
        // ── Surfaces ──────────────────────────────────────────────

        // One look for every panel, window and dialog: dark, half-transparent, rounded
        // (UiKit.Round / CornerRadius), with a hairline edge (PanelEdge). [H] our choice.

        /// <summary>Default panel background: half-transparent, so the scene shows through.</summary>
        public static readonly Color PanelBg = new Color(0.07f, 0.08f, 0.10f, 0.60f);

        /// <summary>Panel background for modals and dialogs that sit over busy content.</summary>
        public static readonly Color PanelBgStrong = new Color(0.07f, 0.08f, 0.10f, 0.80f);

        /// <summary>Hairline edge around every panel.</summary>
        public static readonly Color PanelEdge = new Color(1f, 1f, 1f, 0.10f);

        /// <summary>Title-bar background: a lighter band on the panel.</summary>
        public static readonly Color TitleBar = new Color(1f, 1f, 1f, 0.07f);

        /// <summary>Thin divider / separator line.</summary>
        public static readonly Color Divider = new Color(1f, 1f, 1f, 0.12f);

        // ── Text ──────────────────────────────────────────────────

        /// <summary>Primary text colour.</summary>
        public static readonly Color Text = Color.white;

        /// <summary>Secondary / dimmed text.</summary>
        public static readonly Color TextDim = new Color(0.70f, 0.70f, 0.70f, 1f);

        /// <summary>Disabled / inactive text.</summary>
        public static readonly Color TextDisabled = new Color(0.45f, 0.45f, 0.45f, 1f);

        // ── Accents ───────────────────────────────────────────────

        /// <summary>General accent (highlights, links, selection).</summary>
        public static readonly Color Accent = new Color(0.55f, 0.85f, 1.00f, 1f);

        /// <summary>Toggled-on / active state (e.g. staging armed, assist on).</summary>
        public static readonly Color AccentOn = new Color(0.20f, 0.50f, 0.32f, 1f);

        /// <summary>Amber warning.</summary>
        public static readonly Color Warning = new Color(1.00f, 0.72f, 0.10f, 1f);

        /// <summary>Red danger / error.</summary>
        public static readonly Color Danger = new Color(1.00f, 0.25f, 0.20f, 1f);

        /// <summary>Green for resource bars and positive indicators.</summary>
        public static readonly Color Good = new Color(0.30f, 0.70f, 0.30f, 1f);

        // ── Buttons (absolute colours, used as the ColorBlock; the image itself is white) ──

        /// <summary>Button face, idle. [H] our choice.</summary>
        public static readonly Color ButtonIdle = new Color(0.26f, 0.27f, 0.29f, 1f);

        /// <summary>Button face, hovered — lighter than idle so hover reads on a dark panel.</summary>
        public static readonly Color ButtonHover = new Color(0.34f, 0.36f, 0.39f, 1f);

        /// <summary>Button face, pressed.</summary>
        public static readonly Color ButtonPressed = new Color(0.20f, 0.21f, 0.23f, 1f);

        /// <summary>Button face, disabled.</summary>
        public static readonly Color ButtonDisabled = new Color(0.18f, 0.18f, 0.18f, 0.6f);

        /// <summary>An unselected tab: a faint band, so the selected one (the page colour) stands out.</summary>
        public static readonly Color TabIdle = new Color(1f, 1f, 1f, 0.04f);

        /// <summary>Menu row, idle: no box, just the panel behind it.</summary>
        public static readonly Color MenuItemIdle = new Color(1f, 1f, 1f, 0f);

        /// <summary>Menu row, hovered. [H] our choice.</summary>
        public static readonly Color MenuItemHover = new Color(1f, 1f, 1f, 0.10f);

        /// <summary>Title-bar glyph buttons (pin, ×).</summary>
        public static readonly Color TitleButton = new Color(1f, 1f, 1f, 0.10f);

        /// <summary>Destructive button face (delete, overwrite, clear). [H] our choice.</summary>
        public static readonly Color DangerButton = new Color(0.55f, 0.18f, 0.16f, 1f);

        /// <summary>Destructive button face, hovered.</summary>
        public static readonly Color DangerButtonHover = new Color(0.70f, 0.24f, 0.20f, 1f);

        /// <summary>Text-input background (a step darker than a button). [H] our choice.</summary>
        public static readonly Color InputBg = new Color(0.08f, 0.08f, 0.09f, 1f);

        /// <summary>Text selection highlight in inputs. [H] our choice.</summary>
        public static readonly Color Selection = new Color(0.55f, 0.85f, 1.00f, 0.35f);

        /// <summary>Fill of bars and sliders that carry white text: deep enough for contrast. [H] our choice.</summary>
        public static readonly Color BarFill = new Color(0.16f, 0.42f, 0.62f, 1f);

        /// <summary>Fill-bar track.</summary>
        public static readonly Color BarTrack = new Color(0f, 0f, 0f, 0.4f);

        /// <summary>Full-screen click blocker behind modal windows.</summary>
        public static readonly Color Scrim = new Color(0f, 0f, 0f, 0.55f);

        // ── Type scale (canvas units at the 1920×1080 reference) ──
        // [H] our choice. Every canvas is 1920×1080 since 073a, so these are 1.5× the sizes the
        // 1280×720 flight canvases used (10–12 there is 15–18 here).

        /// <summary>Count badges on stage tiles — the one size below the reading scale.</summary>
        public const float FontTiny = 12f;

        /// <summary>Captions, footnotes, secondary info.</summary>
        public const float FontSmall = 16f;

        /// <summary>Body text, panel content, buttons.</summary>
        public const float FontBody = 19f;

        /// <summary>Window and panel titles.</summary>
        public const float FontTitle = 21f;

        /// <summary>Section headings, dialog titles.</summary>
        public const float FontHeading = 28f;

        /// <summary>Large display text (start menu title).</summary>
        public const float FontDisplay = 56f;

        /// <summary>Every allowed font size, smallest first (the audit checks against this).</summary>
        public static readonly float[] FontScale = { FontTiny, FontSmall, FontBody, FontTitle, FontHeading, FontDisplay };

        // ── Spacing (canvas units) ────────────────────────────────

        /// <summary>Base padding unit.</summary>
        public const float Pad = 8f;

        /// <summary>Double pad.</summary>
        public const float Pad2 = 16f;

        /// <summary>Triple pad.</summary>
        public const float Pad3 = 24f;

        /// <summary>Standard title-bar height.</summary>
        public const float TitleBarHeight = 38f;

        /// <summary>Standard button minimum height — compact, as in the part windows. [H] our choice.</summary>
        public const float ButtonHeight = 38f;

        /// <summary>Height of a flat menu row. [H] our choice.</summary>
        public const float MenuItemHeight = 40f;

        /// <summary>
        /// Scroll distance per mouse-wheel notch, and the floor for every scroll view in the game: Unity's
        /// default is roughly a tenth of a usable speed (owner). Views may scroll faster, never slower.
        /// [H] our choice.
        /// </summary>
        public const float ScrollStep = 300f;

        /// <summary>Fill-bar height.</summary>
        public const float BarHeight = 20f;

        /// <summary>Corner radius of the generated rounded sprite, in sprite pixels. [H] our choice.</summary>
        public const float CornerRadius = 12f;
    }
}
