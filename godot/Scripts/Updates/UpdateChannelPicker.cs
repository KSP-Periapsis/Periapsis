// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Godot;
using Periapsis.GodotHead.Ui;
using Periapsis.Sim.Updates;
using Txt = Periapsis.Data.Localization.OwnText;

namespace Periapsis.GodotHead.Updates;

/// <summary>
/// The channel picker (plan 1602), the Settings page's answer to Steam's Betas tab: a window listing Stable, Dev and the experimental channels that asked to be listed (their
/// <c>channel.json</c> says <c>listed: true</c>), each with its description, newest version, build date and size for this system, a radio mark for the one followed and a Switch button.
/// A channel that is not listed is hidden, not protected: typing its code in the box at the bottom looks it up in the releases the last check already fetched. A channel with no build for this
/// system is shown greyed. Switching to or from an experimental channel replaces the installed build, so it asks first (what happens, that the game restarts, the saves warning); choosing
/// between Stable and Dev only changes the preference. All logic (what the rows are, what a choice does) is in <c>sim/Updates</c> (<see cref="ChannelListing"/>); this class only draws it.
/// </summary>
public sealed partial class UpdateChannelPicker : DraggablePanel
{
    private const float Width = 660f;
    private const float RowsHeight = 300f;

    private readonly UpdateService _service;
    private readonly Dictionary<string, Control> _rowNodes = new(StringComparer.Ordinal);
    private VBoxContainer _rows = null!;
    private VBoxContainer _listView = null!;
    private VBoxContainer _confirmView = null!;
    private Label _status = null!;
    private Label _codeMessage = null!;
    private LineEdit _code = null!;
    private Button _codeGo = null!;
    private Button _refresh = null!;
    private ProgressBar _bar = null!;
    private Label _confirmTitle = null!;
    private Label _confirmBody = null!;
    private Button _confirmYes = null!;
    private Button _confirmNo = null!;
    private string? _codeId;
    private ChannelRow? _pending;
    private string _signature = "";
    private bool _started;

    public UpdateChannelPicker(UpdateService service)
    {
        _service = service;
        Name = "UpdateChannelPicker";
        WindowKey = "update-channels";
        CloseOnEscape = true;
        MouseFilter = MouseFilterEnum.Stop;
        Theme = UiKit.BuildTheme();
        AddThemeStyleboxOverride("panel", UiKit.WindowStyle());
        CustomMinimumSize = new Vector2(UiTheme.Px(Width), 0);
        Build();
    }

    /// <summary>
    /// Opens the picker over the whole game (a layer above the settings window) and starts a check for the list when none was made yet. Closing it removes the layer.
    /// </summary>
    public static UpdateChannelPicker Open(Node anchor, UpdateService service)
    {
        var layer = new CanvasLayer { Layer = 96, Name = "UpdateChannelPickerLayer" };
        var picker = new UpdateChannelPicker(service);
        layer.AddChild(picker);
        anchor.GetTree().Root.AddChild(layer);
        picker.VisibilityChanged += () =>
        {
            if (!picker.Visible && GodotObject.IsInstanceValid(layer))
                layer.QueueFree();
        };
        Godot.Callable.From(picker.Place).CallDeferred();
        return picker;
    }

    /// <summary>The ids of the rows shown, in order.</summary>
    public IReadOnlyList<string> RowIds => _rows.GetChildren().OfType<Control>().Select(c => c.Name.ToString().Replace("Row_", "", StringComparison.Ordinal)).ToList();

    /// <summary>All the text of a row (name, description, version line, status), joined with newlines; empty for a row that is not shown.</summary>
    public string RowText(string id) => _rowNodes.TryGetValue(id, out var row) ? string.Join("\n", Labels(row).Select(l => l.Text)) : "";

    /// <summary>The Switch button of a row, or null for a row without one (the followed channel, a channel with no build for this system).</summary>
    public Button? SwitchButton(string id) => _rowNodes.TryGetValue(id, out var row) ? row.FindChild("Switch_" + id, true, false) as Button : null;

    /// <summary>True for a row drawn greyed (no build for this system).</summary>
    public bool RowGreyed(string id) => _rowNodes.TryGetValue(id, out var row) && row.Modulate.A < 0.9f;

