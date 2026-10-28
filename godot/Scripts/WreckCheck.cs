// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead;

/// <summary>
/// The <c>wreck</c> scenario (plan 727): the controlled craft (run with <c>-site orbit</c> and the Aeris 4A) loses its only cockpit to heat, and from then on no key reaches it.
/// At <see cref="DestroyAt"/> the cockpit is destroyed as the thermal path does it (<see cref="DemoFreePlaySession.OverheatCommandParts"/>); from <see cref="HoldFrom"/> to the end every
/// flight key a player has (full throttle, pitch, yaw, roll, translation, stage) is held through <see cref="FlightInput.Apply(in FlightKeyState, double)"/>, the code the keyboard runs.
/// Passes when the craft has lost command, the throttle is zero, no commanded rate got through, the craft's turning rate did not grow, and the flight-over event said command lost.
/// </summary>
public sealed class WreckCheck
{
    public const string Scenario = "wreck";
    public const double DestroyAt = 2.0;
    public const double HoldFrom = 2.5;
    public const double ScenarioSeconds = 7.0;

    public static bool IsScenario(string? scenario) => string.Equals(scenario, Scenario, StringComparison.OrdinalIgnoreCase);

    private readonly DemoFreePlaySession _session;
    private readonly FlightInput _input;
    private int _destroyed = -1;
    private bool _hadControlBefore;
    private double _maxThrottle, _maxRate, _maxTurn;
    private int _commandLostEvents;
    private int _partsBefore, _partsAfter;
    private bool _subscribed;
    private bool _ended;

    /// <summary>True when a measurement failed (the exit code is then 1).</summary>
    public bool Failed { get; private set; }

    private readonly Func<bool> _reportOpen;
    private readonly Action _continue;
    private bool _reportShown, _continued;

    /// <param name="reportOpen">Whether the flight-over report is open (it stops the session while it is).</param>
    /// <param name="continueFlight">What the report's Continue button does.</param>
    public WreckCheck(DemoFreePlaySession session, FlightInput input, Func<bool> reportOpen, Action continueFlight)
    {
        _session = session;
        _input = input;
        _reportOpen = reportOpen;
        _continue = continueFlight;
    }

    /// <summary>Destroys the cockpit, then holds every key.</summary>
    public void DriveBeforeStep(double t)
    {
        if (!_subscribed)
        {
            _subscribed = true;
            _session.FlightEnded += e => { if (e.Cause == FlightEndCause.CommandLost) _commandLostEvents++; };
        }
        if (_destroyed < 0 && t >= DestroyAt)
        {
            _hadControlBefore = _session.HasControlAuthority;
            _partsBefore = _session.World.Vessels[DemoFreePlaySession.PrimaryVesselIndex].AssemblyParts?.Count ?? 0;
            _destroyed = _session.OverheatCommandParts();
            _partsAfter = _session.World.Vessels[DemoFreePlaySession.PrimaryVesselIndex].AssemblyParts?.Count ?? 0;
        }
        if (t >= HoldFrom && !_continued)
        {
            // The report opened at the command loss and stopped the session; Continue lets the wreck go on, as the player does.
            _reportShown = _reportOpen();
            _continued = true;
            _continue();
        }
        var keys = new FlightKeyState();
        if (t is >= 0.5 and < DestroyAt)
            keys.ThrottleMax = true; // the engines are burning when the cockpit goes: the throttle must drop to zero, not hold
        if (t >= HoldFrom)
        {
            keys.ThrottleUp = true;
            keys.ThrottleMax = true;
            keys.PitchNoseDown = true;
            keys.YawPositive = true;
            keys.RollPositive = true;
            keys.TranslateRightPositive = true;
            keys.TranslateUpPositive = true;
            keys.TranslateForwardPositive = true;
            keys.Stage = t < HoldFrom + 0.1;
            keys.Brake = true;
            keys.SteerPositive = true;
        }
        _input.Apply(keys, Harness.FixedStepSeconds);
    }

    /// <summary>The state after each step.</summary>
    public void Sample(double t)
    {
        if (t < HoldFrom + 0.1)
            return;
        var c = _session.CurrentControls;
        _maxThrottle = Math.Max(_maxThrottle, Math.Abs(c.Throttle));
        _maxRate = Math.Max(_maxRate, Math.Max(Math.Abs(c.PitchRate), Math.Max(Math.Abs(c.YawRate), Math.Abs(c.RollRate))));
        _maxRate = Math.Max(_maxRate, Math.Max(Math.Abs(c.Brake), Math.Abs(c.WheelSteer)));
        _maxTurn = Math.Max(_maxTurn, _session.AngularVelocity.Magnitude);
        _ended = t >= ScenarioSeconds - 0.1;
    }

    /// <summary>The scenario's JSON object.</summary>
    public object Report()
    {
        var lost = _session.HasLostCommand;
        var reason = _session.ControlLostReason;
        var checks = new (string Name, bool Pass)[]
        {
            ("the cockpit was destroyed", _destroyed >= 1 && _partsAfter < _partsBefore),
            ("the craft had control before", _hadControlBefore),
            ("the flight-over report opened and Continue closed it", _reportShown),
            ("it has lost command", lost && !_session.HasControlAuthority),
            ("the HUD says why", reason == DemoFreePlaySession.NoCommandNoControlMessage),
            ("the throttle is zero whatever was held", _maxThrottle < 1e-9),
            ("no commanded rate got through", _maxRate < 1e-9),
            // In air or on the ground the wreck turns by itself (aero torque, contact); only in vacuum is any turning the keys' doing.
            ("the craft did not turn under the held keys (vacuum only)", _session.LastAir.Density > 1e-9 || _maxTurn < 0.05),
            ("the flight-over event said command lost, once", _commandLostEvents == 1),
            ("the scenario ran to its end", _ended),
        };
        var rows = new System.Collections.Generic.List<object>();
        foreach (var (name, pass) in checks)
        {
            Failed |= !pass;
            rows.Add(new { check = name, pass });
        }
        return new
        {
            checks = rows,
            destroyedParts = _destroyed,
            partsBefore = _partsBefore,
            partsAfter = _partsAfter,
            maxThrottle = _maxThrottle,
            maxCommandedRate = _maxRate,
            maxTurningRateRadPerSec = Math.Round(_maxTurn, 5),
            controlLostReason = reason,
            hasControlAuthority = _session.HasControlAuthority,
            ecCapacity = _session.PrimaryInventory?.PoolElectricChargeCapacity,
            ecCharge = _session.PrimaryInventory?.PoolElectricCharge,
            commandLostEvents = _commandLostEvents,
        };
    }
}
