// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using Godot;

namespace Periapsis.GodotHead.Ui;

/// <summary>
/// The vessel editor's top bar and status line (plan 274), in the kit's style: the building's name, the ship-name field, Save, Load, Launch and Return (to the space
/// centre), and under the bottom edge one line on what is happening (the part in hand, what was saved, why a launch was refused). It only asks: saving, loading and launching are
/// the editor's.
/// </summary>
public sealed partial class EditorTopBar : Control
{
    private readonly string _title;
    private readonly string _launchCaption;
    private LineEdit? _name;
    private Label? _status;
    private Button? _save;
    private Button? _load;
    private Button? _launch;
    private Button? _return;
    private Button? _crew;
    private Button? _flag;
    private Button? _actions;

    /// <param name="title">The building's name.</param>
    /// <param name="launchCaption">The Launch button's text (where it launches: the pad or the runway).</param>
    public EditorTopBar(string title, string launchCaption)
    {
        _title = title;
        _launchCaption = launchCaption;
    }

    /// <summary>Raised with the ship name when Save is pressed.</summary>
    public event Action<string>? SaveRequested;

    /// <summary>Raised when Load is pressed.</summary>
    public event Action? LoadRequested;

    /// <summary>Plan 352: raised with the index into <see cref="SetLaunchSites"/>'s list when a site is picked from the Launch button's list (press and hold about 0.4 s, or a right click).</summary>
    public event Action<int>? LaunchSiteRequested;

    /// <summary>How long a press on Launch is held before the site list opens, seconds.</summary>
    public const double HoldSeconds = 0.4;

    private PopupMenu? _siteMenu;
    private bool _launchHeld;
    private bool _suppressLaunch;
    private int _holdToken;

    /// <summary>The site list the Launch button opens: labels in order (the first is the default site).</summary>
    public PopupMenu? SiteMenu => _siteMenu;

