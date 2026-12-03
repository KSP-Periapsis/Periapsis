// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Txt = Periapsis.Data.Localization.OwnText;

namespace Periapsis.GodotHead.Ui;

/// <summary>How near a craft figure is to its facility limit (plan 491): well inside, within a tenth of it, or past it.</summary>
public enum LimitTone
{
    Ok = 0,
    Near = 1,
    Over = 2,
}

/// <summary>One figure of the compact limits line ("Parts 9/30") and how near its limit it is.</summary>
public readonly record struct LimitItem(string Text, LimitTone Tone);

/// <summary>The limits line of the craft summary pill: the compact figures, the full wording with the buildings and the reasons (the pill's tooltip), and the compact text joined.</summary>
public sealed record EditorLimitsView(IReadOnlyList<LimitItem> Items, string Tooltip)
{
    /// <summary>Nothing to show (sandbox and science games).</summary>
    public static EditorLimitsView None { get; } = new(Array.Empty<LimitItem>(), "");

    /// <summary>The figures joined with a middle dot.</summary>
    public string Text => string.Join(" · ", Items.Select(i => i.Text));

    /// <summary>True while any figure is past its limit.</summary>
    public bool Over => Items.Any(i => i.Tone == LimitTone.Over);
}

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
        _launch.TooltipText = Txt.Get("#PERI_ed_launch_tip_hold");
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
        _actions.Text = on ? Txt.Get("#PERI_ed_parts") : Txt.Get("#PERI_ed_groups");
        _actions.TooltipText = on ? Txt.Get("#PERI_ed_back_to_building") : Txt.Get("#PERI_ed_groups_tip");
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
        _flag.TooltipText = Txt.Get("#PERI_ed_change_flag");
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

    /// <summary>Plan 486: raised when Contracts is pressed (the contracts panel opens or closes).</summary>
    public event Action? ContractsRequested;

    /// <summary>Plan 486: the Contracts button (hidden in a game without contracts).</summary>
    public Button? ContractsButton => _contracts;

    private Button? _contracts;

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

    private string _nameOnEnter = "";
    private bool _nameTyped;

    /// <summary>
    /// Plan 1483: entering the field with the default name in it clears it; leaving without typing (focus lost, Escape) puts the name back; Enter, or leaving after typing, keeps what was typed.
    /// Any other name is only selected by the caret, never cleared.
    /// </summary>
    private void WireNameField(LineEdit field)
    {
        field.FocusEntered += () =>
        {
            _nameOnEnter = field.Text;
            _nameTyped = false;
            if (Periapsis.Sim.Craft.EditorCraftFiles.ClearsOnClick(field.Text))
                field.Text = "";
        };
        field.TextChanged += _ => _nameTyped = true;
        field.TextSubmitted += _ =>
        {
            _nameTyped = true;
            field.ReleaseFocus();
        };
        field.GuiInput += input =>
        {
            if (input is InputEventKey { Pressed: true, Keycode: Key.Escape })
            {
                field.AcceptEvent();
                field.ReleaseFocus();
            }
        };
        field.FocusExited += () => field.Text = Periapsis.Sim.Craft.EditorCraftFiles.NameAfterLeaving(_nameOnEnter, field.Text, _nameTyped);
    }

    /// <summary>Sets the status line.</summary>
    public void SetStatus(string text)
    {
        if (_status is not null)
            _status.Text = text;
        if (_statusPill is not null)
            _statusPill.Visible = text.Length > 0; // the line of hints under the view: only while there is one
    }

    private PanelContainer? _statsPill;
    private HBoxContainer? _limitsRow;
    private string _limitsKey = "";

    /// <summary>
    /// Plan 491 (merged into the craft summary pill, plan 485): the facility limits as a compact second line of the pill, each figure coloured by how near its limit it is (amber near, red over),
    /// the full wording with the buildings and the reason in the pill's tooltip; no limits (sandbox, science) hide the line.
    /// </summary>
    public void SetLimits(EditorLimitsView view)
    {
        if (_limitsRow is null || _statsPill is null)
            return;
        var key = view.Text + "|" + string.Join(",", view.Items.Select(i => (int)i.Tone)) + "|" + view.Tooltip;
        if (key == _limitsKey)
            return;
        _limitsKey = key;
        foreach (var child in _limitsRow.GetChildren())
            child.QueueFree();
        _limitsRow.Visible = view.Items.Count > 0;
        for (var i = 0; i < view.Items.Count; i++)
        {
            if (i > 0)
                _limitsRow.AddChild(UiKit.Text("·", UiTheme.FontChip, UiTheme.TextDim));
            var item = view.Items[i];
            var colour = item.Tone == LimitTone.Over ? UiTheme.Danger : item.Tone == LimitTone.Near ? UiTheme.Warning : UiTheme.Text;
            _limitsRow.AddChild(UiKit.Text(item.Text, UiTheme.FontChip, colour));
        }
        _statsPill.TooltipText = view.Tooltip;
        _statsPill.MouseFilter = view.Tooltip.Length > 0 ? MouseFilterEnum.Pass : MouseFilterEnum.Ignore;
        _limitsText = view.Text;
        _limitsTone = view.Items.Count == 0 ? LimitTone.Ok : view.Items.Max(i => i.Tone);
    }

    private string _limitsText = "";
    private LimitTone _limitsTone = LimitTone.Ok;

    /// <summary>The compact limits line as drawn ("" when hidden).</summary>
    public string LimitsText => _limitsRow is { Visible: true } ? _limitsText : "";

    /// <summary>The craft summary pill's tooltip (the limits with their buildings and the reasons).</summary>
    public string LimitsTooltip => _statsPill?.TooltipText ?? "";

    /// <summary>The craft summary pill (top left; plan 716: the tool row keeps clear of it).</summary>
    public Control? StatsPill => _statsPill;

    /// <summary>True while a limit is exceeded (a figure drawn in the danger colour).</summary>
    public bool LimitsOver => _limitsRow is { Visible: true } && _limitsTone == LimitTone.Over;

    /// <summary>True while a limit is near but not exceeded (a figure drawn in the warning colour).</summary>
    public bool LimitsNear => _limitsRow is { Visible: true } && _limitsTone == LimitTone.Near;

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
            PlaceholderText = Txt.Get("#PERI_ed_ship_name"),
            CustomMinimumSize = new Vector2(UiTheme.Px(UiTheme.EditorNameFieldWidth), 0),
        };
        _name.AddThemeFontSizeOverride("font_size", UiTheme.PxI(UiTheme.FontBody));
        WireNameField(_name);
        row.AddChild(_name);
        _save = Button(Txt.Get("#PERI_ed_save"), Txt.Get("#PERI_ed_save_tip"), () => SaveRequested?.Invoke(ShipName));
        _load = Button(Txt.Get("#PERI_ed_load"), Txt.Get("#PERI_ed_load_tip"), () => LoadRequested?.Invoke());
        _launch = Button(_launchCaption, Txt.Get("#PERI_ed_launch_tip"), () =>
        {
            // A press that was held long enough to open the site list is not a launch.
            if (_suppressLaunch)
            {
                _suppressLaunch = false;
                return;
            }
            LaunchRequested?.Invoke();
        });
        _return = Button(Txt.Get("#PERI_ed_return"), Txt.Get("#PERI_ed_return_tip"), () => ReturnRequested?.Invoke());
        _crew = Button(Txt.Get("#PERI_ed_crew"), Txt.Get("#PERI_ed_crew_tip"), () => CrewRequested?.Invoke());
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
        _actions = Button(Txt.Get("#PERI_ed_groups"), "", () => ActionGroupsRequested?.Invoke());
        _actions.CustomMinimumSize = new Vector2(UiTheme.Px(UiTheme.EditorButtonWidth), UiTheme.Px(UiTheme.ActionButtonHeight));
        SetActionGroupsMode(false);
        row.AddChild(_actions);
        row.AddChild(_save);
        row.AddChild(_load);
        row.AddChild(_crew);
        _contracts = Button(Txt.Get("#PERI_ed_contracts"), Txt.Get("#PERI_ed_contracts_tip"), () => ContractsRequested?.Invoke());
        _contracts.Visible = false;
        row.AddChild(_contracts);
        row.AddChild(_launch);
        row.AddChild(_return);

        var panel = UiKit.Panel(row);
        ModReservedHud.Add(panel); // plan 2036: the bar's panel (the control itself covers the screen) is what a mod window first shown over it moves off
        panel.Name = "TopBar";
        panel.MouseFilter = MouseFilterEnum.Stop;
        panel.SetAnchorsPreset(LayoutPreset.CenterTop);
        panel.GrowHorizontal = GrowDirection.Both;
        panel.OffsetTop = UiTheme.Px(UiTheme.EditorTopBarTop);
        AddChild(panel);
        // Plan 713: on a narrow window the ship-name field gives up width so the bar stays inside the screen (it grows back when there is room).
        void FitWidth()
        {
            var baseWidth = UiTheme.Px(UiTheme.EditorNameFieldWidth);
            var current = _name!.CustomMinimumSize.X;
            var available = GetViewportRect().Size.X - UiTheme.Px(UiTheme.Gap * 2f);
            var needed = panel.GetCombinedMinimumSize().X - current; // everything but the name field
            var wanted = Mathf.Clamp(available - needed, UiTheme.Px(60f), baseWidth);
            if (Mathf.Abs(wanted - current) > 0.5f)
                _name.CustomMinimumSize = new Vector2(wanted, 0);
        }
        panel.MinimumSizeChanged += () => Callable.From(FitWidth).CallDeferred();
        GetViewport().SizeChanged += () => Callable.From(FitWidth).CallDeferred();
        Callable.From(FitWidth).CallDeferred();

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
        statsLabel.HorizontalAlignment = HorizontalAlignment.Left;
        // Plan 491: the facility limits are a second line of this pill.
        statsPill.RemoveChild(statsLabel);
        var statsColumn = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        statsColumn.AddThemeConstantOverride("separation", 0);
        statsColumn.AddChild(statsLabel);
        _limitsRow = new HBoxContainer { Name = "LimitsRow", MouseFilter = MouseFilterEnum.Ignore, Visible = false };
        _limitsRow.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap * 0.8f));
        statsColumn.AddChild(_limitsRow);
        statsPill.AddChild(statsColumn);
        _statsPill = statsPill;
        AddChild(statsPill);
        Career.SetAnchorsPreset(LayoutPreset.TopRight);
        Career.GrowHorizontal = GrowDirection.Begin;
        Career.OffsetRight = -UiTheme.Px(UiTheme.Margin);
        Career.OffsetTop = UiTheme.Px(UiTheme.EditorToolStripTop);
        AddChild(Career);
    }

    /// <summary>The career bar in the top right corner (funds, science and reputation of the game, the converting marker); hidden in sandbox.</summary>
    public CareerBar Career { get; } = new();

    /// <summary>Plan 427: where the career bar reads what it shows from (the editor sets it to the session's summary); null shows nothing.</summary>
    public Func<Periapsis.Sim.Presentation.CareerSummary>? CareerSource { get; set; }

    public override void _Process(double delta)
    {
        if (CareerSource is { } source)
            Career.Poll(source, delta);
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
