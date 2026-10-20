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
    private readonly Color _highlightColour = UiTheme.FacilityHighlight;
    private readonly List<MeshInstance3D> _glowing = new();
    private Vector2 _cursor;
    private Vector2? _lastHoverPosition;
    private ulong _leftDownMs;
    private Vector2 _leftDownPosition;
    private bool _leftDown;

    /// <summary>A click landed on a click-target facility: its roster name and the screen position.</summary>
    public event Action<string, Vector2>? Clicked;

    /// <summary>Plan 417: a right click landed on a building that has an info panel: its roster name and the screen position.</summary>
    public event Action<string, Vector2>? RightClicked;

    /// <summary>Plan 417: buildings that are hovered and right-clicked though a left click does nothing on them (every upgradable building in a career game, so each shows its level). Null: none.</summary>
    public Func<string, bool>? ExtraTargets { get; set; }

    private ulong _rightDownMs;
    private Vector2 _rightDownPosition;
    private bool _rightDown;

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
        if (HubFacilityRules.Resolve(name, _vesselInWorld()).Kind == HubClickKind.None && !(ExtraTargets?.Invoke(name) ?? false))
            return null;
        return (name, hit);
    }

    /// <summary>Plan 417: a right click at a position: tells <see cref="RightClicked"/> which building it hit. Ignored over the UI.</summary>
    public void RightClickAt(Vector2 position)
    {
        if (!Enabled || OverUi())
            return;
        if (PickAt(position) is { } picked)
            RightClicked?.Invoke(picked.Name, position);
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

    /// <summary>Plan 381 (harness): hovers a facility by name with no cursor, to look at its glow from any camera.</summary>
    public void ForceHover(string? name) => SetHovered(name);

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
            mesh.MaterialOverlay = InflatedHighlight(mesh);
            _glowing.Add(mesh);
        }
    }

    /// <summary>
    /// Plan 381: the glow is drawn on a copy of the surface pushed out along its normals, as the Unity head's outline ghost was, so it never
    /// shares a depth with the surface it covers (a coincident additive overlay flickered). The push is scaled to the building (its size in the world) and,
    /// as depth precision falls with distance, to how far the camera is, between a small and a larger share of the size.
    /// </summary>
    private Material InflatedHighlight(MeshInstance3D mesh)
    {
        var size = mesh.GetAabb().Size;
        var scale = mesh.GlobalTransform.Basis.Scale;
        var metres = new Vector3(size.X * scale.X, size.Y * scale.Y, size.Z * scale.Z).Length();
        if (System.Environment.GetEnvironmentVariable("PERIAPSIS_HIGHLIGHT") == "flat")
            return _flatHighlight; // plan 381 harness: the old coincident overlay, for the before pictures
        var material = new ShaderMaterial { Shader = HighlightShader() };
        material.SetShaderParameter("glow", _highlightColour);
        material.SetShaderParameter("size", Math.Max(metres, 0.5f));
        return material;
    }

    private readonly StandardMaterial3D _flatHighlight = MakeFlat();

    private static StandardMaterial3D MakeFlat()
    {
        var m = UiKit.PartHighlightMaterial();
        m.AlbedoColor = UiTheme.FacilityHighlight;
        return m;
    }

    private static Shader? _highlightShader;

    private static Shader HighlightShader() => _highlightShader ??= new Shader
    {
        Code = @"
shader_type spatial;
render_mode unshaded, blend_add, cull_back, depth_draw_never;
uniform vec4 glow : source_color = vec4(0.3, 0.86, 0.95, 0.22);
uniform float size = 10.0;
void vertex() {
    vec3 n = normalize(MODEL_NORMAL_MATRIX * NORMAL);
    vec4 world = MODEL_MATRIX * vec4(VERTEX, 1.0);
    float dist = length(world.xyz - CAMERA_POSITION_WORLD);
    float push = clamp(dist * 0.0003, size * 0.0015, size * 0.008);
    world.xyz += n * push;
    POSITION = PROJECTION_MATRIX * VIEW_MATRIX * world;
}
void fragment() {
    ALBEDO = glow.rgb;
    ALPHA = glow.a;
}
",
    };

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
        if (Enabled && @event is InputEventMouseButton { ButtonIndex: MouseButton.Right } right)
        {
            if (right.Pressed)
            {
                _rightDown = true;
                _rightDownMs = Time.GetTicksMsec();
                _rightDownPosition = right.Position;
            }
            else if (_rightDown)
            {
                _rightDown = false;
                var held = (Time.GetTicksMsec() - _rightDownMs) / 1000.0;
                if (held < UiTheme.ClickSeconds && right.Position.DistanceTo(_rightDownPosition) < UiTheme.ClickPixels)
                    RightClickAt(right.Position);
            }
            return;
        }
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
