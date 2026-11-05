// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead;

/// <summary>
/// The <c>firespitter</c> scenario (plan 1484): a biplane built of Firespitter parts (<c>tools/bench/firespitter-biplane.craft</c>: cockpit, tail fuselage, engine, a pair of gear) on the runway
/// (<c>-site runway -craft tools/bench/firespitter-biplane.craft -install &lt;modded copy&gt;</c>). The engine is staged at 1 s with the throttle at zero, so its rotor winds up on its own (the module's rise is
/// <c>powerProduction / maxRPM</c> a second: 15 s to full), the throttle goes to 0.5 at 18 s and the aircraft rolls on its gear.
/// <para>
/// Readings (each against a number worked out here from the published rules): the engine is activated by the stage (it appears in the engine readouts as activated); its rotor share at 8 s is the rise times the seconds since the
/// stage and at 17 s it is full; no thrust before the throttle; the propeller turns while the rotor does (turn angle grows, the blur copies show above half the rotor speed); the aircraft gains speed after the throttle; the wheel
/// meshes turn about their Z with the roll (the accumulated turn against distance over the wheel's radius times the scale <c>rotationAdjustment / 6</c>); fuel burns. Pictures: the gear from the side at rest and rolling
/// (<c>firespitter-gear-rest.png</c>, <c>firespitter-gear-roll.png</c>), the propeller blurred (<c>firespitter-prop.png</c>), the whole aircraft (<c>firespitter-craft.png</c>).
/// </para>
/// </summary>
public sealed class FirespitterCheck
{
    public const string Scenario = "firespitter";
    public const double StageAtSeconds = 1.0;
    public const double ThrottleAtSeconds = 18.0;
    public const double ThrottleValue = 0.5;
    public const double ScenarioSeconds = 32.0;

    public static bool IsScenario(string? scenario) => string.Equals(scenario, Scenario, StringComparison.OrdinalIgnoreCase);

    private readonly DemoFreePlaySession _session;
    private readonly VesselNodes _vessel;
    private readonly OrbitCamera? _camera;
    private readonly Action<string> _saveShot;
    private readonly string _outDir;
    private bool _stageRequested;
    private string _view = "";
    private readonly HashSet<string> _taken = new();
    private readonly Dictionary<string, object> _reads = new();
    private readonly List<object> _trace = new();
    private double _lastTrace = -10;

    // Per-wheel accumulated turn (degrees) of the mesh node and the distance the craft rolled while the throttle was on.
    private readonly Dictionary<int, Basis> _lastWheelBasis = new();
    private readonly Dictionary<int, double> _wheelTurnDegrees = new();
    private double _rolledMetres, _lastSpeed;
    private double _maxRpm, _rpmAt8 = -1, _rpmAt17 = -1, _thrustBeforeThrottle, _maxSpeed, _fuelStart = -1, _fuelEnd = -1;
    private double _propTurnDegrees, _propTurnAtRest, _lastPropAngle;
    private bool _havePropAngle;
    private int _blurredMax;
    private bool _engineActivated;
    private string _enginePart = "";
    private double _wheelRadius, _wheelScale;

    /// <summary>True when a measurement failed (the exit code is then 1).</summary>
    public bool Failed { get; private set; }

    public FirespitterCheck(DemoFreePlaySession session, VesselNodes vessel, OrbitCamera? camera, Action<string> saveShot, string outDir)
    {
        _session = session;
        _vessel = vessel;
        _camera = camera;
        _saveShot = saveShot;
        _outDir = outDir;
    }

    public void DriveBeforeStep(double t)
    {
        var stageNow = !_stageRequested && t >= StageAtSeconds;
        if (stageNow)
            _stageRequested = true;
        var throttle = t >= ThrottleAtSeconds ? ThrottleValue : 0.0;
        var held = _session.CurrentControls;
        _session.SetControls(new FlightControls(throttle, held.Attitude, 0.0, 0.0, 0.0, StageRequested: stageNow));
    }

    private static IEnumerable<PartSpinNodes> SpinsUnder(Node node)
    {
        foreach (var child in node.GetChildren())
        {
            if (child is PartSpinNodes spin)
                yield return spin;
            foreach (var inner in SpinsUnder(child))
                yield return inner;
        }
    }

