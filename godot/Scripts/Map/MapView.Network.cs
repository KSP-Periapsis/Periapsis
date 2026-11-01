// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using Godot;
using Periapsis.GodotHead.Ui;
using Periapsis.Sim.CommNet;
using Periapsis.Sim.Math;

namespace Periapsis.GodotHead.Map;

/// <summary>
/// Commnet step 07 in the map (plan 429): the link lines of the network, the ground stations' dots on the home body, the controlled vessel's path home highlighted, the
/// "Network: ..." button that cycles what is drawn (the active vessel's links, all of them, none), and the vessel's one-line signal summary in the caption. Nothing of this exists while the
/// game's network option is off. The lines come from the shared <see cref="NetworkOverlayModel"/> at live positions; <see cref="NetworkOverlay"/> projects and draws them.
/// </summary>
public sealed partial class MapView
{
    private NetworkOverlay _network = null!;
    private NetworkOverlayMode _networkMode = NetworkOverlayMode.ActivePath;
    private string _networkSummary = "";

    /// <summary>The model drawn at the last update (empty with the network off).</summary>
    public NetworkOverlayModel NetworkModel { get; private set; } = NetworkOverlayModel.Empty;

    /// <summary>The lines overlay.</summary>
    public NetworkOverlay Network => _network;

    /// <summary>The words for the network's mode, as the Overlays tool shows them under the Network row (plan 689; it was the text of the network button).</summary>
    public string NetworkModeText => ModeText(_networkMode);

    /// <summary>True while the game's network is on (the overlay is listed then).</summary>
    public bool NetworkAvailable => _session.CommNetEnabled;

    /// <summary>The caption text the network adds (the active vessel's summary), empty when none.</summary>
    public string NetworkSummary => _networkSummary;

    /// <summary>Raised when the player (or the harness) changed the mode; the host stores it as a setting.</summary>
    public event Action<NetworkOverlayMode>? NetworkModeChanged;

    /// <summary>Which links the map draws (a setting of the player, set by the host from the settings file).</summary>
    public NetworkOverlayMode NetworkMode
    {
        get => _networkMode;
        set
        {
            if (value == _networkMode)
                return;
            _networkMode = value;
            NetworkModeChanged?.Invoke(value);
        }
    }

    /// <summary>The mode after <paramref name="mode"/> when the button is pressed: the active vessel's, all, off, then back.</summary>
    public static NetworkOverlayMode NextMode(NetworkOverlayMode mode) => mode switch
    {
        NetworkOverlayMode.ActivePath => NetworkOverlayMode.ActiveVessel,
        NetworkOverlayMode.ActiveVessel => NetworkOverlayMode.All,
        NetworkOverlayMode.All => NetworkOverlayMode.Off,
        _ => NetworkOverlayMode.ActivePath,
    };

    private static string ModeText(NetworkOverlayMode mode) => mode switch
    {
        NetworkOverlayMode.All => "Network: all links",
        NetworkOverlayMode.Off => "Network: off",
        NetworkOverlayMode.ActiveVessel => "Network: this vessel",
        _ => "Network: active link",
    };

    private void CreateNetworkUi()
    {
        // Under the markers and the arrows, so the dots and labels stay readable over the lines.
        _network = new NetworkOverlay();
        _overlay.AddChild(_network);
        _overlay.MoveChild(_network, 0);
        // Plan 689: the network's mode is switched from the rail's Overlays tool (a row that cycles this vessel, all, off), not by a button of its own.
        Overlays.Register(new OverlayEntry
        {
            Id = NetworkOverlayId,
            Group = "Network",
            Label = "Communication links",
            Available = () => _session.CommNetEnabled && !StationMode, // the tracking station draws no network lines (plan 429)
            IsOn = () => _networkMode != NetworkOverlayMode.Off,
            Toggle = () => NetworkMode = NextMode(_networkMode),
            Detail = () => ModeText(_networkMode) + " (press to change)",
        });
        // The controlled vessel's signal and path home, at the top centre (the caption pill is already long with the facility notes).
        var info = UiKit.Pill("", UiTheme.FontBody, active: false);
        _networkInfo = info.Pill;
        _networkInfoLabel = info.Label;
        _networkInfo.Name = "NetworkInfo";
        _networkInfo.Visible = false;
        _overlay.AddChild(_networkInfo);
    }

    private PanelContainer _networkInfo = null!;
    private Label _networkInfoLabel = null!;
    private string _networkInfoText = "";

    /// <summary>The screen rectangle of the signal pill under the button (empty while hidden).</summary>
    public Rect2 NetworkInfoRect => _networkInfo.Visible ? new Rect2(_networkInfo.GlobalPosition, _networkInfo.Size) : new Rect2();

    /// <summary>The text of the pill under the network button (the active vessel's signal and path), empty and hidden when none.</summary>
    public string NetworkInfoText => _networkInfo.Visible ? _networkInfoLabel.Text : "";

