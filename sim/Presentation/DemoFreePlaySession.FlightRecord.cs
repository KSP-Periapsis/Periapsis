// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Globalization;
using Periapsis.Data.Parts;
using Periapsis.Sim.Frames;
using Periapsis.Sim.Math;
using Periapsis.Sim.World;

namespace Periapsis.Sim.Presentation;

/// <summary>Why a flight ended (plan 234).</summary>
public enum FlightEndCause
{
    None,
    /// <summary>The craft is gone: impact or overheating of every part.</summary>
    Destroyed,
    /// <summary>The vessel still exists but no part with command capability is left.</summary>
    CommandLost,
}

/// <summary>The primary craft's flight statistics since launch (plan 234). Immutable snapshot.</summary>
public sealed record FlightRecordSnapshot(
    bool Started,
    double StartUt,
    double DurationSeconds,
    double MaxSurfaceSpeed,
    double MaxMach,
    double MaxAltitudeMetres,
    double MaxDynamicPressureKPa,
    double MaxFeltG,
    double GroundDistanceMetres,
    double MaxGroundDistanceMetres,
    int PartsAtLaunch,
    int PartsNow,
    FlightEndCause EndCause)
{
    public static FlightRecordSnapshot Empty { get; } =
        new(false, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, FlightEndCause.None);
}

/// <summary>Raised once when a flight ends: the cause, the one-line reason and the record at that moment.</summary>
public sealed record FlightEndedEvent(FlightEndCause Cause, string Message, FlightRecordSnapshot Record);

public sealed partial class DemoFreePlaySession
{
    private const double StandardGravityMetresPerSecondSquared = 9.80665;

    private bool _recStarted;
    private double _recStartUt;
    private double _recLastUt;
    private double _recMaxSpeed, _recMaxMach, _recMaxAltitude, _recMaxQKPa, _recMaxG;
    private double _recGroundDistance, _recMaxGroundDistance;
    private int _recPartsAtLaunch, _recPartsNow;
    private bool _recHadCommand;
    private Vec3 _recStartBodyFixed;
    private Vec3? _recPrevVelocity;
    private Vec3? _recPrevPosition;
    private double _recPrevVelocityUt;
    private int _recSwitchCount;
    private bool _recEnded;
    private FlightEndCause _recEndCause;

    /// <summary>Raised once, the first step the craft is destroyed or loses its command parts (plan 234).</summary>
    public event Action<FlightEndedEvent>? FlightEnded;

    /// <summary>The newest flight end, or null; with <see cref="FlightEndSerial"/> so a host says it once.</summary>
    public FlightEndedEvent? LastFlightEnd { get; private set; }

    /// <summary>Grows with each flight end.</summary>
    public int FlightEndSerial { get; private set; }

    /// <summary>The primary craft's flight statistics since launch or the last revert (plan 234). Not saved.</summary>
    public FlightRecordSnapshot FlightRecord => BuildFlightRecord();

    /// <summary>Forget the record and re-arm the end event. Called on every spawn (launch, revert, orbital fixtures).</summary>
    public void ResetFlightRecord()
    {
        _recStarted = false;
        _recEnded = false;
        _recEndCause = FlightEndCause.None;
        _recPrevVelocity = null;
        _recMaxSpeed = _recMaxMach = _recMaxAltitude = _recMaxQKPa = _recMaxG = 0;
        _recGroundDistance = _recMaxGroundDistance = 0;
        _recPartsAtLaunch = _recPartsNow = 0;
        _recHadCommand = false;
    }

    private FlightRecordSnapshot BuildFlightRecord() => !_recStarted
        ? FlightRecordSnapshot.Empty
        : new FlightRecordSnapshot(
            true, _recStartUt, System.Math.Max(0, _recLastUt - _recStartUt), _recMaxSpeed, _recMaxMach,
            _recMaxAltitude, _recMaxQKPa, _recMaxG, _recGroundDistance, _recMaxGroundDistance,
            _recPartsAtLaunch, _recPartsNow, _recEndCause);

    /// <summary>Whether the primary has any part with command capability, asleep or not. False when not judged.</summary>
    private bool PrimaryHasAnyCommandPart(WorldVessel entry)
    {
        if (entry.AssemblyParts is not { } parts || _partCatalogueByName is null)
            return false;
        foreach (var part in parts)
        {
            if (part.PartName is { } name && _partCatalogueByName.TryGetValue(name, out var def)
                && CommandModuleData.HasCommandModule(def))
                return true;
        }
        return false;
    }

