// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using Godot;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead.Ui;

/// <summary>
/// Plan 416: the small popup that sets the target, one kit panel for every place that can: a click on a body or another vessel (or on its orbit path) in the map, a right click on a vessel
/// in flight. A title (the thing's name), then "Set as target" (or "Clear target" when it already is the target) and the extra actions the caller adds ("Focus", "Switch to vessel").
/// It stops the mouse; whoever opens it closes it on the next click elsewhere.
/// </summary>
public sealed partial class TargetMenu : PanelContainer
{
    /// <summary>One action of the menu.</summary>
    public readonly record struct Entry(string Label, string Tooltip, Action Run, bool Enabled = true);

    private readonly Label _title;
    private readonly VBoxContainer _column;
    private readonly List<Button> _buttons = new();

    /// <summary>The title shown (the target's name).</summary>
    public string TitleText => _title.Text;

    /// <summary>The "Set as target" / "Clear target" button, or null while the menu is closed.</summary>
    public Button? TargetButton { get; private set; }

    /// <summary>The buttons shown, in order (the harness reads their labels).</summary>
    public IReadOnlyList<Button> Buttons => _buttons;

    public TargetMenu()
    {
        Name = "TargetMenu";
        MouseFilter = MouseFilterEnum.Stop;
        Visible = false;
        AddThemeStyleboxOverride("panel", UiKit.PanelStyle());
        CustomMinimumSize = new Vector2(UiTheme.Px(UiTheme.TargetMenuWidth), 0);
        _column = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        _column.AddThemeConstantOverride("separation", UiTheme.PxI(UiTheme.Gap * 0.75f));
        _title = UiKit.Text("", UiTheme.FontBody, UiTheme.MapTarget);
        _title.ClipText = true;
        _column.AddChild(_title);
        AddChild(_column);
    }

    /// <summary>
    /// Opens the menu for something at a screen position: <paramref name="title"/> is its name; the first button sets (<paramref name="isTarget"/> false) or clears (true) the target through
    /// <paramref name="setTarget"/> / <paramref name="clearTarget"/>, then <paramref name="extra"/>. The top left corner is at the pointer, kept inside the screen.
    /// </summary>
    public void OpenAt(Vector2 screen, string title, bool isTarget, Action setTarget, Action clearTarget, IEnumerable<Entry>? extra = null)
    {
        foreach (var button in _buttons)
        {
            _column.RemoveChild(button);
            button.QueueFree();
        }
        _buttons.Clear();
        _title.Text = title;
        TargetButton = AddButton(isTarget
            ? new Entry(Periapsis.Data.Localization.OwnText.Get("#PERI_ts_clear_target"),Periapsis.Data.Localization.OwnText.Get("#PERI_tm_clear_target_tip"), clearTarget)
            : new Entry(Periapsis.Data.Localization.OwnText.Get("#PERI_ts_set_as_target"),Periapsis.Data.Localization.OwnText.Get("#PERI_tm_set_target_tip"), setTarget));
        TargetButton.Name = isTarget ? "ClearTarget" : "SetTarget";
        if (extra is not null)
        {
            foreach (var entry in extra)
                AddButton(entry).Name = entry.Label.Replace(' ', '_');
        }
        Visible = true;
        ResetSize();
        var viewport = GetViewportRect().Size;
        Position = new Vector2(
            Mathf.Clamp(screen.X + UiTheme.Px(UiTheme.ContextMenuOffset), 0f, Mathf.Max(0f, viewport.X - Size.X)),
            Mathf.Clamp(screen.Y + UiTheme.Px(UiTheme.ContextMenuOffset), 0f, Mathf.Max(0f, viewport.Y - Size.Y)));
        // The menu has just been sized from its content: a second pass once the buttons have their own heights.
        CallDeferred(nameof(Settle), screen);
    }

    private void Settle(Vector2 screen)
    {
        if (!Visible)
            return;
        ResetSize();
        var viewport = GetViewportRect().Size;
        Position = new Vector2(
            Mathf.Clamp(screen.X + UiTheme.Px(UiTheme.ContextMenuOffset), 0f, Mathf.Max(0f, viewport.X - Size.X)),
            Mathf.Clamp(screen.Y + UiTheme.Px(UiTheme.ContextMenuOffset), 0f, Mathf.Max(0f, viewport.Y - Size.Y)));
    }

    private Button AddButton(Entry entry)
    {
        var button = UiKit.ActionButton(entry.Label, entry.Tooltip);
        button.Disabled = !entry.Enabled;
        button.Pressed += () =>
        {
            Close();
            entry.Run();
        };
        _column.AddChild(button);
        _buttons.Add(button);
        return button;
    }

    /// <summary>Closes the menu.</summary>
    public void Close() => Visible = false;