    /// <summary>
    /// Draws the network for this frame (called between the markers' begin and end, after the other markers): the stations' dots on the near side of their body, then the lines. With the
    /// network off, or the mode off, nothing is drawn and the button hides (the off mode keeps the button, so the player can switch it back on).
    /// </summary>
    private void UpdateNetwork(Vector2 viewportSize)
    {
        var on = _session.CommNetEnabled;
        _network.Begin();
        NetworkModel = on ? _session.NetworkOverlayNow(_networkMode) : NetworkOverlayModel.Empty;
        _networkSummary = on && _session.CommNetHud() is { Enabled: true } hud ? hud.Summary : "";
        if ((TopBandBottom?.Invoke() ?? 0f) is var topNow && Math.Abs(topNow - _networkTop) > 0.5f)
            PlaceNetworkButton(viewportSize); // the career bar moved or came
        UpdateNetworkInfo(viewportSize);
        if (!on || _networkMode == NetworkOverlayMode.Off)
        {
            _network.End();
            return;
        }
        var camera = _camera.GlobalPosition;
        foreach (var node in NetworkModel.Nodes)
        {
            if (!node.IsStation)
                continue;
            var at = MapPosition(node.Position - _origin);
            // A station on the far side of its body is hidden by the body: the dot is shown only when the station faces the camera.
            if (node.BodyId >= 0)
            {
                var up = at - MapPosition(node.BodyCentre - _origin);
                if (up.Dot(camera - at) <= 0f)
                    continue;
            }
            _markers.Place("net-" + node.Id, at, _camera, UiTheme.NetStation, "", dot: true, pill: false, dotPixels: UiTheme.NetStationDot);
        }
        foreach (var link in NetworkModel.Links)
        {
            if (!TryProject(MapPosition(link.PositionA - _origin), MapPosition(link.PositionB - _origin), out var from, out var to))
                continue;
            var colour = link.Blocked ? UiTheme.NetBlocked : UiTheme.NetBand(link.Band);
            var width = link.Blocked ? UiTheme.NetBlockedWidth : link.OnActivePath ? UiTheme.NetPathWidth : UiTheme.NetLineWidth;
            _network.Add(from, to, colour, width, link.Blocked, link.OnActivePath);
        }
        _network.End();
    }

    /// <summary>
    /// Projects the segment between two map positions to the screen. A segment partly behind the camera is cut at the camera's near plane first (a point behind it has no screen position);
    /// false when all of it is behind.
    /// </summary>
    private bool TryProject(Vector3 a, Vector3 b, out Vector2 from, out Vector2 to)
    {
        from = to = Vector2.Zero;
        var origin = _camera.GlobalPosition;
        var forward = -_camera.GlobalBasis.Z;
        const float near = 1e-3f;
        var da = (a - origin).Dot(forward);
        var db = (b - origin).Dot(forward);
        if (da < near && db < near)
            return false;
        if (da < near)
            a += (b - a) * ((near - da) / (db - da));
        else if (db < near)
            b = a + (b - a) * ((da - near) / (da - db));
        from = _camera.UnprojectPosition(a);
        to = _camera.UnprojectPosition(b);
        return true;
    }

    /// <summary>A harness label appended to the caption (empty in play).</summary>
    public string CaptionSuffix { get; set; } = "";

    private Vector2 _networkViewport = new(1280f, 720f);
    private float _networkTop = float.NaN;

    /// <summary>
    /// The bottom edge of what the HUD keeps at the top centre (the career bar of plan 427 in a game that has one), set by the host; 0 when nothing is there. The network's button sits under it.
    /// </summary>
    public Func<float>? TopBandBottom { get; set; }

    /// <summary>
    /// Places the network's button at the top centre, between the radar-altitude panel and the data panel of the HUD (the band the flight HUD keeps free; the left and right edges are the
    /// status panels, the hold-button column and the tool rail, and the bottom caption is already long with the facility notes), under the career bar when there is one, with the vessel's
    /// signal pill under it. Called when the layout changes.
    /// </summary>
    private void PlaceNetworkButton(Vector2 viewportSize)
    {
        _networkViewport = viewportSize;
        _networkTop = TopBandBottom?.Invoke() ?? 0f;
        PlaceNetworkInfo();
    }

    private void PlaceNetworkInfo()
    {
        // A long path wraps instead of reaching the HUD panels on either side of the band.
        var limit = Math.Min(UiTheme.Px(380f), _networkViewport.X * 0.30f);
        var font = _networkInfoLabel.GetThemeFont("font");
        var wide = font.GetStringSize(_networkInfoLabel.Text, fontSize: UiTheme.PxI(UiTheme.FontBody)).X + UiTheme.Px(2f * UiTheme.PanelPadding) > limit;
        _networkInfoLabel.AutowrapMode = wide ? TextServer.AutowrapMode.WordSmart : TextServer.AutowrapMode.Off;
        _networkInfoLabel.CustomMinimumSize = new Vector2(wide ? limit - UiTheme.Px(2f * UiTheme.PanelPadding) : 0f, 0f);
        _networkInfo.ResetSize();
        _networkInfo.Size = _networkInfo.GetCombinedMinimumSize();
        _networkInfo.Position = new Vector2((_networkViewport.X - _networkInfo.Size.X) * 0.5f, (_networkTop > 0f ? _networkTop + UiTheme.Px(UiTheme.Gap) : UiTheme.Px(UiTheme.Margin))
            + (_legend.Visible ? _legend.Size.Y + UiTheme.Px(UiTheme.Gap) : 0f)); // under the overlay's scale legend (plan 689)
    }

    /// <summary>Shows the active vessel's signal and path in the pill beside the button, laid out again only when its text changes.</summary>
    private void UpdateNetworkInfo(Vector2 viewportSize)
    {
        var show = _networkSummary.Length > 0;
        if (_networkInfo.Visible != show)
            _networkInfo.Visible = show;
        if (!show || _networkSummary == _networkInfoText)
            return;
        _networkInfoText = _networkSummary;
        _networkInfoLabel.Text = _networkSummary;
        PlaceNetworkInfo();
    }
}
