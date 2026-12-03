// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Linq;
using Periapsis.GodotHead.Ui;
using Periapsis.ModHost.Native;
using Periapsis.Sim.World;

namespace Periapsis.GodotHead;

/// <summary>
/// Plan 2023: the control checks of a mod window, read from the window model the head draws (<see cref="ExternalGuiWindow"/>). Shared by the
/// <c>modwindow</c> scenario (FAR's debug window) and the flight-computers scenario (Kerbal Alarm Clock's window, which exists only in a flight).
/// Each check returns the problems it found; an empty list passes.
/// </summary>
public static class GuiControlChecks
{
    /// <summary>Plan 2023: the head's inset for a control's text (the text starts 2 px in and is drawn in the width less 4 px, <c>ExternalGuiLayer.Text</c>).</summary>
    private const double TextInset = 4;

    /// <summary>Plan 2023: the text's width as the head draws it (the widest line, at the element's font size).</summary>
    public static double TextWidth(string text, int fontSize)
    {
        var size = fontSize > 0 ? fontSize : 12;
        var measure = NativeModuleProvider.TextMeasure;
        double widest = 0;
        foreach (var line in text.Replace("\r", "").Split('\n'))
            widest = Math.Max(widest, measure != null ? measure(line, size) : line.Length * size * 0.6);
        return widest;
    }

    /// <summary>The window's dump for the JSON: one entry per element, in draw order.</summary>
    public static Dictionary<string, object?>[] Dump(ExternalGuiWindow w) => w.Elements.Select((e, i) => new Dictionary<string, object?>
    {
        ["index"] = i,
        ["kind"] = e.Kind.ToString(),
        ["text"] = e.Text,
        ["x"] = Math.Round(e.X, 1),
        ["y"] = Math.Round(e.Y, 1),
        ["width"] = Math.Round(e.Width, 1),
        ["height"] = Math.Round(e.Height, 1),
        ["clip"] = e.ClipIndex,
        ["fontSize"] = e.FontSize,
        ["style"] = e.Style,
        // Plan 2046: what a blank control was given (its key, value, picture and whether the head drew it), for the blank-control check.
        ["key"] = e.Key,
        ["value"] = e.Value,
        ["enabled"] = e.Enabled,
        ["texture"] = e.TextureName,
        ["pictureDrawn"] = PictureDrawn(e),
        // Plan 2049: a label the layout wrapped, a control in a row, and the style's padding (what the head insets the text by).
        ["wrapped"] = e.Wrapped,
        ["inRow"] = e.InRow,
        ["padding"] = new[] { e.PadLeft, e.PadTop, e.PadRight, e.PadBottom },
        // Plan 2052: the style's alignment (IMGUI's TextAnchor: horizontal = value % 3, vertical = value / 3; 0 upper left, 4 middle centre).
        ["alignment"] = e.Alignment,
        // Plan 2050: the style's look: which states paint a picture (normal, hover, active, on) and the border the picture is sliced by.
        ["look"] = e.Look is null ? null : new { states = e.Look.Backgrounds.Select(k => k.Length > 0).ToArray(), border = e.Look.Border },
    }).ToArray();

    /// <summary>
    /// Plan 2049: a label a row (a horizontal group) or a short label (at most 16 characters) that the layout wrapped onto more than one line. A word
    /// or two cut across lines in a row is what the owner saw in Kerbal Alarm Clock's header ("Alarm / List"). Multi-line text the mod gave itself
    /// (a newline in the text) is left out: only a line the layout broke counts.
    /// </summary>
    public static List<string> WrappedLabels(ExternalGuiWindow w) =>
        w.Elements
            .Where(e => e.Kind == ExternalGuiKind.Label && e.Wrapped && (e.InRow || e.Text.Replace("\n", " ").Length <= 16))
            .Select(e => $"label '{e.Text.Replace("\n", " / ")}' at {e.X:F0},{e.Y:F0} ({e.Width:F0}x{e.Height:F0}) "
                + (e.InRow ? "in a row" : "in a column") + " wrapped onto " + (e.Text.Split('\n').Length) + " lines")
            .ToList();

