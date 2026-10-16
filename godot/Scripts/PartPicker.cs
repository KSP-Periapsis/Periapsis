// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Periapsis.GodotHead.Ui;

namespace Periapsis.GodotHead;

/// <summary>
/// Picks the part under the mouse (plan 268, the counterpart of the Unity head's part pick ray): a ray from the camera through the cursor against
/// the triangles of the vessel's drawn meshes (<see cref="MeshRayCast"/>), mapped to a part through <see cref="VesselNodes.PartIndexOf"/>. The
/// part under the cursor is highlighted (<see cref="PartHeatNodes.SetHighlight"/>). Nothing is picked while the cursor is over a UI control that takes the
/// mouse (a panel, a button, a part window), so a click on the HUD never reaches the vessel behind it. A short, still press-and-release of the left
/// button, or a right-click, is a click (<see cref="UiTheme.ClickSeconds"/>, <see cref="UiTheme.ClickPixels"/>: anything longer is a camera drag).
/// </summary>
public sealed partial class PartPicker : Node
{
    private readonly Camera3D _camera;
    private readonly VesselNodes _vessel;
    private readonly MeshRayCast _cast = new();
    private Vector2 _cursor;
    private Vector2? _lastHoverPosition;
    private ulong _leftDownMs;
    private Vector2 _leftDownPosition;
    private bool _leftDown;
    private ulong _rightDownMs;
    private Vector2 _rightDownPosition;
    private bool _rightDown;

    /// <summary>A click landed: the part index and id (-1 and null when it hit no part), the screen position and whether it was the right button.</summary>
    public event Action<int, string?, Vector2, bool>? Clicked;

    /// <summary>
    /// Plan 323: a click landed on a part of another vessel (the craft a person left behind): the vessel's index in the frame, the part id, the screen position and whether it was
    /// the right button. Only fired when that part is nearer the camera than anything of the controlled vessel under the cursor.
    /// </summary>
    public event Action<int, string, Vector2, bool>? OtherClicked;

    /// <summary>The other vessels drawn now (their frame index and nodes), or null for none; the boot node sets it from <see cref="OtherVesselNodes"/>.</summary>
    public Func<IReadOnlyList<(int Index, VesselNodes Nodes)>>? OtherVessels { get; set; }

    /// <summary>The part under the cursor, or null.</summary>
    public string? HoveredPartId { get; private set; }

    /// <summary>The index of the part under the cursor, or -1.</summary>
    public int HoveredPartIndex { get; private set; } = -1;

    /// <summary>The number of meshes the hover highlight is drawn on now (those of the hovered part that carry an overlay).</summary>
    public int HighlightCount =>
        HoveredPartIndex >= 0 && HoveredPartIndex < _vessel.HeatTints.Count && _vessel.HeatTints[HoveredPartIndex] is { Highlighted: true } heat
            ? heat.Meshes.Count(m => m.MaterialOverlay is not null)
            : 0;

    public PartPicker(Camera3D camera, VesselNodes vessel)
    {
        _camera = camera;
        _vessel = vessel;
    }

    /// <summary>
    /// The part under a screen position (viewport pixels): index, id and the hit point, or null when the ray meets no part. Does not look at the UI;
    /// <see cref="HoverAt"/> and the click path do.
    /// </summary>
    public (int Index, string Id, Vector3 Hit)? PickAt(Vector2 position)
    {
        if (_vessel.PartIds.Count == 0)
            return null;
        var origin = _camera.ProjectRayOrigin(position);
        var direction = _camera.ProjectRayNormal(position);
        if (!_cast.TryCast(_vessel.PickMeshes(), origin, direction, out var hit, out var mesh))
            return null;
        var index = _vessel.PartIndexOf(mesh);
        return index < 0 || index >= _vessel.PartIds.Count ? null : (index, _vessel.PartIds[index], hit);
    }

