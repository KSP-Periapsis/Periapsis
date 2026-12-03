// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using Godot;
using Periapsis.GodotHead.Ui;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.World;
using Txt = Periapsis.Data.Localization.OwnText;

namespace Periapsis.GodotHead;

/// <summary>
/// The part of <see cref="Boot"/> that is about what the flight camera looks at (plan 308): the focus the keys and a double click set (<see cref="FlightInput.Focus"/>: a craft, a body or
/// none, the shared <see cref="MapCameraRules"/> cycle), the camera distance and limits that go with it (the shared limits), the PageUp and PageDown zoom, and the double click that
/// focuses what is under the cursor. The camera still orbits one point; this decides which.
/// </summary>
public partial class Boot
{
    private MapCameraRules.CameraFocus _appliedFocus = MapCameraRules.CameraFocus.OnCraft(DemoFreePlaySession.PrimaryVesselIndex);
    private int _lastFocusBodyId = -1;
    private double _craftCameraDistance = CameraSwitchRules.CraftCameraMetres;
    private RenderFrameSnapshot? _focusFrame;
    private ulong _lastClickMs;
    private Vector2 _lastClickPosition;

    /// <summary>The map view node (the harness reads whether it is shown).</summary>
    public Map.MapView? MapViewNode => _map;

    /// <summary>The focus the camera has been set up for (the harness reads it).</summary>
    public MapCameraRules.CameraFocus CameraFocus => _appliedFocus;

    /// <summary>The body the camera stays on when nothing is focused: the last one focused, or the controlled craft's own (-1 before the first frame).</summary>
    public int LastFocusBodyId => _lastFocusBodyId;

    private double BodyRadiusMetres(int bodyId)
    {
        if (_session is null)
            return 0.0;
        foreach (var body in _session.World.Bodies)
        {
            if (body.Id == bodyId)
                return body.EquatorialRadius ?? 0.0;
        }
        return 0.0;
    }

    /// <summary>The body a focus is at: the craft's dominant body, the focused body, else the last one.</summary>
    private int FocusLodBodyId(MapCameraRules.CameraFocus focus)
    {
        if (_session is not null && focus.VesselIndex >= 0 && focus.VesselIndex < _session.World.Vessels.Count)
            return _session.World.Vessels[focus.VesselIndex].Vessel.DominantBodyId;
        return focus.BodyId >= 0 ? focus.BodyId : _lastFocusBodyId;
    }

    /// <summary>
    /// Plan 308: sets the camera up for this frame's focus. When the focus changed, the distance follows the shared rule (a body at its canonical framing, a craft back at the distance it was
    /// left at, none where it was, never inside the crust); the limits are the shared ones for the focus (a craft 3 m to 30 km, a body 1.2 radii and out); the zoom keys then scale it.
    /// </summary>
    private void SyncCameraFocus(double deltaSeconds)
    {
        if (_input is null || _camera is null || _session is null)
            return;
        var focus = _input.Focus;
        var lodBody = FocusLodBodyId(focus);
        if (lodBody >= 0)
            _lastFocusBodyId = lodBody;
        var radius = BodyRadiusMetres(lodBody);
        var hasCraft = focus.HasCraft;
        _camera.MinDistanceMetres = hasCraft ? Math.Min(3.0, MapCameraRules.OrbitMinMetres(false, true, radius)) : MapCameraRules.OrbitMinMetres(false, false, radius);
        _camera.MaxDistanceMetres = MapCameraRules.OrbitMaxMetresForMode(false, hasCraft);

        if (focus != _appliedFocus)
        {
            if (_appliedFocus.HasCraft && !hasCraft)
                _craftCameraDistance = _camera.Distance;
            if (focus.BodyId >= 0)
                _camera.Distance = CloseUpFactor.MapOrbitMetres(radius);
            else if (hasCraft && !_appliedFocus.HasCraft)
                _camera.Distance = _craftCameraDistance;
            else
                _camera.Distance = _camera.Distance; // re-clamp into the new limits (none: the crust is never entered)
            _appliedFocus = focus;
            GD.Print($"[Periapsis.Godot] camera focus: {(hasCraft ? "craft " + focus.VesselIndex : focus.BodyId >= 0 ? "body " + focus.BodyId : "none (body " + _lastFocusBodyId + ")")}, distance {_camera.Distance:F1} m");
        }

        // The depth range follows the distance away from a craft: a body view reaches the star from any body, and its near plane stays a small fraction of the distance.
        _camera.Far = (float)Math.Max(1.0e9, _camera.Distance * 8.0);
        _camera.Near = _iva is { Active: true } or { Holding: true } ? Iva.IvaView.NearInRoom : hasCraft ? 0.05f : (float)Math.Max(0.05, _camera.Distance * 1e-4);

        var zoom = _input.TakeZoomDirection();
        if (Math.Abs(zoom) > 0.5 && deltaSeconds > 0.0)
            _camera.ZoomBy(MapCameraRules.KeyboardZoomMultiplier(zoom, deltaSeconds, hasCraft, _camera.Distance * MapCameraRules.MapDisplayFactor));
    }