    /// <summary>
    /// Two controls that are siblings (the same scroll clip) must not draw over each other by more than a pixel square. Text, buttons, fields, toggles and
    /// toolbars count; boxes and textures (frames and pictures) are drawn under their controls and are left out.
    /// </summary>
    public static List<string> Overlaps(ExternalGuiWindow w)
    {
        var controls = w.Elements
            .Where(e => e.Kind is ExternalGuiKind.Label or ExternalGuiKind.Button or ExternalGuiKind.Toggle or ExternalGuiKind.TextField
                or ExternalGuiKind.TextArea or ExternalGuiKind.Slider or ExternalGuiKind.Toolbar)
            .Where(e => e.Width > 0 && e.Height > 0)
            .ToList();
        var found = new List<string>();
        for (var i = 0; i < controls.Count; i++)
        for (var j = i + 1; j < controls.Count; j++)
        {
            var a = controls[i];
            var b = controls[j];
            if (a.ClipIndex != b.ClipIndex)
                continue;
            var ox = Math.Min(a.X + a.Width, b.X + b.Width) - Math.Max(a.X, b.X);
            var oy = Math.Min(a.Y + a.Height, b.Y + b.Height) - Math.Max(a.Y, b.Y);
            if (ox > 1 && oy > 1)
                found.Add($"{Describe(a)} over {Describe(b)} (overlap {ox:F0}x{oy:F0})");
        }
        return found;
    }

    /// <summary>
    /// The text of a button, and of each choice of a toolbar, fits its width: the head draws it in the width less <see cref="TextInset"/>. A toolbar's
    /// cell is its width over its columns.
    /// </summary>
    public static List<string> ClippedText(ExternalGuiWindow w)
    {
        var found = new List<string>();
        foreach (var e in w.Elements)
        {
            if (e.Kind == ExternalGuiKind.Button && e.Text.Length > 0 && e.Style != "label")
            {
                var need = TextWidth(e.Text, e.FontSize);
                if (need > e.Width - TextInset)
                    found.Add($"button '{e.Text}' needs {need:F1} of {e.Width - TextInset:F1}");
            }
            else if (e.Kind == ExternalGuiKind.Toolbar && e.Choices.Count > 0)
            {
                var cell = e.Width / Math.Max(1, e.Columns);
                foreach (var choice in e.Choices.Where(c => c.Length > 0))
                {
                    var need = TextWidth(choice, e.FontSize);
                    if (need > cell - TextInset)
                        found.Add($"toolbar choice '{choice}' needs {need:F1} of {cell - TextInset:F1}");
                }
            }
        }
        return found;
    }

    /// <summary>
    /// Plan 2040: a label, button or toggle whose text is still wider than its room at the smallest size the head draws it at
    /// (<c>ExternalGuiLayer.FitTextSize</c>, 7 px): the text is cut. The room is the element's width less the head's inset (4 px; a toggle with a box,
    /// 22 px). Multi-line text is left out.
    /// </summary>
    public static List<string> CutText(ExternalGuiWindow w)
    {
        var found = new List<string>();
        foreach (var e in w.Elements)
        {
            if (e.Text.Length == 0 || e.Text.Contains('\n') || e.Kind is not (ExternalGuiKind.Label or ExternalGuiKind.Button or ExternalGuiKind.Toggle))
                continue;
            var boxed = e.Kind == ExternalGuiKind.Toggle && e.Width > 40;
            // Plan 2049: the style's padding comes off the room too (the head insets the text by it).
            var room = e.Width - (boxed ? 22 : TextInset) - e.PadLeft - e.PadRight;
            var size = e.FontSize > 0 ? e.FontSize : 12;
            var fitted = ExternalGuiLayer.FitTextSize(e.Text, size, (float)room);
            if (TextWidth(e.Text, fitted) > room)
                found.Add($"{e.Kind} '{e.Text}' needs {TextWidth(e.Text, fitted):F1} of {room:F1} at {fitted} px");
        }
        return found;
    }

    /// <summary>
    /// Plan 2046: a control drawn as a button (a button, or a toggle styled as one) with neither text nor a picture the head can draw: the mod gave it a
    /// caption or an icon and it does not show. A picture the head does not hold (no provider picture of that name with visible pixels, no install file
    /// of that name) counts as no picture. A button with no key is not a control; a label style draws no frame and is left out.
    /// </summary>
    public static List<string> BlankButtons(ExternalGuiWindow w) =>
        w.Elements
            .Where(e => (e.Kind == ExternalGuiKind.Button || e.Kind == ExternalGuiKind.Toggle && e.Style == "button")
                && e.Text.Length == 0 && !PictureDrawn(e) && e.Key.Length > 0 && e.Style != "label" && e.Width > 0)
            .Select(e => $"{e.Kind.ToString().ToLowerInvariant()} at {e.X:F0},{e.Y:F0} ({e.Width:F0}x{e.Height:F0}) key {e.Key}"
                + (e.TextureName.Length > 0 ? $" picture '{e.TextureName}' not drawn" : " no picture"))
            .ToList();

