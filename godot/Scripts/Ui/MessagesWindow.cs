// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using Godot;
using Periapsis.Sim.Messages;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead.Ui;

/// <summary>
/// The message window (plan 364), the counterpart of the original's message app: the game's <see cref="MessageLog"/> newest first, one row per message with a category icon tinted by its
/// severity, the title, the game date, the body, a Read button while it is unread and a Delete button. The header has Read all and Clear all. A movable window
/// (<see cref="DraggablePanel"/>, key <c>messages</c>), shared by the flight's tool rail and the space centre. It reads and changes the log only; the words are the sim's
/// (<see cref="MessageTexts"/>) and the date is <see cref="TrackingStationModel.FormatUniversalTime"/>.
/// </summary>
public sealed partial class MessagesWindow : DraggablePanel
{
    /// <summary>Tallest the list grows before it scrolls, in unscaled pixels. [H] our choice (the vessels list's own 420).</summary>
    public const float MaxListHeight = 420f;

    /// <summary>Height reserved per row when sizing the list, in unscaled pixels. [H] our choice.</summary>
    public const float RowHeightEstimate = 118f;

    private readonly MessageLog _log;
    private readonly Label _header;
    private readonly Label _empty;
    private readonly VBoxContainer _rows;
    private readonly ScrollContainer _scroll;
    private readonly Button _readAll;
    private readonly Button _clearAll;
    private readonly Button _close;
    private readonly List<long> _ids = new();
    private readonly Dictionary<long, (Button? Read, Button Delete, Label Title)> _buttons = new();
    private string _shown = "";
    private bool _dirty = true;

    /// <summary>Raised when the close button is pressed (the owner hides the window and lights its button).</summary>
    public event Action? CloseRequested;

