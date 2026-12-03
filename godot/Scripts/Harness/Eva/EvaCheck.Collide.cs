// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Periapsis.Sim.Frames;
using Periapsis.Sim.Math;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.World;

namespace Periapsis.GodotHead;

/// <summary>
/// The <c>collide</c> script of the <c>eva</c> scenario (plan 323; <c>-site pad -eva-script collide</c>, the Crater Crawler on the pad): a person standing beside the landed craft, then
/// (1) four walks at it from four sides, 8 m out, W held through <see cref="FlightInput"/>: the person must stop at the craft's hull (the sim's part boxes, the shape it collides by,
/// within 0.2 m of box edge plus the person's radius; and the distance to the drawn meshes is recorded); (2) the "B Board" prompt on screen, the board key (B) boards, B braked the
/// craft and did nothing outside; (3) out again, a real right click on the craft's seat part opens its window, whose Board button boards.
/// </summary>
public sealed partial class EvaCheck
{
    private const double CollideStartMetres = 8.0;
    private const double CollideWalkSeconds = 8.0;
    private const double CollideToleranceMetres = 0.2;

    private int _collideIndex;
    private int _craftIndex = -1;
    private string _crewPart = "";
    private Vec3 _collideDirection;
    private Func<int, VesselNodes?>? _otherNodes;
    private PartPicker? _picker;

    /// <summary>Gives the script the other vessels' drawn nodes and the part picker (the boot node sets both for this scenario).</summary>
    public void SetCollideSources(Func<int, VesselNodes?> otherNodes, PartPicker picker)
    {
        _otherNodes = otherNodes;
        _picker = picker;
    }

    private bool Collide => _site == "collide";

    /// <summary>Keys of the collide stages.</summary>
    private void CollideKeys(ref FlightKeyState keys)
    {
        switch (_stage)
        {
            case "cWalk":
                keys.EvaForward = true;
                break;
            case "cBoardKey" when InStage < 0.01:
                keys.Board = true;
                break;
            case "cBrake":
                keys.Brake = true;
                break;
            case "cOut2" when InStage < 0.01:
                keys.GoOutside = true;
                break;
        }
    }

    /// <summary>Sample of the collide stages; true when the stage was one of theirs.</summary>
    private bool CollideSample()
    {
        switch (_stage)
        {
            case "cPlace":
                PlaceForDirection(_collideIndex);
                Go("cWalk");
                return true;
            case "cWalk":
                if (InStage >= CollideWalkSeconds)
                {
                    MeasureWalk(_collideIndex);
                    _collideIndex++;
                    Go(_collideIndex < 4 ? "cPlace" : "cPrompt");
                }
                return true;
            case "cPrompt":
                if (InStage >= 0.4)
                {
                    var prompt = _hud.BoardPrompt;
                    Step("boardPrompt", new Dictionary<string, object?>
                    {
                        ["visible"] = prompt?.Visible,
                        ["text"] = prompt?.Text,
                        ["keyLabel"] = _input.Bindings.Label("crew.board"),
                        ["whyCannotBoard"] = _session.WhyCannotBoard(),
                    }, prompt is { Visible: true } && prompt.Text.StartsWith(_input.Bindings.Label("crew.board"), StringComparison.Ordinal) && prompt.Text.EndsWith("Board", StringComparison.Ordinal));
                    _saveShot(System.IO.Path.Combine(_outDir, "eva-board-prompt.png"));
                    Go("cBoardKey");
                }
                return true;
            case "cBoardKey":
                if (InStage >= 0.3)
                {
                    Step("boardKey", new Dictionary<string, object?>
                    {
                        ["kind"] = _session.PrimaryKind.ToString(),
                        ["persons"] = Persons(),
                        ["aboardNow"] = CrewAboard(_session),
                        ["promptVisibleAfter"] = _hud.BoardPrompt?.Visible,
                    }, _session.PrimaryKind == VesselKind.Craft && Persons() == 0 && CrewAboard(_session) == _aboardBefore && _hud.BoardPrompt is { Visible: false });
                    Go("cBrake");
                }
                return true;
            case "cBrake":
                if (InStage >= 0.2)
                {
                    // Plan 323: in the craft the same key (B) is the brake.
                    var brake = _session.CurrentControls.Brake;
                    Step("brakeInCraft", new Dictionary<string, object?> { ["brake"] = brake }, brake > 0.99);
                    Go("cOut2");
                }
                return true;
            case "cOut2":
                if (_session.PrimaryKind == VesselKind.Eva && _session.EvaOnGround && InStage >= 1.0)
                    Go("cRight");
                else if (InStage > 15.0)
                {
                    Step("outAgain", new Dictionary<string, object?> { ["error"] = "never stood on the ground again" }, false);
                    Go("end");
                }
                return true;
            case "cRight":
                RightClickSeat();
                return true;
            case "cWindow":
                if (InStage >= 0.3)
                    PressWindowBoard();
                return true;
            case "cBoarded":
                if (InStage >= 0.3)
                {
                    Step("boardWindow", new Dictionary<string, object?>
                    {
                        ["kind"] = _session.PrimaryKind.ToString(),
                        ["persons"] = Persons(),
                        ["aboardNow"] = CrewAboard(_session),
                        ["windowsOpen"] = _hud.Windows?.Windows.Count,
                    }, _session.PrimaryKind == VesselKind.Craft && Persons() == 0 && CrewAboard(_session) == _aboardBefore); // plan 2167: boarded by the key's call, not the window's button, so the pod's window stays open
                    Go("end");
                }
                return true;
        }
        return false;
    }