    /// <summary>
    /// Plan 2052: a single-line text drawn over a picture. Two cases, both as the head draws them (<c>ExternalGuiLayer.Text</c>, <c>ContentIn</c>,
    /// <c>FreeSpan</c>): (a) the control's own picture (a square at its left, the text centred in the rest), whose text must stay right of it; (b) a picture
    /// the mod drew over the control after it (a texture element on its button, as the alarm clock mod's add-alarm buttons put an icon on their text),
    /// which the text must not be drawn over. The check reads where the head drew each line (<see cref="ExternalGuiLayer.DrawnTexts"/>), so it fails
    /// when the head's placement puts a line over a picture, whatever rule the head uses to place it.
    /// </summary>
    public static List<string> PictureTextOverlaps(ExternalGuiWindow w)
    {
        var found = new List<string>();
        var originX = w.Screen ? 0.0 : w.X;
        for (var i = 0; i < w.Elements.Count; i++)
        {
            var e = w.Elements[i];
            if (e.Text.Length == 0 || e.Text.Contains('\n') || e.Width <= 0 || e.Height <= 0
                || e.Kind is not (ExternalGuiKind.Button or ExternalGuiKind.Toggle or ExternalGuiKind.Label or ExternalGuiKind.Box))
                continue;
            // Where the head drew the line (screen units, recorded by the layer), in window units.
            if (!ExternalGuiLayer.DrawnTexts.TryGetValue((w.Id, i), out var drawn))
                continue;
            var textLeft = drawn.Left - originX;
            var textRight = textLeft + drawn.Width;
            var text = e.Text.Replace("\n", " / ");
            // The pictures over this control: a texture after it in its clip, drawn with a picture the head holds, overlapping its height.
            var covers = new List<ExternalGuiElement>();
            for (var j = i + 1; j < w.Elements.Count; j++)
            {
                var t = w.Elements[j];
                if (t.Kind == ExternalGuiKind.Texture && t.ClipIndex == e.ClipIndex && t.Width > 0 && t.Height > 0 && PictureDrawn(t)
                    && !(t.Y >= e.Y + e.Height || t.Y + t.Height <= e.Y))
                    covers.Add(t);
            }
            foreach (var c in covers)
                if (textLeft < c.X + c.Width - 0.5 && c.X < textRight - 0.5)
                    found.Add($"{Describe(e)}: text '{text}' drawn {textLeft:F0} to {textRight:F0} over the picture '{c.TextureName}' at {c.X:F0} to {c.X + c.Width:F0}");
            // The control's own picture: its text must be drawn right of it (the head's ContentIn draws the text in the rest beside it).
            var side = Math.Max(0, e.Height - 6);
            if (drawn.Beside && e.TextureName.Length > 0)
            {
                var pictureRight = e.X + 3 + side;
                if (textLeft < pictureRight - 0.5)
                    found.Add($"{Describe(e)}: text '{text}' drawn from {textLeft:F0} over its picture '{e.TextureName}' (to x {pictureRight:F0})");
            }
            if ((covers.Count > 0 || drawn.Beside) && (textLeft < e.X - 0.5 || textRight > e.X + e.Width + 0.5))
                found.Add($"{Describe(e)}: text '{text}' drawn {textLeft:F0} to {textRight:F0} leaves its control");
        }
        return found;
    }

    /// <summary>Plan 2046: whether the head can draw a control's picture: a provider's picture with visible pixels, or an install file the head loads.</summary>
    public static bool PictureDrawn(ExternalGuiElement e)
    {
        if (e.TextureName.Length == 0)
            return false;
        if (e.TextureName.StartsWith(ExternalTextures.Prefix, StringComparison.Ordinal))
        {
            if (!ExternalTextures.TryGet(e.TextureName, out var p) || p.Width <= 0 || p.Height <= 0)
                return false;
            for (var i = 3; i < p.Rgba.Length; i += 4)
                if (p.Rgba[i] > 0)
                    return true;
            return false;
        }
        return AgencyLogos.Texture(e.TextureName) is not null;
    }

