// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Godot;

namespace Periapsis.GodotHead.Ui;

/// <summary>
/// Builders for the Godot head's UI (plan 266): a <see cref="Theme"/> made in code from <see cref="UiTheme"/>, and a few small
/// constructors (panel, pill, caption + value readout, button, bar, scroll). The Godot counterpart of the Unity <c>UiKit</c>. Screens call
/// these and never name a colour or a size themselves.
/// </summary>
public static class UiKit
{
    /// <summary>How a hold-style button is drawn.</summary>
    public enum ButtonLook
    {
        /// <summary>At rest.</summary>
        Idle,
        /// <summary>The armed or selected one: accent outline and glow.</summary>
        Active,
        /// <summary>Dim but clickable.</summary>
        Dim,
        /// <summary>Not clickable.</summary>
        Disabled,
    }

    /// <summary>The Godot <see cref="Theme"/> for every control: default font size, label and button looks. The font is Godot's default.</summary>
    public static Theme BuildTheme()
    {
        var theme = new Theme { DefaultFontSize = UiTheme.PxI(UiTheme.FontBody) };
        theme.SetColor("font_color", "Label", UiTheme.Text);
        theme.SetColor("font_color", "Button", UiTheme.Text);
        theme.SetColor("font_hover_color", "Button", UiTheme.Text);
        theme.SetColor("font_pressed_color", "Button", UiTheme.Text);
        theme.SetColor("font_disabled_color", "Button", UiTheme.TextDisabled);
        theme.SetStylebox("normal", "Button", ButtonStyle(ButtonLook.Idle));
        theme.SetStylebox("hover", "Button", ButtonStyle(ButtonLook.Idle, hover: true));
        theme.SetStylebox("pressed", "Button", ButtonStyle(ButtonLook.Active));
        theme.SetStylebox("disabled", "Button", ButtonStyle(ButtonLook.Disabled));
        theme.SetStylebox("focus", "Button", new StyleBoxEmpty());
        return theme;
    }

    /// <summary>The fill, outline and glow of a panel: dark, translucent, thin accent outline; <paramref name="active"/> adds the glow.</summary>
    public static StyleBoxFlat PanelStyle(bool active = false, float radius = UiTheme.CornerRadius)
    {
        var box = new StyleBoxFlat { BgColor = UiTheme.PanelBg };
        SetBorder(box, active ? UiTheme.Accent : UiTheme.Outline, UiTheme.OutlineWidth);
        SetRadius(box, radius);
        SetMargins(box, UiTheme.PanelPadding);
        if (active)
        {
            box.ShadowColor = UiTheme.Glow;
            box.ShadowSize = UiTheme.PxI(UiTheme.GlowSize);
        }
        return box;
    }

    /// <summary>A button's look in one state.</summary>
    public static StyleBoxFlat ButtonStyle(ButtonLook look, bool hover = false)
    {
        var box = new StyleBoxFlat { BgColor = look == ButtonLook.Active ? UiTheme.AccentFill : hover ? UiTheme.ControlHover : UiTheme.ControlBg };
        SetRadius(box, UiTheme.CornerRadius * 0.6f);
        SetMargins(box, UiTheme.Gap * 0.5f);
        var border = look switch
        {
            ButtonLook.Active => UiTheme.Accent,
            ButtonLook.Idle => new Color(UiTheme.Outline.R, UiTheme.Outline.G, UiTheme.Outline.B, hover ? UiTheme.BorderHoverAlpha : UiTheme.BorderIdleAlpha),
            _ => new Color(UiTheme.TextDisabled.R, UiTheme.TextDisabled.G, UiTheme.TextDisabled.B, UiTheme.BorderIdleAlpha),
        };
        SetBorder(box, border, UiTheme.OutlineWidth);
        if (look == ButtonLook.Active)
        {
            box.ShadowColor = UiTheme.Glow;
            box.ShadowSize = UiTheme.PxI(UiTheme.GlowSize);
        }
        return box;
    }

