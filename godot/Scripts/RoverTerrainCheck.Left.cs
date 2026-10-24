// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Linq;
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Frames;
using Periapsis.Sim.Math;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.World;

namespace Periapsis.GodotHead;

/// <summary>
/// Plan 607, <c>-rt-left brake|free</c>: the rover is put on the moon as above, settles, and its person goes outside (the brake latch on for <c>brake</c>, off for <c>free</c>). The craft left behind is
/// read every frame: near (12 s, the person beside it) it must be on its wheels (a rover on a slope stays put with the brakes on and rolls without); the person is then moved 230 m away (past the
/// wheel physics' range: the craft's height and speed must carry over with no jump), brought back (the wheels take it again), put beside it, and boards (the craft must not jump). Run with
/// <c>PERIAPSIS_HARNESS_SECONDS=32</c>.
/// </summary>
public sealed partial class RoverTerrainCheck
{
    private readonly string? _left;
    private const double LeftEvaAt = 4.0, LeftNearSeconds = 12.0, LeftFarSeconds = 4.0, LeftBackSeconds = 5.0, LeftWalkMetres = 230.0;

    private string _leftPhase = "settle";
    private double _leftPhaseStart;
    private int _leftCraft = -1;
    private string? _leftEvaRefusal, _leftBoardRefusal;
    private Vec3 _leftStart, _leftOffset;
    private double _leftHeightBefore = double.NaN;
    private double _nearMaxMoved, _nearMinContacts = double.MaxValue, _nearHeightMin = double.MaxValue, _nearHeightMax = double.MinValue, _nearTopSpeed;
    private int _nearFrames, _nearOnWheels;
    private double _handOverSpeedBefore = double.NaN, _handOverSpeedAfter = double.NaN, _farWorstStep, _farHeightMin = double.MaxValue, _farHeightMax = double.MinValue;
    private int _farFrames, _farOnWheels;
    private double _lastHeight = double.NaN;
    private double _backWorstStep;
    private bool _backOnWheels;
    private bool _boardedLeft;
    private double _boardPeakVertical, _boardHeightMin = double.MaxValue, _boardHeightMax = double.MinValue;
    private bool _leftDone;

    private void PlaceOnBody()
    {
        var home = _session.PadBodyId;
        var id = home;
        if (int.TryParse(_bodyKind, out var explicitId))
        {
            id = explicitId;
        }
        else if (!string.Equals(_bodyKind, "home", StringComparison.OrdinalIgnoreCase))
        {
            var moon = _session.DebugBodies().FirstOrDefault(b => b.ParentId == home);
            if (moon.EquatorialRadius is null)
            {
                _error = "no moon of the home body";
                return;
            }
            id = moon.Id;
        }
        _bodyId = id;
        if (!_place(id, _lat, _lon))
            _error = "the debug placement was refused";
    }

    private bool LeftFailed =>
        _leftEvaRefusal is not null || _leftBoardRefusal is not null || _leftCraft < 0 || !_leftDone
        || _nearOnWheels < _nearFrames || _nearMinContacts < 1
        || (_left == "brake" && _nearMaxMoved > 0.15)
        || _farOnWheels > 1 || _farWorstStep > 0.1 || Math.Abs(_handOverSpeedAfter - _handOverSpeedBefore) > 0.15
        || !_backOnWheels || _backWorstStep > 0.1
        || !_boardedLeft || _boardPeakVertical > 0.3 || Math.Abs(_boardHeightMin - _leftHeightBefore) > 0.15 || Math.Abs(_boardHeightMax - _leftHeightBefore) > 0.15;

    private Vec3 CraftBodyFixed()
    {
        var body = _session.World.Bodies.First(b => b.Id == _bodyId);
        var vessel = _session.World.Vessels[_leftCraft].Vessel;
        return BodyFixedFrame.FromInertial(vessel.RelativeState(body.Mu).Position, body.RotationAngleAt(vessel.UniversalTime));
    }

    private double CraftHeight()
    {
        var body = _session.World.Bodies.First(b => b.Id == _bodyId);
        var bf = CraftBodyFixed();
        var (lat, lon, _) = BodyFixedFrame.ToElevationSpherical(bf);
        return bf.Magnitude - SurfaceQuery.ContactRadius(body, _sampler, lat, lon);
    }

    private double CraftSpeed()
    {
        var body = _session.World.Bodies.First(b => b.Id == _bodyId);
        var rel = _session.World.Vessels[_leftCraft].Vessel.RelativeState(body.Mu);
        return (rel.Velocity - BodyFixedFrame.SurfaceVelocity(rel.Position, body.RotationPeriod)).Magnitude;
    }

    private void LeftGo(string phase, double t)
    {
        _leftPhase = phase;
        _leftPhaseStart = t;
    }

    private void MovePerson(Vec3 bodyFixedPosition)
    {
        if (!_session.TryPrimaryPhys(out var phys, out var body))
            return;
        var position = BodyFixedFrame.ToInertial(bodyFixedPosition, body.RotationAngleAt(phys.UniversalTime));
        _session.SetPrimaryPhysicsOnGround(phys with { Position = position, Velocity = BodyFixedFrame.SurfaceVelocity(position, body.RotationPeriod) });
    }

