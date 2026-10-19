// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead;

/// <summary>
/// Plan 377 harness part of <c>plumes</c> (run with <c>PERIAPSIS_AEROSPIKE=1</c>): the toroidal aerospike's plume at sea level, 10 km and in vacuum, at 30 % and
/// 100 % throttle, one picture each (<c>aerospike-&lt;air&gt;-&lt;throttle&gt;.png</c>) and the drawn dimensions in the report. <c>PERIAPSIS_AEROSPIKE_OLD=1</c> draws the
/// plan 357 per-nozzle look (the "before" set).
/// </summary>
internal sealed partial class PlumeCensus
{
    private static bool AerospikeRequested => System.Environment.GetEnvironmentVariable("PERIAPSIS_AEROSPIKE") == "1";

    private static readonly (string Label, double Pressure)[] AerospikeAir = { ("pad", 1.0), ("10km", 0.26), ("vacuum", 0.0) };
    private static readonly double[] AerospikeThrottles = { 0.3, 1.0 };

    private readonly List<object> _aerospikeRows = new();
    private Node3D? _asParent;
    private PlumeNodes? _asPlumes;
    private int _asConfig, _asFrame;

    private void StepAerospike()
    {
        var total = AerospikeAir.Length * AerospikeThrottles.Length;
        if (_camera is null || _asConfig >= total)
        {
            _camera?.ClearFreeView();
            _asParent?.QueueFree();
            _phase = 10;
            return;
        }
        var up = (_vessel.RadialUpProvider?.Invoke() ?? Vector3.Up).Normalized();
        if (_asPlumes is null)
        {
            _asParent = new Node3D { Name = "AerospikeGallery" };
            (_vessel.Root.GetParent() ?? _vessel.Root).AddChild(_asParent);
            _asParent.GlobalPosition = _vessel.Root.GlobalPosition + up * 90f + new Vector3(0f, 0f, 40f);
            _asPlumes = _vessel.BuildEnginePart("toroidalAerospike", _asParent);
            if (_asPlumes is null)
            {
                _aerospikeRows.Add(new { error = "no aerospike engine part" });
                _asConfig = total;
                return;
            }
            var origins = _asPlumes.Nozzles.Select(n => n.ThrustNode.GlobalPosition - _asParent.GlobalPosition).ToList();
            _aerospikeRows.Add(new
            {
                nozzles = _asPlumes.Nozzles.Count,
                ring = _asPlumes.RingPlume,
                origins = origins.Take(6).Select(o => new[] { Math.Round(o.X, 3), Math.Round(o.Y, 3), Math.Round(o.Z, 3) }).ToList(),
                radii = _asPlumes.Nozzles.Take(4).Select(n => Math.Round(n.NozzleRadiusMetres, 3)).ToList(),
            });
        }
        var air = AerospikeAir[_asConfig / AerospikeThrottles.Length];
        var throttle = AerospikeThrottles[_asConfig % AerospikeThrottles.Length];
        _galleryTime += 1.0 / 60.0;
        _asPlumes.Apply(true, throttle, air.Pressure, null, double.NaN, Vector3.Zero, Vector3.Zero, _galleryTime);
        var nozzle = _asPlumes.Nozzles[0];
        var length = nozzle.LengthMetres;
        var focus = nozzle.ThrustNode.GlobalPosition - up * (float)Math.Max(2.0, length * 0.45);
        var side = up.Cross(Vector3.Right).Normalized();
        if (side.LengthSquared() < 0.5f)
            side = up.Cross(Vector3.Forward).Normalized();
        var distance = (float)Math.Max(9.0, length * 1.6);
        _camera.SetFreeView(focus + side * distance, focus, up);
        if (++_asFrame < 8)
            return;
        _asFrame = 0;
        _saveShot(System.IO.Path.Combine(_outDir, $"aerospike-{air.Label}-{(int)Math.Round(throttle * 100):D3}.png"));
        _aerospikeRows.Add(new
        {
            air = air.Label,
            throttle,
            visible = _asPlumes.Nozzles.Count(n => n.Visible),
            lengthMetres = Math.Round(length, 2),
            radiusMetres = Math.Round(nozzle.Node.GlobalTransform.Basis.X.Length(), 3),
            spread = Math.Round(nozzle.Parameters.Spread, 3),
        });
        _asConfig++;
    }
}