    /// <summary>A dark translucent panel with a thin accent outline, holding <paramref name="content"/>.</summary>
    public static PanelContainer Panel(Control content, bool active = false)
    {
        var panel = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Pass };
        panel.AddThemeStyleboxOverride("panel", PanelStyle(active));
        panel.AddChild(content);
        return panel;
    }

    /// <summary>A pill-shaped tab holding one text (the heading tab, the mode chip). Returns the pill and its label.</summary>
    public static (PanelContainer Pill, Label Label) Pill(string text, int fontSize = UiTheme.FontBody, bool active = true)
    {
        var label = Text(text, fontSize, UiTheme.Text);
        label.HorizontalAlignment = HorizontalAlignment.Center;
        var box = PanelStyle(active, UiTheme.PillRadius);
        SetMargins(box, UiTheme.Gap * 1.5f, UiTheme.Gap * 0.4f);
        var pill = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        pill.AddThemeStyleboxOverride("panel", box);
        pill.AddChild(label);
        return (pill, label);
    }

    /// <summary>A label in the theme's font at <paramref name="size"/> (unscaled) and <paramref name="color"/>.</summary>
    public static Label Text(string text, int size = UiTheme.FontBody, Color? color = null)
    {
        var label = new Label { Text = text, MouseFilter = Control.MouseFilterEnum.Ignore };
        label.AddThemeFontSizeOverride("font_size", UiTheme.PxI(size));
        label.AddThemeColorOverride("font_color", color ?? UiTheme.Text);
        return label;
    }

    /// <summary>A small dim caption over a big value (the flanking readouts). Returns the box and the value label to update.</summary>
    public static (VBoxContainer Box, Label Value) Readout(string caption, string value, HorizontalAlignment align = HorizontalAlignment.Left)
    {
        var box = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        box.AddThemeConstantOverride("separation", 0);
        var cap = Text(caption, UiTheme.FontCaption, UiTheme.TextDim);
        cap.HorizontalAlignment = align;
        var val = Text(value, UiTheme.FontValue, UiTheme.Text);
        val.HorizontalAlignment = align;
        box.AddChild(cap);
        box.AddChild(val);
        return (box, val);
    }

    /// <summary>A caption on the left and a value on the right (altitude rows).</summary>
    public static (HBoxContainer Row, Label Value) Row(string caption, string value)
    {
        var row = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        row.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap * 2f));
        var cap = Text(caption, UiTheme.FontCaption, UiTheme.TextDim);
        cap.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        var val = Text(value, UiTheme.FontBody, UiTheme.Text);
        val.HorizontalAlignment = HorizontalAlignment.Right;
        row.AddChild(cap);
        row.AddChild(val);
        return (row, val);
    }

    /// <summary>A button with an icon, a text or both. The look (<see cref="SetButtonLook"/>) is set separately.</summary>
    public static Button IconButton(Texture2D? icon, string text, string tooltip)
    {
        var button = new Button
        {
            Text = text,
            Icon = icon,
            ExpandIcon = icon is not null,
            TooltipText = tooltip,
            IconAlignment = HorizontalAlignment.Center,
            CustomMinimumSize = new Vector2(UiTheme.Px(UiTheme.ButtonWidth), UiTheme.Px(UiTheme.ButtonHeight)),
            FocusMode = Control.FocusModeEnum.None,
        };
        button.AddThemeFontSizeOverride("font_size", UiTheme.PxI(UiTheme.FontButton));
        return button;
    }

    /// <summary>Sets a button's look: the armed one glows, a dim one is clickable but faded, a disabled one is not clickable.</summary>
    public static void SetButtonLook(Button button, ButtonLook look)
    {
        button.Disabled = look == ButtonLook.Disabled;
        button.Modulate = look == ButtonLook.Dim ? UiTheme.DimModulate : UiTheme.NoModulate;
        button.AddThemeStyleboxOverride("normal", ButtonStyle(look));
        button.AddThemeStyleboxOverride("hover", ButtonStyle(look, hover: true));
        button.AddThemeStyleboxOverride("disabled", ButtonStyle(ButtonLook.Disabled));
    }

    /// <summary>A thin horizontal bar, <paramref name="fraction"/> filled in <paramref name="fill"/> (default the accent).</summary>
    public static ProgressBar Bar(double fraction, Color? fill = null)
    {
        var bar = new ProgressBar
        {
            MinValue = 0, MaxValue = 1, Step = 0.0005, Value = fraction, ShowPercentage = false,
            CustomMinimumSize = new Vector2(0, UiTheme.Px(UiTheme.BarHeight)),
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        var back = new StyleBoxFlat { BgColor = UiTheme.GaugeTrack };
        SetRadius(back, UiTheme.BarHeight);
        var front = new StyleBoxFlat { BgColor = fill ?? UiTheme.Accent };
        SetRadius(front, UiTheme.BarHeight);
        bar.AddThemeStyleboxOverride("background", back);
        bar.AddThemeStyleboxOverride("fill", front);
        return bar;
    }

    /// <summary>
    /// A vertical <see cref="ScrollContainer"/> whose wheel step is at least <see cref="UiTheme.ScrollStep"/> (the Unity kit's rule: the
    /// engine default is about a tenth of a usable step).
    /// </summary>
    public static ScrollContainer Scroll(Control content)
    {
        var scroll = new ScrollContainer { HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        scroll.AddChild(content);
        scroll.GuiInput += ev =>
        {
            if (ev is InputEventMouseButton { Pressed: true } mouse && (mouse.ButtonIndex == MouseButton.WheelUp || mouse.ButtonIndex == MouseButton.WheelDown))
            {
                var direction = mouse.ButtonIndex == MouseButton.WheelUp ? -1 : 1;
                scroll.ScrollVertical += direction * UiTheme.PxI(UiTheme.ScrollStep);
                scroll.AcceptEvent();
            }
        };
        return scroll;
    }

    /// <summary>A rounded square tile (a stage icon): the control fill with a thin outline.</summary>
    public static StyleBoxFlat TileStyle()
    {
        var box = new StyleBoxFlat { BgColor = UiTheme.ControlBg };
        SetBorder(box, new Color(UiTheme.Outline.R, UiTheme.Outline.G, UiTheme.Outline.B, UiTheme.BorderIdleAlpha), UiTheme.OutlineWidth);
        SetRadius(box, UiTheme.TileRadius);
        return box;
    }

    /// <summary>An icon: a <see cref="TextureRect"/> of <paramref name="size"/> (unscaled) pixels, tinted.</summary>
    public static TextureRect Icon(Texture2D? texture, float size, Color? tint = null)
    {
        return new TextureRect
        {
            Texture = texture,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            CustomMinimumSize = new Vector2(UiTheme.Px(size), UiTheme.Px(size)),
            Modulate = tint ?? UiTheme.IconTint,
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
    }

    /// <summary>A thin vertical divider line (inside a horizontal pill).</summary>
    public static ColorRect Divider() => new()
    {
        Color = UiTheme.Divider,
        CustomMinimumSize = new Vector2(Mathf.Max(1, UiTheme.PxI(UiTheme.OutlineWidth * 0.7f)), UiTheme.Px(UiTheme.WarpButtonHeight)),
        MouseFilter = Control.MouseFilterEnum.Ignore,
    };

    /// <summary>A pill-shaped panel (fully rounded ends) holding <paramref name="content"/>: the warp bar and the tool rail.</summary>
    public static PanelContainer PillPanel(Control content)
    {
        var box = PanelStyle(false, UiTheme.PillRadius);
        SetMargins(box, UiTheme.PanelPadding, UiTheme.Gap);
        var panel = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Stop }; // a click on it must not reach the 3D view
        panel.AddThemeStyleboxOverride("panel", box);
        panel.AddChild(content);
        return panel;
    }

    /// <summary>
    /// A tool rail button: an icon over a small label, drawn as a <see cref="Button"/> (so <see cref="SetButtonLook"/> applies). Returns the
    /// button and the icon, so the caller can dim it.
    /// </summary>
    public static (Button Button, TextureRect Icon) RailButton(Texture2D? icon, string label, string tooltip)
    {
        var button = new Button
        {
            TooltipText = tooltip,
            FocusMode = Control.FocusModeEnum.None,
            CustomMinimumSize = new Vector2(UiTheme.Px(UiTheme.RailButtonWidth), UiTheme.Px(UiTheme.RailButtonHeight)),
        };
        var column = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore, Alignment = BoxContainer.AlignmentMode.Center };
        column.AddThemeConstantOverride("separation", 0);
        column.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        var glyph = Icon(icon, UiTheme.RailIconSize);
        glyph.SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter;
        var caption = Text(label, UiTheme.FontTile, UiTheme.TextDim);
        caption.HorizontalAlignment = HorizontalAlignment.Center;
        column.AddChild(glyph);
        column.AddChild(caption);
        button.AddChild(column);
        return (button, glyph);
    }

    private static void SetBorder(StyleBoxFlat box, Color color, float width)
    {
        box.BorderColor = color;
        var w = Mathf.Max(1, UiTheme.PxI(width));
        box.BorderWidthLeft = box.BorderWidthRight = box.BorderWidthTop = box.BorderWidthBottom = w;
    }

    private static void SetRadius(StyleBoxFlat box, float radius)
    {
        var r = UiTheme.PxI(radius);
        box.CornerRadiusTopLeft = box.CornerRadiusTopRight = box.CornerRadiusBottomLeft = box.CornerRadiusBottomRight = r;
        box.AntiAliasing = true;
    }

    private static void SetMargins(StyleBoxFlat box, float margin, float? vertical = null)
    {
        var h = UiTheme.Px(margin);
        var v = UiTheme.Px(vertical ?? margin);
        box.ContentMarginLeft = box.ContentMarginRight = h;
        box.ContentMarginTop = box.ContentMarginBottom = v;
    }
}
