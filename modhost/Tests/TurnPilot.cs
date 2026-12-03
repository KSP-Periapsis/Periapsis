// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Math;

namespace Periapsis.ModHost.Native.Tests;

/// <summary>
/// Plan 1682: a scripted pilot for a level turn: 5 s level, a 30 degree bank held until the heading has turned 90 degrees (less a lead for the roll-out),
/// back to wings level and 15 s more. Pitch from the climb rate and the height error, roll from the bank error, throttle from the airspeed; our controls'
/// signs (a positive pitch rate is nose down, a positive roll rate lowers the bank as the readout measures it). Keeps what the check needs. The Godot
/// harness <c>-mods-aero-fly</c> flies the same law.
/// </summary>
internal sealed class TurnPilot
{
    public const double Altitude = 1000, Airspeed = 200, Bank = 30, Turn = 90, Lead = 3, LevelSeconds = 5, AfterSeconds = 15;

    private double _throttle = 0.5;
    private double _lastT;
    private double? _startHeading;
    private double _turnedDeg;
    private double? _rolloutAt;

    public bool Done { get; private set; }
    public double MaxBank { get; private set; }
    public double WorstHeight { get; private set; }
    public double WorstBankLast10 { get; private set; }
    public double TurnedDeg => _turnedDeg;
    public string Phase => _rolloutAt is not null ? "rollout" : _lastT > LevelSeconds ? "turn" : "level";

    public List<string> Failures
    {
        get
        {
            var f = new List<string>();
            if (Math.Abs(MaxBank - Bank) > 6)
                f.Add($"bank reached {MaxBank:F1} deg, not {Bank}");
            if (Math.Abs(_turnedDeg - Turn) > 15)
                f.Add($"heading turned {_turnedDeg:F1} deg, not {Turn}");
            if (WorstHeight > 150)
                f.Add($"height error {WorstHeight:F1} m");
            if (WorstBankLast10 > 5)
                f.Add($"bank over the last 10 s {WorstBankLast10:F1} deg");
            return f;
        }
    }

    public string Summary => string.Format(System.Globalization.CultureInfo.InvariantCulture,
        "max bank {0:F1} deg, heading turned {1:F1} deg, worst height error {2:F1} m, worst bank over the last 10 s {3:F1} deg, roll-out at {4:F1} s",
        MaxBank, _turnedDeg, WorstHeight, WorstBankLast10, _rolloutAt ?? double.NaN);

    /// <summary>The controls for this moment (time since release, s; heading degrees clockwise from north).</summary>
    public (double Pitch, double Roll, double Throttle) Fly(double t, double alt, double speed, double vs, double bank, double heading)
    {
        var dt = Math.Max(0, t - _lastT);
        _lastT = t;
        _startHeading ??= heading;
        var turned = heading - _startHeading.Value;
        turned = Math.Abs(((turned + 540) % 360) - 180);
        _turnedDeg = Math.Max(_turnedDeg, turned);
        double target = 0;
        if (t > LevelSeconds && _rolloutAt is null)
        {
            target = Bank;
            MaxBank = Math.Max(MaxBank, Math.Abs(bank));
            if (_turnedDeg >= Turn - Lead)
                _rolloutAt = t;
        }
        if (t > LevelSeconds)
            WorstHeight = Math.Max(WorstHeight, Math.Abs(alt - Altitude));
        if (_rolloutAt is { } r)
        {
            if (t > r + AfterSeconds - 10)
                WorstBankLast10 = Math.Max(WorstBankLast10, Math.Abs(bank));
            if (t > r + AfterSeconds)
                Done = true;
        }
        var pitch = Math.Clamp(0.04 * vs + 0.01 * (alt - Altitude), -0.785, 0.785);
        var roll = Math.Clamp(0.015 * (bank - target), -0.25, 0.25);
        _throttle = Math.Clamp(_throttle + dt * 0.005 * (Airspeed - speed), 0, 1);
        return (pitch, roll, Math.Clamp(_throttle + 0.05 * (Airspeed - speed), 0, 1));
    }

    public string Row(double t, double alt, double speed, double vs, double bank, Vec3 command) => string.Format(System.Globalization.CultureInfo.InvariantCulture,
        "t {0,5:F1} s ({1}): altitude {2,7:F1} m, airspeed {3,6:F1} m/s, vertical {4,6:F1} m/s, bank {5,6:F1} deg, turned {6,5:F1} deg, throttle {7:F2}, surface command {8:F2} {9:F2} {10:F2}",
        t, Phase, alt, speed, vs, bank, _turnedDeg, _throttle, command.X, command.Y, command.Z);
}
