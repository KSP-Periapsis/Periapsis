// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;
using Txt = Periapsis.Data.Localization.OwnText;
using System.Globalization;
using System.Linq;
using Godot;
using Periapsis.Sim.Contracts;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead.Ui;

/// <summary>
/// Mission Control (plan 422, career step 10): the Available, Active and Archive lists on the left, the selected contract's briefing, parameters and deadlines in the middle, its reward panel and the
/// Accept, Decline and Cancel buttons on the right. A movable window (key <c>mission-control</c>). It decides nothing: rows, words, previews and refusals are <see cref="MissionControlModel"/>'s, the actions
/// are the session's.
/// </summary>
public sealed partial class MissionControlWindow : DraggablePanel
{
    /// <summary>Share of the screen the window takes, and its smallest and largest unscaled size. [H] our choice.</summary>
    public const float ScreenShare = 0.8f, MinWidth = 900f, MaxWidth = 1500f, MinHeight = 480f, MaxHeight = 1000f;

    /// <summary>Unscaled width of the list and of the reward panel; the detail takes the rest. [H] our choice.</summary>
    private const float ListWidth = 290f, RewardWidth = 260f, DetailMinWidth = 240f;

    /// <summary>Unscaled size of an agency logo in a list row (the widest it may be) and in the detail header. [H] our choice.</summary>
    private const float LogoRowPixels = 56f, LogoDetailWidth = 128f, LogoDetailHeight = 64f;

    private int _rowLogos;
    private bool _detailLogo;

    /// <summary>Plan 426: how many rows of the list show an agency logo (for the harness).</summary>
    public int RowLogoCount => _rowLogos;

    /// <summary>Plan 426: true when the detail pane shows the issuing agency's logo (for the harness).</summary>
    public bool DetailShowsLogo => _detailLogo;

    private readonly DemoFreePlaySession _session;
    private readonly MissionControlModel _model;
    private readonly Label _limit;
    private readonly Label _blocked;
    private readonly Control _body;
    private readonly Dictionary<MissionControlTab, Button> _tabs = new();
    private readonly OptionButton _filter;
    private readonly VBoxContainer _list;
    private readonly VBoxContainer _detail;
    private readonly VBoxContainer _rewards;
    private readonly Label _listEmpty;
    private readonly Label _status;
    private readonly Button _accept;
    private readonly Button _decline;
    private readonly Button _cancel;
    private readonly Label _acceptNote;
    private readonly Label _declineNote;
    private readonly Label _cancelNote;
    private readonly Button _viewInStation;
    private readonly Dictionary<int, Button> _rowButtons = new();
    private readonly Dictionary<int, Label> _rowSub = new();
    private readonly Dictionary<int, int> _rowStars = new();
    private readonly Dictionary<int, string> _rowPrefix = new();
    private readonly List<string> _rowTexts = new();
    private readonly List<string> _detailLines = new();
    private readonly List<string> _rewardLines = new();
    private List<string> _filterTypes = new();
    private string _rowSignature = "";
    private string _detailSignature = "";
    private int _selected = -1;
    private double _since;