    /// <summary>
    /// The nearest part of another drawn vessel under a screen position (plan 323): the vessel's index in the frame, the part id, the hit point and its distance from
    /// the camera, or null when the ray meets none.
    /// </summary>
    public (int Vessel, string PartId, Vector3 Hit, float Distance)? PickOtherAt(Vector2 position)
    {
        if (OtherVessels?.Invoke() is not { Count: > 0 } others)
            return null;
        var origin = _camera.ProjectRayOrigin(position);
        var direction = _camera.ProjectRayNormal(position);
        (int, string, Vector3, float)? best = null;
        foreach (var (index, nodes) in others)
        {
            if (nodes.PartIds.Count == 0 || !_cast.TryCast(nodes.PickMeshes(), origin, direction, out var hit, out var mesh))
                continue;
            var part = nodes.PartIndexOf(mesh);
            if (part < 0 || part >= nodes.PartIds.Count)
                continue;
            var distance = (float)origin.DistanceTo(hit);
            if (best is null || distance < best.Value.Item4)
                best = (index, nodes.PartIds[part], hit, distance);
        }
        return best;
    }

    /// <summary>True when a UI control that takes the mouse is under the cursor (the cursor is not over the 3D view).</summary>
    public bool OverUi() => GetViewport().GuiGetHoveredControl() is not null;

    /// <summary>Updates the hover from a cursor position: nothing while over the UI.</summary>
    public void HoverAt(Vector2 position)
    {
        var picked = OverUi() ? null : PickAt(position);
        if (picked is { } p)
        {
            if (p.Index == HoveredPartIndex && p.Id == HoveredPartId)
                return;
            ClearHighlight();
            HoveredPartIndex = p.Index;
            HoveredPartId = p.Id;
            if (p.Index < _vessel.HeatTints.Count)
                _vessel.HeatTints[p.Index]?.SetHighlight(true);
        }
        else if (HoveredPartIndex >= 0)
        {
            ClearHighlight();
            HoveredPartIndex = -1;
            HoveredPartId = null;
        }
    }

    private void ClearHighlight()
    {
        if (HoveredPartIndex >= 0 && HoveredPartIndex < _vessel.HeatTints.Count)
            _vessel.HeatTints[HoveredPartIndex]?.SetHighlight(false);
    }

    /// <summary>A click at a position: tells <see cref="Clicked"/> what is under it. Ignored over the UI.</summary>
    public void ClickAt(Vector2 position, bool rightButton)
    {
        if (OverUi())
            return;
        var picked = PickAt(position);
        if (PickOtherAt(position) is { } other && (picked is not { } own || other.Distance < _camera.ProjectRayOrigin(position).DistanceTo(own.Hit)))
        {
            OtherClicked?.Invoke(other.Vessel, other.PartId, position, rightButton);
            return;
        }
        Clicked?.Invoke(picked?.Index ?? -1, picked?.Id, position, rightButton);
    }

    public override void _Process(double delta)
    {
        if (!Enabled)
        {
            if (HoveredPartIndex >= 0)
            {
                ClearHighlight();
                HoveredPartIndex = -1;
                HoveredPartId = null;
            }
            _lastHoverPosition = null;
            return;
        }
        // The hover follows the cursor; the cast runs only when it moved (or the vessel was rebuilt under it), not every frame.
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

    /// <summary>False while the map view is shown (plan 269): nothing is picked or hovered on the vessel then.</summary>
    public bool Enabled { get; set; } = true;

    public override void _UnhandledInput(InputEvent @event)
    {
        if (!Enabled || @event is not InputEventMouseButton button)
            return;
        if (button.ButtonIndex == MouseButton.Right)
        {
            // A right press may start an orbit drag (plan 279): it is a click only when it is short and still, as the left one is.
            if (button.Pressed)
            {
                _rightDown = true;
                _rightDownMs = Time.GetTicksMsec();
                _rightDownPosition = button.Position;
            }
            else if (_rightDown)
            {
                _rightDown = false;
                var seconds = (Time.GetTicksMsec() - _rightDownMs) / 1000.0;
                if (seconds < UiTheme.ClickSeconds && button.Position.DistanceTo(_rightDownPosition) < UiTheme.ClickPixels)
                    ClickAt(button.Position, rightButton: true);
            }
        }
        else if (button.ButtonIndex == MouseButton.Left)
        {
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
                    ClickAt(button.Position, rightButton: false);
            }
        }
    }
}
