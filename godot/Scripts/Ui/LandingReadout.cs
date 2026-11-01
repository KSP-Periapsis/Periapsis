// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Godot;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead.Ui;

/// <summary>
/// The suicide-burn readout (plan 386), right of the navball where the burn lines sit: "SUICIDE BURN T-7.8s" (the time until a full-thrust burn must start to stop just over the
/// predicted landing; "BURN NOW" when it is time, "THRUST UNDER GRAVITY" when the stage cannot out-push the pull) and under it "LANDING T-20.1s  246 m/s". Shown only on an airless body
/// with a predicted landing. The texts are <see cref="HudText.SuicideBurnLines"/>; the same timing is a tick on the navball's burn arc (<see cref="NavballView.SetLandingTick"/>).
/// </summary>
public sealed partial class LandingReadout : Control
{
    private readonly Label _main;
    private readonly Label _detail;

    public LandingReadout()
    {
        Name = "LandingReadout";
        MouseFilter = MouseFilterEnum.Ignore;
        Visible = false;
        var box = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore };
        box.AddThemeConstantOverride("separation", 0);
        _main = UiKit.WorldOutlined(UiKit.Text("", UiTheme.FontChip, UiTheme.MapLanding));
        _detail = UiKit.WorldOutlined(UiKit.Text("", UiTheme.FontCaption, UiTheme.TextDim));
        box.AddChild(_main);
        box.AddChild(_detail);
        AddChild(box);
        CustomMinimumSize = new Vector2(UiTheme.Px(UiTheme.BurnBarTextWidth), UiTheme.Px(UiTheme.FontChip + UiTheme.FontCaption) * 1.4f);
        Size = CustomMinimumSize;
    }

    /// <summary>The first line shown now ("" while hidden), for the harness.</summary>
    public string MainText => Visible ? _main.Text : "";

    /// <summary>The second line shown now ("" while hidden), for the harness.</summary>
    public string DetailText => Visible ? _detail.Text : "";

    /// <summary>Updates the readout from one HUD snapshot.</summary>
    public void Refresh(in FlightHudSnapshot snapshot)
    {
        var lines = HudText.SuicideBurnLines(snapshot);
        var shown = lines is not null;
        if (Visible != shown)
            Visible = shown;
        if (lines is not { } l)
            return;
        if (_main.Text != l.Main)
            _main.Text = l.Main;
        if (_detail.Text != l.Detail)
            _detail.Text = l.Detail;
        // Red once the burn is due or cannot be made; the normal text colour while there is time.
        var urgent = snapshot.SuicideBurn is { } burn && (burn.Late || burn.Insufficient || burn.SecondsUntilStart < 10.0);
        _main.AddThemeColorOverride("font_color", urgent ? UiTheme.MapLanding : UiTheme.Warning);
    }
}