    /// <summary>The "Enter a channel code" box.</summary>
    public LineEdit CodeBox => _code;

    /// <summary>The look-up button beside the code box.</summary>
    public Button CodeGoButton => _codeGo;

    /// <summary>The refresh button.</summary>
    public Button RefreshButton => _refresh;

    /// <summary>The line under the code box (the answer to a look-up).</summary>
    public string CodeMessage => _codeMessage.Text;

    /// <summary>The status line under the title (a check's result, a failure, the progress).</summary>
    public string StatusText => _status.Text;

    /// <summary>True while the confirm question is shown instead of the list.</summary>
    public bool Confirming => _confirmView.Visible;

    /// <summary>The confirm question's text (title, then body).</summary>
    public string ConfirmText => _confirmTitle.Text + "\n" + _confirmBody.Text;

    /// <summary>The confirm question's Switch button.</summary>
    public Button ConfirmYes => _confirmYes;

    /// <summary>The confirm question's Cancel button.</summary>
    public Button ConfirmNo => _confirmNo;

    private void Build()
    {
        var column = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, SizeFlagsVertical = SizeFlags.ExpandFill };
        column.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.WindowSectionGap));
        _refresh = UiKit.GlyphButton("ChannelRefresh", Txt.Get("#PERI_upd_channel_refresh_tip"), false, (icon, _, s, tint) => DrawRefresh(icon, s, tint));
        _refresh.Pressed += () => _service.Check(manual: true);
        column.AddChild(UiKit.TitleBar(this, Txt.Get("#PERI_upd_channel_title"), out _, _refresh));

        _status = UiKit.Text("", UiTheme.FontBody, UiTheme.TextDim);
        _status.Name = "ChannelStatus";
        _status.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _status.CustomMinimumSize = new Vector2(UiTheme.Px(Width - 40f), 0);
        column.AddChild(_status);
        _bar = UiKit.Bar(0);
        _bar.Visible = false;
        column.AddChild(_bar);

        _listView = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, Name = "ChannelList", SizeFlagsVertical = SizeFlags.ExpandFill };
        _listView.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.WindowSectionGap));
        _rows = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, Name = "Rows", SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _rows.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap));
        var scroll = UiKit.Scroll(_rows, 80f);
        scroll.CustomMinimumSize = new Vector2(0, UiTheme.Px(RowsHeight));
        scroll.SizeFlagsVertical = SizeFlags.ExpandFill;
        _listView.AddChild(scroll);
        _listView.AddChild(UiKit.HorizontalDivider());

        var codeRow = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        codeRow.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap));
        _code = new LineEdit
        {
            Name = "ChannelCode", PlaceholderText = Txt.Get("#PERI_upd_channel_code_hint"), MaxLength = UpdateChannelId.MaxLength + 8, SizeFlagsHorizontal = SizeFlags.ExpandFill,
            CustomMinimumSize = new Vector2(0, UiTheme.Px(UiTheme.ActionButtonHeight)),
        };
        _code.TextSubmitted += _ => LookUp();
        _codeGo = UiKit.GlyphButton("ChannelCodeGo", Txt.Get("#PERI_upd_channel_code_tip"), false, (icon, _, s, tint) => DrawGo(icon, s, tint));
        _codeGo.Pressed += LookUp;
        codeRow.AddChild(_code);
        codeRow.AddChild(_codeGo);
        _listView.AddChild(codeRow);
        _codeMessage = UiKit.Text("", UiTheme.FontCaption, UiTheme.TextDim);
        _codeMessage.Name = "ChannelCodeMessage";
        _codeMessage.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _codeMessage.CustomMinimumSize = new Vector2(UiTheme.Px(Width - 40f), 0);
        _listView.AddChild(_codeMessage);
        column.AddChild(_listView);

        _confirmView = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, Name = "ChannelConfirm", Visible = false };
        _confirmView.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.WindowSectionGap));
        _confirmTitle = UiKit.Text("", UiTheme.FontHeading);
        _confirmTitle.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _confirmBody = UiKit.Text("", UiTheme.FontBody);
        _confirmBody.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _confirmBody.CustomMinimumSize = new Vector2(UiTheme.Px(Width - 40f), 0);
        var buttons = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        buttons.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap));
        _confirmYes = UiKit.ActionButton(Txt.Get("#PERI_upd_channel_confirm_yes"));
        _confirmYes.Name = "ChannelConfirmYes";
        _confirmYes.Pressed += ConfirmSwitch;
        _confirmNo = UiKit.ActionButton(Txt.Get("#PERI_upd_channel_cancel"));
        _confirmNo.Name = "ChannelConfirmNo";
        _confirmNo.Pressed += CancelConfirm;
        buttons.AddChild(_confirmYes);
        buttons.AddChild(_confirmNo);
        _confirmView.AddChild(_confirmTitle);
        _confirmView.AddChild(_confirmBody);
        _confirmView.AddChild(buttons);
        column.AddChild(_confirmView);
        AddChild(column);
    }

    public override void _Ready()
    {
        _service.StateChanged += OnState;
        TreeExiting += () => _service.StateChanged -= OnState;
        Refresh();
        if (!_started)
        {
            _started = true;
            // The list comes from the last check; one is made now when none was (the player opened the picker before any check ran).
            if (_service.Listing.Channels.Count == 0 && _service.Listing.Stable is null && _service.Listing.Dev is null)
                _service.Check(manual: true);
        }
    }

    /// <summary>Sizes and places the window (deferred one frame, once its contents are laid out).</summary>
    public void Place()
    {
        var view = GetViewport().GetVisibleRect().Size;
        FitToScreen(new Vector2(UiTheme.Px(Width), Mathf.Min(view.Y * 0.8f, UiTheme.Px(RowsHeight + 190f))), new Vector2(UiTheme.Px(Width), UiTheme.Px(240f)));
    }

    private void OnState()
    {
        Refresh();
        _bar.Visible = _service.Phase is UpdatePhase.Downloading;
        _bar.Value = _service.Progress;
    }

    /// <summary>Rebuilds the rows and the status line from the service (only when what they show changed).</summary>
    public void Refresh()
    {
        var busy = _service.Phase is UpdatePhase.Checking or UpdatePhase.Downloading or UpdatePhase.Preparing or UpdatePhase.Restarting;
        var text = _service.Message;
        if (_service.Phase == UpdatePhase.Downloading)
            text += " " + Mathf.RoundToInt((float)(_service.Progress * 100.0)) + " %";
        if (!_service.Updatable)
            text = Txt.Get("#PERI_upd_dev_build");
        _status.Text = text;
        _status.AddThemeColorOverride("font_color", _service.MessageIsError ? UiTheme.Danger : UiTheme.TextDim);
        _refresh.Disabled = busy || !_service.Updatable;
        var rows = _service.ChannelRows(_codeId);
        var sb = new StringBuilder();
        sb.Append(busy).Append('|').Append(_service.FollowedChannel).Append('|').Append(_service.InstalledChannel).Append('|').Append(rows.Count == 0 ? "-" : "");
        foreach (var r in rows)
            sb.Append(r.Id).Append(':').Append(r.Version).Append(':').Append(r.Available).Append(':').Append(r.Title).Append(':').Append(r.Ended).Append(':').Append(r.Description).Append(';');
        if (sb.ToString() == _signature)
            return;
        _signature = sb.ToString();
        foreach (var child in _rows.GetChildren())
            child.QueueFree();
        _rowNodes.Clear();
        foreach (var row in rows)
        {
            var node = BuildRow(row, busy);
            _rows.AddChild(node);
            _rowNodes[row.Id] = node;
        }
    }

    private Control BuildRow(ChannelRow row, bool busy)
    {
        var kind = _service.SwitchKindFor(row.Id);
        var box = new PanelContainer { Name = "Row_" + row.Id, SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore };
        box.AddThemeStyleboxOverride("panel", UiKit.PanelStyle(row.Current));
        if (!row.Available)
            box.Modulate = new Color(1f, 1f, 1f, 0.55f);
        var line = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        line.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap * 1.5f));
        line.AddChild(RadioMark(row.Current));

        var text = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        var head = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        head.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap));
        var name = UiKit.Text(row.Kind switch
        {
            ChannelRowKind.Stable => Txt.Get("#PERI_upd_channel_stable_name"),
            ChannelRowKind.Dev => Txt.Get("#PERI_upd_channel_dev_name"),
            _ => row.Title,
        }, UiTheme.FontBody);
        name.Name = "Name";
        head.AddChild(name);
        if (row.Ended)
            head.AddChild(UiKit.Text(Txt.Get("#PERI_upd_channel_ended_tag"), UiTheme.FontCaption, UiTheme.Danger));
        text.AddChild(head);
        var description = row.Kind switch
        {
            ChannelRowKind.Stable => Txt.Get("#PERI_upd_channel_stable_desc"),
            ChannelRowKind.Dev => Txt.Get("#PERI_upd_channel_dev_desc"),
            _ => row.Description,
        };
        if (description.Length > 0)
            text.AddChild(Wrapped(description, UiTheme.FontCaption, UiTheme.TextDim, "Description"));
        var meta = Meta(row);
        if (meta.Length > 0)
            text.AddChild(Wrapped(meta, UiTheme.FontCaption, UiTheme.TextDim, "Meta"));
        line.AddChild(text);

        Control action;
        if (!row.Available)
        {
            action = UiKit.Text(Txt.Get("#PERI_upd_channel_unavailable_here"), UiTheme.FontCaption, UiTheme.TextDim);
            ((Label)action).Name = "Unavailable";
        }
        else if (kind == ChannelSwitchKind.None)
        {
            action = UiKit.Text(Txt.Get("#PERI_upd_channel_current"), UiTheme.FontCaption, UiTheme.Accent);
            ((Label)action).Name = "CurrentMark";
        }
        else
        {
            var back = row.Kind == ChannelRowKind.Stable && UpdateChannelId.IsExperimental(_service.InstalledChannel);
            var button = UiKit.ActionButton(Txt.Get(back ? "#PERI_upd_channel_switch_back" : "#PERI_upd_channel_switch"));
            button.Name = "Switch_" + row.Id;
            button.SizeFlagsHorizontal = SizeFlags.ShrinkEnd;
            button.CustomMinimumSize = new Vector2(UiTheme.Px(back ? 190f : 110f), UiTheme.Px(UiTheme.ActionButtonHeight));
            button.Disabled = busy;
            button.Pressed += () => OnSwitch(row);
            action = button;
        }
        action.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        line.AddChild(action);
        box.AddChild(line);
        return box;
    }

    private static Control RadioMark(bool on)
    {
        var size = UiTheme.Px(16f);
        var mark = new Control { CustomMinimumSize = new Vector2(size, size), MouseFilter = MouseFilterEnum.Ignore, SizeFlagsVertical = SizeFlags.ShrinkCenter, Name = "RadioMark" };
        mark.Draw += () =>
        {
            var c = mark.Size * 0.5f;
            var r = Mathf.Min(mark.Size.X, mark.Size.Y) * 0.42f;
            mark.DrawArc(c, r, 0f, Mathf.Tau, 28, on ? UiTheme.Accent : UiTheme.TextDim, Mathf.Max(1.5f, size * 0.1f), true);
            if (on)
                mark.DrawCircle(c, r * 0.55f, UiTheme.Accent);
        };
        return mark;
    }

    private static Label Wrapped(string text, int size, Color color, string name)
    {
        var label = UiKit.Text(text, size, color);
        label.Name = name;
        label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        label.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        label.CustomMinimumSize = new Vector2(UiTheme.Px(Width * 0.5f), 0);
        return label;
    }

    private static string Meta(ChannelRow row)
    {
        var parts = new List<string>();
        if (row.Version is { } v)
            parts.Add(Txt.Get("#PERI_upd_channel_version", v.ToString()));
        if (row.PublishedUtc is { } built)
            parts.Add(Txt.Get("#PERI_upd_channel_built", built.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)));
        if (row.Size > 0)
            parts.Add(FormatSize(row.Size));
        return string.Join("  |  ", parts);
    }

    private static string FormatSize(long bytes) => bytes < 104858 ? "< 0.1 MB" : (bytes / 1048576.0).ToString("0.#", CultureInfo.InvariantCulture) + " MB";

    private static IEnumerable<Label> Labels(Node node)
    {
        if (node is Label label)
            yield return label;
        foreach (var child in node.GetChildren())
            foreach (var found in Labels(child))
                yield return found;
    }

    /// <summary>What pressing Switch on a row does: a preference change goes straight through; replacing the build asks first.</summary>
    public void OnSwitch(ChannelRow row)
    {
        var kind = _service.SwitchKindFor(row.Id);
        if (kind == ChannelSwitchKind.None)
            return;
        if (kind == ChannelSwitchKind.Preference)
        {
            _service.SwitchTo(row.Id);
            return;
        }
        _pending = row;
        var title = row.Kind switch
        {
            ChannelRowKind.Stable => Txt.Get("#PERI_upd_channel_stable_name"),
            ChannelRowKind.Dev => Txt.Get("#PERI_upd_channel_dev_name"),
            _ => row.Title,
        };
        _confirmTitle.Text = Txt.Get("#PERI_upd_channel_confirm_title", title);
        var body = new StringBuilder();
        if (row.Kind == ChannelRowKind.Experimental)
            body.Append(Txt.Get("#PERI_upd_channel_confirm_experimental", title)).Append("\n\n");
        body.Append(Txt.Get("#PERI_upd_channel_confirm_what", row.Version?.ToString() ?? "", row.Size > 0 ? FormatSize(row.Size) : "?")).Append("\n\n");
        body.Append(Txt.Get("#PERI_upd_channel_confirm_saves"));
        _confirmBody.Text = body.ToString();
        _listView.Visible = false;
        _confirmView.Visible = true;
    }

    private void ConfirmSwitch()
    {
        if (_pending is { } row)
            _service.SwitchTo(row.Id);
        CancelConfirm();
    }

    private void CancelConfirm()
    {
        _pending = null;
        _confirmView.Visible = false;
        _listView.Visible = true;
    }

    /// <summary>Looks the typed code up in the releases the last check fetched; a hit is shown as a row (listed or not) for as long as the picker is open.</summary>
    public void LookUp()
    {
        var code = _code.Text.Trim();
        if (code.Length == 0)
            return;
        _codeMessage.Text = "";
        _service.LookUpCode(code, id =>
        {
            if (!IsInsideTree())
                return;
            if (id is null)
            {
                _codeMessage.Text = Txt.Get("#PERI_upd_channel_code_unknown");
                _codeMessage.AddThemeColorOverride("font_color", UiTheme.Danger);
                return;
            }
            _codeId = id;
            _codeMessage.Text = Txt.Get("#PERI_upd_channel_code_found", id);
            _codeMessage.AddThemeColorOverride("font_color", UiTheme.TextDim);
            _signature = "";
            Refresh();
        });
    }

    private static void DrawRefresh(Control icon, float s, Color tint)
    {
        var line = Mathf.Max(1.5f, s * 0.1f);
        var centre = new Vector2(s * 0.5f, s * 0.5f);
        var r = s * 0.36f;
        const float start = 0.35f;
        var end = Mathf.Tau * 0.92f;
        icon.DrawArc(centre, r, start, end, 24, tint, line, true);
        var tip = centre + new Vector2(Mathf.Cos(end), Mathf.Sin(end)) * r;
        var tangent = new Vector2(-Mathf.Sin(end), Mathf.Cos(end));
        var normal = new Vector2(Mathf.Cos(end), Mathf.Sin(end));
        var head = s * 0.2f;
        icon.DrawColoredPolygon(new[] { tip + tangent * head, tip - tangent * head * 0.2f + normal * head, tip - tangent * head * 0.2f - normal * head }, tint);
    }

    private static void DrawGo(Control icon, float s, Color tint)
    {
        var line = Mathf.Max(1.5f, s * 0.12f);
        var y = s * 0.5f;
        icon.DrawLine(new Vector2(s * 0.08f, y), new Vector2(s * 0.66f, y), tint, line, true);
        icon.DrawColoredPolygon(new[] { new Vector2(s * 0.62f, y - s * 0.3f), new Vector2(s * 0.62f, y + s * 0.3f), new Vector2(s * 0.94f, y) }, tint);
    }
}