    /// <summary>One cheap update after each step (plan 234). Does nothing for a person, a flag or a frozen hub.</summary>
    private void UpdateFlightRecord(double deltaTime, double warpRate)
    {
        if (Frozen || World.Vessels.Count <= PrimaryVesselIndex)
            return;
        var entry = World.Vessels[PrimaryVesselIndex];
        if (entry.Kind != VesselKind.Craft)
        {
            // EVA and flags are not the flight: pause the record; it restarts when a craft is controlled again.
            _recStarted = false;
            _recPrevVelocity = null;
            return;
        }
        if (!TryGetPrimaryRelativeState(out var state, out var body))
            return;

        var ut = World.UniversalTime;
        // A switch of controlled vessel, or time running backwards (a load), starts a new record.
        if (_recStarted && (_recSwitchCount != ControlSwitchCount || ut < _recLastUt - 1e-9))
        {
            _recStarted = false;
            _recEnded = false;
            _recEndCause = FlightEndCause.None;
        }
        var partCount = entry.AssemblyParts?.Count ?? 0;
        var bodyFixed = BodyFixedFrame.FromInertial(state.Position, body.RotationAngleAt(ut));
        if (!_recStarted)
        {
            _recStarted = true;
            _recSwitchCount = ControlSwitchCount;
            _recStartUt = ut;
            _recMaxSpeed = _recMaxMach = _recMaxAltitude = _recMaxQKPa = _recMaxG = 0;
            _recGroundDistance = _recMaxGroundDistance = 0;
            _recPartsAtLaunch = partCount;
            _recHadCommand = PrimaryHasAnyCommandPart(entry);
            _recStartBodyFixed = bodyFixed;
            _recPrevVelocity = null;
            _recEndCause = FlightEndCause.None;
        }
        _recLastUt = ut;
        _recPartsNow = partCount;

        var surface = BodyFixedFrame.SurfaceVelocity(state.Position, body.RotationPeriod);
        var speed = (state.Velocity - surface).Magnitude;
        _recMaxSpeed = System.Math.Max(_recMaxSpeed, speed);
        if (body.EquatorialRadius is double radius && radius > 0)
            _recMaxAltitude = System.Math.Max(_recMaxAltitude, state.Position.Magnitude - radius);
        var air = LastAir;
        if (air.Airspeed > 0)
        {
            _recMaxMach = System.Math.Max(_recMaxMach, air.Mach);
            _recMaxQKPa = System.Math.Max(_recMaxQKPa, 0.5 * air.Density * air.Airspeed * air.Airspeed / 1000.0);
        }

        // Felt acceleration: what the craft's own structure carries, from the inertial velocity change less gravity.
        var warped = System.Math.Abs(warpRate - 1.0) > 1e-6;
        if (_recPrevVelocity is { } prev && body.Mu > 0 && !warped)
        {
            var dt = ut - _recPrevVelocityUt;
            var r = state.Position.Magnitude;
            // A step whose position jump the mean velocity cannot explain is a teleport (spawn, revert, harness
            // placement), not flight: it carries no felt acceleration. 10 m of slack covers integration error.
            var teleported = _recPrevPosition is { } prevPos
                && ((state.Position - prevPos) - (state.Velocity + prev) * (0.5 * dt)).Magnitude > 10.0;
            if (dt > 0 && dt <= 1.0 && r > 0 && !teleported)
            {
                var gravity = state.Position * (-body.Mu / (r * r * r));
                var felt = ((state.Velocity - prev) * (1.0 / dt) - gravity).Magnitude / StandardGravityMetresPerSecondSquared;
                _recMaxG = System.Math.Max(_recMaxG, felt);
            }
        }
        _recPrevVelocity = warped ? null : state.Velocity;
        _recPrevPosition = warped ? null : state.Position;
        _recPrevVelocityUt = ut;

        if (body.EquatorialRadius is double rad && rad > 0
            && _recStartBodyFixed.Magnitude > 0 && bodyFixed.Magnitude > 0)
        {
            var cos = Vec3.Dot(_recStartBodyFixed.Normalized, bodyFixed.Normalized);
            _recGroundDistance = rad * System.Math.Acos(System.Math.Clamp(cos, -1.0, 1.0));
            _recMaxGroundDistance = System.Math.Max(_recMaxGroundDistance, _recGroundDistance);
        }

        if (_recEnded)
            return;
        if (IsCrashed)
            RaiseFlightEnd(FlightEndCause.Destroyed, DestroyedCauseLine());
        else if (_recHadCommand && !PrimaryHasAnyCommandPart(entry))
            RaiseFlightEnd(FlightEndCause.CommandLost, "The command part is gone; nobody can fly the craft.");
    }

    /// <summary>The reason a craft was destroyed, for the report: the overheat message or the impact speed.</summary>
    public string DestroyedCauseLine()
    {
        if (LastOverheat is { } burnt && (LastImpact is not { } hit || burnt.Time >= hit.Time))
            return burnt.Message;
        if (LastImpact is { } crash)
            return string.Format(CultureInfo.InvariantCulture, "Impact at {0:F1} m/s.", crash.Speed);
        return "The craft was destroyed.";
    }

    private void RaiseFlightEnd(FlightEndCause cause, string message)
    {
        _recEnded = true;
        _recEndCause = cause;
        var ended = new FlightEndedEvent(cause, message, BuildFlightRecord());
        LastFlightEnd = ended;
        FlightEndSerial++;
        FlightEnded?.Invoke(ended);
    }

    /// <summary>Test and harness seam: raise the end event without destroying anything. Returns false if one already fired.</summary>
    public bool ForceFlightEnd(FlightEndCause cause)
    {
        if (_recEnded || cause == FlightEndCause.None)
            return false;
        if (!_recStarted)
            UpdateFlightRecord(0, 1.0);
        RaiseFlightEnd(cause, cause == FlightEndCause.Destroyed
            ? "Forced for testing: craft destroyed."
            : "Forced for testing: command lost.");
        return true;
    }
}
