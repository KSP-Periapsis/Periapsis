// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Periapsis.GodotHead.Ui;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead;

/// <summary>
/// The <c>cheats</c> scenario (plan 1679): on the pad, the debug window is opened on its Cheats page (photographed with every box off), each of the three
/// boxes is ticked through the checkbox itself (photographed again), and the craft burns at full throttle for <see cref="BurnSeconds"/>.
/// Held: each box sets its session flag, and with unlimited propellant every propellant tank is full at the end of the burn while the craft has climbed.
/// </summary>
public sealed class CheatsCheck
{
    public const string Scenario = "cheats";
    public const double OpenAtSeconds = 0.5;
    public const double TickAtSeconds = 1.0;
    public const double BurnFromSeconds = 1.5;
    public const double BurnSeconds = 8.0;
    public const double ScenarioSeconds = BurnFromSeconds + BurnSeconds + 1.0;

    public static bool IsScenario(string? scenario) => string.Equals(scenario, Scenario, StringComparison.OrdinalIgnoreCase);

    private readonly DemoFreePlaySession _session;
    private readonly Action _open;
    private readonly Func<DebugWindow?> _window;
    private readonly Action _close;
    private readonly Action _finish;
    private readonly Action<string> _saveShot;
    private readonly string _outDir;
    private readonly List<string> _problems = new();
    private int _phase;
    private double _startAltitude = double.NaN;
    private double _endAltitude = double.NaN;
    private double _minPropellantShare = 1.0;
    private bool _flagsSet;
    private bool _done;

    public bool Failed { get; private set; }

    public CheatsCheck(DemoFreePlaySession session, Action open, Func<DebugWindow?> window, Action close, Action finish, Action<string> saveShot, string outDir)
    {
        _session = session;
        _open = open;
        _window = window;
        _close = close;
        _finish = finish;
        _saveShot = saveShot;
        _outDir = outDir;
    }

    public void DriveBeforeStep(double t)
    {
        var held = _session.CurrentControls;
        var throttle = t >= BurnFromSeconds ? 1.0 : 0.0;
        _session.SetControls(new Periapsis.Sim.Physics.FlightControls(throttle, held.Attitude, StageRequested: _phase == 3 && t >= BurnFromSeconds && Mark(4)));
    }

    private bool Mark(int phase)
    {
        _phase = phase;
        return true;
    }

    public void Sample(double t)
    {
        if (_done)
            return;
        if (_phase == 0 && t >= OpenAtSeconds)
        {
            _phase = 1;
            _open();
            _window()?.ShowCategory("Cheats");
        }
        else if (_phase == 1 && t >= OpenAtSeconds + 0.2)
        {
            _phase = 2;
            _saveShot(Path.Combine(_outDir, "cheats-off.png"));
        }
        else if (_phase == 2 && t >= TickAtSeconds)
        {
            if (_window()?.CheatBoxes is { } boxes)
            {
                boxes.Electricity.ButtonPressed = true;
                boxes.Propellant.ButtonPressed = true;
                boxes.NoHeating.ButtonPressed = true;
            }
            else
                _problems.Add("the debug window has no cheat boxes");
            _flagsSet = _session.Cheats is { UnlimitedElectricity: true, UnlimitedPropellant: true, NoHeating: true };
            if (!_flagsSet)
                _problems.Add("ticking the boxes did not set the session's cheats");
            _phase = 3;
        }
        else if (_phase == 3 && t >= TickAtSeconds + 0.2 && !_shotOn)
        {
            _shotOn = true;
            _saveShot(Path.Combine(_outDir, "cheats-on.png"));
            _close();
        }

        if (_session.TryPrimaryPhys(out var phys, out var body))
        {
            var altitude = phys.Position.Magnitude - (body.EquatorialRadius ?? 0.0);
            if (t >= BurnFromSeconds && double.IsNaN(_startAltitude))
                _startAltitude = altitude;
            _endAltitude = altitude;
        }
        if (t >= BurnFromSeconds + 0.5 && _session.PrimaryInventory is { } inv)
        {
            var propellant = inv.Tanks.Where(tank => tank.MaxAmount > 0 && _session.Cheats.Refills(tank.Definition.Name) && tank.Definition.Name != "ElectricCharge").ToList();
            if (propellant.Count > 0)
                _minPropellantShare = Math.Min(_minPropellantShare, propellant.Sum(tank => tank.Amount) / propellant.Sum(tank => tank.MaxAmount));
        }
        if (t >= BurnFromSeconds + BurnSeconds)
        {
            _done = true;
            _finish();
        }
    }

    private bool _shotOn;

    public object Report()
    {
        if (_minPropellantShare < 1 - 1e-9)
            _problems.Add($"a propellant tank drained to {_minPropellantShare:P3} with unlimited propellant on");
        var climbed = _endAltitude - _startAltitude;
        if (!(climbed > 10.0))
            _problems.Add($"the craft did not climb under full throttle (climbed {climbed:F1} m)");
        Failed = _problems.Count > 0;
        return new Dictionary<string, object?>
        {
            ["cheats"] = new Dictionary<string, object?>
            {
                ["passed"] = !Failed,
                ["flagsSetByBoxes"] = _flagsSet,
                ["minPropellantShare"] = Math.Round(_minPropellantShare, 9),
                ["climbedMetres"] = Math.Round(climbed, 1),
                ["problems"] = _problems,
            },
        };
    }
}