    /// <summary>
    /// Plan 2034: no control of a titled window starts above the window's title strip, except a button or a toggle wholly inside the strip (a title bar's own
    /// control: MechJeb's close and expand buttons, KER's header toggles; plan 2036 extends it to toggles). The title is drawn in the strip, so content there is drawn under it (MechJeb's "Ascent Settings" over
    /// its first row). A box, a picture or a scroll view is a frame or a background and is left out. Returns one line a problem.
    /// </summary>
    public static List<string> TitleStripProblems(IEnumerable<ExternalGuiWindow> windows)
    {
        var found = new List<string>();
        foreach (var w in windows)
        {
            if (w.Screen || w.Title.Length == 0)
                continue;
            foreach (var e in w.Elements)
            {
                if (e.ClipIndex >= 0 || e.Kind is ExternalGuiKind.Box or ExternalGuiKind.Texture or ExternalGuiKind.ScrollView || e.Y >= w.TitleStrip - 0.5)
                    continue;
                // Plan 2036: a button or a toggle wholly inside the strip is a title bar's control (KER's header toggles, MechJeb's E and C buttons).
                var titleBarButton = e.Kind is ExternalGuiKind.Button or ExternalGuiKind.Toggle && e.Y >= -0.5 && !CoversTitleOrClose(w, e);
                if (!titleBarButton)
                    found.Add($"'{w.Title}' ({w.Owner}): {Describe(e)} starts above the title strip {w.TitleStrip:F0}");
            }
        }
        return found;
    }

    /// <summary>
    /// Plan 2036: a window's title that is an object's name, not a title. A canvas window's owner is <c>Canvas:&lt;root object name&gt;</c>; its title must be
    /// empty (the root's name is not a title: "SCAN_BigMap", "DBSToolbar", "SystemHeatToolbar" were drawn in the strip). An immediate-mode window keeps its
    /// own title, which must not be an identifier of the form <c>Word_Word</c> either. Returns one line a problem.
    /// </summary>
    public static List<string> RawTitles(IEnumerable<ExternalGuiWindow> windows)
    {
        var found = new List<string>();
        foreach (var w in windows)
        {
            if (w.Screen)
                continue;
            if (w.Owner.StartsWith("Canvas:", StringComparison.Ordinal))
            {
                if (w.Title.Length > 0)
                    found.Add($"canvas '{w.Owner}' is titled '{w.Title}' (its root's name)");
            }
            else if (System.Text.RegularExpressions.Regex.IsMatch(w.Title, "^[A-Za-z][A-Za-z0-9]*(_[A-Za-z0-9]+)+$"))
                found.Add($"'{w.Title}' ({w.Owner}) is an identifier, not a title");
        }
        return found;
    }

    /// <summary>
    /// Plan 2036: the head panels (the reserved rectangles, screen pixels) a window covers, one line per panel. A window first shown over one of them is
    /// the failure the window layer's first-show rule (<c>GuiRecorder.FreeSpot</c>) exists to prevent.
    /// </summary>
    public static List<string> OverReserved(ExternalGuiWindow w, IEnumerable<(double X, double Y, double W, double H)> reserved)
    {
        var found = new List<string>();
        if (w.Screen)
            return found;
        foreach (var r in reserved)
            if (w.X < r.X + r.W && r.X < w.X + w.Width && w.Y < r.Y + r.H && r.Y < w.Y + w.Height)
                found.Add($"'{w.Title}' ({w.Owner}) at {w.X:F0},{w.Y:F0} {w.Width:F0}x{w.Height:F0} covers the head panel {r.X:F0},{r.Y:F0} {r.W:F0}x{r.H:F0}");
        return found;
    }

    /// <summary>
    /// Plan 2036: whether a control covers the window's title text (window coordinates, the title strip's height). A control that starts inside the strip
    /// beside the title is a title bar's control (KER's header toggles are the mod's own layout). The head's close X is not checked here.
    /// </summary>
    private static bool CoversTitleOrClose(ExternalGuiWindow w, ExternalGuiElement e)
    {
        var strip = w.TitleStrip;
        var (tx, tw) = Periapsis.GodotHead.Ui.ExternalGuiLayer.TitleBox(w);
        return Overlaps(e.X, e.Y, e.Width, e.Height, tx, 0, tw, strip);
    }

    private static bool Overlaps(double x, double y, double w, double h, double x2, double y2, double w2, double h2) =>
        x < x2 + w2 && x2 < x + w && y < y2 + h2 && y2 < y + h;

    private static string Describe(ExternalGuiElement e) => $"{e.Kind} '{e.Text}' ({e.X:F0},{e.Y:F0} {e.Width:F0}x{e.Height:F0})";
}
