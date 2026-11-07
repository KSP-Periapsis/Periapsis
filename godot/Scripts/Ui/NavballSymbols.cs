// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using Godot;

namespace Periapsis.GodotHead.Ui;

/// <summary>
/// The navball's direction symbols, drawn procedurally (never an install icon), the same shapes as the Unity head's <c>NavballSymbols</c>:
/// a ring for prograde, a cross for retrograde, a solid and a hollow triangle for normal and anti-normal, a solid and a hollow diamond for
/// radial out and in, a dot and a cross for target and anti-target, a large ring for the manoeuvre. Used by the ball's markers and by the
/// hold buttons, so a button cannot disagree with the marker it arms. Tints come from <see cref="UiTheme"/>.
/// </summary>
public static class NavballSymbols
{
    /// <summary>One direction symbol.</summary>
    public enum Symbol
    {
        Prograde, Retrograde, Normal, AntiNormal, RadialOut, RadialIn, Target, AntiTarget, Manoeuvre,
    }

    // Plan 1527: drawn at twice the old 96 px (the shapes keep their proportions), so a symbol shown at any ball size or UI scale is made from the mip level
    // nearest its size and edges stay crisp instead of being averaged from the 96 px picture.
    private const int Scale = 2;
    private const int TexSize = 96 * Scale;
    private const float Radius = 34f * Scale;
    private const float Stroke = 11f * Scale;

    /// <summary>The symbol textures' side in pixels (the ball's sprites size themselves from it).</summary>
    public const int TextureSize = TexSize;
    private static readonly ImageTexture?[] Cache = new ImageTexture?[9];

    /// <summary>The glyph, built once and cached.</summary>
    public static ImageTexture Get(Symbol symbol) => Cache[(int)symbol] ??= ImageTexture.CreateFromImage(Build(symbol));

    private static ImageTexture? _upCache;

    /// <summary>
    /// Plan 1545: the "hold the local vertical" button's glyph, an arrow pointing up. Not a <see cref="Symbol"/>: the ball has no marker for it, so it
    /// must not get a sprite there (the ball makes one per enum value).
    /// </summary>
    public static ImageTexture GetUp() => _upCache ??= ImageTexture.CreateFromImage(BuildUp());

    /// <summary>The up arrow's coverage at a point (+Y up): a head triangle on a shaft.</summary>
    public static float UpArrowCoverage(float dx, float dy)
    {
        var half = Stroke * 0.5f;
        var head = 0f;
        if (dy <= Radius && dy >= 0f)
        {
            var halfWidth = Radius * 0.85f * ((Radius - dy) / Radius);
            head = Mathf.Clamp(halfWidth - Mathf.Abs(dx) + 0.5f, 0f, 1f);
        }
        var shaft = 0f;
        if (dy < 0f && dy >= -Radius)
            shaft = Mathf.Clamp(half * 0.8f - Mathf.Abs(dx) + 0.5f, 0f, 1f);
        return Mathf.Max(head, shaft);
    }

    private static Image BuildUp()
    {
        var tint = UiTheme.MarkerRadial;
        var pixels = new byte[TexSize * TexSize * 4];
        var centre = (TexSize - 1) * 0.5f;
        for (var y = 0; y < TexSize; y++)
        {
            for (var x = 0; x < TexSize; x++)
            {
                var coverage = UpArrowCoverage(x - centre, centre - y);
                var i = (y * TexSize + x) * 4;
                pixels[i] = (byte)(Mathf.Clamp(tint.R, 0f, 1f) * 255f);
                pixels[i + 1] = (byte)(Mathf.Clamp(tint.G, 0f, 1f) * 255f);
                pixels[i + 2] = (byte)(Mathf.Clamp(tint.B, 0f, 1f) * 255f);
                pixels[i + 3] = (byte)(Mathf.Clamp(coverage, 0f, 1f) * 255f);
            }
        }
        var image = Image.CreateFromData(TexSize, TexSize, false, Image.Format.Rgba8, pixels);
        image.GenerateMipmaps();
        return image;
    }

    /// <summary>Drops the cache, so the next <see cref="Get"/> uses the current <see cref="UiTheme"/> tints.</summary>
    public static void ResetCache()
    {
        Array.Clear(Cache);
        _upCache = null;
    }

    /// <summary>The button's hover text, as a key (the consumer translates a text that starts with <c>#</c>, so a static table of them stays in the player's language).</summary>
    public static string NameOf(Symbol symbol) => symbol switch
    {
        Symbol.Prograde => "#PERI_nav_hold_prograde",
        Symbol.Retrograde => "#PERI_nav_hold_retrograde",
        Symbol.Normal => "#PERI_nav_hold_normal",
        Symbol.AntiNormal => "#PERI_nav_hold_anti_normal",
        Symbol.RadialOut => "#PERI_nav_hold_radial_out",
        Symbol.RadialIn => "#PERI_nav_hold_radial_in",
        Symbol.Target => "#PERI_nav_hold_target",
        Symbol.AntiTarget => "#PERI_nav_hold_anti_target",
        _ => "#PERI_nav_hold_manoeuvre",
    };

