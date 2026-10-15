// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using Godot;
using Periapsis.GodotHead.Ui;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead;

/// <summary>
/// Picks the facility under the mouse in the space-centre hub (plan 273), the counterpart of the Unity head's <c>InteractiveMarker</c> hover and click: a ray from
/// the camera through the cursor against the triangles of the drawn facility meshes (<see cref="SpaceCentreNodes.TryRayCast"/>), mapped to the roster
/// node it hit (<see cref="SpaceCentreNodes.FacilityOf"/>). Only a facility the shared <see cref="HubFacilityRules"/> gives a click to is hovered, and the
/// nearest drawn surface decides, so a building in front of a launch pad hides it as it does on screen. The hovered facility glows (an additive overlay on its meshes).
/// Nothing is picked while the cursor is over a UI control that takes the mouse (a window, a button), and a short, still press and release of the left button is a click
/// (<see cref="UiTheme.ClickSeconds"/>, <see cref="UiTheme.ClickPixels"/>: longer or further is a camera drag).
/// </summary>
public sealed partial class FacilityPicker : Node
{
    private readonly Camera3D _camera;
    private readonly Func<SpaceCentreNodes?> _site;
    private readonly Func<bool> _vesselInWorld;
    private readonly StandardMaterial3D _highlight = UiKit.PartHighlightMaterial();
    private readonly List<MeshInstance3D> _glowing = new();
    private Vector2 _cursor;
    private Vector2? _lastHoverPosition;
    private ulong _leftDownMs;
    private Vector2 _leftDownPosition;
    private bool _leftDown;

    /// <summary>A click landed on a click-target facility: its roster name and the screen position.</summary>
    public event Action<string, Vector2>? Clicked;

    /// <summary>The facility under the cursor (a click target), or null.</summary>
    public string? Hovered { get; private set; }

    /// <summary>The cursor position the hover was last taken at (viewport pixels).</summary>
    public Vector2 CursorPosition => _cursor;

    /// <summary>Milliseconds the last ray cast took (reported by the harness).</summary>
    public double LastPickMilliseconds { get; private set; }

    /// <summary>False while a window is open over the hub: nothing is hovered or clicked.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>The number of meshes the hover glow is drawn on now.</summary>
    public int GlowCount => _glowing.Count;

    public FacilityPicker(Camera3D camera, Func<SpaceCentreNodes?> site, Func<bool> vesselInWorld)
    {
        _camera = camera;
        _site = site;
        _vesselInWorld = vesselInWorld;
        _highlight.AlbedoColor = UiTheme.FacilityHighlight;
    }

    /// <summary>
    /// The click-target facility under a screen position (viewport pixels): its roster name and the hit point, or null when the ray meets nothing, a building
    /// that is not a target, or the ground. Does not look at the UI.
    /// </summary>
    public (string Name, Vector3 Hit)? PickAt(Vector2 position)
    {
        if (_site() is not { } site)
            return null;
        var start = Time.GetTicksUsec();
        var origin = _camera.ProjectRayOrigin(position);
        var direction = _camera.ProjectRayNormal(position);
        var found = site.TryRayCast(origin, direction, out var hit, out var mesh);
        LastPickMilliseconds = (Time.GetTicksUsec() - start) / 1000.0;
        if (!found || site.FacilityOf(mesh) is not { } name)
            return null;
        return HubFacilityRules.Resolve(name, _vesselInWorld()).Kind == HubClickKind.None ? null : (name, hit);
    }

    /// <summary>True when a UI control that takes the mouse is under the cursor.</summary>
    public bool OverUi() => GetViewport().GuiGetHoveredControl() is not null;

    /// <summary>Updates the hover from a cursor position: nothing while over the UI.</summary>
    public void HoverAt(Vector2 position)
    {
        var picked = Enabled && !OverUi() ? PickAt(position) : null;
        SetHovered(picked?.Name);
    }

    /// <summary>A click at a position: tells <see cref="Clicked"/> which facility it hit. Ignored over the UI.</summary>
    public void ClickAt(Vector2 position)
    {
        if (!Enabled || OverUi())
            return;
        if (PickAt(position) is { } picked)
            Clicked?.Invoke(picked.Name, position);
    }

    /// <summary>Forgets the hover (the hub is left, or a window opened).</summary>
    public void ClearHover() => SetHovered(null);

    private void SetHovered(string? name)
    {
        if (name == Hovered)
            return;
        ClearGlow();
        Hovered = name;
        if (name is null || _site() is not { } site)
            return;
        foreach (var mesh in site.Meshes(name))
        {
            mesh.MaterialOverlay = _highlight;
            _glowing.Add(mesh);
        }
    }

    private void ClearGlow()
    {
        foreach (var mesh in _glowing)
        {
            if (IsInstanceValid(mesh))
                mesh.MaterialOverlay = null;
        }
        _glowing.Clear();
    }

    public override void _Process(double delta)
    {
        if (!Enabled)
        {
            ClearHover();
            _lastHoverPosition = null;
            return;
        }
        // The hover follows the cursor; the cast runs only when it moved, not every frame.
        if (_lastHoverPosition is { } last && last == _cursor)
            return;
        _lastHoverPosition = _cursor;
        HoverAt(_cursor);
    }

    public override void _Input(InputEvent @event)
    {
        // The cursor from the events themselves (before the GUI takes them), so a pushed event moves it like a real one.
        if (@event is InputEventMouse mouse)
            _cursor = mouse.Position;
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (!Enabled || @event is not InputEventMouseButton { ButtonIndex: MouseButton.Left } button)
            return;
        if (button.Pressed)
        {
            _leftDown = true;
            _leftDownMs = Time.GetTicksMsec();
            _leftDownPosition = button.Position;
        }
        else if (_leftDown)
        {
            _leftDown = false;
            var seconds = (Time.GetTicksMsec() - _leftDownMs) / 1000.0;
            if (seconds < UiTheme.ClickSeconds && button.Position.DistanceTo(_leftDownPosition) < UiTheme.ClickPixels)
                ClickAt(button.Position);
        }
    }

    public override void _ExitTree() => ClearGlow();
}