    /// <summary>Gives the Launch button its list of launch sites (plan 352); a plain click still launches at the default.</summary>
    public void SetLaunchSites(System.Collections.Generic.IReadOnlyList<string> labels)
    {
        if (_launch is null)
            return;
        if (_siteMenu is null)
        {
            _siteMenu = new PopupMenu { Name = "LaunchSites" };
            _siteMenu.IdPressed += id =>
            {
                UiKit.Clicked?.Invoke();
                LaunchSiteRequested?.Invoke((int)id);
            };
            AddChild(_siteMenu);
            _launch.ButtonDown += () =>
            {
                _launchHeld = true;
                var token = ++_holdToken;
                GetTree().CreateTimer(HoldSeconds).Timeout += () =>
                {
                    if (_launchHeld && token == _holdToken)
                    {
                        _suppressLaunch = true;
                        OpenSiteMenu();
                    }
                };
            };
            _launch.ButtonUp += () =>
            {
                _launchHeld = false;
                _holdToken++;
            };
            _launch.GuiInput += e =>
            {
                if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Right })
                {
                    _suppressLaunch = false;
                    OpenSiteMenu();
                }
            };
        }
        _siteMenu.Clear();
        for (var i = 0; i < labels.Count; i++)
            _siteMenu.AddItem(labels[i], i);
        _launch.TooltipText = "Save and launch the craft (hold or right-click for other launch sites)";
    }

    /// <summary>Opens the site list under the Launch button (what the hold and the right click do).</summary>
    public void OpenSiteMenu()
    {
        if (_siteMenu is null || _launch is null || _siteMenu.ItemCount == 0)
            return;
        _siteMenu.Position = (Vector2I)(_launch.GlobalPosition + new Vector2(0, _launch.Size.Y));
        _siteMenu.Popup();
    }

    /// <summary>Raised when Launch is pressed.</summary>
    public event Action? LaunchRequested;

    /// <summary>Raised when Return is pressed.</summary>
    public event Action? ReturnRequested;

    /// <summary>Raised when the flag button is pressed (plan 350): the flag picker opens.</summary>
    public event Action? FlagRequested;

    /// <summary>Plan 375: raised when the Action groups button is pressed (the editor switches between Parts and Action Groups).</summary>
    public event Action? ActionGroupsRequested;

    /// <summary>The Action groups button (plan 375).</summary>
    public Button? ActionGroupsButton => _actions;

    /// <summary>Shows whether the editor is in Action Groups mode (plan 375): the button glows and reads "Parts" (back to building).</summary>
    public void SetActionGroupsMode(bool on)
    {
        if (_actions is null)
            return;
        _actions.Text = on ? "Parts" : "Groups";
        _actions.TooltipText = on ? "Back to building the craft" : "Assign part actions to action groups (keys 1 to 0, Abort, gear, lights, brakes)";
        UiKit.SetButtonLook(_actions, on ? UiKit.ButtonLook.Active : UiKit.ButtonLook.Idle);
    }

    /// <summary>The flag button: the craft's flag as a picture (plan 350).</summary>
    public Button? FlagButton => _flag;

    /// <summary>Shows the craft's flag on the flag button.</summary>
    public void SetFlag(string url)
    {
        if (_flag is null)
            return;
        _flag.Icon = FlagLibrary.PreviewTexture(url);
        _flag.TooltipText = "Change flag";
    }

    /// <summary>Raised when Crew is pressed (plan 275): the crew window opens or closes.</summary>
    public event Action? CrewRequested;

    /// <summary>The ship-name field (the editor stops its keys while it has the keyboard).</summary>
    public LineEdit? NameField => _name;

    /// <summary>The Save, Load, Launch and Return buttons (the harness presses them).</summary>
    public Button? SaveButton => _save;
    public Button? LoadButton => _load;
    public Button? LaunchButton => _launch;
    public Button? ReturnButton => _return;

    /// <summary>The Crew button (plan 275).</summary>
    public Button? CrewButton => _crew;

    /// <summary>The status line's text.</summary>
    public string StatusText => string.IsNullOrEmpty(_status?.Text) ? _stats?.Text ?? "" : string.IsNullOrEmpty(_stats?.Text) ? _status!.Text : _stats!.Text + "   |   " + _status!.Text;

    private Label? _stats;
    private PanelContainer? _statusPill;

    /// <summary>The craft summary pill's text (top left).</summary>
    public string StatsText => _stats?.Text ?? "";

    /// <summary>Plan 485: sets the craft summary (parts, dry mass, cost), top left.</summary>
    public void SetStats(string text)
    {
        if (_stats is not null)
            _stats.Text = text;
    }

    /// <summary>The ship name as typed (the default when empty).</summary>
    public string ShipName => string.IsNullOrWhiteSpace(_name?.Text) ? "Untitled Ship" : _name!.Text.Trim();

    /// <summary>Sets the ship name field.</summary>
    public void SetShipName(string name)
    {
        if (_name is not null)
            _name.Text = name;
    }

    /// <summary>Sets the status line.</summary>
    public void SetStatus(string text)
    {
        if (_status is not null)
            _status.Text = text;
        if (_statusPill is not null)
            _statusPill.Visible = text.Length > 0; // the line of hints under the view: only while there is one
    }

    private PanelContainer? _limitsPill;
    private Label? _limitsLabel;

    /// <summary>Plan 417: the facility limits line ("Vehicle Assembly Building level 1: parts 12 of 30, mass 4.2 of 18 t"), drawn in the danger colour while a limit is exceeded; empty hides it.</summary>
    public void SetLimits(string text, bool over)
    {
        if (_limitsPill is null || _limitsLabel is null)
            return;
        _limitsLabel.Text = text;
        _limitsPill.Visible = text.Length > 0;
        _limitsLabel.AddThemeColorOverride("font_color", over ? UiTheme.Danger : UiTheme.Text);
    }

    /// <summary>The facility limits line as drawn ("" when hidden).</summary>
    public string LimitsText => _limitsPill is { Visible: true } && _limitsLabel is not null ? _limitsLabel.Text : "";

    /// <summary>True while the limits line is drawn in the danger colour.</summary>
    public bool LimitsOver => _limitsLabel is not null && _limitsPill is { Visible: true } && _limitsLabel.GetThemeColor("font_color") == UiTheme.Danger;

    public override void _Ready()
    {
        Theme = UiKit.BuildTheme();
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);

        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap * 1.5f));
        var title = UiKit.Text(_title, UiTheme.FontHeading);
        title.VerticalAlignment = VerticalAlignment.Center;
        row.AddChild(title);
        _name = new LineEdit
        {
            Name = "ShipName",
            PlaceholderText = "Ship name",
            CustomMinimumSize = new Vector2(UiTheme.Px(UiTheme.EditorNameFieldWidth), 0),
        };
        _name.AddThemeFontSizeOverride("font_size", UiTheme.PxI(UiTheme.FontBody));
        row.AddChild(_name);
        _save = Button("Save", "Save the craft to the game's Ships folder", () => SaveRequested?.Invoke(ShipName));
        _load = Button("Load", "Load a craft into the editor", () => LoadRequested?.Invoke());
        _launch = Button(_launchCaption, "Save and launch the craft", () =>
        {
            // A press that was held long enough to open the site list is not a launch.
            if (_suppressLaunch)
            {
                _suppressLaunch = false;
                return;
            }
            LaunchRequested?.Invoke();
        });
        _return = Button("Return", "Back to the space centre", () => ReturnRequested?.Invoke());
        _crew = Button("Crew", "Choose who sits in the craft's seats", () => CrewRequested?.Invoke());
        _flag = new Button
        {
            Name = "Flag",
            ExpandIcon = true,
            IconAlignment = HorizontalAlignment.Center,
            CustomMinimumSize = new Vector2(UiTheme.Px(UiTheme.EditorButtonWidth), UiTheme.Px(UiTheme.ActionButtonHeight)),
            FocusMode = FocusModeEnum.None,
        };
        _flag.Pressed += () =>
        {
            UiKit.Clicked?.Invoke();
            FlagRequested?.Invoke();
        };
        SetFlag(FlagLibrary.Agency);
        row.AddChild(_flag);
        _actions = Button("Groups", "", () => ActionGroupsRequested?.Invoke());
        _actions.CustomMinimumSize = new Vector2(UiTheme.Px(UiTheme.EditorButtonWidth), UiTheme.Px(UiTheme.ActionButtonHeight));
        SetActionGroupsMode(false);
        row.AddChild(_actions);
        row.AddChild(_save);
        row.AddChild(_load);
        row.AddChild(_crew);
        row.AddChild(_launch);
        row.AddChild(_return);

        var panel = UiKit.Panel(row);
        panel.Name = "TopBar";
        panel.MouseFilter = MouseFilterEnum.Stop;
        panel.SetAnchorsPreset(LayoutPreset.CenterTop);
        panel.GrowHorizontal = GrowDirection.Both;
        panel.OffsetTop = UiTheme.Px(UiTheme.EditorTopBarTop);
        AddChild(panel);

        var (pill, label) = UiKit.Pill("", UiTheme.FontChip);
        _status = label;
        _statusPill = pill;
        pill.SetAnchorsPreset(LayoutPreset.CenterBottom);
        pill.GrowHorizontal = GrowDirection.Both;
        pill.GrowVertical = GrowDirection.Begin;
        pill.OffsetBottom = -UiTheme.Px(UiTheme.EditorStatusBottom);
        pill.Visible = false;
        AddChild(pill);
        // Plan 485: the craft's summary (parts, dry mass, cost) is a pill in the top left corner, the career bar (funds, science, reputation) one in the top right: neither sits in the middle of the view.
        var (statsPill, statsLabel) = UiKit.Pill("", UiTheme.FontChip);
        _stats = statsLabel;
        statsPill.Name = "StatsPill";
        statsPill.SetAnchorsPreset(LayoutPreset.TopLeft);
        statsPill.OffsetLeft = UiTheme.Px(UiTheme.Margin);
        statsPill.OffsetTop = UiTheme.Px(UiTheme.EditorToolStripTop);
        statsPill.GrowHorizontal = GrowDirection.End;
        statsLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        statsLabel.CustomMinimumSize = new Vector2(UiTheme.Px(UiTheme.EditorCatalogueWidth) - UiTheme.Px(UiTheme.Gap * 3f), 0);
        AddChild(statsPill);
        Career.SetAnchorsPreset(LayoutPreset.TopRight);
        Career.GrowHorizontal = GrowDirection.Begin;
        Career.OffsetRight = -UiTheme.Px(UiTheme.Margin);
        Career.OffsetTop = UiTheme.Px(UiTheme.EditorToolStripTop);
        AddChild(Career);
        // Plans 417 and 427: one summary strip under the tool strip (the bottom of the screen holds the symmetry bar and the status line): the career bar, then the facility limits line wrapped to the
        // width the panels on both sides leave, so neither reaches over the catalogue or the staging column.
        var (limitsPill, limitsLabel) = UiKit.Pill("", UiTheme.FontChip);
        _limitsPill = limitsPill;
        _limitsLabel = limitsLabel;
        limitsPill.Name = "LimitsPill";
        var limitsBox = UiKit.PanelStyle(true, UiTheme.CornerRadius);
        limitsBox.ContentMarginLeft = limitsBox.ContentMarginRight = UiTheme.Px(UiTheme.Gap * 1.5f);
        limitsBox.ContentMarginTop = limitsBox.ContentMarginBottom = UiTheme.Px(UiTheme.Gap * 0.8f);
        limitsPill.AddThemeStyleboxOverride("panel", limitsBox);
        limitsLabel.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        limitsPill.Visible = false;
        limitsPill.SizeFlagsHorizontal = SizeFlags.ShrinkCenter;
        _strip = new VBoxContainer { Name = "SummaryStrip", MouseFilter = MouseFilterEnum.Ignore };
        _strip.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap));
        _strip.SetAnchorsPreset(LayoutPreset.CenterTop);
        _strip.GrowHorizontal = GrowDirection.Both;
        _strip.GrowVertical = GrowDirection.End;
        _strip.OffsetTop = UiTheme.Px(UiTheme.EditorToolStripTop) + UiTheme.Px(52f);
        _strip.AddChild(limitsPill);
        AddChild(_strip);
        FitStrip();
        GetViewport().SizeChanged += FitStrip;
        TreeExiting += () => GetViewport().SizeChanged -= FitStrip;
    }

    private VBoxContainer? _strip;

    /// <summary>The career bar in the summary strip (funds, science and reputation of the game, the converting marker); hidden in sandbox.</summary>
    public CareerBar Career { get; } = new();

    /// <summary>Plan 427: where the career bar reads what it shows from (the editor sets it to the session's summary); null shows nothing.</summary>
    public Func<Periapsis.Sim.Presentation.CareerSummary>? CareerSource { get; set; }

    public override void _Process(double delta)
    {
        if (CareerSource is { } source)
            Career.Poll(source, delta);
    }

    /// <summary>The widest the strip is: what the catalogue on the left and the staging column on the right leave, never more than <see cref="StripMaxWidth"/>.</summary>
    public const float StripMaxWidth = 720f;

    /// <summary>Plan 427: the width of the summary strip's limits line now (the harness checks it stays between the two side panels).</summary>
    public float StripWidth { get; private set; }

    private void FitStrip()
    {
        if (_limitsLabel is null || !IsInsideTree())
            return;
        var width = GetViewport().GetVisibleRect().Size.X;
        var margin = UiTheme.Px(UiTheme.Margin);
        var side = margin + Mathf.Max(UiTheme.Px(UiTheme.EditorCatalogueWidth), UiTheme.Px(UiTheme.EditorStagingWidth)) + UiTheme.Px(UiTheme.Gap * 2f);
        StripWidth = (float)Mathf.Clamp(width - 2f * side, UiTheme.Px(220f), UiTheme.Px(StripMaxWidth));
        _limitsLabel.CustomMinimumSize = new Vector2(StripWidth - UiTheme.Px(UiTheme.Gap * 3f) - 2f * UiTheme.Px(UiTheme.OutlineWidth), 0);
        _limitsPill?.ResetSize();
    }

    private static Button Button(string text, string tooltip, Action pressed)
    {
        var button = UiKit.ActionButton(text, tooltip);
        button.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        button.CustomMinimumSize = new Vector2(UiTheme.Px(UiTheme.EditorButtonWidth), UiTheme.Px(UiTheme.ActionButtonHeight));
        button.Name = text;
        button.Pressed += pressed;
        return button;
    }
}