    private void DriveLeft(double t)
    {
        _input.Apply(new FlightKeyState(), Harness.FixedStepSeconds);
        if (_error is not null || _leftDone)
            return;
        if (!_placed && t >= PlaceAtSeconds)
        {
            _placed = true;
            PlaceOnBody();
            return;
        }
        var inPhase = t - _leftPhaseStart;
        switch (_leftPhase)
        {
            case "settle" when _placed && t >= LeftEvaAt:
            {
                _session.EvaStartsOnLadder = false;
                if (ReadHeight() is { } h)
                    _leftHeightBefore = h.Height;
                _session.BrakeLatched = _left == "brake";
                var crew = _session.PrimaryCrew.Values.SelectMany(n => n).FirstOrDefault();
                _leftEvaRefusal = crew is null ? "no crew aboard" : _session.GoEva(crew);
                if (_leftEvaRefusal is not null)
                    return;
                _leftCraft = Enumerable.Range(0, _session.World.Vessels.Count).First(i => _session.World.Vessels[i].Kind == VesselKind.Craft);
                _leftStart = CraftBodyFixed();
                _session.TryPrimaryPhys(out var person, out var body);
                _leftOffset = BodyFixedFrame.FromInertial(person.Position, body.RotationAngleAt(person.UniversalTime)) - _leftStart;
                _leftHeightBefore = CraftHeight();
                _lastHeight = _leftHeightBefore;
                LeftGo("near", t);
                break;
            }
            case "near":
            {
                _nearFrames++;
                if (_session.IsLeftCraftOnWheels(_leftCraft))
                    _nearOnWheels++;
                var contacts = _session.LeftCraftContacts(_leftCraft).Count(c => c.InContact);
                _nearMinContacts = Math.Min(_nearMinContacts, contacts);
                _nearMaxMoved = Math.Max(_nearMaxMoved, (CraftBodyFixed() - _leftStart).Magnitude);
                var height = CraftHeight();
                _nearHeightMin = Math.Min(_nearHeightMin, height);
                _nearHeightMax = Math.Max(_nearHeightMax, height);
                _nearTopSpeed = Math.Max(_nearTopSpeed, CraftSpeed());
                if (inPhase >= LeftNearSeconds)
                {
                    _handOverSpeedBefore = CraftSpeed();
                    _lastHeight = height;
                    MovePerson(CraftBodyFixed() + _leftOffset.Normalized * LeftWalkMetres);
                    LeftGo("far", t);
                }
                break;
            }
            case "far":
            {
                _farFrames++;
                if (_session.IsLeftCraftOnWheels(_leftCraft))
                    _farOnWheels++;
                if (_farFrames == 1)
                    _handOverSpeedAfter = CraftSpeed();
                var height = CraftHeight();
                _farWorstStep = Math.Max(_farWorstStep, Math.Abs(height - _lastHeight));
                _lastHeight = height;
                _farHeightMin = Math.Min(_farHeightMin, height);
                _farHeightMax = Math.Max(_farHeightMax, height);
                if (inPhase >= LeftFarSeconds)
                {
                    MovePerson(CraftBodyFixed() + _leftOffset);
                    LeftGo("back", t);
                }
                break;
            }
            case "back":
            {
                var height = CraftHeight();
                _backWorstStep = Math.Max(_backWorstStep, Math.Abs(height - _lastHeight));
                _lastHeight = height;
                _backOnWheels = _session.IsLeftCraftOnWheels(_leftCraft);
                if (inPhase >= LeftBackSeconds)
                {
                    MovePerson(CraftBodyFixed() + _leftOffset);
                    _leftBoardRefusal = _session.Board();
                    _boardedLeft = _leftBoardRefusal is null;
                    LeftGo("boarded", t);
                }
                break;
            }
            case "boarded":
                if (ReadHeight() is { } r)
                {
                    _boardPeakVertical = Math.Max(_boardPeakVertical, Math.Abs(r.Vertical));
                    _boardHeightMin = Math.Min(_boardHeightMin, r.Height);
                    _boardHeightMax = Math.Max(_boardHeightMax, r.Height);
                }
                if (inPhase >= 4.0)
                    _leftDone = true;
                break;
        }
    }

    private object LeftReport() => new
    {
        mode = _left,
        evaRefusal = _leftEvaRefusal,
        boardRefusal = _leftBoardRefusal,
        completed = _leftDone,
        heightOverGroundBeforeMetres = Safe(_leftHeightBefore),
        near = new
        {
            frames = _nearFrames, framesOnWheels = _nearOnWheels, fewestWheelsInContact = _nearMinContacts == double.MaxValue ? -1 : (int)_nearMinContacts,
            maxMovedMetres = Safe(_nearMaxMoved), topSpeed = Safe(_nearTopSpeed), heightMinMetres = Safe(_nearHeightMin), heightMaxMetres = Safe(_nearHeightMax),
        },
        past230m = new
        {
            frames = _farFrames, framesOnWheels = _farOnWheels, speedBefore = Safe(_handOverSpeedBefore), speedAfterFirstStep = Safe(_handOverSpeedAfter),
            worstHeightStepMetres = Safe(_farWorstStep), heightMinMetres = Safe(_farHeightMin), heightMaxMetres = Safe(_farHeightMax),
        },
        backNear = new { onWheelsAgain = _backOnWheels, worstHeightStepMetres = Safe(_backWorstStep) },
        boarding = new { boarded = _boardedLeft, peakVerticalSpeed = Safe(_boardPeakVertical), heightMinMetres = Safe(_boardHeightMin), heightMaxMetres = Safe(_boardHeightMax) },
        pass = !LeftFailed,
    };
}