    public MessagesWindow(MessageLog log)
    {
        _log = log;
        MouseFilter = MouseFilterEnum.Stop;
        WindowKey = "messages"; // plan 363: movable, the place kept per game
        Visible = false;
        Name = "MessagesWindow";
        AddThemeStyleboxOverride("panel", UiKit.PanelStyle());
        CustomMinimumSize = new Vector2(UiTheme.Px(UiTheme.WindowWidth), 0);

        var column = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        column.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.ResourceRowGap));
        var title = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        var heading = UiKit.Text("MESSAGES", UiTheme.FontHeading, UiTheme.Text);
        heading.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        heading.MouseFilter = MouseFilterEnum.Ignore;
        title.AddChild(heading);
        _close = UiKit.IconButton(null, "X", "Close");
        _close.Name = "CloseBtn";
        _close.CustomMinimumSize = new Vector2(UiTheme.Px(UiTheme.TitleButtonWidth), UiTheme.Px(UiTheme.ActionButtonHeight));
        title.AddChild(_close);
        column.AddChild(title);
        _header = UiKit.Text("", UiTheme.FontCaption, UiTheme.TextDim);
        _header.Name = "Header";
        column.AddChild(_header);
        var actions = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        _readAll = UiKit.ActionButton("Read all", "Mark every message read");
        _readAll.Name = "ReadAllBtn";
        _clearAll = UiKit.ActionButton("Clear all", "Delete every message");
        _clearAll.Name = "ClearAllBtn";
        actions.AddChild(_readAll);
        actions.AddChild(_clearAll);
        column.AddChild(actions);
        _empty = UiKit.Text("No messages.", UiTheme.FontBody, UiTheme.TextDim);
        _empty.Name = "Empty";
        column.AddChild(_empty);
        _rows = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, Name = "Rows", SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _rows.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.ResourceRowGap));
        _scroll = UiKit.Scroll(_rows);
        _scroll.CustomMinimumSize = new Vector2(0, UiTheme.Px(RowHeightEstimate));
        _scroll.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        column.AddChild(_scroll);
        AddChild(column);

        _readAll.Pressed += () => _log.MarkAllRead();
        _clearAll.Pressed += () => _log.Clear();
        _close.Pressed += () => CloseRequested?.Invoke();
        VisibilityChanged += () =>
        {
            if (Visible && _dirty)
                Refresh();
        };
    }

    public override void _EnterTree()
    {
        base._EnterTree();
        _log.Changed += OnChanged;
        _dirty = true;
        if (Visible)
            Refresh();
    }

    public override void _ExitTree()
    {
        base._ExitTree();
        _log.Changed -= OnChanged;
    }

    private void OnChanged()
    {
        _dirty = true;
        if (Visible)
            Refresh();
    }

    /// <summary>The header line as drawn ("3 messages, 2 unread").</summary>
    public string HeaderText => _header.Text;

    /// <summary>How many rows are drawn.</summary>
    public int RowCount => _ids.Count;

    /// <summary>The ids of the rows as drawn, newest first.</summary>
    public IReadOnlyList<long> RowIds => _ids;

    /// <summary>The Read button of a row (null once it is read), or null for no such row.</summary>
    public Button? ReadButtonFor(long id) => _buttons.TryGetValue(id, out var pair) ? pair.Read : null;

    /// <summary>The Delete button of a row, or null.</summary>
    public Button? DeleteButtonFor(long id) => _buttons.TryGetValue(id, out var pair) ? pair.Delete : null;

    /// <summary>The title as drawn of a row, or null.</summary>
    public string? TitleOf(long id) => _buttons.TryGetValue(id, out var pair) ? pair.Title.Text : null;

    /// <summary>The Read all button.</summary>
    public Button ReadAllButton => _readAll;

    /// <summary>The Clear all button.</summary>
    public Button ClearAllButton => _clearAll;

    /// <summary>The close button.</summary>
    public Button CloseButton => _close;

    /// <summary>The line under the title: the number of messages and how many are unread.</summary>
    public static string HeaderFor(int count, int unread) => count == 0
        ? "Nothing to report"
        : count.ToString(System.Globalization.CultureInfo.InvariantCulture) + (count == 1 ? " message, " : " messages, ") + unread.ToString(System.Globalization.CultureInfo.InvariantCulture) + " unread";

    /// <summary>The icon a category is drawn with.</summary>
    public static string IconFor(MessageCategory category) => category switch
    {
        MessageCategory.Vessel => ToolIcons.Vessels,
        MessageCategory.Crew => ToolIcons.Crew,
        MessageCategory.Contract => ToolIcons.Contract,
        MessageCategory.Science => ToolIcons.Science,
        _ => ToolIcons.Info,
    };

    /// <summary>The tint a severity is drawn with.</summary>
    public static Color TintFor(MessageSeverity severity) => severity switch
    {
        MessageSeverity.Good => UiTheme.Good,
        MessageSeverity.Warning => UiTheme.Warning,
        MessageSeverity.Critical => UiTheme.Danger,
        _ => UiTheme.Accent,
    };

    /// <summary>Redraws from the log: the rows when they changed.</summary>
    public void Refresh()
    {
        _dirty = false;
        var messages = _log.NewestFirst();
        var signature = Signature(messages);
        _header.Text = HeaderFor(messages.Count, _log.UnreadCount);
        _empty.Visible = messages.Count == 0;
        _readAll.Disabled = _log.UnreadCount == 0;
        _clearAll.Disabled = messages.Count == 0;
        if (signature == _shown)
            return;
        _shown = signature;
        foreach (var child in _rows.GetChildren())
        {
            _rows.RemoveChild(child);
            child.QueueFree();
        }
        _ids.Clear();
        _buttons.Clear();
        foreach (var message in messages)
            AddRow(message);
        _scroll.Visible = messages.Count > 0;
        _scroll.CustomMinimumSize = new Vector2(0, UiTheme.Px(Mathf.Clamp(messages.Count * RowHeightEstimate, RowHeightEstimate, MaxListHeight)));
        CallDeferred(Control.MethodName.ResetSize);
    }

    private static string Signature(IReadOnlyList<GameMessage> messages)
    {
        var text = new System.Text.StringBuilder();
        foreach (var m in messages)
            text.Append(m.Id).Append(m.Read ? 'r' : 'u').Append(',');
        return text.ToString();
    }

    private void AddRow(GameMessage message)
    {
        var id = message.Id;
        var row = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore, Name = "Row_" + id, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        row.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap));
        var icon = UiKit.Icon(ToolIcons.Get(IconFor(message.Category)), UiTheme.RailIconSize, TintFor(message.Severity));
        icon.Name = "Icon";
        icon.TooltipText = message.Category + ", " + message.Severity.ToString().ToLowerInvariant();
        icon.SizeFlagsVertical = SizeFlags.ShrinkBegin;
        icon.MouseFilter = MouseFilterEnum.Pass;
        row.AddChild(icon);

        var box = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, SizeFlagsHorizontal = SizeFlags.ExpandFill };
        box.AddThemeConstantOverride("separation", 2);
        var wrapWidth = UiTheme.Px(UiTheme.WindowWidth - 2f * UiTheme.PanelPadding - UiTheme.RailIconSize - 3f * UiTheme.Gap - 8f);
        var title = UiKit.Text((message.Read ? "" : "* ") + message.Title, UiTheme.FontBody, message.Read ? UiTheme.TextDim : UiTheme.Text);
        title.Name = "Title";
        title.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        title.CustomMinimumSize = new Vector2(wrapWidth, 0);
        box.AddChild(title);
        var date = UiKit.Text(TrackingStationModel.FormatUniversalTime(message.UniversalTime), UiTheme.FontCaption, UiTheme.TextDim);
        date.Name = "Date";
        box.AddChild(date);
        if (message.Body.Length > 0)
        {
            var body = UiKit.Text(message.Body, UiTheme.FontCaption, message.Read ? UiTheme.TextDim : UiTheme.Text);
            body.Name = "Body";
            body.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            body.CustomMinimumSize = new Vector2(wrapWidth, 0);
            box.AddChild(body);
        }
        var buttons = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        Button? read = null;
        if (!message.Read)
        {
            read = UiKit.ActionButton("Read", "Mark this message read");
            read.Name = "ReadBtn";
            read.Pressed += () => _log.SetRead(id);
            buttons.AddChild(read);
        }
        var delete = UiKit.ActionButton("Delete", "Delete this message");
        delete.Name = "DeleteBtn";
        delete.Pressed += () => _log.Delete(id);
        buttons.AddChild(delete);
        box.AddChild(buttons);
        box.AddChild(UiKit.HorizontalDivider());
        row.AddChild(box);
        _rows.AddChild(row);
        _ids.Add(id);
        _buttons[id] = (read, delete, title);
    }
}