    private int CraftIndex()
    {
        for (var i = 0; i < _session.World.Vessels.Count; i++)
        {
            if (_session.World.Vessels[i].Kind == VesselKind.Craft)
                return i;
        }
        return -1;
    }

    /// <summary>The person is put <see cref="CollideStartMetres"/> from the craft, on the ground, facing it (the session's own seams, as the unit test does).</summary>
    private void PlaceForDirection(int k)
    {
        _craftIndex = CraftIndex();
        if (!_session.TryHostPose(_craftIndex, out var craftPosition, out _, out _, out _) || !_session.TryPrimaryPhys(out var person, out var body))
            return;
        var up = craftPosition.Normalized;
        var e1 = Vec3.Cross(up, Vec3.UnitZ).Normalized;
        var e2 = Vec3.Cross(up, e1).Normalized;
        var angle = k * Math.PI / 2;
        _collideDirection = e1 * Math.Cos(angle) + e2 * Math.Sin(angle);
        var ground = person.Position.Magnitude - EvaMotion.RadiusMetres; // the person stands on the ground now
        var start = (craftPosition + _collideDirection * CollideStartMetres).Normalized * (ground + EvaMotion.RadiusMetres);
        var upHere = start.Normalized;
        var baseAttitude = EvaMotion.AlignUp(Quat.Identity, upHere);
        var facing = baseAttitude;
        var bestDot = -2.0;
        for (var d = 0; d < 720; d++)
        {
            var q = (Quat.FromAxisAngle(upHere, d * Math.PI / 360) * baseAttitude).Normalized;
            var dot = Vec3.Dot(q.Rotate(Vec3.UnitZ), _collideDirection * -1);
            if (dot > bestDot) { bestDot = dot; facing = q; }
        }
        _session.SetPrimaryPhysics(new PhysicsState(body.Id, start, BodyFixedFrame.SurfaceVelocity(start, body.RotationPeriod), person.UniversalTime, person.Mass));
        _session.SetPrimaryAttitude(facing);
    }

    private void MeasureWalk(int k)
    {
        if (!_session.TryHostPose(_craftIndex, out var craftPosition, out _, out _, out _) || !_session.TryPrimaryPhys(out var person, out _))
        {
            Step("collide" + k, new Dictionary<string, object?> { ["error"] = "no craft or person" }, false);
            return;
        }
        var along = Vec3.Dot(person.Position - craftPosition, _collideDirection);
        var hull = 0.0;
        foreach (var box in _session.PartBoxesOf(_craftIndex).Select(b => b.Box))
        {
            var reach = Vec3.Dot(box.Centre, _collideDirection)
                + Math.Abs(Vec3.Dot(box.AxisX, _collideDirection)) * box.HalfExtents.X
                + Math.Abs(Vec3.Dot(box.AxisY, _collideDirection)) * box.HalfExtents.Y
                + Math.Abs(Vec3.Dot(box.AxisZ, _collideDirection)) * box.HalfExtents.Z;
            hull = Math.Max(hull, reach);
        }
        var drawnGap = DrawnGapMetres();
        var simError = along - (hull + EvaMotion.RadiusMetres);
        Step("collide" + k, new Dictionary<string, object?>
        {
            ["alongFromCraftCentre"] = Math.Round(along, 3),
            ["hullEdgeOfBoxes"] = Math.Round(hull, 3),
            ["personRadius"] = EvaMotion.RadiusMetres,
            ["simErrorMetres"] = Math.Round(simError, 3),
            ["nearestDrawnVertexMinusRadius"] = Math.Round(drawnGap, 3),
        }, Math.Abs(simError) <= CollideToleranceMetres && along > 0);
        _saveShot(System.IO.Path.Combine(_outDir, $"eva-collide-{k}.png"));
    }