    /// <summary>Plan 831: the marker's own name, the base of its hover text (<see cref="Periapsis.Sim.Presentation.HudText.NavMarkerName"/> adds the speed frame to prograde and retrograde).</summary>
    public static string TitleOf(Symbol symbol) => Periapsis.Data.Localization.OwnText.Get(symbol switch
    {
        Symbol.Prograde => "#PERI_nav_prograde",
        Symbol.Retrograde => "#PERI_nav_retrograde",
        Symbol.Normal => "#PERI_nav_normal",
        Symbol.AntiNormal => "#PERI_nav_anti_normal",
        Symbol.RadialOut => "#PERI_nav_radial_out",
        Symbol.RadialIn => "#PERI_nav_radial_in",
        Symbol.Target => "#PERI_nav_target",
        Symbol.AntiTarget => "#PERI_nav_anti_target",
        _ => "#PERI_nav_manoeuvre",
    });

    private static Color TintOf(Symbol symbol) => symbol switch
    {
        Symbol.Prograde => UiTheme.MarkerPrograde,
        Symbol.Retrograde => UiTheme.MarkerRetrograde,
        Symbol.Normal or Symbol.AntiNormal => UiTheme.MarkerNormal,
        Symbol.RadialOut or Symbol.RadialIn => UiTheme.MarkerRadial,
        Symbol.Target or Symbol.AntiTarget => UiTheme.MarkerTarget,
        _ => UiTheme.MarkerManoeuvre,
    };

    private static Image Build(Symbol symbol)
    {
        var tint = TintOf(symbol);
        var pixels = new byte[TexSize * TexSize * 4];
        var centre = (TexSize - 1) * 0.5f;
        var half = Stroke * 0.5f;
        for (var y = 0; y < TexSize; y++)
        {
            for (var x = 0; x < TexSize; x++)
            {
                // Image rows run top to bottom; the glyph's +Y is up.
                var coverage = Coverage(symbol, x - centre, centre - y, half);
                var i = (y * TexSize + x) * 4;
                pixels[i] = (byte)(Mathf.Clamp(tint.R, 0f, 1f) * 255f);
                pixels[i + 1] = (byte)(Mathf.Clamp(tint.G, 0f, 1f) * 255f);
                pixels[i + 2] = (byte)(Mathf.Clamp(tint.B, 0f, 1f) * 255f);
                pixels[i + 3] = (byte)(Mathf.Clamp(coverage, 0f, 1f) * 255f);
            }
        }
        var image = Image.CreateFromData(TexSize, TexSize, false, Image.Format.Rgba8, pixels);
        image.GenerateMipmaps();
        return image;
    }

    private static float Coverage(Symbol symbol, float dx, float dy, float half)
    {
        switch (symbol)
        {
            case Symbol.Prograde:
                return Mathf.Clamp(half - Mathf.Abs(Mathf.Sqrt(dx * dx + dy * dy) - Radius) + 0.5f, 0f, 1f);
            case Symbol.Retrograde:
            case Symbol.AntiTarget:
            {
                if (Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dy)) > Radius)
                    return 0f;
                var d1 = Mathf.Abs(dy - dx) * 0.70710678f;
                var d2 = Mathf.Abs(dy + dx) * 0.70710678f;
                return Mathf.Clamp(half - Mathf.Min(d1, d2) + 0.5f, 0f, 1f);
            }
            case Symbol.Normal:
                return TriangleSolid(dx, dy);
            case Symbol.AntiNormal:
                return TriangleOutline(dx, -dy, half);
            case Symbol.RadialOut:
                return Mathf.Clamp(Radius - (Mathf.Abs(dx) + Mathf.Abs(dy)) + 0.5f, 0f, 1f);
            case Symbol.RadialIn:
                return Mathf.Clamp(half - Mathf.Abs(Mathf.Abs(dx) + Mathf.Abs(dy) - Radius) + 0.5f, 0f, 1f);
            case Symbol.Target:
            {
                // A circled dot (the original's target marker).
                var d = Mathf.Sqrt(dx * dx + dy * dy);
                var dot = Mathf.Clamp(Radius * 0.35f - d + 0.5f, 0f, 1f);
                var ring = Mathf.Clamp(half * 0.7f - Mathf.Abs(d - Radius) + 0.5f, 0f, 1f);
                return Mathf.Max(dot, ring);
            }
            case Symbol.Manoeuvre:
            {
                var d = Mathf.Sqrt(dx * dx + dy * dy);
                var outer = Mathf.Clamp(Radius * 1.3f - d + 0.5f, 0f, 1f);
                var inner = Mathf.Clamp(Radius * 1.3f - Stroke - d + 0.5f, 0f, 1f);
                return Mathf.Clamp(outer - inner, 0f, 1f);
            }
            default:
                return 0f;
        }
    }

    private static float TriangleSolid(float dx, float dy)
    {
        if (dy > Radius || dy < -Radius)
            return 0f;
        var halfWidth = Radius * ((Radius - dy) / (2f * Radius));
        return Mathf.Clamp(halfWidth - Mathf.Abs(dx) + 0.5f, 0f, 1f);
    }

    private static float TriangleOutline(float dx, float dy, float half)
    {
        var outer = TriangleSolid(dx, dy);
        if (outer <= 0f)
            return 0f;
        var scale = (Radius - 2f * half) / Radius;
        if (scale <= 0f)
            return outer;
        var centroidY = -Radius / 3f;
        var inner = TriangleSolid(dx / scale, (dy - centroidY) / scale + centroidY);
        return Mathf.Clamp(outer - inner, 0f, 1f);
    }
}
