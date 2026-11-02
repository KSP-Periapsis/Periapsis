// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using Godot;
using Periapsis.Sim.Contracts.Config;

namespace Periapsis.GodotHead.Ui;

/// <summary>
/// Plan 1417: a story dialog a configured contract raised (<see cref="ContractDialog"/>): the title bar, then its blocks in rows (a BREAK starts a new row): text, an image read from the player's install,
/// and a portrait tile for an adviser or crew member (the animated 3D avatars of the original are not ours to draw: a tile with the initial and the name stands in) [H]. An OK button closes it.
/// </summary>
public sealed partial class ContractDialogWindow : DraggablePanel
{
    private readonly ContractDialog _dialog;
    private readonly string _installRoot;

    /// <summary>Raised when the player closes the dialog.</summary>
    public event Action<ContractDialogWindow>? Finished;

    public ContractDialog Dialog => _dialog;

    public ContractDialogWindow(ContractDialog dialog, string installRoot)
    {
        _dialog = dialog;
        _installRoot = installRoot;
        WindowKey = "contract-dialog";
        CloseOnEscape = true;
        MouseFilter = MouseFilterEnum.Stop;
        Name = "ContractDialogWindow";
        AddThemeStyleboxOverride("panel", UiKit.WindowStyle());
    }

    public override void _Ready()
    {
        var view = GetViewport().GetVisibleRect().Size;
        // the width is a share of the 4:3 screen width of the screen's height
        var width = Mathf.Min((float)_dialog.Width * view.Y * 4f / 3f, view.X - 2f * UiTheme.Px(UiTheme.Margin));
        width = Mathf.Max(width, UiTheme.Px(360f));
        var column = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        column.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.WindowSectionGap));
        var bar = UiKit.TitleBar(this, _dialog.Title.Length > 0 ? _dialog.Title : _dialog.ContractTitle, out var close);
        close.Pressed += () => Finished?.Invoke(this);
        column.AddChild(bar);
        var inner = width - 2f * UiTheme.Px(UiTheme.PanelPadding);
        HBoxContainer NewRow()
        {
            var r = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
            r.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap * 2f));
            column.AddChild(r);
            return r;
        }
        var row = NewRow();
        row.Name = "Row0";
        var tiles = 0;
        foreach (var block in _dialog.Blocks)
        {
            switch (block.Kind)
            {
                case DialogBlockKind.Break:
                    row = NewRow();
                    break;
                case DialogBlockKind.Text:
                    var label = UiKit.Text(block.Text, Mathf.RoundToInt(block.FontSize * 0.8f), ColorOf(block.Color, UiTheme.TextDim));
                    label.Name = "Text";
                    label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
                    label.SizeFlagsHorizontal = SizeFlags.ExpandFill;
                    label.CustomMinimumSize = new Vector2(Mathf.Min(inner * 0.5f, UiTheme.Px(240f)), 0);
                    row.AddChild(label);
                    break;
                case DialogBlockKind.Image:
                    row.AddChild(ImageTile(block, tiles++));
                    break;
                case DialogBlockKind.Instructor:
                case DialogBlockKind.Kerbal:
                    var who = block.Kind == DialogBlockKind.Instructor ? ConfigDialogs.InstructorName(block.Name) : (block.Name.Length > 0 ? block.Name : "Crew");
                    row.AddChild(PortraitTile(who, block.Caption, ColorOf(block.Color, UiTheme.Accent), tiles++));
                    break;
            }
        }
        var ok = UiKit.ActionButton("OK");
        ok.Name = "Ok";
        ok.Pressed += () => Finished?.Invoke(this);
        column.AddChild(ok);
        AddChild(column);
        CustomMinimumSize = new Vector2(width, 0);
        Size = new Vector2(width, 0);
    }

    private static Color ColorOf(string html, Color fallback) => html.Length > 0 && Color.HtmlIsValid(html) ? Color.FromHtml(html) : fallback;

    private static Control PortraitTile(string who, string caption, Color color, int index)
    {
        var box = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, Name = "Portrait" + index };
        var tile = new PanelContainer { CustomMinimumSize = new Vector2(UiTheme.Px(84f), UiTheme.Px(84f)), MouseFilter = MouseFilterEnum.Ignore };
        tile.AddThemeStyleboxOverride("panel", new StyleBoxFlat
        {
            BgColor = UiTheme.AccentFill,
            BorderColor = UiTheme.Outline,
            CornerRadiusBottomLeft = 8,
            CornerRadiusBottomRight = 8,
            CornerRadiusTopLeft = 8,
            CornerRadiusTopRight = 8,
            BorderWidthBottom = 1,
            BorderWidthLeft = 1,
            BorderWidthRight = 1,
            BorderWidthTop = 1,
        });
        var initial = UiKit.Text(who.Length > 0 ? who.Substring(0, 1).ToUpperInvariant() : "?", UiTheme.FontHeading * 2, UiTheme.Accent);
        initial.HorizontalAlignment = HorizontalAlignment.Center;
        initial.VerticalAlignment = VerticalAlignment.Center;
        tile.AddChild(initial);
        box.AddChild(tile);
        if (caption.Length > 0)
        {
            var name = UiKit.Text(caption, UiTheme.FontCaption, color);
            name.HorizontalAlignment = HorizontalAlignment.Center;
            name.Name = "Caption";
            box.AddChild(name);
        }
        return box;
    }

    private Control ImageTile(DialogBlock block, int index)
    {
        var box = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, Name = "Image" + index };
        var relative = block.Text.EndsWith(".noload", StringComparison.Ordinal) ? block.Text[..^7] : block.Text;
        var path = System.IO.Path.Combine(_installRoot, "GameData", relative);
        var image = System.IO.File.Exists(path) ? Image.LoadFromFile(path) : null;
        if (image is null)
            GD.PushWarning("[Periapsis.Godot] contract dialog image not readable: " + block.Text);
        else
            box.AddChild(new TextureRect { Texture = ImageTexture.CreateFromImage(image), ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered, CustomMinimumSize = new Vector2(UiTheme.Px(160f), UiTheme.Px(120f)), MouseFilter = MouseFilterEnum.Ignore });
        if (block.Caption.Length > 0)
        {
            var name = UiKit.Text(block.Caption, UiTheme.FontCaption, ColorOf(block.Color, UiTheme.Accent));
            name.HorizontalAlignment = HorizontalAlignment.Center;
            box.AddChild(name);
        }
        return box;
    }
}

