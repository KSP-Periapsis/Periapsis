// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using Periapsis.ModHost.Native.Gui;
using Periapsis.Sim.World;

namespace Periapsis.ModHost.Native;

/// <summary>
/// Plan 1960: the sim's model of the GUI pass's windows. A window that drew the same as in the previous pass gets the previous pass's model back: the
/// records are immutable, so one object serves every pass it stays the same. About 220 element records a frame on the 55-mod launch were made again each
/// pass before. The comparison reads every field the conversion copies, floats by their bits (a copy of a value is then the same value exactly), and it
/// makes the same texture calls the conversion makes, so a texture whose pixels changed under the same name is still published.
/// </summary>
internal sealed class GuiWindowModels
{
    private Dictionary<(string Owner, int Id), ExternalGuiWindow> _previous = new();
    private Dictionary<(string Owner, int Id), ExternalGuiWindow> _current = new();

    /// <summary>The model of each window of the pass, in draw order; a window the same as in the previous conversion is that conversion's model.</summary>
    public List<ExternalGuiWindow> Convert(IReadOnlyList<GuiWindow> windows)
    {
        var models = new List<ExternalGuiWindow>(windows.Count);
        foreach (var w in windows)
        {
            var key = (w.Owner, w.Id);
            var model = _previous.TryGetValue(key, out var old) && SameWindow(w, old) ? old : Build(w);
            _current[key] = model;
            models.Add(model);
        }
        // The two tables trade places: this pass's models are the next pass's previous ones. A key drawn twice in one pass keeps its last model, and a
        // window compares as its own content says, so a duplicate key costs a conversion, never a wrong model.
        (_previous, _current) = (_current, _previous);
        _current.Clear();
        return models;
    }

    private static ExternalGuiWindow Build(GuiWindow w)
    {
        var elements = new List<ExternalGuiElement>(w.Elements.Count);
        foreach (var e in w.Elements)
            elements.Add(BuildElement(e));
        return new ExternalGuiWindow(w.Id, w.Owner, w.Id == GuiRecorder.ScreenWindowId, w.X, w.Y, w.Width, w.Height, RichTextMarkup.Strip(w.Title), Movable(w),
            elements, w.TitleStrip, LookOf(w.Look));
    }

    /// <summary>
    /// Plan 2069: whether the player may drag a window. A window the mod draws as draggable is; so is every Kerbal Engineer editor window (its overlays are
    /// locked to the bottom of the screen by the mod, and the mod never calls its drag, so they could not be moved). The head's drag is the same either way.
    /// Plan 2086: so is every Kerbal Engineer flight window (the top readout stack, the DisplayStack): an owner design choice that improves on the original.
    /// </summary>
    internal static bool Movable(GuiWindow w) =>
        w.Draggable || (w.Owner ?? "").StartsWith(ExternalGuiOwners.KerEditorPrefix, StringComparison.Ordinal)
        || (w.Owner ?? "").StartsWith(ExternalGuiOwners.KerFlightPrefix, StringComparison.Ordinal);

    /// <summary>
    /// Plan 2050: a style's look as the model holds it: each state's background published as a picture (<see cref="NativeModuleProvider.PublishedTexture"/>,
    /// the key a texture element gets), the state text colours and the border. Null for no look.
    /// </summary>
    private static ExternalGuiStyle? LookOf(GuiStyleLook? look)
    {
        if (look is null)
            return null;
        var keys = new string[GuiStyleLook.States];
        var texts = new (double R, double G, double B, double A)[GuiStyleLook.States];
        for (var i = 0; i < GuiStyleLook.States; i++)
        {
            keys[i] = NativeModuleProvider.PublishedTexture(look.Backgrounds[i]) ?? "";
            var t = look.Text[i];
            texts[i] = (t.R, t.G, t.B, t.A);
        }
        return new ExternalGuiStyle(keys, texts, look.Border);
    }

    /// <summary>Plan 2050: whether the model holds the look <see cref="LookOf"/> gives for <paramref name="e"/> (the keys publish as the conversion does).</summary>
    private static bool SameLook(ExternalGuiStyle? m, GuiStyleLook? e)
    {
        if (m is null || e is null)
            return m is null && e is null;
        for (var i = 0; i < GuiStyleLook.States; i++)
        {
            if (m.Backgrounds[i] != (NativeModuleProvider.PublishedTexture(e.Backgrounds[i]) ?? ""))
                return false;
            var t = e.Text[i];
            if (!SameBits(m.Texts[i].R, t.R) || !SameBits(m.Texts[i].G, t.G) || !SameBits(m.Texts[i].B, t.B) || !SameBits(m.Texts[i].A, t.A))
                return false;
        }
        return m.Border == e.Border;
    }

