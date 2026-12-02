// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using Godot;
using Periapsis.GodotHead.Ui;
using Periapsis.Sim.Presentation;
using Txt = Periapsis.Data.Localization.OwnText;

namespace Periapsis.GodotHead;

/// <summary>
/// Plan 2127: the markers the space-centre hub draws over a launch site that a vessel stands on (the pad, the runway). A marker is a small glyph button at the site's place on screen; a click raises
/// <see cref="Pressed"/> with the site, and the host asks whether to recover the vessel or fly it. What stands where is the session's answer (<see cref="DemoFreePlaySession.VesselsOnSite"/>), read a few
/// times a second; only the screen position is worked out every frame.
/// </summary>
public sealed partial class HubSiteMarkers : CanvasLayer
{
    /// <summary>How often what stands on a site is asked again, in seconds.</summary>
    public const double RefreshSeconds = 0.25;

    private readonly Camera3D _camera;
    private readonly Func<SpaceCentreNodes?> _site;
    private readonly Dictionary<SpawnSite, Button> _buttons = new();
    private readonly Dictionary<SpawnSite, IReadOnlyList<LaunchSiteVessel>> _on = new();
    private Control _root = null!;
    private double _sinceRefresh = RefreshSeconds;
    private Vector3 _up = Vector3.Up;

    public HubSiteMarkers(Camera3D camera, Func<SpaceCentreNodes?> site)
    {
        _camera = camera;
        _site = site;
        Layer = 2;
    }

    /// <summary>A marker was pressed: the site it is over.</summary>
    public event Action<SpawnSite>? Pressed;

    /// <summary>Asks what stands on a site; set by the host (the session).</summary>
    public Func<SpawnSite, IReadOnlyList<LaunchSiteVessel>>? VesselsOn { get; set; }

    /// <summary>The sites the hub marks: its node's roster name and the site a launch from it uses.</summary>
    public static readonly (string Node, SpawnSite Site)[] Sites = { ("LaunchPad", SpawnSite.Pad), ("Runway", SpawnSite.Runway) };

    /// <summary>The marker button over a site, or null when none is shown (the harness presses it).</summary>
    public Button? ButtonFor(SpawnSite site) => _buttons.TryGetValue(site, out var button) && button.Visible ? button : null;

    /// <summary>The vessels the marker over a site stands for (empty when it has none).</summary>
    public IReadOnlyList<LaunchSiteVessel> VesselsAt(SpawnSite site) => _on.TryGetValue(site, out var list) ? list : Array.Empty<LaunchSiteVessel>();

    public override void _Ready()
    {
        _root = new Control { Theme = UiKit.BuildTheme(), MouseFilter = Control.MouseFilterEnum.Ignore };
        _root.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(_root);
    }

    /// <summary>Asks again at the next <see cref="Tick"/> (after a recovery or a launch).</summary>
    public void Invalidate() => _sinceRefresh = RefreshSeconds;

    /// <summary>Hides every marker (the hub is left).</summary>
    public void HideAll()
    {
        foreach (var button in _buttons.Values)
            button.Visible = false;
    }

    /// <summary>
    /// One frame of the hub: re-reads what stands on the sites when it is time, then places each marker over its site. <paramref name="up"/> is the site's radial up in the Godot world;
    /// <paramref name="shown"/> is false while a window covers the hub or the hub is not the scene.
    /// </summary>
    public void Tick(double deltaSeconds, Vector3 up, bool shown)
    {
        _up = up;
        _sinceRefresh += deltaSeconds;
        if (_sinceRefresh >= RefreshSeconds)
        {
            _sinceRefresh = 0.0;
            foreach (var (_, site) in Sites)
                _on[site] = VesselsOn?.Invoke(site) ?? Array.Empty<LaunchSiteVessel>();
        }
        var scene = _site();
        foreach (var (node, site) in Sites)
        {
            var list = VesselsAt(site);
            var centre = scene?.FacilityCentre(node);
            if (!shown || list.Count == 0 || centre is not { } at || _camera.IsPositionBehind(at))
            {
                if (_buttons.TryGetValue(site, out var hidden))
                    hidden.Visible = false;
                continue;
            }
            var button = ButtonOf(site);
            button.TooltipText = Txt.Get("#PERI_hub_site_vessel_tip", list[0].Name, HubFacilityRules.DisplayName(node));
            // Over the site, lifted above the deck so the glyph is not on the vessel's own picture.
            var screen = _camera.UnprojectPosition(at + _up * (site == SpawnSite.Pad ? 14f : 6f));
            button.Position = screen - button.Size * 0.5f;
            button.Visible = true;
        }
    }

    private Button ButtonOf(SpawnSite site)
    {
        if (_buttons.TryGetValue(site, out var existing))
            return existing;
        var button = UiKit.GlyphButton("SiteVessel_" + site, "", false, (icon, _, s, tint) => DrawVessel(icon, s, tint));
        button.CustomMinimumSize *= 1.25f;
        button.Pressed += () => Pressed?.Invoke(site);
        _root.AddChild(button);
        _buttons[site] = button;
        return button;
    }

    /// <summary>A small upright craft (nose, body, two fins) into the square <paramref name="s"/>, in the accent colour so it reads over the scenery.</summary>
    private static void DrawVessel(Control icon, float s, Color tint)
    {
        var colour = UiTheme.Accent;
        var line = Mathf.Max(1.5f, s * 0.08f);
        icon.DrawPolyline(new[] { new Vector2(s * 0.5f, s * 0.04f), new Vector2(s * 0.66f, s * 0.3f), new Vector2(s * 0.66f, s * 0.78f), new Vector2(s * 0.34f, s * 0.78f), new Vector2(s * 0.34f, s * 0.3f), new Vector2(s * 0.5f, s * 0.04f) }, colour, line, true);
        icon.DrawPolyline(new[] { new Vector2(s * 0.34f, s * 0.58f), new Vector2(s * 0.16f, s * 0.9f), new Vector2(s * 0.34f, s * 0.78f) }, colour, line, true);
        icon.DrawPolyline(new[] { new Vector2(s * 0.66f, s * 0.58f), new Vector2(s * 0.84f, s * 0.9f), new Vector2(s * 0.66f, s * 0.78f) }, colour, line, true);
        icon.DrawCircle(new Vector2(s * 0.5f, s * 0.38f), s * 0.07f, tint);
    }
}
