// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;
using Godot;
using Periapsis.GodotHead.Ui;
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Orbit;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead.Map;

/// <summary>
/// The map's landing crosses (plan 386): a red cross at the predicted landing point of the vessel's path and a lighter one for each planned node's path that reaches a surface,
/// on bodies without an atmosphere. Flat 2D, drawn at the screen position of the point on the body's globe; a point on the far side of the globe is not drawn. The points come from the
/// session (<see cref="DemoFreePlaySession.LandingAids"/>), which already hides them on a body with air.
/// </summary>
public sealed partial class MapLandingMarkers : Control
{
    /// <summary>One cross on screen.</summary>
    public readonly record struct Cross(string Key, Vector2 Screen, bool Node, int NodeIndex);

    private readonly List<Cross> _crosses = new();
    private readonly List<Cross> _drawn = new();

    public MapLandingMarkers()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsPreset(LayoutPreset.FullRect);
    }

    /// <summary>The crosses placed this frame (for the harness).</summary>
    public IReadOnlyList<Cross> Crosses => _crosses;

    /// <summary>Starts a frame: no crosses.</summary>
    public void Begin() => _crosses.Clear();

    /// <summary>
    /// Places one cross at <paramref name="world"/> (a point on the drawn sphere of radius <paramref name="drawnRadius"/> centred at <paramref name="centre"/>) unless it is behind the
    /// camera, off screen, or on the far side of the sphere.
    /// </summary>
    public void Add(string key, Vector3 world, Vector3 centre, Camera3D camera, bool node, int nodeIndex)
    {
        if (camera.IsPositionBehind(world))
            return;
        // The far side of the globe: the surface normal there faces away from the camera.
        if ((world - centre).Dot(camera.GlobalPosition - world) < 0f)
            return;
        var screen = camera.UnprojectPosition(world);
        var size = GetViewportRect().Size;
        if (screen.X < -40 || screen.Y < -40 || screen.X > size.X + 40 || screen.Y > size.Y + 40)
            return;
        _crosses.Add(new Cross(key, screen, node, nodeIndex));
    }

    /// <summary>Ends a frame: redraws when a cross moved.</summary>
    public void End()
    {
        var same = _crosses.Count == _drawn.Count;
        for (var i = 0; same && i < _crosses.Count; i++)
            same = _crosses[i] == _drawn[i];
        if (same)
            return;
        _drawn.Clear();
        _drawn.AddRange(_crosses);
        QueueRedraw();
    }

    public override void _Draw()
    {
        var half = UiTheme.Px(UiTheme.MapLandingCrossHalf);
        var width = UiTheme.Px(UiTheme.MapLandingCrossWidth);
        foreach (var cross in _drawn)
        {
            var colour = cross.Node ? UiTheme.MapLandingNode : UiTheme.MapLanding;
            var c = cross.Screen;
            // A dark under-stroke so the cross reads on a bright globe, then the cross.
            var dark = new Color(0f, 0f, 0f, 0.6f);
            DrawLine(c + new Vector2(-half, -half), c + new Vector2(half, half), dark, width + 2f, true);
            DrawLine(c + new Vector2(-half, half), c + new Vector2(half, -half), dark, width + 2f, true);
            DrawLine(c + new Vector2(-half, -half), c + new Vector2(half, half), colour, width, true);
            DrawLine(c + new Vector2(-half, half), c + new Vector2(half, -half), colour, width, true);
        }
    }
}