    private static ExternalGuiElement BuildElement(GuiElement e) => new()
    {
        Kind = (ExternalGuiKind)(int)e.Kind,
        X = e.X,
        Y = e.Y,
        Width = e.Width,
        Height = e.Height,
        Text = ElementText(e),
        Value = e.Value,
        Min = e.Min,
        Max = e.Max,
        Vertical = e.Vertical,
        Key = e.Key,
        Style = e.Style,
        FontSize = e.FontSize,
        Bold = e.Bold,
        Alignment = e.Alignment,
        Tint = (e.R, e.G, e.B, e.A),
        Enabled = e.Enabled,
        TextureName = TextureOf(e),
        Uv = (e.U, e.V, e.UWidth, e.VHeight),
        ClipIndex = e.ClipIndex,
        ContentWidth = e.ContentWidth,
        ContentHeight = e.ContentHeight,
        ScrollX = e.ScrollX,
        ScrollY = e.ScrollY,
        Choices = e.Choices,
        Columns = e.Columns,
        PadLeft = e.PadLeft,
        PadRight = e.PadRight,
        PadTop = e.PadTop,
        PadBottom = e.PadBottom,
        Wrapped = e.Wrapped,
        InRow = e.InRow,
        Look = LookOf(e.Look),
    };

    private static string ElementText(GuiElement e) =>
        e.Kind is GuiElementKind.TextField or GuiElementKind.TextArea ? e.Text : RichTextMarkup.Strip(e.Text);

    /// <summary>The texture's published name (the publish happens here, as the conversion does it), else the database name.</summary>
    private static string TextureOf(GuiElement e) =>
        NativeModuleProvider.PublishedTexture(e.TextureObject) ?? NativeModuleProvider.PublishedRenderTexture(e.TextureRender) ?? e.TextureName;

    private static bool SameWindow(GuiWindow w, ExternalGuiWindow m)
    {
        if (m.Id != w.Id || m.Owner != w.Owner || m.Screen != (w.Id == GuiRecorder.ScreenWindowId) || m.Draggable != Movable(w))
            return false;
        if (!SameBits(m.X, w.X) || !SameBits(m.Y, w.Y) || !SameBits(m.Width, w.Width) || !SameBits(m.Height, w.Height))
            return false;
        if (m.Title != RichTextMarkup.Strip(w.Title) || m.Elements.Count != w.Elements.Count || !SameBits(m.TitleStrip, w.TitleStrip) || !SameLook(m.Look, w.Look))
            return false;
        for (var i = 0; i < w.Elements.Count; i++)
            if (!SameElement(w.Elements[i], m.Elements[i]))
                return false;
        return true;
    }

    /// <summary>Every field <see cref="BuildElement"/> copies, compared with the same calls it makes.</summary>
    private static bool SameElement(GuiElement e, ExternalGuiElement m) =>
        m.Kind == (ExternalGuiKind)(int)e.Kind
        && SameBits(m.X, e.X) && SameBits(m.Y, e.Y) && SameBits(m.Width, e.Width) && SameBits(m.Height, e.Height)
        && m.Text == ElementText(e)
        && SameBits(m.Value, e.Value) && SameBits(m.Min, e.Min) && SameBits(m.Max, e.Max)
        && m.Vertical == e.Vertical && m.Key == e.Key && m.Style == e.Style
        && m.FontSize == e.FontSize && m.Bold == e.Bold && m.Alignment == e.Alignment
        && SameBits(m.Tint.R, e.R) && SameBits(m.Tint.G, e.G) && SameBits(m.Tint.B, e.B) && SameBits(m.Tint.A, e.A)
        && m.Enabled == e.Enabled
        && m.TextureName == TextureOf(e)
        && SameBits(m.Uv.U, e.U) && SameBits(m.Uv.V, e.V) && SameBits(m.Uv.Width, e.UWidth) && SameBits(m.Uv.Height, e.VHeight)
        && m.ClipIndex == e.ClipIndex
        && SameBits(m.ContentWidth, e.ContentWidth) && SameBits(m.ContentHeight, e.ContentHeight)
        && SameBits(m.ScrollX, e.ScrollX) && SameBits(m.ScrollY, e.ScrollY)
        && SameChoices(m.Choices, e.Choices)
        && m.Columns == e.Columns
        && m.PadLeft == e.PadLeft && m.PadRight == e.PadRight && m.PadTop == e.PadTop && m.PadBottom == e.PadBottom
        && m.Wrapped == e.Wrapped && m.InRow == e.InRow
        && SameLook(m.Look, e.Look);

    private static bool SameChoices(IReadOnlyList<string> model, string[] choices)
    {
        if (model.Count != choices.Length)
            return false;
        for (var i = 0; i < choices.Length; i++)
            if (model[i] != choices[i])
                return false;
        return true;
    }

    /// <summary>Exact equality of the two values' bits: a copy keeps the value, and NaN equals NaN (a plain comparison would not).</summary>
    private static bool SameBits(double model, float value) =>
        BitConverter.DoubleToInt64Bits(model) == BitConverter.DoubleToInt64Bits(value);
}
