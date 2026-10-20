// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;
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
    private const float ListWidth = 330f, RewardWidth = 290f;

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
    private readonly Dictionary<int, Button> _rowButtons = new();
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
        MouseFilter = MouseFilterEnum.Stop;
        Visible = false;
        Name = "MissionControlWindow";
        AddThemeStyleboxOverride("panel", UiKit.PanelStyle(active: true));
        CustomMinimumSize = new Vector2(UiTheme.Px(MinWidth), 0);

        var column = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, SizeFlagsVertical = SizeFlags.ExpandFill };
        column.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.WindowSectionGap));
        var bar = new HBoxContainer { MouseFilter = MouseFilterEnum.Stop };
        var heading = UiKit.Text("MISSION CONTROL", UiTheme.FontHeading, UiTheme.Text);
        heading.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        bar.AddChild(heading);
        _limit = UiKit.Text("", UiTheme.FontCaption, UiTheme.TextDim);
        _limit.Name = "Limit";
        _limit.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        bar.AddChild(_limit);
        var close = new Button { Text = "X", TooltipText = "Close", FocusMode = FocusModeEnum.None, Name = "Close", CustomMinimumSize = new Vector2(UiTheme.Px(UiTheme.TitleButtonWidth), UiTheme.Px(UiTheme.WarpButtonHeight)) };
        close.Pressed += () => Visible = false;
        bar.AddChild(close);
        Handle = bar;
        column.AddChild(bar);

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
        _filter = new OptionButton { Name = "TypeFilter", FocusMode = FocusModeEnum.None, TooltipText = "Show one kind of contract" };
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
        detailScroll.CustomMinimumSize = new Vector2(UiTheme.Px(300f), UiTheme.Px(300f));
        panes.AddChild(detailScroll);

        var right = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        right.CustomMinimumSize = new Vector2(UiTheme.Px(RewardWidth), 0);
        right.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.WindowSectionGap));
        right.AddChild(UiKit.Section("Rewards"));
        _rewards = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, Name = "Rewards" };
        _rewards.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap));
        right.AddChild(_rewards);
        _accept = UiKit.ActionButton("Accept", "Take the contract on");
        _accept.Name = "Accept";
        _accept.Pressed += () => Act(() => _model.Accept(_selected));
        right.AddChild(_accept);
        _acceptNote = Note("AcceptNote");
        right.AddChild(_acceptNote);
        _decline = UiKit.ActionButton("Decline", "Turn the offer down");
        _decline.Name = "Decline";
        _decline.Pressed += () => Act(() => _model.Decline(_selected));
        right.AddChild(_decline);
        _declineNote = Note("DeclineNote");
        right.AddChild(_declineNote);
        _cancel = UiKit.ActionButton("Cancel contract", "Give the contract up");
        _cancel.Name = "Cancel";
        _cancel.Pressed += () => Act(() => _model.Cancel(_selected));
        right.AddChild(_cancel);
        _cancelNote = Note("CancelNote");
        right.AddChild(_cancelNote);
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
        var size = new Vector2(
            Mathf.Clamp(view.X * ScreenShare, UiTheme.Px(MinWidth), UiTheme.Px(MaxWidth)),
            Mathf.Clamp(view.Y * ScreenShare, UiTheme.Px(MinHeight), UiTheme.Px(MaxHeight)));
        size.X = Mathf.Min(size.X, view.X - UiTheme.Px(UiTheme.Margin));
        size.Y = Mathf.Min(size.Y, view.Y - UiTheme.Px(UiTheme.Margin));
        CustomMinimumSize = new Vector2(Mathf.Min(UiTheme.Px(MinWidth), size.X), 0);
        Size = size;
        if (!Moved)
            Position = ((view - size) * 0.5f).Round();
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
        _limit.Text = _model.LimitLine + (string.IsNullOrEmpty(_model.ReputationLine) ? "" : "    " + _model.ReputationLine);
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
                if (_rowPrefix.TryGetValue(r.Id, out var prefix) && _rowButtons.TryGetValue(r.Id, out var button) && button.Text != prefix + r.Chip)
                    button.Text = prefix + r.Chip;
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
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                CustomMinimumSize = new Vector2(UiTheme.Px(ListWidth - 20f), UiTheme.Px(UiTheme.ActionButtonHeight) * 1.9f),
                TooltipText = row.Agent,
            };
            button.AddThemeFontSizeOverride("font_size", UiTheme.PxI(UiTheme.FontBody));
            // Plan 426: the issuing agency's logo from the install, small, at the row's left.
            if (AgencyLogos.Texture(row.LogoUrl) is { } logo)
            {
                button.Icon = logo;
                button.ExpandIcon = true;
                button.AddThemeConstantOverride("icon_max_width", UiTheme.PxI(LogoRowPixels));
                _rowLogos++;
            }
            var prefix = row.Title + "\n" + row.Type + (row.Prestige == ContractPrestige.Trivial || row.IsMilestone ? "" : ", " + row.Prestige) + "  -  ";
            var text = prefix + row.Chip;
            button.Text = text;
            var id = row.Id;
            button.Pressed += () => Select(id);
            _list.AddChild(button);
            _rowButtons[row.Id] = button;
            _rowPrefix[row.Id] = prefix;
            _rowTexts.Add(text);
        }
    }

    private void BuildDetail(bool force)
    {
        var detail = _selected >= 0 ? _model.DetailOf(_selected) : null;
        var signature = detail is null ? "" : string.Join("\n", new[] { detail.Id.ToString(CultureInfo.InvariantCulture), detail.State.ToString(), detail.Briefing }
            .Concat(detail.Parameters.Select(p => p.Mark + p.Text + string.Join("/", p.Lines)))
            .Concat(detail.Deadlines).Concat(detail.Rewards.Select(r => r.Label + r.Funds + r.Science + r.Reputation)).Append(detail.AcceptRefusal ?? "").Append(detail.DeclineNote).Append(detail.CancelNote));
        if (!force && signature == _detailSignature)
            return;
        _detailSignature = signature;
        Clear(_detail);
        Clear(_rewards);
        _detailLines.Clear();
        _rewardLines.Clear();
        if (detail is null)
        {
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
        Line(titles, detail.Title, UiTheme.FontHeading, UiTheme.Text, "Title");
        Line(titles, detail.Agent + "  -  " + detail.Type + (detail.Prestige == "Trivial" || detail.Type == "Milestone" ? "" : "  -  " + detail.Prestige), UiTheme.FontCaption, UiTheme.TextDim, "Agent");
        header.AddChild(titles);
        _detail.AddChild(header);
        Line(_detail, _session.ContractTexts.Render(ContractTextKeys.Briefing), UiTheme.FontCaption, UiTheme.TextDim, null);
        Line(_detail, detail.Briefing, UiTheme.FontBody, UiTheme.Text, "Briefing");
        if (detail.Outcome is { Length: > 0 } outcome)
            Line(_detail, outcome, UiTheme.FontBody, UiTheme.TextDim, "Outcome");
        Line(_detail, _session.ContractTexts.Render(ContractTextKeys.Objectives), UiTheme.FontCaption, UiTheme.TextDim, null);
        foreach (var p in detail.Parameters)
        {
            Line(_detail, p.Mark + "  " + p.Text, UiTheme.FontBody, p.State == Periapsis.Sim.Contracts.ParameterState.Failed ? UiTheme.TextDim : UiTheme.Text, "Parameter");
            foreach (var extra in p.Lines)
                Line(_detail, "        " + extra, UiTheme.FontCaption, UiTheme.TextDim, "ParameterLine");
        }
        foreach (var d in detail.Deadlines)
            Line(_detail, d, UiTheme.FontCaption, UiTheme.TextDim, "Deadline");
        foreach (var r in detail.Rewards)
        {
            var parts = new List<string>();
            if (r.Funds != "-")
                parts.Add(r.Funds + " funds");
            if (r.Science != "-")
                parts.Add(r.Science + " science");
            if (r.Reputation != "-")
                parts.Add(r.Reputation + " reputation");
            Line(_rewards, r.Label, UiTheme.FontCaption, UiTheme.TextDim, "RewardLabel", track: false);
            Line(_rewards, parts.Count == 0 ? "nothing" : string.Join("\n", parts), UiTheme.FontBody, UiTheme.Text, "RewardValue", track: false);
            _rewardLines.Add(r.Label + ": " + (parts.Count == 0 ? "nothing" : string.Join(", ", parts)));
        }
        _accept.Visible = detail.State == ContractState.Offered;
        _decline.Visible = detail.State == ContractState.Offered;
        _cancel.Visible = detail.State == ContractState.Active;
        _accept.Disabled = !detail.CanAccept;
        _accept.TooltipText = detail.AcceptRefusal ?? "Take the contract on";
        _acceptNote.Text = detail.State == ContractState.Offered ? detail.AcceptRefusal ?? "" : "";
        _declineNote.Text = detail.State == ContractState.Offered ? detail.DeclineNote : "";
        _cancelNote.Text = detail.State == ContractState.Active ? detail.CancelNote : "";
        _accept.Text = _session.ContractTexts.Render(ContractTextKeys.AcceptButton);
        _decline.Text = _session.ContractTexts.Render(ContractTextKeys.DeclineButton);
        _cancel.Text = _session.ContractTexts.Render(ContractTextKeys.CancelButton);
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
