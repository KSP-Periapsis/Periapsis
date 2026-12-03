// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using Godot;
using Periapsis.Sim.Career;
using Txt = Periapsis.Data.Localization.OwnText;

namespace Periapsis.GodotHead.Ui;

/// <summary>
/// Plan 2100: the launch check window. A craft the launch checks refuse is never loaded: the picker (and the editor's Launch) opens this window instead, listing every failed check with the craft's value
/// and what is allowed (facility limits with the building and its level, parts not researched yet with the node that unlocks each, funds). A movable window in the kit's style; Close or Escape
/// closes it. It decides nothing: the rows are <see cref="LaunchChecks"/>'s.
/// </summary>
public sealed partial class LaunchCheckWindow : DraggablePanel
{
    /// <summary>Smallest unscaled width of the window. [H] our choice.</summary>
    public const float Width = 640f;

    private readonly string _craftName;
    private readonly IReadOnlyList<LaunchCheckFailure> _failures;
    private readonly List<string> _rowTexts = new();

    public LaunchCheckWindow(string craftName, IReadOnlyList<LaunchCheckFailure> failures)
    {
        _craftName = craftName;
        _failures = failures;
        WindowKey = "launch-check";
        CloseOnEscape = true;
        MouseFilter = MouseFilterEnum.Stop;
        Name = "LaunchCheckWindow";
        AddThemeStyleboxOverride("panel", UiKit.WindowStyle());
        CustomMinimumSize = new Vector2(UiTheme.Px(Width), 0);

        var column = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, SizeFlagsVertical = SizeFlags.ExpandFill };
        column.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.WindowSectionGap));
        column.AddChild(UiKit.TitleBar(this, Txt.Get("#PERI_lc_title"), out _, () => Close()));
        var intro = UiKit.Text(Txt.Get("#PERI_lc_intro", craftName), UiTheme.FontBody, UiTheme.TextDim);
        intro.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        intro.Name = "Intro";
        // A wrapping label's minimum height is measured at its minimum width: without one it is a tall column of single words.
        intro.CustomMinimumSize = new Vector2(UiTheme.Px(Width - 60f), 0);
        column.AddChild(intro);

        var grid = new GridContainer { Columns = 3, MouseFilter = MouseFilterEnum.Ignore, SizeFlagsHorizontal = SizeFlags.ExpandFill, Name = "Checks" };
        grid.AddThemeConstantOverride("h_separation", UiTheme.PxI(UiTheme.Gap * 2));
        grid.AddThemeConstantOverride("v_separation", UiTheme.PxI(UiTheme.Gap));
        grid.AddChild(UiKit.Section(Txt.Get("#PERI_lc_col_check")));
        grid.AddChild(UiKit.Section(Txt.Get("#PERI_lc_col_craft")));
        grid.AddChild(UiKit.Section(Txt.Get("#PERI_lc_col_limit")));
        foreach (var failure in _failures)
        {
            var label = UiKit.Text(failure.Label, UiTheme.FontBody);
            label.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            label.CustomMinimumSize = new Vector2(UiTheme.Px(210f), 0);
            grid.AddChild(label);
            grid.AddChild(UiKit.Text(failure.CraftValue, UiTheme.FontBody, UiTheme.Loss));
            var limit = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
            limit.AddChild(UiKit.Text(failure.Limit, UiTheme.FontBody));
            if (!string.IsNullOrEmpty(failure.Source))
                limit.AddChild(UiKit.Text(failure.Source, UiTheme.FontCaption, UiTheme.TextDim));
            grid.AddChild(limit);
            _rowTexts.Add(failure.Line());
        }
        var scroll = UiKit.Scroll(grid);
        scroll.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        scroll.SizeFlagsVertical = SizeFlags.ExpandFill;
        scroll.CustomMinimumSize = new Vector2(0, UiTheme.Px(120f));
        column.AddChild(scroll);
        column.AddChild(UiKit.HorizontalDivider());
        var closeButton = UiKit.ActionButton(Txt.Get("#PERI_lc_close"));
        closeButton.Name = "CloseButton";
        closeButton.Pressed += () => Close();
        CloseButton = closeButton;
        column.AddChild(closeButton);
        AddChild(column);
        VisibilityChanged += () =>
        {
            if (!Visible)
                Closed?.Invoke();
        };
    }

    /// <summary>Raised once when the window is closed (the X, Close or Escape).</summary>
    public event Action? Closed;

    /// <summary>The Close button.</summary>
    public Button CloseButton { get; }

    /// <summary>The craft the window is about.</summary>
    public string CraftName => _craftName;

    /// <summary>Every failed check as one line each, in the order drawn (the harness reads them).</summary>
    public IReadOnlyList<string> RowTexts => _rowTexts;

    /// <summary>Hides the window (which raises <see cref="Closed"/>).</summary>
    public void Close() => Visible = false;

    /// <summary>Sizes the window to its contents, within the screen and below the career bar, centred unless the player has moved it.</summary>
    public void Place()
    {
        var view = GetViewport().GetVisibleRect().Size;
        var wanted = GetCombinedMinimumSize();
        FitToScreen(new Vector2(Mathf.Max(wanted.X, UiTheme.Px(Width)), Mathf.Min(Mathf.Max(wanted.Y, UiTheme.Px(220f)), view.Y * 0.8f)), new Vector2(UiTheme.Px(Width), UiTheme.Px(220f)));
    }
}