/// <summary>Plan 1417: shows the story dialogs one at a time, in the order they were raised, above everything else of the scene.</summary>
public sealed partial class ContractDialogHost : CanvasLayer
{
    private readonly Queue<ContractDialog> _queue = new();
    private readonly string _installRoot;
    private ContractDialogWindow? _open;

    public ContractDialogHost(string installRoot)
    {
        _installRoot = installRoot;
        Layer = 90;
        Name = "ContractDialogHost";
    }

    /// <summary>The window being shown, or null.</summary>
    public ContractDialogWindow? Open => _open;

    /// <summary>The dialogs waiting behind the open one.</summary>
    public int Waiting => _queue.Count;

    public void Enqueue(IEnumerable<ContractDialog> dialogs)
    {
        foreach (var dialog in dialogs)
            _queue.Enqueue(dialog);
        Next();
    }

    private void Next()
    {
        if (_open is not null || _queue.Count == 0)
            return;
        var window = new ContractDialogWindow(_queue.Dequeue(), _installRoot);
        window.Finished += w =>
        {
            w.QueueFree();
            _open = null;
            Next();
        };
        _open = window;
        AddChild(window);
        window.Visible = false;
        // placed once laid out: the position the dialog asks for, below the career bar
        CallDeferred(nameof(Place));
    }

    /// <summary>Sizes and places the open window (deferred one frame, once its contents are laid out).</summary>
    public void Place()
    {
        if (_open is not { } w)
            return;
        var view = w.GetViewport().GetVisibleRect().Size;
        var wanted = w.GetCombinedMinimumSize();
        w.FitToScreen(wanted, new Vector2(UiTheme.Px(360f), UiTheme.Px(160f)));
        var x = w.Dialog.Position switch
        {
            "CENTER" => (view.X - w.Size.X) * 0.5f,
            "RIGHT" => view.X - w.Size.X - UiTheme.Px(UiTheme.Margin),
            _ => UiTheme.Px(UiTheme.Margin),
        };
        w.Position = new Vector2(x, w.Position.Y).Round();
        w.Visible = true;
    }
}
