// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using UnityEngine;

namespace Periapsis.ModHost.Native.Gui;

/// <summary>
/// Plan 2050: what a <c>GUIStyle</c> paints for a control or a window: the background picture of each state it draws (normal, hover, active and
/// on), the text colour of each state, and the border the picture is sliced by. Only a background the mod gave pixels that show is kept: the stand-in
/// skin's backgrounds are clear 1 x 1 textures, which paint nothing, so a control styled from the skin has no look and is drawn as before.
/// <see cref="Of"/> returns null for a style with no visible background in any state, which keeps the recorder's elements small (most have none).
/// </summary>
public sealed class GuiStyleLook
{
    /// <summary>The index of each state in <see cref="Backgrounds"/> and <see cref="Text"/>.</summary>
    public const int Normal = 0, Hover = 1, Active = 2, On = 3, States = 4;

    /// <summary>Each state's background, or null where the style paints nothing for that state.</summary>
    public Texture2D[] Backgrounds { get; } = new Texture2D[States];

    /// <summary>Each state's text colour (RGBA, 0 to 1).</summary>
    public (float R, float G, float B, float A)[] Text { get; } = new (float, float, float, float)[States];

    /// <summary>The border the background is sliced by (texture pixels; all zero: the picture is stretched over the element).</summary>
    public (int Left, int Right, int Top, int Bottom) Border;

    /// <summary>The style's look, or null when no state of it paints a visible background.</summary>
    public static GuiStyleLook Of(GUIStyle style)
    {
        if (style is null)
            return null;
        var states = new[] { style.normal, style.hover, style.active, style.onNormal };
        GuiStyleLook look = null;
        for (var i = 0; i < States; i++)
        {
            var bg = states[i]?.OwnBackground;
            if (bg is null || !bg.PeriapsisHasVisiblePixels)
                continue;
            look ??= new GuiStyleLook();
            look.Backgrounds[i] = bg;
        }
        if (look is null)
            return null;
        for (var i = 0; i < States; i++)
        {
            var c = states[i]?.textColor ?? UnityEngine.Color.white;
            look.Text[i] = (c.r, c.g, c.b, c.a);
        }
        var b = style.border;
        look.Border = b is null ? default : (b.left, b.right, b.top, b.bottom);
        return look;
    }
}