    /// <summary>The point the camera orbits this frame, in the Godot world: the focused craft, the focused body, else the last body.</summary>
    private Vector3 FlightFocusTarget(RenderFrameSnapshot frame)
    {
        _focusFrame = frame;
        var focus = _input?.Focus ?? _appliedFocus;
        if (focus.VesselIndex >= 0 && focus.VesselIndex < frame.Vessels.Count)
            return GodotFrames.Position(frame.Vessels[focus.VesselIndex]);
        if (FindBody(frame, focus.BodyId >= 0 ? focus.BodyId : _lastFocusBodyId) is { } body)
            return GodotFrames.Position(body);
        return frame.Vessels.Count > 0 ? GodotFrames.Position(frame.Vessels[0]) : Vector3.Zero;
    }

    // ---- the double click ---------------------------------------------------------------------------------------------------------

    /// <summary>
    /// A left press in the flight view: the second of two close together (the shared time and distance) focuses the body or craft nearest to it on screen, within the shared tolerance.
    /// The press is not consumed, so the orbit drag still starts.
    /// </summary>
    private void OnFlightLeftPress(Vector2 position)
    {
        if (_hubActive || _input is null || _camera is null || _focusFrame is not { } frame
            || _settingsWindow is not null || _craftPicker is not null || _editor is not null || _pauseMenu is not null || _report is not null || _map is { Active: true })
            return;
        var now = Time.GetTicksMsec();
        if ((now - _lastClickMs) / 1000.0 > UiTheme.MapDoubleClickSeconds || position.DistanceTo(_lastClickPosition) > UiTheme.MapDoubleClickPixels)
        {
            _lastClickMs = now;
            _lastClickPosition = position;
            return;
        }
        _lastClickMs = 0;
        if (PickFocusAt(frame, position) is not { } hit)
            return;
        // A double click on another person (an EVA kerbal) takes control of them; the camera then follows the controlled vessel, which is index 0 after the switch.
        // A refused switch (out of range, ...) keeps the focus-only behaviour and says why. Any other craft, debris or a body is focused only.
        if (hit.VesselIndex >= 0 && _session is { } session && hit.VesselIndex != DemoFreePlaySession.PrimaryVesselIndex
            && hit.VesselIndex < session.World.Vessels.Count && session.World.Vessels[hit.VesselIndex].Kind == VesselKind.Eva)
        {
            var failed = session.SwitchControlTo(hit.VesselIndex);
            if (failed is null)
            {
                _input.Focus = MapCameraRules.CameraFocus.OnCraft(DemoFreePlaySession.PrimaryVesselIndex);
                return;
            }
            session.PostMessage(Periapsis.Sim.Messages.MessageCategory.Vessel, Periapsis.Sim.Messages.MessageSeverity.Warning,
                Txt.Get("#PERI_tsc_cannot_take_control", failed), "", toast: true);
        }
        _input.Focus = hit.VesselIndex >= 0 ? MapCameraRules.CameraFocus.OnCraft(hit.VesselIndex) : MapCameraRules.CameraFocus.OnBody(hit.BodyId);
    }

    /// <summary>The craft or body nearest to a screen position, within the shared tolerance (scaled with the UI); null when none is near. Public for the harness.</summary>
    public MapCameraRules.FocusCandidate? PickFocusAt(RenderFrameSnapshot frame, Vector2 screen)
    {
        if (_camera is null)
            return null;
        var candidates = new List<MapCameraRules.FocusCandidate>();
        foreach (var body in frame.Bodies)
            AddCandidate(candidates, GodotFrames.Position(body), -1, body.Id);
        for (var i = 0; i < frame.Vessels.Count; i++)
            AddCandidate(candidates, GodotFrames.Position(frame.Vessels[i]), i, -1);
        return MapCameraRules.NearestFocusCandidate(candidates, screen.X, screen.Y, UiTheme.Px(UiTheme.MapFocusClickPixels));
    }

    private void AddCandidate(List<MapCameraRules.FocusCandidate> list, Vector3 world, int vesselIndex, int bodyId)
    {
        if (_camera!.IsPositionBehind(world))
            return;
        var screen = _camera.UnprojectPosition(world);
        list.Add(new MapCameraRules.FocusCandidate(vesselIndex, bodyId, screen.X, screen.Y));
    }

    /// <summary>Where a craft or body is on the screen now (the harness aims its double click with it); null when it is behind the camera.</summary>
    public Vector2? ScreenPositionOf(MapCameraRules.CameraFocus target)
    {
        if (_camera is null || _focusFrame is not { } frame)
            return null;
        Vector3? world = null;
        if (target.VesselIndex >= 0 && target.VesselIndex < frame.Vessels.Count)
            world = GodotFrames.Position(frame.Vessels[target.VesselIndex]);
        else if (FindBody(frame, target.BodyId) is { } body)
            world = GodotFrames.Position(body);
        return world is { } w && !_camera.IsPositionBehind(w) ? _camera.UnprojectPosition(w) : null;
    }
}