    public void Sample(double t, RenderFrameSnapshot frame)
    {
        if (frame.Vessels.Count == 0 || frame.Vessels[0].Parts is not { } parts)
            return;
        var engines = new List<int>();
        var gears = new List<int>();
        for (var i = 0; i < parts.Count; i++)
        {
            if (parts[i].PartName.Contains("Engine", StringComparison.OrdinalIgnoreCase))
                engines.Add(i);
            if (parts[i].PartName.Contains("Gear", StringComparison.OrdinalIgnoreCase))
                gears.Add(i);
        }
        if (engines.Count == 0)
            return;
        var engine = engines[0];
        _enginePart = parts[engine].PartName;
        var id = parts[engine].PartInstanceId ?? "";
        var rpm = _session.EngineRpm(id);
        var output = _session.EngineOutputFraction(id) ?? 0.0;
        var speed = _session.BuildFlightHudSnapshot()?.SurfaceSpeedMetresPerSecond ?? 0.0;
        _maxSpeed = Math.Max(_maxSpeed, speed);
        if (_session.EngineReadouts().FirstOrDefault(r => r.PartInstanceId == id) is { } readout)
            _engineActivated |= readout.Activated;
        if (rpm is { } r)
        {
            _maxRpm = Math.Max(_maxRpm, r);
            if (t >= 8.0 && _rpmAt8 < 0)
                _rpmAt8 = r;
            if (t >= 17.0 && _rpmAt17 < 0)
                _rpmAt17 = r;
        }
        if (t < ThrottleAtSeconds)
            _thrustBeforeThrottle = Math.Max(_thrustBeforeThrottle, output);

        // The propeller: the turn of every rotor and the blur copies shown.
        var spins = SpinsUnder(_vessel.Root).ToList();
        var angles = spins.SelectMany(s => s.Angles).ToArray();
        // The rotors' angles are wrapped to a turn: add up the change of the first.
        var turned = angles.Length == 0 ? 0.0 : angles[0];
        if (_havePropAngle)
        {
            var step = Math.Abs(turned - _lastPropAngle);
            _propTurnDegrees += step > 180.0 ? 360.0 - step : step; // the shorter way round (a step is far under half a turn)
        }
        _lastPropAngle = turned;
        _havePropAngle = angles.Length > 0;
        if (t < StageAtSeconds)
            _propTurnAtRest = _propTurnDegrees;
        _blurredMax = Math.Max(_blurredMax, spins.Sum(s => s.BlurredCount));

        // The wheels: the accumulated turn of each wheel mesh node (the angle between its basis this frame and last).
        foreach (var g in gears)
        {
            if (_vessel.PartPoses.Count <= g || _vessel.PartPoses[g] is not { Spin: { } spin } poses)
                continue;
            if (poses.Wheel is { } wheel)
            {
                _wheelRadius = wheel.RadiusMetres;
                _wheelScale = wheel.SpinScale;
            }
            var basis = spin.Node.Transform.Basis.Orthonormalized();
            if (_lastWheelBasis.TryGetValue(g, out var last))
            {
                var delta = (last.Inverse() * basis).GetRotationQuaternion();
                _wheelTurnDegrees[g] = _wheelTurnDegrees.GetValueOrDefault(g) + Mathf.RadToDeg(delta.GetAngle());
            }
            _lastWheelBasis[g] = basis;
        }
        if (t >= ThrottleAtSeconds + 2.0)
            _rolledMetres += 0.5 * (speed + _lastSpeed) * Harness.FixedStepSeconds;
        _lastSpeed = speed;

        // Fuel: the first tank's liquid fuel, summed over the vessel.
        var fuel = _session.World.Vessels[DemoFreePlaySession.PrimaryVesselIndex].Inventory?.Tanks.Where(tank => tank.Definition.Name == "LiquidFuel").Sum(tank => tank.Amount) ?? 0.0;
        if (_fuelStart < 0 && t >= StageAtSeconds)
            _fuelStart = fuel;
        _fuelEnd = fuel;

        PlaceCamera(parts, engine, gears);
        if (t - _lastTrace >= 2.0 - 1e-9)
        {
            _lastTrace = t;
            _trace.Add(new { t = Math.Round(t, 2), rpm = rpm is null ? (double?)null : Math.Round(rpm.Value, 4), thrustFraction = Math.Round(output, 4), speed = Math.Round(speed, 2), propTurn = Math.Round(turned, 1), blurred = spins.Sum(s => s.BlurredCount), wheelTurn = _wheelTurnDegrees.Values.DefaultIfEmpty(0).Max() });
        }
        Shot(t, 2.5, "gear-rest", "gear");
        Shot(t, 12.0, "prop", "prop");
        Shot(t, ThrottleAtSeconds + 9.0, "gear-roll", "gear");
        Shot(t, ThrottleAtSeconds + 11.0, "craft", "craft");
        _ = parts;
    }

    private void Shot(double t, double at, string name, string view)
    {
        _view = t >= at - 0.5 && t <= at + 0.5 ? view : _view;
        if (t >= at - 1e-9 && _taken.Add(name))
            _saveShot(System.IO.Path.Combine(_outDir, $"firespitter-{name}.png"));
    }

