// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Globalization;
using Godot;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead.Ui;

/// <summary>
/// The info panel of a space-centre building (plan 417, career step 03), opened by a right click on the building: its level, what the level allows, what the next one would allow, the price
/// and an Upgrade button (career only; a disabled one says why beside it). A movable window (<see cref="DraggablePanel"/>, key <c>facility-info</c>). It decides nothing: the words, the price
/// and the refusal are <see cref="FacilityInfoModel"/>'s, the purchase is <see cref="Periapsis.Sim.Career.FacilityLevels.TryUpgrade"/>.
/// </summary>
public sealed partial class FacilityInfoPanel : DraggablePanel
{
    /// <summary>Unscaled width of the panel. [H] our choice.</summary>
    public const float Width = 460f;

    private readonly DemoFreePlaySession _session;
    private readonly Label _title;
    private readonly Label _level;
    private readonly VBoxContainer _now;
    private readonly Label _nextHeading;
    private readonly VBoxContainer _next;
    private readonly Label _cost;
    private readonly Button _upgrade;
    private readonly Label _status;
    private string? _building;
    private FacilityInfo? _shown;

    /// <summary>Raised after an upgrade went through: the building and its new level.</summary>
    public event Action<string, int>? Upgraded;

    public FacilityInfoPanel(DemoFreePlaySession session)
    {
        _session = session;
        WindowKey = "facility-info";
        MouseFilter = MouseFilterEnum.Stop;
        Visible = false;
        Name = "FacilityInfoPanel";
        AddThemeStyleboxOverride("panel", UiKit.PanelStyle(active: true));
        CustomMinimumSize = new Vector2(UiTheme.Px(Width), 0);

        var column = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        column.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.WindowSectionGap));
        var bar = new HBoxContainer { MouseFilter = MouseFilterEnum.Stop };
        _title = UiKit.Text("", UiTheme.FontHeading, UiTheme.Text);
        _title.Name = "Title";
        _title.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        bar.AddChild(_title);
        var close = new Button { Text = "X", TooltipText = "Close", FocusMode = FocusModeEnum.None, Name = "Close", CustomMinimumSize = new Vector2(UiTheme.Px(UiTheme.TitleButtonWidth), UiTheme.Px(UiTheme.WarpButtonHeight)) };
        close.Pressed += () => Visible = false;
        bar.AddChild(close);
        Handle = bar;
        column.AddChild(bar);

        _level = UiKit.Text("", UiTheme.FontBody, UiTheme.Text);
        _level.Name = "Level";
        column.AddChild(_level);
        column.AddChild(UiKit.Section("This level"));
        _now = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, Name = "Now" };
        column.AddChild(_now);
        _nextHeading = UiKit.Section("Next level");
        column.AddChild(_nextHeading);
        _next = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, Name = "Next" };
        column.AddChild(_next);
        _cost = UiKit.Text("", UiTheme.FontBody, UiTheme.Text);
        _cost.Name = "Cost";
        column.AddChild(_cost);
        _upgrade = UiKit.ActionButton("Upgrade", "");
        _upgrade.Name = "Upgrade";
        _upgrade.Pressed += OnUpgrade;
        column.AddChild(_upgrade);
        _status = UiKit.Text("", UiTheme.FontCaption, UiTheme.TextDim);
        _status.Name = "Status";
        _status.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _status.CustomMinimumSize = new Vector2(UiTheme.Px(Width - 40f), 0);
        column.AddChild(_status);
        AddChild(column);
    }

    /// <summary>The roster node the panel shows, or null.</summary>
    public string? Building => _building;

    /// <summary>The panel as plain text (the harness reads it), or "" while nothing is shown.</summary>
    public string ShownText => _shown?.Text() ?? "";

    /// <summary>The Upgrade button.</summary>
    public Button UpgradeButton => _upgrade;

    /// <summary>The line under the button (the refusal, or the result of the last press).</summary>
    public string StatusText => _status.Text;

    /// <summary>The level line as drawn.</summary>
    public string LevelText => _level.Text;

    /// <summary>The cost line as drawn.</summary>
    public string CostText => _cost.Text;

    /// <summary>The "this level" lines as drawn.</summary>
    public IReadOnlyList<string> NowLines => Lines(_now);

    /// <summary>The "next level" lines as drawn.</summary>
    public IReadOnlyList<string> NextLines => Lines(_next);

    private static IReadOnlyList<string> Lines(Container box)
    {
        var list = new List<string>();
        foreach (var child in box.GetChildren())
        {
            if (child is Label label)
                list.Add(label.Text);
        }
        return list;
    }

    /// <summary>Shows the panel for a building (and refreshes it); a node that is not one of the nine does nothing.</summary>
    public void ShowFor(string building)
    {
        if (FacilityInfoModel.Build(_session, building) is null)
            return;
        _building = building;
        _status.Text = "";
        Visible = true;
        Refresh();
        var view = GetViewport().GetVisibleRect().Size;
        if (!Moved)
        {
            ResetSize();
            Position = new Vector2(Mathf.Round(view.X * 0.5f - UiTheme.Px(Width) * 0.5f), Mathf.Round(view.Y * 0.18f));
        }
    }

    /// <summary>Draws the current facts again (after an upgrade or a change of funds).</summary>
    public void Refresh()
    {
        if (_building is null || FacilityInfoModel.Build(_session, _building) is not { } info)
            return;
        _shown = info;
        _title.Text = info.Title;
        _level.Text = info.LevelLine;
        Fill(_now, info.NowLines);
        Fill(_next, info.NextLines);
        _nextHeading.Visible = info.NextLines.Count > 0;
        _next.Visible = info.NextLines.Count > 0;
        _cost.Text = info.CostLine;
        _cost.Visible = info.ShowsUpgrade;
        _upgrade.Visible = info.ShowsUpgrade;
        _upgrade.Disabled = !info.CanUpgrade;
        _upgrade.TooltipText = info.UpgradeRefusal ?? "Buy the next level";
        if (_status.Text.Length == 0 && info.UpgradeRefusal is { } why && info.ShowsUpgrade)
            _status.Text = why;
        else if (info.CanUpgrade && _status.Text == info.UpgradeRefusal)
            _status.Text = "";
    }

    private static void Fill(Container box, IReadOnlyList<string> lines)
    {
        foreach (var child in box.GetChildren())
            child.QueueFree();
        foreach (var line in lines)
        {
            var label = UiKit.Text(line, UiTheme.FontCaption, UiTheme.Text);
            label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            label.CustomMinimumSize = new Vector2(UiTheme.Px(Width - 40f), 0);
            box.AddChild(label);
        }
    }

    private void OnUpgrade()
    {
        if (_building is not { } building || _session.Facilities is not { } levels)
            return;
        var refusal = levels.TryUpgrade(building);
        if (refusal is null)
        {
            _status.Text = "Upgraded to level " + levels.LevelOf(building).ToString(CultureInfo.InvariantCulture) + ".";
            Upgraded?.Invoke(building, levels.LevelOf(building));
        }
        else
        {
            _status.Text = refusal;
        }
        Refresh();
    }
}
