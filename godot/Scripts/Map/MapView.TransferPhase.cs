// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using Godot;
using Periapsis.GodotHead.Ui;
using Txt = Periapsis.Data.Localization.OwnText;

namespace Periapsis.GodotHead.Map;

/// <summary>
/// Plan 1581: the transfer phase readout. With a planet targeted, the map shows the angle the target is ahead of the body whose sphere the craft is in (as seen from the star) and, beside it, the
/// angle the Hohmann transfer wants: the same two numbers the alarm clock's transfer window is found from, so the player can see the window coming. One row of the rail's Overlays tool switches it.
/// </summary>
public sealed partial class MapView
{
    /// <summary>The overlay id of the phase readout.</summary>
    public const string TransferPhaseOverlayId = "transfer-phase";

    private Label _phaseLabel = null!;
    private bool _phaseOn = true;
    private ulong _phaseAskedMsec;
    private string _phaseText = "";

    /// <summary>The readout as drawn (empty when nothing is shown).</summary>
    public string TransferPhaseText => _phaseLabel.Visible ? _phaseLabel.Text : "";

    private void CreateTransferPhaseUi()
    {
        _phaseLabel = UiKit.Text("", UiTheme.FontBody, UiTheme.MapTarget);
        _phaseLabel.Name = "TransferPhase";
        _phaseLabel.Visible = false;
        _phaseLabel.MouseFilter = Control.MouseFilterEnum.Ignore;
        _phaseLabel.HorizontalAlignment = HorizontalAlignment.Center;
        _phaseLabel.SetAnchorsPreset(Control.LayoutPreset.CenterTop);
        _phaseLabel.OffsetTop = UiTheme.Px(UiTheme.WindowTopInset);
        _phaseLabel.GrowHorizontal = Control.GrowDirection.Both;
        _overlay.AddChild(_phaseLabel);
        Overlays.Register(new OverlayEntry
        {
            Id = TransferPhaseOverlayId,
            Group = Txt.Get("#PERI_map_group_transfer"),
            Label = Txt.Get("#PERI_map_phase_label"),
            Available = () => !StationMode && _session.TransferPhaseReadout() is not null,
            IsOn = () => _phaseOn,
            Toggle = () => _phaseOn = !_phaseOn,
            Detail = () => _phaseText,
        });
    }

    /// <summary>Refreshes the readout a few times a second (two body longitudes: cheap, but the text is only written when it changes).</summary>
    private void UpdateTransferPhase()
    {
        var now = Time.GetTicksMsec();
        if (now - _phaseAskedMsec < 250 && _phaseAskedMsec != 0)
            return;
        _phaseAskedMsec = now;
        string text = "";
        if (!StationMode && _session.TransferPhaseReadout() is { } phase)
        {
            text = Txt.Get("#PERI_map_phase_text", phase.TargetName,
                phase.CurrentDegrees.ToString("F0", CultureInfo.InvariantCulture), phase.IdealDegrees.ToString("F0", CultureInfo.InvariantCulture));
        }
        _phaseText = text;
        var show = _phaseOn && text.Length > 0;
        if (_phaseLabel.Visible != show)
            _phaseLabel.Visible = show;
        if (show && _phaseLabel.Text != text)
            _phaseLabel.Text = text;
    }
}