    /// <summary>A press outside the menu, or Escape, closes it (the click that opens it comes after this in the event order, so it is not closed by its own).</summary>
    public override void _Input(InputEvent @event)
    {
        if (!Visible)
            return;
        if (@event is InputEventMouseButton { Pressed: true } press && !GetGlobalRect().HasPoint(press.GlobalPosition))
            Close();
        else if (@event is InputEventKey { Pressed: true, Keycode: Key.Escape })
            Close();
    }
}

/// <summary>
/// Plan 416: the target on the HUD, right of the navball above the burn lines: "TARGET  Name" in the target colour, "12.4 km   rel 123 m/s   closing 120 m/s" and, when the current orbit
/// comes near it, "CLOSEST 8.3 km in 12m 03s". The text is <see cref="HudText.TargetReadout"/>. Hidden with no target.
/// </summary>
public sealed partial class TargetReadout : Control
{
    private readonly Label _title;
    private readonly Label _detail;
    private readonly Label _approach;

    public TargetReadout()
    {
        Name = "TargetReadout";
        MouseFilter = MouseFilterEnum.Ignore;
        Visible = false;
        var box = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        box.AddThemeConstantOverride("separation", 0);
        _title = UiKit.Text("", UiTheme.FontChip, UiTheme.MapTarget);
        _detail = UiKit.Text("", UiTheme.FontCaption, UiTheme.Text);
        _approach = UiKit.Text("", UiTheme.FontCaption, UiTheme.MapClosestApproach);
        // Plan 738: a landed craft with a vessel target in orbit gets the launch lines under the title: the countdown to the best launch in the chip size, then the plane and phase lines.
        // Plan 1506: drawn on the world like the burn and landing readouts, so they carry the same black outline.
        _launch = UiKit.WorldOutlined(UiKit.Text("", UiTheme.FontChip, UiTheme.Gain));
        _launchPlane = UiKit.WorldOutlined(UiKit.Text("", UiTheme.FontCaption, UiTheme.Text));
        _launchPhase = UiKit.WorldOutlined(UiKit.Text("", UiTheme.FontCaption, UiTheme.Text));
        box.AddChild(_title);
        box.AddChild(_launch);
        box.AddChild(_launchPlane);
        box.AddChild(_launchPhase);
        box.AddChild(_detail);
        box.AddChild(_approach);
        AddChild(box);
        _launch.Visible = _launchPlane.Visible = _launchPhase.Visible = false;
        FitSize(false);
    }

    private readonly Label _launch;
    private readonly Label _launchPlane;
    private readonly Label _launchPhase;

    private void FitSize(bool pad)
    {
        var lines = pad ? 3f * UiTheme.FontCaption + 2f * UiTheme.FontChip : 2f * UiTheme.FontCaption + UiTheme.FontChip;
        CustomMinimumSize = new Vector2(UiTheme.Px(UiTheme.BurnBarTextWidth * (pad ? 2.2f : 1.4f)), UiTheme.Px(lines) * 1.35f);
        Size = CustomMinimumSize;
    }

    /// <summary>The launch countdown line shown now ("" without one), for the harness.</summary>
    public string LaunchText => Visible && _launch.Visible ? _launch.Text : "";

    /// <summary>The plane line shown now, for the harness.</summary>
    public string LaunchPlaneText => Visible && _launchPlane.Visible ? _launchPlane.Text : "";

    /// <summary>The phase line shown now, for the harness.</summary>
    public string LaunchPhaseText => Visible && _launchPhase.Visible ? _launchPhase.Text : "";

    /// <summary>The first line shown now ("" while hidden), for the harness.</summary>
    public string TitleText => Visible ? _title.Text : "";

    /// <summary>The second line shown now, for the harness.</summary>
    public string DetailText => Visible ? _detail.Text : "";

    /// <summary>The closest-approach line shown now, for the harness.</summary>
    public string ApproachText => Visible && _approach.Visible ? _approach.Text : "";

    /// <summary>Updates the readout from one HUD snapshot.</summary>
    public void Refresh(in FlightHudSnapshot snapshot)
    {
        var lines = HudText.TargetReadout(snapshot);
        var shown = lines is not null;
        if (Visible != shown)
            Visible = shown;
        if (lines is not { } l)
            return;
        if (_title.Text != l.Name)
            _title.Text = l.Name;
        if (_detail.Text != l.Detail)
            _detail.Text = l.Detail;
        var text = l.Approach ?? "";
        if (_approach.Text != text)
            _approach.Text = text;
        _approach.Visible = text.Length > 0;
        var pad = l.Launch is not null;
        if (_launch.Visible != pad)
        {
            _launch.Visible = _launchPlane.Visible = _launchPhase.Visible = pad;
            FitSize(pad);
        }
        if (pad)
        {
            if (_launch.Text != l.Launch)
                _launch.Text = l.Launch;
            var plane = l.LaunchPlane ?? "";
            if (_launchPlane.Text != plane)
                _launchPlane.Text = plane;
            var phase = l.LaunchPhase ?? "";
            if (_launchPhase.Text != phase)
                _launchPhase.Text = phase;
        }
    }
}