    /// <summary>The camera of the current view, fresh each frame (the aircraft rolls): from the side (the craft's lateral axis) at the gear, in front of the propeller, or far from the whole craft.</summary>
    private void PlaceCamera(IReadOnlyList<RenderPartSnapshot> parts, int engine, List<int> gears)
    {
        if (_camera is null || string.IsNullOrEmpty(_view))
            return;
        var up = (_vessel.RadialUpProvider?.Invoke() ?? Vector3.Up).Normalized();
        if (up.LengthSquared() < 0.5)
            return;
        var lateral = _vessel.Root.GlobalBasis * GodotFrames.Direction(Periapsis.Sim.Math.Vec3.UnitX);
        lateral = (lateral - up * lateral.Dot(up)).Normalized();
        if (lateral.LengthSquared() < 0.5)
            lateral = up.Cross(Vector3.Forward).Normalized();
        var forward = lateral.Cross(up).Normalized();
        switch (_view)
        {
            case "gear" when gears.Count > 0:
            {
                // The wheel mesh itself when the part has one (its hub is a metre from the part's origin), seen from the side.
                var target = _vessel.PartPoses.Count > gears[0] && _vessel.PartPoses[gears[0]] is { Spin: { } wheel } ? wheel.Node.GlobalPosition : _vessel.PartNodes[gears[0]].GlobalPosition - up * 0.9f;
                _camera.SetFreeView(target + lateral * 4.5f + up * 0.2f, target, up);
                break;
            }
            case "prop":
            {
                var target = _vessel.PartNodes[engine].GlobalPosition;
                _camera.SetFreeView(target + forward * 3.0f + lateral * 1.5f + up * 0.4f, target, up);
                break;
            }
            default:
            {
                var target = _vessel.PartNodes[engine].GlobalPosition - forward * 1.0f - up * 0.5f;
                _camera.SetFreeView(target + lateral * 7.0f + forward * 3.0f + up * 1.2f, target, up);
                break;
            }
        }
    }

    /// <summary>The scenario's JSON object.</summary>
    public object Report()
    {
        var problems = new List<string>();
        var wheelTurn = _wheelTurnDegrees.Values.DefaultIfEmpty(0.0).Max();
        // Expected turn of the wheel mesh: the roll (distance over radius, radians) times the module's scale, from the throttle's start plus 2 s.
        var expectedTurn = _wheelRadius > 0.0 ? _rolledMetres / _wheelRadius * _wheelScale * 180.0 / Math.PI : 0.0;
        if (_enginePart.Length == 0) problems.Add("no engine part on the craft");
        if (!_engineActivated) problems.Add("the stage did not activate the engine");
        // Rise 40 / 600 a second from the stage at 1 s: 8 s is 7 s of rise, 17 s is full.
        var expectedAt8 = Math.Min(1.0, 40.0 / 600.0 * (8.0 - StageAtSeconds));
        if (Math.Abs(_rpmAt8 - expectedAt8) > 0.06) problems.Add($"rotor share at 8 s {_rpmAt8:F3}, expected about {expectedAt8:F3}");
        if (_rpmAt17 < 0.99) problems.Add($"rotor share at 17 s {_rpmAt17:F3}, expected full");
        if (_thrustBeforeThrottle > 1e-6) problems.Add($"thrust {_thrustBeforeThrottle:F4} before the throttle");
        if (_propTurnAtRest > 1e-6) problems.Add("the propeller turned before the engine was staged");
        if (_propTurnDegrees < 360.0) problems.Add($"the propeller turned only {_propTurnDegrees:F0} degrees");
        if (_blurredMax == 0) problems.Add("the blur copies never showed");
        if (_maxSpeed < 5.0) problems.Add($"the aircraft reached only {_maxSpeed:F1} m/s");
        if (_fuelEnd >= _fuelStart - 1e-6) problems.Add("no fuel burned");
        if (_wheelRadius <= 0.0) problems.Add("no wheel with a spin node");
        else if (expectedTurn > 30.0 && Math.Abs(wheelTurn - expectedTurn) > 0.5 * expectedTurn) problems.Add($"the wheel mesh turned {wheelTurn:F0} degrees, expected about {expectedTurn:F0}");
        Failed = problems.Count > 0;
        return new
        {
            enginePart = _enginePart,
            engineActivated = _engineActivated,
            rotorShareAt8s = Math.Round(_rpmAt8, 4),
            rotorShareAt17s = Math.Round(_rpmAt17, 4),
            thrustFractionBeforeThrottle = _thrustBeforeThrottle,
            propellerTurnDegrees = Math.Round(_propTurnDegrees, 1),
            propellerTurnAtRest = _propTurnAtRest,
            blurCopiesShownMax = _blurredMax,
            maxSpeedMetresPerSecond = Math.Round(_maxSpeed, 2),
            rolledMetres = Math.Round(_rolledMetres, 2),
            wheelRadiusMetres = _wheelRadius,
            wheelSpinScale = _wheelScale,
            wheelMeshTurnDegrees = Math.Round(wheelTurn, 1),
            expectedWheelMeshTurnDegrees = Math.Round(expectedTurn, 1),
            liquidFuelStart = Math.Round(_fuelStart, 4),
            liquidFuelEnd = Math.Round(_fuelEnd, 4),
            trace = _trace,
            problems,
            failed = Failed,
        };
    }
}
