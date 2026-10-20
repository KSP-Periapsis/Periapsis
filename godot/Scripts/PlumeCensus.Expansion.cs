// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Periapsis.GodotHead;

/// <summary>
/// Plan 414 harness part of <c>plumes</c> (run with <c>PERIAPSIS_EXPANSION=1</c>): the Reliant, Swivel, Terrier and Poodle at full throttle at the pad, 10 km, 30 km and in
/// vacuum, one side-on picture each (<c>expansion-&lt;engine&gt;-&lt;air&gt;.png</c>) and the drawn spread in the report.
/// </summary>
internal sealed partial class PlumeCensus
{
    private static bool ExpansionRequested => System.Environment.GetEnvironmentVariable("PERIAPSIS_EXPANSION") is "1" or "2";

    // PERIAPSIS_EXPANSION=2 (plan 436): the Swivel alone at 6, 20, 40 km and in vacuum (Earth-like pressures).
    private static bool SwivelSet => System.Environment.GetEnvironmentVariable("PERIAPSIS_EXPANSION") == "2";

    private static readonly (string Label, string Part)[] AllExpansionEngines =
    {
        ("reliant", "liquidEngine_v2"), ("swivel", "liquidEngine2_v2"), ("terrier", "liquidEngine3_v2"), ("poodle", "liquidEngine2-2_v2"),
    };
    private static readonly (string Label, string Part)[] SwivelEngine = { ("swivel", "liquidEngine2_v2") };
    private static readonly (string Label, double Pressure)[] AllExpansionAir = { ("pad", 1.0), ("10km", 0.26), ("30km", 0.0125), ("vacuum", 0.0) };
    private static readonly (string Label, double Pressure)[] SwivelAir = { ("6km", 0.47), ("20km", 0.055), ("40km", 0.0029), ("vacuum", 0.0) };

    private static (string Label, string Part)[] ExpansionEngines => SwivelSet ? SwivelEngine : AllExpansionEngines;
    private static (string Label, double Pressure)[] ExpansionAir => SwivelSet ? SwivelAir : AllExpansionAir;

    private readonly List<object> _expansionRows = new();
    private Node3D? _exParent;
    private PlumeNodes? _exPlumes;
    private int _exConfig, _exFrame;

    private void StepExpansion()
    {
        var total = ExpansionEngines.Length * ExpansionAir.Length;
        if (_camera is null || _exConfig >= total)
        {
            _camera?.ClearFreeView();
            _exParent?.QueueFree();
            _phase = 12;
            return;
        }
        var up = (_vessel.RadialUpProvider?.Invoke() ?? Vector3.Up).Normalized();
        var engine = ExpansionEngines[_exConfig / ExpansionAir.Length];
        var air = ExpansionAir[_exConfig % ExpansionAir.Length];
        if (_exPlumes is null)
        {
            _exParent = new Node3D { Name = "ExpansionGallery" };
            (_vessel.Root.GetParent() ?? _vessel.Root).AddChild(_exParent);
            _exParent.GlobalPosition = _vessel.Root.GlobalPosition + up * 90f + new Vector3(0f, 0f, 40f);
            _exPlumes = _vessel.BuildEnginePart(engine.Part, _exParent);
            if (_exPlumes is null)
            {
                _expansionRows.Add(new { engine = engine.Label, error = "no engine part" });
                _exConfig += ExpansionAir.Length - _exConfig % ExpansionAir.Length;
                return;
            }
        }
        _galleryTime += 1.0 / 60.0;
        _exPlumes.Apply(true, 1.0, air.Pressure, null, double.NaN, Vector3.Zero, Vector3.Zero, _galleryTime);
        var nozzle = _exPlumes.Nozzles[0];
        var length = nozzle.LengthMetres;
        var spread = nozzle.Parameters.Spread;
        var focus = nozzle.ThrustNode.GlobalPosition - up * (float)Math.Max(1.5, length * 0.4);
        var side = up.Cross(Vector3.Right).Normalized();
        if (side.LengthSquared() < 0.5f)
            side = up.Cross(Vector3.Forward).Normalized();
        var distance = (float)Math.Max(9.0, Math.Max(length * 1.8, nozzle.NozzleRadiusMetres * spread * 5.0));
        _camera.SetFreeView(focus + side * distance, focus, up);
        if (++_exFrame < 8)
            return;
        _exFrame = 0;
        _saveShot(System.IO.Path.Combine(_outDir, $"expansion-{engine.Label}-{air.Label}.png"));
        _expansionRows.Add(new
        {
            engine = engine.Label,
            air = air.Label,
            lengthMetres = Math.Round(length, 2),
            bellRadius = Math.Round(nozzle.NozzleRadiusMetres, 3),
            spread = Math.Round(spread, 3),
            tailRadius = Math.Round(nozzle.NozzleRadiusMetres * spread, 3),
            intensity = Math.Round(nozzle.Parameters.Intensity, 3),
        });
        _exConfig++;
        if (_exConfig % ExpansionAir.Length == 0 && _exConfig < total)
        {
            _exPlumes.HideAll();
            _exParent?.QueueFree();
            _exParent = null;
            _exPlumes = null;
        }
    }
}
