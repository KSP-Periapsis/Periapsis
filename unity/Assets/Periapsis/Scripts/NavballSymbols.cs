// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
// csc warnings: CS8632 — Unity does not enable nullable ref types by default.
#pragma warning disable CS8632
using UnityEngine;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// The navball's direction symbols, drawn procedurally — never an install icon
    /// (docs/10-presentation-layer.md section 4).
    /// <para>
    /// Extracted from <see cref="Navball"/> (plan 023f follow-up) so the hold-mode selector buttons in
    /// <see cref="FlightHud"/> can show the same glyph the ball shows. Two copies of this drawing code
    /// would be two chances for a button to disagree with the marker it selects, which is exactly the
    /// sort of quiet divergence this project keeps paying for.
    /// </para>
    /// <para>
    /// Textures are built once and cached: six small RGBA textures shared by both the world-space
    /// marker quads and the UI buttons.
    /// </para>
    /// </summary>
    public static class NavballSymbols
    {
        public enum Symbol
        {
            Prograde,
            Retrograde,
            Normal,
            AntiNormal,
            RadialOut,
            RadialIn,
            Target,
            AntiTarget,
            Manoeuvre,
        }

        // 023a's marker tints, kept so shape and brightness reinforce each other.
        public static readonly Color PrograteTint = new Color(0.2f, 1f, 0.2f);
        public static readonly Color RetrogradeTint = new Color(0.6f, 1f, 0.6f);
        public static readonly Color NormalTint = new Color(0.35f, 0.6f, 1f);
        public static readonly Color AntiNormalTint = new Color(0.35f, 0.6f, 1f);
        public static readonly Color RadialOutTint = new Color(1f, 0.3f, 1f);
        public static readonly Color RadialInTint = new Color(1f, 0.3f, 1f);
        public static readonly Color TargetTint = new Color(1f, 0.85f, 0.2f);
        public static readonly Color AntiTargetTint = new Color(0.1f, 0.25f, 0.7f); // dark blue, matches manoeuvre
        public static readonly Color ManoeuvreTint = new Color(0.1f, 0.25f, 0.7f); // dark blue

        private const int TexSize = 96;
        private const float Radius = 34f;

        /// <summary>
        /// Stroke width for outlined glyphs, in texture pixels.
        /// <para>
        /// Raised from 5 to 11 on player feedback: at the size these are drawn on the ball a thin
        /// outline read as no symbol at all ("radial out does not seem to have a symbol… needs
        /// thicker lines"). A glyph that cannot be seen is worse than a missing one, because the
        /// player concludes the mode is broken.
        /// </para>
        /// </summary>
        private const float Stroke = 11f;

        private static readonly Texture2D[] _cache = new Texture2D[9];

        /// <summary>The glyph for one direction, tinted and cached.</summary>
        public static Texture2D Get(Symbol symbol)
        {
            var i = (int)symbol;
            if (_cache[i] != null)
                return _cache[i];

            _cache[i] = Build(symbol);
            return _cache[i];
        }

        /// <summary>Human-readable name, used for the selector buttons' hover text.</summary>
        public static string NameOf(Symbol symbol)
        {
            switch (symbol)
            {
                case Symbol.Prograde: return "hold prograde";
                case Symbol.Retrograde: return "hold retrograde";
                case Symbol.Normal: return "hold normal";
                case Symbol.AntiNormal: return "hold anti-normal";
                case Symbol.RadialOut: return "hold radial out";
                case Symbol.RadialIn: return "hold radial in";
                case Symbol.Target: return "hold target";
                case Symbol.AntiTarget: return "hold anti-target";
                case Symbol.Manoeuvre: return "manoeuvre";
                default: return "hold";
            }
        }

        private static Texture2D Build(Symbol symbol)
        {
            var tint = TintOf(symbol);
            var tex = new Texture2D(TexSize, TexSize, TextureFormat.RGBA32, false);
            tex.filterMode = FilterMode.Bilinear;
            tex.wrapMode = TextureWrapMode.Clamp;

            var pixels = new Color32[TexSize * TexSize];
            var centre = (TexSize - 1) * 0.5f;
            var half = Stroke * 0.5f;

            for (var y = 0; y < TexSize; y++)
            {
                for (var x = 0; x < TexSize; x++)
                {
                    var dx = x - centre;
                    var dy = y - centre;
                    pixels[y * TexSize + x] = Tinted(tint, Coverage(symbol, dx, dy, half));
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply();
            return tex;
        }

        private static Color TintOf(Symbol symbol)
        {
            switch (symbol)
            {
                case Symbol.Prograde: return PrograteTint;
                case Symbol.Retrograde: return RetrogradeTint;
                case Symbol.Normal: return NormalTint;
                case Symbol.AntiNormal: return AntiNormalTint;
                case Symbol.RadialOut: return RadialOutTint;
                case Symbol.RadialIn: return RadialInTint;
                case Symbol.Target: return TargetTint;
                case Symbol.AntiTarget: return AntiTargetTint;
                case Symbol.Manoeuvre: return ManoeuvreTint;
                default: return Color.white;
            }
        }

        /// <summary>
        /// Ink coverage at one pixel, in [0, 1]. Every glyph is expressed as a distance to its own
        /// boundary so one clamp anti-aliases all of them.
        /// <para>
        /// <b>Solid versus outline is the pair distinction, on player feedback.</b> Normal and
        /// anti-normal were both solid triangles differing only in which way they pointed, and were
        /// "hard to see the difference" — apex direction is a weak cue at glyph size. Each pair is now
        /// one solid glyph and one hollow one, which reads instantly even when small: solid means the
        /// positive direction (normal, radial out), hollow its opposite.
        /// </para>
        /// </summary>
        private static float Coverage(Symbol symbol, float dx, float dy, float half)
        {
            switch (symbol)
            {
                case Symbol.Prograde:
                {
                    // Ring.
                    var d = Mathf.Sqrt(dx * dx + dy * dy);
                    return Mathf.Clamp01(half - Mathf.Abs(d - Radius) + 0.5f);
                }

                case Symbol.Retrograde:
                {
                    // Diagonal cross, clipped to the glyph's span.
                    if (Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dy)) > Radius)
                        return 0f;
                    var d1 = Mathf.Abs(dy - dx) * 0.70710678f;
                    var d2 = Mathf.Abs(dy + dx) * 0.70710678f;
                    return Mathf.Clamp01(half - Mathf.Min(d1, d2) + 0.5f);
                }

                case Symbol.Normal:
                    return TriangleSolid(dx, dy);

                case Symbol.AntiNormal:
                    return TriangleOutline(dx, -dy, half);

                case Symbol.RadialOut:
                {
                    // Solid diamond: Manhattan distance is a square rotated 45 degrees.
                    var d = Mathf.Abs(dx) + Mathf.Abs(dy);
                    return Mathf.Clamp01(Radius - d + 0.5f);
                }

                case Symbol.RadialIn:
                {
                    var d = Mathf.Abs(dx) + Mathf.Abs(dy);
                    return Mathf.Clamp01(half - Mathf.Abs(d - Radius) + 0.5f);
                }

                case Symbol.Target:
                {
                    var d = Mathf.Sqrt(dx * dx + dy * dy);
                    return Mathf.Clamp01(Radius * 0.55f - d + 0.5f);
                }

                case Symbol.AntiTarget:
                {
                    // Same diagonal cross as retrograde, in target colour.
                    if (Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dy)) > Radius)
                        return 0f;
                    var d1 = Mathf.Abs(dy - dx) * 0.70710678f;
                    var d2 = Mathf.Abs(dy + dx) * 0.70710678f;
                    return Mathf.Clamp01(half - Mathf.Min(d1, d2) + 0.5f);
                }

                case Symbol.Manoeuvre:
                {
                    // Hollow circle (ring), large.
                    var d = Mathf.Sqrt(dx * dx + dy * dy);
                    var outer = Mathf.Clamp01(Radius * 1.3f - d + 0.5f);
                    var inner = Mathf.Clamp01(Radius * 1.3f - Stroke - d + 0.5f);
                    return Mathf.Clamp01(outer - inner);
                }

                default:
                    return 0f;
            }
        }

        /// <summary>Solid triangle, apex toward +Y. Negate dy for apex-down.</summary>
        private static float TriangleSolid(float dx, float dy)
        {
            if (dy > Radius || dy < -Radius)
                return 0f;
            var halfWidth = Radius * ((Radius - dy) / (2f * Radius));
            return Mathf.Clamp01(halfWidth - Mathf.Abs(dx) + 0.5f);
        }

        /// <summary>
        /// Hollow triangle: the solid form minus an inset copy of itself, which keeps the outline an
        /// even width without needing per-edge line maths.
        /// </summary>
        private static float TriangleOutline(float dx, float dy, float half)
        {
            var outer = TriangleSolid(dx, dy);
            if (outer <= 0f)
                return 0f;

            // Inset by the stroke: shrink about the centroid, which sits a third of the way up.
            var scale = (Radius - 2f * half) / Radius;
            if (scale <= 0f)
                return outer;

            var centroidY = -Radius / 3f;
            var inner = TriangleSolid(dx / scale, (dy - centroidY) / scale + centroidY);
            return Mathf.Clamp01(outer - inner);
        }

        private static Color32 Tinted(Color tint, float coverage)
        {
            return new Color32(
                (byte)(Mathf.Clamp01(tint.r) * 255f),
                (byte)(Mathf.Clamp01(tint.g) * 255f),
                (byte)(Mathf.Clamp01(tint.b) * 255f),
                (byte)(Mathf.Clamp01(coverage * tint.a) * 255f));
        }
    }
}
