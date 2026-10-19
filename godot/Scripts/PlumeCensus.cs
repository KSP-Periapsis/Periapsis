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
internal sealed partial class PlumeCensus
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

    private readonly SortedDictionary<string, int> _nozzleCounts = new();
    private int _engines, _nozzles, _measured, _fallback, _noFlame;
    private double _worstBellError, _worstThrottleSpread;
    private int _lengthSamples, _lengthOrderViolations;
    private double _thrustLengthMinRatio = double.MaxValue, _thrustLengthMaxRatio;

    /// <summary>True once the measurements and the close-up shots are done.</summary>
    public bool Finished => _phase == 6 || _phase == 8 || _phase >= 10;

    public PlumeCensus(VesselNodes vessel, OrbitCamera? camera, Action<string> saveShot, string outDir)
    {
        _vessel = vessel;
        _camera = camera;
        _saveShot = saveShot;
        _outDir = outDir;
    }

    public void Step()
    {
        if (_phase == 5)
        {
            StepGallery();
            return;
        }
        if (_phase == 7)
        {
            StepJetLook();
            return;
        }
        if (_phase == 9)
        {
            StepAerospike();
            return;
        }
        if (_phase >= 6)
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
                plumes.Apply(true, 1.0, 1.0, null, double.NaN, Vector3.Zero, Vector3.Zero, 0.0);
                if (!nozzle.Visible)
                {
                    // Plan 357: the engine's effects define no flame (a jet's smoke trail); nothing is drawn.
                    _noFlame++;
                    _rows.Add(new { part, flame = "none", thrustKn = Math.Round(nozzle.MaxThrustNewtons / 1000.0, 1) });
                    continue;
                }
                if (nozzle.BellMeasured) _measured++; else _fallback++;
                var radii = new List<double>();
                var lengths = new List<double>();
                foreach (var throttle in Throttles)
                {
                    plumes.Apply(true, throttle, 1.0, null, double.NaN, Vector3.Zero, Vector3.Zero, 0.0);
                    if (!nozzle.Visible)
                        break;
                    var radius = nozzle.Node.GlobalTransform.Basis.X.Length();
                    var length = nozzle.Node.GlobalTransform.Basis.Y.Length();
                    radii.Add(radius);
                    lengths.Add(length);
                    points.Add((nozzle.MaxThrustNewtons * throttle, length / (nozzle.IsRing ? AerospikeRules.LengthScale : EngineEffects.LengthScale(nozzle.FlameStyle ?? nozzle.Style))));
                    if (nozzle.BellMeasured)
                    {
                        var expected = nozzle.NozzleRadiusMetres * (nozzle.IsRing ? 1.0 : EngineEffects.WidthScale(nozzle.FlameStyle ?? nozzle.Style));
                        var error = Math.Abs(radius - expected) / expected;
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
                    flame = (nozzle.FlameStyle ?? nozzle.Style).ToString(),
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

        // Plan 377: the nozzles drawn per engine, base variant and every variant of the engines that have them.
        foreach (var (part, plumes) in census)
            _nozzleCounts[part] = plumes?.Nozzles.Count ?? 0;
        foreach (var (part, variant, plumes) in _vessel.BuildEngineVariantCensus(_parent))
        {
            _nozzleCounts[$"{part}/{variant}"] = plumes?.Nozzles.Count ?? 0;
            plumes?.HideAll();
        }
        // Plan 377: the variants of the two-bell engine show their own bells only (one plume per bell, none from a hidden variant's).
        foreach (var (key, want) in new[] { ("liquidEngine2-2_v2/SingleBell", 1), ("liquidEngine2-2_v2/DoubleBell", 2) })
        {
            if (_nozzleCounts.TryGetValue(key, out var have) && have != want)
                _fails.Add($"{key}: {have} plumes, expected {want}");
        }

        _parent.QueueFree();
        // Plan 361: PERIAPSIS_JET_LOOK=1 runs the jet shimmer and trail gallery (phase 7) after the other galleries.
        _phase = AerospikeRequested ? 9 : System.Environment.GetEnvironmentVariable("PERIAPSIS_PLUME_GALLERY") == "1" ? 5 : JetLookRequested ? 7 : 6;
    }

    // ---- plan 357 gallery: one engine of each kind, full throttle at sea level, side-on ----------------------------

    private static readonly (string Part, bool Secondary, string Label)[] Gallery =
    {
        ("miniJetEngine", false, "juno"), ("JetEngine", false, "wheesley"), ("turboFanEngine", false, "whiplash"),
        ("turboJet", false, "panther-dry"), ("turboJet", true, "panther-wet"), ("turboFanSize2", false, "goliath"),
        ("RAPIER", false, "rapier-air"), ("RAPIER", true, "rapier-closed"), ("liquidEngine3_v2", false, "rocket"),
    };

    private int _galleryIndex, _galleryFrame;
    private PlumeNodes? _galleryPlumes;
    private Node3D? _galleryParent;
    private double _galleryTime;
    private readonly List<object> _galleryRows = new();

    private void StepGallery()
    {
        if (_camera is null || _galleryIndex >= Gallery.Length)
        {
            _camera?.ClearFreeView();
            _galleryParent?.QueueFree();
            _phase = JetLookRequested ? 7 : 6;
            return;
        }
        var (part, secondary, label) = Gallery[_galleryIndex];
        if (_galleryPlumes is null)
        {
            _galleryParent?.QueueFree();
            _galleryParent = new Node3D { Name = "PlumeGallery" };
            // Under the vessel root's parent, not the root: staging rebuilds the root's children.
            (_vessel.Root.GetParent() ?? _vessel.Root).AddChild(_galleryParent);
            _galleryParent.GlobalPosition = _vessel.Root.GlobalPosition + new Vector3(0f, 90f, 40f);
            _galleryPlumes = _vessel.BuildEnginePart(part, _galleryParent);
            _galleryFrame = 0;
            if (_galleryPlumes is null)
            {
                _galleryRows.Add(new { label, part, error = "no engine part" });
                _galleryIndex++;
                return;
            }
        }
        _galleryTime += 1.0 / 60.0;
        _galleryPlumes.Apply(true, 1.0, 1.0, null, double.NaN, Vector3.Zero, Vector3.Zero, _galleryTime, secondary);
        var nozzle = _galleryPlumes.Nozzles[0];
        var focus = nozzle.ThrustNode.GlobalPosition + -(_vessel.RadialUpProvider?.Invoke() ?? Vector3.Up).Normalized() * 1.2f;
        var distance = part == "liquidEngine3_v2" ? 10f : 5f;
        // From below the plume, looking up a little, so the background is sky and an additive flame reads against it.
        var up = (_vessel.RadialUpProvider?.Invoke() ?? Vector3.Up).Normalized();
        var side = up.Cross(Vector3.Right).Normalized();
        if (side.LengthSquared() < 0.5f)
            side = up.Cross(Vector3.Forward).Normalized();
        _camera.SetFreeView(focus + side * distance - up * (0.2f * distance), focus, up);
        if (++_galleryFrame < 6)
            return;
        var path = System.IO.Path.Combine(_outDir, $"effects-jet-{label}.png");
        _saveShot(path);
        _galleryRows.Add(new
        {
            label,
            part,
            secondary,
            flame = nozzle.Visible ? (nozzle.FlameStyle ?? nozzle.Style).ToString() : "none",
            nozzles = _galleryPlumes.Nozzles.Count,
            baseRadius = nozzle.Visible ? Math.Round(nozzle.Node.GlobalTransform.Basis.X.Length(), 3) : 0.0,
            bellRadius = Math.Round(nozzle.NozzleRadiusMetres, 3),
            length = Math.Round(nozzle.LengthMetres, 2),
            measured = nozzle.BellMeasured,
        });
        _galleryPlumes.HideAll();
        _galleryPlumes = null;
        _galleryIndex++;
    }

    public IReadOnlyList<string> Fails => _fails;

    public object Report() => new
    {
        engines = _engines,
        nozzles = _nozzles,
        bellMeasured = _measured,
        fallbackThrustRadius = _fallback,
        nozzlesWithoutFlame = _noFlame,
        gallery = _galleryRows,
        jetLook = _jetLookReport,
        aerospike = _aerospikeRows,
        nozzleCounts = _nozzleCounts,
        worstBellRadiusError = Math.Round(_worstBellError, 5),
        worstThrottleWidthChange = Math.Round(_worstThrottleSpread, 7),
        lengthSamples = _lengthSamples,
        lengthOrderViolations = _lengthOrderViolations,
        lengthOverSqrtThrustMinMax = new[] { Math.Round(_thrustLengthMinRatio, 5), Math.Round(_thrustLengthMaxRatio, 5) },
        engineRows = _rows,
    };
}