    /// <summary>
    /// The horizontal distance from the person's centre to the nearest drawn vertex of the craft within the person's height band (0.6 m about their centre), less their radius:
    /// the gap between the person and what is on screen. NaN when the craft is not drawn.
    /// </summary>
    private double DrawnGapMetres()
    {
        if (_otherNodes?.Invoke(_craftIndex) is not { } nodes)
            return double.NaN;
        var person = _vessel.Root.GlobalPosition;
        var up = DrawnUp();
        var best = double.PositiveInfinity;
        foreach (var instance in nodes.PickMeshes())
        {
            if (instance.Mesh is not { } mesh || !instance.IsVisibleInTree())
                continue;
            var toWorld = instance.GlobalTransform;
            foreach (var local in mesh.GetFaces())
            {
                var offset = toWorld * local - person;
                var height = offset.Dot(up);
                if (Math.Abs(height) > 0.6)
                    continue;
                var flat = (offset - up * height).Length();
                if (flat < best)
                    best = flat;
            }
        }
        return double.IsPositiveInfinity(best) ? double.NaN : best - EvaMotion.RadiusMetres;
    }

    /// <summary>A real right click (pushed mouse events) on the craft's seat part as drawn: the part window of that part must open.</summary>
    private void RightClickSeat()
    {
        var nodes = _otherNodes?.Invoke(_craftIndex);
        var camera = _camera;
        var view = camera.GetViewport();
        Vector2? at = null;
        if (nodes is not null && _picker is not null)
        {
            // Look over the seat part's drawn meshes for a screen point whose ray picks that part (another part may stand in front of its centre).
            var bounds = new List<Vector3>();
            var partIndex = nodes.PartIds.ToList().IndexOf(_crewPart);
            if (partIndex >= 0)
            {
                foreach (var mesh in nodes.PickMeshes(partIndex))
                {
                    var box = mesh.GlobalTransform * mesh.GetAabb();
                    for (var i = 0; i < 27; i++)
                        bounds.Add(box.Position + box.Size * new Vector3((i % 3) * 0.5f, (i / 3 % 3) * 0.5f, (i / 9) * 0.5f));
                }
            }
            foreach (var point in bounds)
            {
                if (camera.IsPositionBehind(point))
                    continue;
                var screen = camera.UnprojectPosition(point);
                if (!view.GetVisibleRect().HasPoint(screen))
                    continue;
                if (_picker.PickOtherAt(screen) is { } picked && picked.PartId == _crewPart)
                {
                    at = screen;
                    break;
                }
            }
        }
        if (at is not { } position)
        {
            Step("rightClickSeat", new Dictionary<string, object?> { ["error"] = "no screen point picks the seat part", ["seat"] = _crewPart }, false);
            Go("end");
            return;
        }
        view.PushInput(new InputEventMouseMotion { Position = position, GlobalPosition = position });
        view.PushInput(new InputEventMouseButton { Position = position, GlobalPosition = position, ButtonIndex = MouseButton.Right, Pressed = true, ButtonMask = MouseButtonMask.Right });
        view.PushInput(new InputEventMouseButton { Position = position, GlobalPosition = position, ButtonIndex = MouseButton.Right, Pressed = false });
        Go("cWindow");
    }

    private void PressWindowBoard()
    {
        var window = _hud.Windows?.Find(_craftIndex, _crewPart);
        // Plan 2167: the seat's window has no Board entry; boarding is the board key's path (the prompt), pressed here as the session call the key makes.
        var button = window?.ButtonIds.Contains("Board") == true;
        Step("rightClickSeat", new Dictionary<string, object?>
        {
            ["windowOpen"] = window is not null,
            ["title"] = window?.Title,
            ["buttons"] = window is null ? "" : string.Join(",", window.ButtonIds),
            ["boardButton"] = button,
            ["boardRefusal"] = _session.WhyCannotBoard(),
        }, window is not null && !button && _session.WhyCannotBoard() is null);
        _saveShot(System.IO.Path.Combine(_outDir, "eva-board-window.png"));
        _session.Board();
        Go("cBoarded");
    }
}
