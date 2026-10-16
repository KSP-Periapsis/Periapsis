// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead;

/// <summary>
/// Plan 322 harness part of <c>plumes</c>: every engine part of the catalogue gets its plume nodes built, is driven at throttle 0.3 / 0.6 / 1.0, and the
/// drawn cone is measured: the base radius against the bell exit (constant across throttles), the length against thrust.
/// </summary>
internal sealed class PlumeCensus
{
    private static readonly double[] Throttles = { 0.3, 0.6, 1.0 };

    private readonly VesselNodes _vessel;
    private readonly OrbitCamera? _camera;
    private readonly Action<string> _saveShot;
    private readonly string _outDir;
    private readonly List<string> _fails = new();
    private readonly List<object> _rows = new();
    private Node3D? _parent;
    private int _phase;
    private bool _built;

    private int _engines, _nozzles, _measured, _fallback;
    private double _worstBellError, _worstThrottleSpread;
    private int _lengthSamples, _lengthOrderViolations;
    private double _thrustLengthMinRatio = double.MaxValue, _thrustLengthMaxRatio;

    /// <summary>True once the measurements and the close-up shots are done.</summary>
    public bool Finished => _phase >= 5;

    public PlumeCensus(VesselNodes vessel, OrbitCamera? camera, Action<string> saveShot, string outDir)
    {
        _vessel = vessel;
        _camera = camera;
        _saveShot = saveShot;
        _outDir = outDir;
    }

    public void Step()
    {
        if (_phase >= 5)
            return;
        if (!_built)
        {
            _built = true;
            Build();
            return;
        }
    }

    private void Build()
    {
        _parent = new Node3D { Name = "PlumeCensus" };
        _vessel.Root.AddChild(_parent);
        var census = _vessel.BuildEngineCensus(_parent);
        var points = new List<(double Thrust, double Length)>();
        foreach (var (part, plumes) in census)
        {
            _engines++;
            if (plumes is null)
            {
                _fails.Add($"{part}: engine without plume nodes");
                continue;
            }
            foreach (var nozzle in plumes.Nozzles)
            {
                _nozzles++;
                if (nozzle.BellMeasured) _measured++; else _fallback++;
                var radii = new List<double>();
                var lengths = new List<double>();
                foreach (var throttle in Throttles)
                {
                    plumes.Apply(true, throttle, 1.0, null, double.NaN, Vector3.Zero, Vector3.Zero, 0.0);
                    var radius = nozzle.Node.GlobalTransform.Basis.X.Length();
                    var length = nozzle.Node.GlobalTransform.Basis.Y.Length();
                    radii.Add(radius);
                    lengths.Add(length);
                    points.Add((nozzle.MaxThrustNewtons * throttle, length));
                    if (nozzle.BellMeasured)
                    {
                        var error = Math.Abs(radius - nozzle.NozzleRadiusMetres) / nozzle.NozzleRadiusMetres;
                        _worstBellError = Math.Max(_worstBellError, error);
                        if (error > 0.03)
                            _fails.Add($"{part}: cone base radius {radius:F3} m differs from the bell exit {nozzle.NozzleRadiusMetres:F3} m by {error:P1} at throttle {throttle}");
                    }
                }
                var spread = (radii.Max() - radii.Min()) / radii.Max();
                _worstThrottleSpread = Math.Max(_worstThrottleSpread, spread);
                if (spread > 1e-4)
                    _fails.Add($"{part}: cone base radius changes with throttle ({radii.Min():F4} to {radii.Max():F4} m)");
                if (!(lengths[0] < lengths[1] && lengths[1] < lengths[2]))
                    _fails.Add($"{part}: length does not grow with throttle ({string.Join(", ", lengths.Select(l => l.ToString("F2")))})");
                _rows.Add(new
                {
                    part,
                    measured = nozzle.BellMeasured,
                    thrustKn = Math.Round(nozzle.MaxThrustNewtons / 1000.0, 1),
                    baseRadius = Math.Round(radii[2], 3),
                    thrustRadius = Math.Round(ExhaustRules.NozzleRadiusMetres(nozzle.MaxThrustNewtons), 3),
                    lengths = lengths.Select(l => Math.Round(l, 2)).ToList(),
                });
            }
        }
        // Length against thrust across every engine and throttle: sorted by thrust, the lengths must not fall.
        var sorted = points.OrderBy(p => p.Thrust).ToList();
        for (var i = 1; i < sorted.Count; i++)
        {
            _lengthSamples++;
            if (sorted[i].Length < sorted[i - 1].Length - 1e-6)
                _lengthOrderViolations++;
        }
        foreach (var (thrust, length) in sorted.Where(p => p.Thrust > 0))
        {
            var ratio = length / Math.Sqrt(thrust);
            _thrustLengthMinRatio = Math.Min(_thrustLengthMinRatio, ratio);
            _thrustLengthMaxRatio = Math.Max(_thrustLengthMaxRatio, ratio);
        }
        if (_lengthOrderViolations > 0)
            _fails.Add($"{_lengthOrderViolations} of {_lengthSamples} thrust-ordered neighbours had a shorter plume at the higher thrust");
        foreach (var (_, plumes) in census)
            plumes?.HideAll();

        _parent.QueueFree();
        _phase = 5;
    }

    public IReadOnlyList<string> Fails => _fails;

    public object Report() => new
    {
        engines = _engines,
        nozzles = _nozzles,
        bellMeasured = _measured,
        fallbackThrustRadius = _fallback,
        worstBellRadiusError = Math.Round(_worstBellError, 5),
        worstThrottleWidthChange = Math.Round(_worstThrottleSpread, 7),
        lengthSamples = _lengthSamples,
        lengthOrderViolations = _lengthOrderViolations,
        lengthOverSqrtThrustMinMax = new[] { Math.Round(_thrustLengthMinRatio, 5), Math.Round(_thrustLengthMaxRatio, 5) },
        engineRows = _rows,
    };
}