    public MissionControlWindow(DemoFreePlaySession session)
    {
        _session = session;
        _model = session.MissionControl;
        WindowKey = "mission-control";
        CloseOnEscape = true;
        MouseFilter = MouseFilterEnum.Stop;
        Visible = false;
        Name = "MissionControlWindow";
        AddThemeStyleboxOverride("panel", UiKit.WindowStyle());
        CustomMinimumSize = new Vector2(UiTheme.Px(MinWidth), 0);

        var column = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, SizeFlagsVertical = SizeFlags.ExpandFill };
        column.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.WindowSectionGap));
        _limit = UiKit.Text("", UiTheme.FontCaption, UiTheme.TextDim);
        _limit.Name = "Limit";
        _limit.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        column.AddChild(UiKit.TitleBar(this, Txt.Get("#PERI_mc_mission_control"), out _, _limit));

        _blocked = UiKit.Text("", UiTheme.FontBody, UiTheme.TextDim);
        _blocked.Name = "Blocked";
        _blocked.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _blocked.CustomMinimumSize = new Vector2(UiTheme.Px(MinWidth - 60f), 0);
        column.AddChild(_blocked);

        var body = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, SizeFlagsVertical = SizeFlags.ExpandFill };
        body.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.WindowSectionGap));
        _body = body;
        column.AddChild(body);

        var tabRow = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        tabRow.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap));
        foreach (var tab in new[] { MissionControlTab.Available, MissionControlTab.Active, MissionControlTab.Archive })
        {
            var button = UiKit.ActionButton(_model.TabLabel(tab), "");
            button.Name = "Tab_" + tab;
            button.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
            button.CustomMinimumSize = new Vector2(UiTheme.Px(150f), UiTheme.Px(UiTheme.ActionButtonHeight));
            var captured = tab;
            button.Pressed += () => SelectTab(captured);
            _tabs[tab] = button;
            tabRow.AddChild(button);
        }
        var spacer = new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore };
        tabRow.AddChild(spacer);
        _filter = new OptionButton { Name = "TypeFilter", FocusMode = FocusModeEnum.None, TooltipText = Txt.Get("#PERI_l4_mc_tip_filter") };
        _filter.AddThemeFontSizeOverride("font_size", UiTheme.PxI(UiTheme.FontBody));
        _filter.ItemSelected += index =>
        {
            _model.TypeFilter = index <= 0 || index - 1 >= _filterTypes.Count ? null : _filterTypes[(int)index - 1];
            Refresh(true);
        };
        tabRow.AddChild(_filter);
        body.AddChild(tabRow);

        var panes = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore, SizeFlagsVertical = SizeFlags.ExpandFill };
        panes.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.WindowSectionGap));

        _list = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, Name = "List", SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _list.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap));
        var listScroll = UiKit.Scroll(_list);
        listScroll.CustomMinimumSize = new Vector2(UiTheme.Px(ListWidth), UiTheme.Px(300f));
        listScroll.SizeFlagsVertical = SizeFlags.ExpandFill;
        var listColumn = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        _listEmpty = UiKit.Text("", UiTheme.FontBody, UiTheme.TextDim);
        _listEmpty.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _listEmpty.CustomMinimumSize = new Vector2(UiTheme.Px(ListWidth - 20f), 0);
        _listEmpty.Name = "ListEmpty";
        listColumn.AddChild(_listEmpty);
        listColumn.AddChild(listScroll);
        listColumn.SizeFlagsVertical = SizeFlags.ExpandFill;
        panes.AddChild(listColumn);

        _detail = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, Name = "Detail", SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _detail.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.WindowSectionGap));
        var detailScroll = UiKit.Scroll(_detail);
        detailScroll.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        detailScroll.SizeFlagsVertical = SizeFlags.ExpandFill;
        detailScroll.CustomMinimumSize = new Vector2(UiTheme.Px(DetailMinWidth), UiTheme.Px(300f));
        panes.AddChild(detailScroll);

        var right = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        right.CustomMinimumSize = new Vector2(UiTheme.Px(RewardWidth), 0);
        right.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.WindowSectionGap));
        right.AddChild(UiKit.Section(Txt.Get("#PERI_mc_rewards")));
        _rewards = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, Name = "Rewards" };
        _rewards.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap));
        // Plan 510: the rewards scroll and take the spare height; the notes and the buttons are a footer pinned to the bottom, so the
        // buttons stay at one place whatever the contract's rewards or text.
        var rewardScroll = UiKit.Scroll(_rewards);
        rewardScroll.SizeFlagsVertical = SizeFlags.ExpandFill;
        rewardScroll.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        rewardScroll.CustomMinimumSize = new Vector2(0, UiTheme.Px(120f));
        right.AddChild(rewardScroll);
        _acceptNote = Note("AcceptNote");
        right.AddChild(_acceptNote);
        _declineNote = Note("DeclineNote");
        right.AddChild(_declineNote);
        _cancelNote = Note("CancelNote");
        right.AddChild(_cancelNote);
        _accept = UiKit.ActionButton(Txt.Get("#PERI_mc_accept"), Txt.Get("#PERI_mc_take_the_contract_on"));
        _accept.Name = "Accept";
        _accept.Pressed += () => Act(() => _model.Accept(_selected));
        right.AddChild(_accept);
        _decline = UiKit.ActionButton(Txt.Get("#PERI_mc_decline"), Txt.Get("#PERI_mc_turn_the_offer_down"));
        _decline.Name = "Decline";
        _decline.Pressed += () => Act(() => _model.Decline(_selected));
        right.AddChild(_decline);
        _cancel = UiKit.ActionButton(Txt.Get("#PERI_mc_cancel_contract"), Txt.Get("#PERI_mc_give_the_contract_up"));
        _cancel.Name = "Cancel";
        _cancel.Pressed += () => Act(() => _model.Cancel(_selected));
        right.AddChild(_cancel);
        // Plan 484: a contract with survey waypoints can be looked at in the tracking station (they stand out there).
        _viewInStation = UiKit.ActionButton(Txt.Get("#PERI_mc_view_in_tracking_station"), Txt.Get("#PERI_mc_open_the_tracking_station_on_this_co"));
        _viewInStation.Name = "ViewInStation";
        _viewInStation.Visible = false;
        _viewInStation.Pressed += () =>
        {
            if (_selected >= 0)
                ViewInTrackingStationRequested?.Invoke(_selected);
        };
        right.AddChild(_viewInStation);
        right.MoveChild(_viewInStation, rewardScroll.GetIndex() + 1);
        _rewards.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        panes.AddChild(right);
        body.AddChild(panes);

        _status = UiKit.Text("", UiTheme.FontCaption, UiTheme.TextDim);
        _status.Name = "Status";
        _status.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _status.CustomMinimumSize = new Vector2(UiTheme.Px(MinWidth - 60f), 0);
        column.AddChild(_status);
        AddChild(column);
        VisibilityChanged += () =>
        {
            if (Visible)
                Refresh(true);
        };
    }

    private Label Note(string name)
    {
        var label = UiKit.Text("", UiTheme.FontCaption, UiTheme.TextDim);
        label.Name = name;
        label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        label.CustomMinimumSize = new Vector2(UiTheme.Px(RewardWidth - 10f), 0);
        return label;
    }

    // ---- what the harness reads -------------------------------------------------------------------------------------------------------

    /// <summary>The rows of the list as drawn, in order (title, type and chip).</summary>
    public IReadOnlyList<string> RowTexts => _rowTexts;

    /// <summary>The lines of the detail pane as drawn.</summary>
    public IReadOnlyList<string> DetailLines => _detailLines;

    /// <summary>The lines of the reward panel as drawn.</summary>
    public IReadOnlyList<string> RewardLines => _rewardLines;

    public string StatusText => _status.Text;

    public string LimitText => _limit.Text;

    public string BlockedText => _blocked.Visible ? _blocked.Text : "";

    public string DeclineNoteText => _declineNote.Text;

    public string CancelNoteText => _cancelNote.Text;

    public string AcceptNoteText => _acceptNote.Text;

    public int SelectedId => _selected;

    /// <summary>Plan 484: raised with the contract's id when Txt.Get("#PERI_mc_view_in_tracking_station") is pressed.</summary>
    public event System.Action<int>? ViewInTrackingStationRequested;

    /// <summary>Plan 484: the Txt.Get("#PERI_mc_view_in_tracking_station") button (shown for a contract with survey waypoints).</summary>
    public Button ViewInStationButton => _viewInStation;

    /// <summary>Plan 484: how many stars the row of a contract draws (for the harness), or 0 when the row is not in the list.</summary>
    public int RowStarCount(int id) => _rowStars.TryGetValue(id, out var stars) ? stars : 0;

    /// <summary>Plan 484: the stars drawn in the detail header (for the harness).</summary>
    public int DetailStars { get; private set; }

    /// <summary>Plan 484: the Txt.Get("#PERI_ts_set_as_target") buttons of the detail's waypoint rows (for the harness), by parameter id.</summary>
    public IReadOnlyDictionary<int, Button> WaypointTargetButtons => _waypointButtons;

    private readonly Dictionary<int, Button> _waypointButtons = new();

    /// <summary>Plan 484: opens the list the contract is in and selects it ("Open in Mission Control" of the tracking station).</summary>
    public void ShowContract(int contractId)
    {
        if (_model.TabOf(contractId) is not { } tab)
            return;
        _model.Tab = tab;
        _model.TypeFilter = null;
        _selected = contractId;
        Refresh(true);
    }

    public MissionControlTab Tab => _model.Tab;

    public Button AcceptButton => _accept;

    public Button DeclineButton => _decline;

    public Button CancelButton => _cancel;

    public Button? TabButton(MissionControlTab tab) => _tabs.TryGetValue(tab, out var b) ? b : null;

    public Button? RowButton(int id) => _rowButtons.TryGetValue(id, out var b) ? b : null;

    public IReadOnlyCollection<int> RowIds => _rowButtons.Keys;

    // ---- opening, sizing --------------------------------------------------------------------------------------------------------------

    /// <summary>Opens or closes the window (refreshing it when it opens).</summary>
    public void Toggle(bool? open = null)
    {
        Visible = open ?? !Visible;
        if (Visible)
        {
            SizeToViewport();
            Refresh(true);
        }
    }

    /// <summary>Sizes the window to most of the screen (within the limits) and, unless the player has moved it, centres it.</summary>
    public void SizeToViewport()
    {
        var view = GetViewport().GetVisibleRect().Size;
        FitToScreen(new Vector2(Mathf.Clamp(view.X * ScreenShare, UiTheme.Px(MinWidth), UiTheme.Px(MaxWidth)), Mathf.Clamp(view.Y * ScreenShare, UiTheme.Px(MinHeight), UiTheme.Px(MaxHeight))), new Vector2(UiTheme.Px(MinWidth), UiTheme.Px(MinHeight)));
    }

    public override void _Process(double delta)
    {
        if (!Visible)
            return;
        _since += delta;
        if (_since >= 1.0)
        {
            _since = 0.0;
            Refresh(false);
        }
    }

    // ---- actions ----------------------------------------------------------------------------------------------------------------------

    private void SelectTab(MissionControlTab tab)
    {
        _model.Tab = tab;
        _model.TypeFilter = null;
        _selected = -1;
        Refresh(true);
    }

    /// <summary>Opens a tab (the harness and the hub do).</summary>
    public void ShowTab(MissionControlTab tab) => SelectTab(tab);

    /// <summary>Selects a contract's row.</summary>
    public void Select(int id)
    {
        _selected = id;
        Refresh(true);
    }

    private void Act(System.Func<string> action)
    {
        if (_selected < 0)
            return;
        _status.Text = action();
        // What happened moves the contract to another list: select what is left, or nothing.
        _detailSignature = "";
        Refresh(true);
    }

    // ---- drawing ----------------------------------------------------------------------------------------------------------------------

    /// <summary>Redraws from the session. The lists are rebuilt when their rows changed (<paramref name="force"/> always); chips and the detail are kept in step.</summary>
    public void Refresh(bool force)
    {
        // Plan 2072: the header holds the contract limit only; the career bar shows the reputation.
        _limit.Text = _model.LimitLine;
        var blocked = _model.BlockedText;
        _blocked.Visible = blocked is not null;
        _blocked.Text = blocked ?? "";
        _body.Visible = blocked is null;
        if (blocked is not null)
            return;
        foreach (var kv in _tabs)
            UiKit.SetButtonLook(kv.Value, kv.Key == _model.Tab ? UiKit.ButtonLook.Active : UiKit.ButtonLook.Idle);
        if (_model.Tab == MissionControlTab.Available)
            _model.MarkListed();
        RefreshFilter();
        var rows = _model.Rows();
        var signature = _model.Tab + "|" + _model.TypeFilter + "|" + string.Join(",", rows.Select(r => r.Id + ":" + r.State));
        if (force || signature != _rowSignature)
        {
            _rowSignature = signature;
            BuildList(rows);
        }
        else
        {
            foreach (var r in rows)
            {
                if (_rowPrefix.TryGetValue(r.Id, out var prefix) && _rowSub.TryGetValue(r.Id, out var sub) && sub.Text != prefix + r.Chip)
                    sub.Text = prefix + r.Chip;
            }
        }
        if (_selected < 0 || rows.All(r => r.Id != _selected))
            _selected = rows.Count > 0 ? rows[0].Id : -1;
        foreach (var kv in _rowButtons)
            UiKit.SetButtonLook(kv.Value, kv.Key == _selected ? UiKit.ButtonLook.Active : UiKit.ButtonLook.Idle);
        BuildDetail(force);
    }

    private void RefreshFilter()
    {
        var types = _model.TypesInTab().ToList();
        if (types.SequenceEqual(_filterTypes) && _filter.ItemCount == types.Count + 1)
            return;
        _filterTypes = types;
        _filter.Clear();
        _filter.AddItem(_session.ContractTexts.Render(ContractTextKeys.AllContracts));
        var selected = 0;
        for (var i = 0; i < types.Count; i++)
        {
            _filter.AddItem(MissionControlModel.TypeLabel(types[i]));
            if (types[i] == _model.TypeFilter)
                selected = i + 1;
        }
        _filter.Select(selected);
    }

    private static void Clear(Control box)
    {
        foreach (var child in box.GetChildren())
        {
            box.RemoveChild(child);
            child.QueueFree();
        }
    }

    private void BuildList(IReadOnlyList<MissionControlRow> rows)
    {
        Clear(_list);
        _rowLogos = 0;
        _rowButtons.Clear();
        _rowSub.Clear();
        _rowStars.Clear();
        _rowPrefix.Clear();
        _rowTexts.Clear();
        _listEmpty.Visible = rows.Count == 0;
        _listEmpty.Text = rows.Count == 0
            ? _session.ContractTexts.Render(_model.Tab switch
            {
                MissionControlTab.Available => ContractTextKeys.NoOffered,
                MissionControlTab.Active => ContractTextKeys.NoActive,
                _ => ContractTextKeys.NoArchived,
            })
            : "";
        foreach (var row in rows)
        {
            var button = new Button
            {
                Name = "Row_" + row.Id.ToString(CultureInfo.InvariantCulture),
                FocusMode = FocusModeEnum.None,
                Alignment = HorizontalAlignment.Left,
                ClipText = false,
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                CustomMinimumSize = new Vector2(UiTheme.Px(ListWidth - 20f), UiTheme.Px(UiTheme.ActionButtonHeight) * 2.5f),
                TooltipText = row.Agent,
            };
            button.AddThemeFontSizeOverride("font_size", UiTheme.PxI(UiTheme.FontBody));
            // Plan 426: the issuing agency's logo from the install, small, at the row's left.
            var hasLogo = false;
            if (AgencyLogos.Texture(row.LogoUrl) is { } logo)
            {
                button.Icon = logo;
                button.ExpandIcon = true;
                button.AddThemeConstantOverride("icon_max_width", UiTheme.PxI(LogoRowPixels));
                _rowLogos++;
                hasLogo = true;
            }
            // Plan 484: the contract's number in front of its title, and its difficulty as stars under it (a milestone has neither a number nor a rating).
            var margin = new MarginContainer { MouseFilter = MouseFilterEnum.Ignore };
            margin.SetAnchorsPreset(LayoutPreset.FullRect);
            var side = UiTheme.PxI(UiTheme.Gap * 1.5f);
            margin.AddThemeConstantOverride("margin_left", hasLogo ? UiTheme.PxI(LogoRowPixels) + side * 2 : side);
            margin.AddThemeConstantOverride("margin_right", side);
            margin.AddThemeConstantOverride("margin_top", UiTheme.PxI(UiTheme.Gap * 0.5f));
            margin.AddThemeConstantOverride("margin_bottom", UiTheme.PxI(UiTheme.Gap * 0.5f));
            var column = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
            column.AddThemeConstantOverride("separation", 0);
            var title = UiKit.Text(row.NumberedTitle, UiTheme.FontBody, UiTheme.Text);
            title.Name = "Title";
            title.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            title.MaxLinesVisible = 2;
            title.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            column.AddChild(title);
            column.AddChild(new Control { SizeFlagsVertical = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore });
            var sub = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
            sub.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap));
            var stars = row.IsMilestone ? 0 : row.Stars;
            if (stars > 0)
                sub.AddChild(UiKit.Stars(stars, ContractPrestigeRules.MaxStars, UiTheme.FontCaption));
            var prefix = row.Type + "  -  ";
            var text = row.NumberedTitle + "\n" + prefix + row.Chip;
            var subLabel = UiKit.Text(prefix + row.Chip, UiTheme.FontCaption, UiTheme.TextDim);
            subLabel.Name = "Sub";
            subLabel.ClipText = true;
            subLabel.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            sub.AddChild(subLabel);
            column.AddChild(sub);
            margin.AddChild(column);
            button.AddChild(margin);
            var id = row.Id;
            button.Pressed += () => Select(id);
            _list.AddChild(button);
            _rowButtons[row.Id] = button;
            _rowSub[row.Id] = subLabel;
            _rowStars[row.Id] = stars;
            _rowPrefix[row.Id] = prefix;
            _rowTexts.Add(text);
        }
    }

    private void BuildDetail(bool force)
    {
        var detail = _selected >= 0 ? _model.DetailOf(_selected) : null;
        var signature = detail is null ? "" : string.Join("\n", new[] { detail.Id.ToString(CultureInfo.InvariantCulture), detail.State.ToString(), detail.Briefing }
            .Concat(detail.Parameters.Select(p => p.Mark + p.Text + string.Join("/", p.Lines)))
            .Concat(detail.Deadlines).Concat(detail.Rewards.Select(r => r.Label + r.Funds + r.Science + r.Reputation)).Append(detail.AcceptRefusal ?? "").Append(detail.DeclineNote).Append(detail.CancelNote)
            .Append(_session.TargetKind == TargetKind.Waypoint ? _session.TargetKey ?? "" : ""));
        if (!force && signature == _detailSignature)
            return;
        _detailSignature = signature;
        Clear(_detail);
        Clear(_rewards);
        _detailLines.Clear();
        _rewardLines.Clear();
        _waypointButtons.Clear();
        if (detail is null)
        {
            _viewInStation.Visible = false;
            _accept.Visible = _decline.Visible = _cancel.Visible = false;
            _acceptNote.Text = _declineNote.Text = _cancelNote.Text = "";
            return;
        }
        // Plan 426: the agency's logo beside the title and the issuer.
        var header = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore, Name = "Header" };
        header.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.WindowSectionGap));
        _detailLogo = false;
        if (AgencyLogos.Texture(detail.LogoUrl) is { } logo)
        {
            header.AddChild(new TextureRect
            {
                Name = "AgencyLogo",
                Texture = logo,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
                CustomMinimumSize = new Vector2(UiTheme.Px(LogoDetailWidth), UiTheme.Px(LogoDetailHeight)),
                SizeFlagsVertical = SizeFlags.ShrinkBegin,
                MouseFilter = MouseFilterEnum.Ignore,
            });
            _detailLogo = true;
        }
        var titles = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        titles.AddThemeConstantOverride("separation", 0);
        Line(titles, detail.NumberedTitle, UiTheme.FontHeading, UiTheme.Text, "Title");
        // Plan 484: the difficulty as stars beside the issuer and the type.
        var subline = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        subline.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap));
        DetailStars = detail.Type == "Milestone" ? 0 : detail.Stars;
        if (DetailStars > 0)
            subline.AddChild(UiKit.Stars(DetailStars, ContractPrestigeRules.MaxStars, UiTheme.FontBody));
        var agent = UiKit.Text(detail.Agent + "  -  " + detail.Type, UiTheme.FontCaption, UiTheme.TextDim);
        agent.Name = "Agent";
        agent.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        agent.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        subline.AddChild(agent);
        titles.AddChild(subline);
        _detailLines.Add(agent.Text);
        header.AddChild(titles);
        _detail.AddChild(header);
        _detail.AddChild(UiKit.HorizontalDivider()); // plan 636: lines between the summary's categories
        Line(_detail, _session.ContractTexts.Render(ContractTextKeys.Briefing), UiTheme.FontCaption, UiTheme.TextDim, null);
        Line(_detail, detail.Briefing, UiTheme.FontBody, UiTheme.Text, "Briefing");
        if (detail.Outcome is { Length: > 0 } outcome)
            Line(_detail, outcome, UiTheme.FontBody, UiTheme.TextDim, "Outcome");
        _detail.AddChild(UiKit.HorizontalDivider());
        Line(_detail, _session.ContractTexts.Render(ContractTextKeys.Objectives), UiTheme.FontCaption, UiTheme.TextDim, null);
        foreach (var p in detail.Parameters)
        {
            Line(_detail, p.Mark + "  " + p.Text, UiTheme.FontBody, p.State == Periapsis.Sim.Contracts.ParameterState.Failed ? UiTheme.TextDim : p.State == Periapsis.Sim.Contracts.ParameterState.Complete ? UiTheme.Good : UiTheme.Text, "Parameter");
            // Plan 486: the same condition rows as the contracts panel (situation, biome, limits); green once the parameter is complete.
            var conditionTexts = p.ConditionRows.Select(c => c.Text).ToHashSet(StringComparer.Ordinal);
            foreach (var condition in p.ConditionRows)
                Line(_detail, "        " + (condition.Met ? "[x]   " : "[ ]   ") + condition.Text, UiTheme.FontCaption, condition.Met ? UiTheme.Good : UiTheme.TextDim, "ParameterLine");
            foreach (var extra in p.Lines.Where(l => !conditionTexts.Contains(l)))
                Line(_detail, "        " + extra, UiTheme.FontCaption, UiTheme.TextDim, "ParameterLine");
            if (p.IsWaypoint)
                AddWaypointTarget(p);
        }
        if (detail.Deadlines.Count > 0)
            _detail.AddChild(UiKit.HorizontalDivider());
        foreach (var d in detail.Deadlines)
            Line(_detail, d, UiTheme.FontCaption, UiTheme.TextDim, "Deadline");
        foreach (var r in detail.Rewards)
        {
            var parts = new List<string>();
            if (r.Funds != "-")
                parts.Add(Txt.Get("#PERI_mc_x_funds", r.Funds));
            if (r.Science != "-")
                parts.Add(Txt.Get("#PERI_mc_x_science", r.Science));
            if (r.Reputation != "-")
                parts.Add(Txt.Get("#PERI_mc_x_reputation", r.Reputation));
            if (r != detail.Rewards[0])
                _rewards.AddChild(UiKit.HorizontalDivider()); // plan 636: a line between the groups (advance, completion, failure ...)
            Line(_rewards, r.Label, UiTheme.FontCaption, UiTheme.TextDim, "RewardLabel", track: false);
            // Plan 427: a gain in the gain colour, a loss in the loss colour, one line per currency (the same colours as the career bar's changes).
            if (parts.Count == 0)
                Line(_rewards, Txt.Get("#PERI_mc_nothing"), UiTheme.FontBody, UiTheme.Text, "RewardValue", track: false);
            for (var i = 0; i < parts.Count; i++)
            {
                if (i > 0)
                    _rewards.AddChild(UiKit.HorizontalDivider()); // plan 636: and between funds, science and reputation
                Line(_rewards, parts[i], UiTheme.FontBody, parts[i].StartsWith('-') ? UiTheme.Loss : UiTheme.Gain, "RewardValue", track: false);
            }
            _rewardLines.Add(r.Label + ": " + (parts.Count == 0 ? Txt.Get("#PERI_mc_nothing") : string.Join(", ", parts)));
        }
        _viewInStation.Visible = detail.HasWaypoints;
        _accept.Visible = detail.State == ContractState.Offered;
        _decline.Visible = detail.State == ContractState.Offered;
        _cancel.Visible = detail.State == ContractState.Active;
        _accept.Disabled = !detail.CanAccept;
        _accept.TooltipText = detail.AcceptRefusal ?? Txt.Get("#PERI_mc_take_the_contract_on");
        _acceptNote.Text = detail.State == ContractState.Offered ? detail.AcceptRefusal ?? "" : "";
        _declineNote.Text = detail.State == ContractState.Offered ? detail.DeclineNote : "";
        _cancelNote.Text = detail.State == ContractState.Active ? detail.CancelNote : "";
        _accept.Text = _session.ContractTexts.Render(ContractTextKeys.AcceptButton);
        _decline.Text = _session.ContractTexts.Render(ContractTextKeys.DeclineButton);
        _cancel.Text = _session.ContractTexts.Render(ContractTextKeys.CancelButton);
    }

    /// <summary>Plan 484: under a survey waypoint's lines, a button that makes it the target (or clears it when it is).</summary>
    private void AddWaypointTarget(MissionControlParameter p)
    {
        var isTarget = _session.TargetWaypoint is { } target && target.ContractId == p.ContractId && target.ParameterId == p.ParameterId;
        var button = UiKit.ActionButton(isTarget ? Txt.Get("#PERI_ts_clear_target") : Txt.Get("#PERI_ts_set_as_target"), Txt.Get("#PERI_mc_make_this_waypoint_the_target_the_na"));
        button.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        button.CustomMinimumSize = new Vector2(UiTheme.Px(150f), UiTheme.Px(UiTheme.ActionButtonHeight));
        button.Name = "WaypointTarget_" + p.ParameterId.ToString(CultureInfo.InvariantCulture);
        var contractId = p.ContractId;
        var parameterId = p.ParameterId;
        button.Pressed += () =>
        {
            if (isTarget)
            {
                _session.ClearTarget();
                _status.Text = Txt.Get("#PERI_mc_target_cleared");
            }
            else
            {
                _status.Text = _session.SetTargetWaypoint(contractId, parameterId) ?? Txt.Get("#PERI_mc_waypoint_set_as_the_target");
            }
            _detailSignature = "";
            Refresh(true);
        };
        _detail.AddChild(button);
        _waypointButtons[p.ParameterId] = button;
    }

    private void Line(VBoxContainer box, string text, int size, Color color, string? name, bool track = true)
    {
        var label = UiKit.Text(text, size, color);
        label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        label.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        label.CustomMinimumSize = new Vector2(UiTheme.Px(track ? 260f : RewardWidth - 10f), 0);
        if (name is not null)
            label.Name = name;
        box.AddChild(label);
        if (track)
            _detailLines.Add(text);
    }
}
