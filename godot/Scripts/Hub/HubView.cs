// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using Godot;
using Periapsis.GodotHead.Ui;

namespace Periapsis.GodotHead;

/// <summary>
/// What the space-centre hub draws over the scene (plan 273), in the kit style: a title pill at the top left (the game, how much of the site is built, and the
/// buttons Resume flight, when a flight is kept, and Settings), a label that follows the cursor over a facility you can click, and the notice line at the bottom
/// (the shared "not implemented yet" texts). It shows and asks; what a click does is the hub's.
/// </summary>
public sealed partial class HubView : CanvasLayer
{
    private readonly PanelContainer _title;
    private readonly Label _gameLine;
    private readonly Label _status;
    private readonly Button _resume;
    private readonly Button _settings;
    private readonly PanelContainer _hover;
    private readonly Label _hoverName;
    private readonly Label _hoverHint;
    private readonly FlightMessages _notice = new();
    private Control _root = null!;

    public HubView()
    {
        Layer = 2;
        var column = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        column.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap * 0.5f));
        column.AddChild(UiKit.Text("SPACE CENTRE", UiTheme.FontHeading));
        _gameLine = UiKit.Text("", UiTheme.FontCaption, UiTheme.TextDim);
        column.AddChild(_gameLine);
        _status = UiKit.Text("", UiTheme.FontCaption, UiTheme.TextDim);
        column.AddChild(_status);
        column.AddChild(UiKit.HorizontalDivider());
        _resume = UiKit.ActionButton("Resume flight", "Back to the flight in progress");
        _resume.Name = "ResumeFlight";
        _resume.Visible = false;
        column.AddChild(_resume);
        _settings = UiKit.ActionButton("Settings", "Install, controls, graphics, cache");
        _settings.Name = "Settings";
        column.AddChild(_settings);
        _title = UiKit.Panel(column, active: true);

        var hoverBox = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore };
        hoverBox.AddThemeConstantOverride("separation", 0);
        _hoverName = UiKit.Text("", UiTheme.FontBody);
        _hoverHint = UiKit.Text("", UiTheme.FontCaption, UiTheme.TextDim);
        hoverBox.AddChild(_hoverName);
        hoverBox.AddChild(_hoverHint);
        _hover = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore, Visible = false };
        _hover.AddThemeStyleboxOverride("panel", UiKit.PanelStyle());
        _hover.AddChild(hoverBox);
    }

    /// <summary>Raised when Resume flight is pressed.</summary>
    public event Action? ResumeRequested;

    /// <summary>Raised when Settings is pressed.</summary>
    public event Action? SettingsRequested;

    /// <summary>The notice line (the harness reads what is shown).</summary>
    public FlightMessages Notice => _notice;

    /// <summary>The Resume flight button.</summary>
    public Button ResumeButton => _resume;

    /// <summary>The Settings button.</summary>
    public Button SettingsButton => _settings;

    /// <summary>The label that follows the cursor: its text (<c>name</c>, then the hint), or null while hidden.</summary>
    public (string Name, string Hint)? HoverLabel => _hover.Visible ? (_hoverName.Text, _hoverHint.Text) : null;

    /// <summary>The text of the status line (what is built).</summary>
    public string StatusText => _status.Text;

    public override void _Ready()
    {
        _root = new Control { Theme = UiKit.BuildTheme(), MouseFilter = Control.MouseFilterEnum.Ignore };
        _root.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(_root);
        _root.AddChild(_title);
        _root.AddChild(_hover);
        _root.AddChild(_notice);
        _resume.Pressed += () => ResumeRequested?.Invoke();
        _settings.Pressed += () => SettingsRequested?.Invoke();
        _root.Resized += Place;
        _title.Resized += Place;
        CallDeferred(nameof(Place));
    }

    /// <summary>Names the game (the line under the title).</summary>
    public void SetGame(string text) => _gameLine.Text = text;

    /// <summary>The status line: how much of the site is built, or empty once it is.</summary>
    public void SetStatus(string text) => _status.Text = text;

    /// <summary>Shows or hides Resume flight (it is there when the session holds a vessel).</summary>
    public void SetResumeVisible(bool visible)
    {
        if (_resume.Visible == visible)
            return;
        _resume.Visible = visible;
        CallDeferred(nameof(Place));
    }

    /// <summary>Shows the cursor label for a facility, or hides it (<paramref name="name"/> null).</summary>
    public void SetHover(string? name, string hint, Vector2 cursor)
    {
        _hover.Visible = name is not null;
        if (name is null)
            return;
        _hoverName.Text = name;
        _hoverHint.Text = hint;
        var size = GetViewport().GetVisibleRect().Size;
        var offset = UiTheme.Px(UiTheme.HubLabelOffset);
        var at = cursor + new Vector2(offset, offset);
        var box = _hover.GetCombinedMinimumSize();
        at.X = Mathf.Min(at.X, size.X - box.X - UiTheme.Px(UiTheme.Margin));
        at.Y = Mathf.Min(at.Y, size.Y - box.Y - UiTheme.Px(UiTheme.Margin));
        _hover.Position = at;
    }

    /// <summary>Shows a notice for a few seconds.</summary>
    public void ShowNotice(string text) => _notice.Show(text, seconds: HubNoticeSeconds);

    /// <summary>How long a notice stays, in seconds (the Unity hub's value).</summary>
    public const double HubNoticeSeconds = 4.0;

    /// <summary>Counts time for the notice.</summary>
    public void Tick(double deltaSeconds) => _notice.Tick(deltaSeconds);

    private void Place()
    {
        var size = GetViewport().GetVisibleRect().Size;
        var margin = UiTheme.Px(UiTheme.Margin);
        _title.Position = new Vector2(margin, margin);
        var noticeWidth = UiTheme.Px(UiTheme.ToastWidth);
        _notice.Position = new Vector2((size.X - noticeWidth) * 0.5f, size.Y - UiTheme.Px(UiTheme.HubNoticeBottom) - margin);
    }
}
