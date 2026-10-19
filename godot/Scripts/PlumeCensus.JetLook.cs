// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead;

/// <summary>
/// Plan 361 harness part of <c>plumes</c> (run with <c>PERIAPSIS_JET_LOOK=1</c>): the jet exhaust's shimmer and vapour trail, drawn for a Juno and a Wheesley at 10, 40
/// and 100 % throttle at a low and a high altitude (the air pressure and the altitude are the ones given to the rules; the scene behind stays the pad's), each
/// flown through the air for nine simulated seconds so the trail has formed, then two pictures (the nozzle close, the trail wide); then the cost of four jets together
/// with the effect shown and hidden, alternating, at the Medium preset's render scale (77 %, FSR).
/// </summary>
internal sealed partial class PlumeCensus
{
    private static bool JetLookRequested => System.Environment.GetEnvironmentVariable("PERIAPSIS_JET_LOOK") == "1";

    private static readonly (string Part, string Label)[] JetLookParts = { ("miniJetEngine", "juno"), ("JetEngine", "wheesley") };
    private static readonly double[] JetLookThrottles = { 0.1, 0.4, 1.0 };
    // (label, altitude over sea level m, airspeed m/s)
    private static readonly (string Label, double Altitude, double Speed)[] JetLookAltitudes = { ("low", 1500.0, 110.0), ("high", 11000.0, 220.0) };
    private static readonly string[] JetCostParts = { "miniJetEngine", "JetEngine", "turboFanEngine", "turboJet" };

    private const int JetFlyFrames = 90;          // 0.1 s of sim each: nine seconds in the air
    private const double JetFlyStep = 0.1;
    private const int JetSettleFrames = 6;
    private const int JetCostWarmup = 90;
    private const int JetCostBlockFrames = 150;
    private const int JetCostBlocks = 4;

    private readonly List<object> _jetLookRows = new();
    private object? _jetLookReport;
    private Node3D? _jlBody;
    private JetTrailNodes? _jlTrails;
    private readonly List<(Node3D Mover, PlumeNodes Plumes)> _jlEngines = new();
    private int _jlConfig, _jlFrame;
    private string? _jlPart;
    private double _jlTime;
    private int _jlCostFrame;
    private readonly List<double>[] _jlStepMs = { new(), new() }, _jlGpuMs = { new(), new() }, _jlCpuMs = { new(), new() };
    private int _jlVertices, _jlTrailsDrawn, _jlShimmers;

    private static double PressureAt(double altitude) => Math.Exp(-altitude / 5600.0);

    private Vector3 JetUp() => (_vessel.RadialUpProvider?.Invoke() ?? Vector3.Up).Normalized();

    private void EnsureJetBody()
    {
        if (_jlBody is not null)
            return;
        _jlBody = new Node3D { Name = "JetLookBody" };
        (_vessel.Root.GetParent() ?? _vessel.Root).AddChild(_jlBody);
        _jlBody.GlobalPosition = _vessel.Root.GlobalPosition + JetUp() * 90f + new Vector3(0f, 0f, 40f);
        _jlTrails = new JetTrailNodes();
        _jlTrails.SetLight(1f);
    }

    private (Node3D Mover, PlumeNodes? Plumes) AddEngine(string part, Vector3 offset)
    {
        var mover = new Node3D { Name = "JetMover", Position = offset };
        _jlBody!.AddChild(mover);
        var plumes = _vessel.BuildEnginePart(part, mover);
        if (plumes is not null)
        {
            // Turn the engine so its exhaust leaves horizontally (the world is not y-up at the pad: up is the radial direction).
            plumes.Apply(true, 1.0, 1.0, null, double.NaN, Vector3.Zero, Vector3.Zero, 0.0, false);
            var up = JetUp();
            var horizontal = up.Cross(Math.Abs(up.Dot(Vector3.Right)) > 0.9f ? Vector3.Forward : Vector3.Right).Normalized();
            var current = plumes.Nozzles[0].ExhaustWorld.Normalized();
            mover.GlobalBasis = new Basis(new Quaternion(current, horizontal)) * mover.GlobalBasis;
        }
        return (mover, plumes);
    }

    private void ClearJetEngines()
    {
        foreach (var (mover, plumes) in _jlEngines)
        {
            plumes.HideAll();
            mover.QueueFree();
        }
        _jlEngines.Clear();
    }

    private void StepJetLook()
    {
        if (_camera is null)
        {
            _phase = 8;
            return;
        }
        EnsureJetBody();
        var configs = JetLookParts.Length * JetLookAltitudes.Length * JetLookThrottles.Length;
        if (_jlConfig < configs)
            StepJetLookShots();
        else
            StepJetLookCost();
    }

    /// <summary>One engine's frame: pose its plume nodes (the exit and the exhaust direction), then move it against the exhaust.</summary>
    private Vector3 PoseJet(PlumeNodes plumes, double throttle, double speed, double stepSeconds)
    {
        plumes.Apply(true, throttle, 1.0, null, double.NaN, Vector3.Zero, Vector3.Zero, _jlTime, false);
        return plumes.Nozzles[0].ExhaustWorld;
    }

    private void StepJetLookShots()
    {
        var perPart = JetLookAltitudes.Length * JetLookThrottles.Length;
        var part = JetLookParts[_jlConfig / perPart];
        var altitude = JetLookAltitudes[_jlConfig % perPart / JetLookThrottles.Length];
        var throttle = JetLookThrottles[_jlConfig % JetLookThrottles.Length];
        var pressure = PressureAt(altitude.Altitude);

        if (_jlPart != part.Part || _jlEngines.Count == 0)
        {
            ClearJetEngines();
            var (mover, plumes) = AddEngine(part.Part, Vector3.Zero);
            if (plumes is null)
            {
                _jetLookRows.Add(new { part = part.Label, error = "no engine part" });
                _jlConfig += JetLookAltitudes.Length * JetLookThrottles.Length;
                _jlEngines.Clear();
                return;
            }
            _jlEngines.Add((mover, plumes));
            _jlPart = part.Part;
        }
        if (_jlFrame == 0)
        {
            _jlTrails!.Clear();
            _jlEngines[0].Mover.Position = Vector3.Zero;
        }

        var (engine, jet) = _jlEngines[0];
        var exhaust = PoseJet(jet, throttle, altitude.Speed, JetFlyStep);
        var flying = _jlFrame < JetFlyFrames;
        var dt = flying ? JetFlyStep : 0.0;
        if (flying && exhaust.LengthSquared() > 0.5f && _jlFrame > 0)
            engine.GlobalPosition += -exhaust * (float)(altitude.Speed * dt);
        _jlTime += 1.0 / 60.0;
        jet.Apply(true, throttle, 1.0, null, double.NaN, Vector3.Zero, Vector3.Zero, _jlTime, false);
        var plumeList = new List<PlumeNodes> { jet };
        _jlTrails!.Step(_jlBody!, _camera, plumeList, dt, 1.0, false, pressure, altitude.Altitude, altitude.Speed);

        var nozzle = jet.Nozzles[0];
        var exit = nozzle.ExitWorld;
        var up = JetUp();
        var side = exhaust.Cross(up).Normalized();
        if (side.LengthSquared() < 0.5f)
            side = Vector3.Right;
        var closeStart = JetFlyFrames;
        var wideStart = JetFlyFrames + JetSettleFrames + 1;
        if (_jlFrame >= closeStart && _jlFrame < wideStart)
            _camera!.SetFreeView(exit + exhaust * 2.2f + side * 7f + up * 0.7f, exit + exhaust * 2.2f, up);
        else if (_jlFrame >= wideStart)
        {
            var span = altitude.Label == "low" ? 40f : 80f;
            var focus = exit + exhaust * (span * 0.55f);
            _camera!.SetFreeView(focus + side * (span * 1.15f) + up * (span * 0.12f), focus, up);
        }
        _jlFrame++;

        var tag = $"{part.Label}-{altitude.Label}-{(int)Math.Round(throttle * 100):D3}";
        if (_jlFrame == closeStart + JetSettleFrames)
            _saveShot(System.IO.Path.Combine(_outDir, $"jet-look-{tag}-close.png"));
        if (_jlFrame == wideStart + JetSettleFrames)
        {
            _saveShot(System.IO.Path.Combine(_outDir, $"jet-look-{tag}-wide.png"));
            var p = _jlTrails.LastParameters;
            _jetLookRows.Add(new
            {
                part = part.Label,
                altitude = altitude.Label,
                altitudeMetres = altitude.Altitude,
                pressureAtm = Math.Round(pressure, 4),
                airspeed = altitude.Speed,
                throttle,
                nozzleRadius = Math.Round(nozzle.NozzleRadiusMetres, 3),
                isJet = jet.IsJet,
                trails = _jlTrails.TrailCount,
                points = _jlTrails.PointCount,
                ribbonVertices = _jlTrails.VertexCount,
                shimmerCones = _jlTrails.ShimmerCount,
                active = p.Active,
                shimmerLengthRadii = Math.Round(p.ShimmerLengthRadii, 2),
                shimmerStrength = Math.Round(p.ShimmerStrength, 3),
                trailAlpha = Math.Round(p.TrailAlpha, 3),
                trailEndRadii = Math.Round(p.TrailEndRadii, 2),
                trailLifetime = Math.Round(p.TrailLifetimeSeconds, 2),
                contrail = Math.Round(p.Contrail, 3),
            });
            if (!jet.IsJet || !p.Active || _jlTrails.PointCount < 20 || _jlTrails.ShimmerCount != jet.Nozzles.Count)
                _fails.Add($"jet look {tag}: isJet {jet.IsJet}, active {p.Active}, points {_jlTrails.PointCount}, shimmer cones {_jlTrails.ShimmerCount} of {jet.Nozzles.Count}");
            _jlConfig++;
            _jlFrame = 0;
        }
    }

    private void StepJetLookCost()
    {
        var viewport = _vessel.Root.GetViewport();
        if (_jlEngines.Count != JetCostParts.Length)
        {
            ClearJetEngines();
            for (var i = 0; i < JetCostParts.Length; i++)
            {
                var (mover, plumes) = AddEngine(JetCostParts[i], new Vector3(0f, 0f, 7f * i));
                if (plumes is null)
                    continue;
                _jlEngines.Add((mover, plumes));
            }
            _jlTrails!.Clear();
            _jlCostFrame = 0;
            viewport.Scaling3DMode = Viewport.Scaling3DModeEnum.Fsr;
            viewport.Scaling3DScale = 0.77f;
            _jlTrails.Suppress = false;
        }
        var high = JetLookAltitudes[1];
        var pressure = PressureAt(high.Altitude);
        var warmup = _jlCostFrame < JetCostWarmup;
        var dt = warmup ? JetFlyStep : 1.0 / 60.0;
        var plumeList = new List<PlumeNodes>();
        var lead = Vector3.Zero;
        foreach (var (mover, plumes) in _jlEngines)
        {
            var exhaust = PoseJet(plumes, 1.0, high.Speed, dt);
            if (_jlCostFrame > 0 && exhaust.LengthSquared() > 0.5f)
                mover.GlobalPosition += -exhaust * (float)(high.Speed * dt);
            plumes.Apply(true, 1.0, 1.0, null, double.NaN, Vector3.Zero, Vector3.Zero, _jlTime, false);
            plumeList.Add(plumes);
            lead = plumes.Nozzles[0].ExitWorld;
        }
        _jlTime += dt;
        var first = _jlEngines[0].Plumes.Nozzles[0].ExhaustWorld;
        var up = JetUp();
        var side = first.Cross(up).Normalized();
        if (side.LengthSquared() < 0.5f)
            side = Vector3.Right;
        var focus = lead + first * 40f + side * 10f;
        _camera!.SetFreeView(focus + side * 55f + up * 8f, focus, up);

        // Blocks: shown, hidden, shown, hidden (the viewport's measured render time of that frame is the previous frame's, so the first frames of a block are skipped).
        var measured = _jlCostFrame - JetCostWarmup;
        var block = measured < 0 ? -1 : measured / JetCostBlockFrames;
        _jlTrails!.Suppress = block >= 0 && block % 2 == 1;
        _jlTrails.Step(_jlBody!, _camera, plumeList, dt, 1.0, false, pressure, high.Altitude, high.Speed);
        if (block >= 0 && block < JetCostBlocks && measured % JetCostBlockFrames >= 10)
        {
            var slot = block % 2;
            var rid = viewport.GetViewportRid();
            _jlStepMs[slot].Add(_jlTrails.LastMilliseconds);
            _jlGpuMs[slot].Add(RenderingServer.ViewportGetMeasuredRenderTimeGpu(rid));
            _jlCpuMs[slot].Add(RenderingServer.ViewportGetMeasuredRenderTimeCpu(rid));
            _jlVertices = Math.Max(_jlVertices, _jlTrails.VertexCount);
            _jlTrailsDrawn = Math.Max(_jlTrailsDrawn, _jlTrails.TrailCount);
            _jlShimmers = Math.Max(_jlShimmers, _jlTrails.ShimmerCount);
        }
        _jlCostFrame++;
        if (_jlCostFrame == JetCostWarmup + 1)
            _saveShot(System.IO.Path.Combine(_outDir, "jet-look-cost-scene.png"));
        if (block >= JetCostBlocks)
        {
            double Mean(List<double> v) => v.Count == 0 ? 0.0 : v.Average();
            double P95(List<double> v) => v.Count == 0 ? 0.0 : v.OrderBy(x => x).ElementAt((int)(v.Count * 0.95));
            _jetLookReport = new
            {
                scenes = _jetLookRows,
                cost = new
                {
                    engines = _jlEngines.Count,
                    renderScale = 0.77,
                    framesPerBlock = JetCostBlockFrames - 10,
                    blocks = JetCostBlocks,
                    stepMsMean = Math.Round(Mean(_jlStepMs[0]), 4),
                    stepMsP95 = Math.Round(P95(_jlStepMs[0]), 4),
                    stepMsMeanWhileHidden = Math.Round(Mean(_jlStepMs[1]), 4),
                    gpuMsShown = Math.Round(Mean(_jlGpuMs[0]), 3),
                    gpuMsHidden = Math.Round(Mean(_jlGpuMs[1]), 3),
                    cpuRenderMsShown = Math.Round(Mean(_jlCpuMs[0]), 3),
                    cpuRenderMsHidden = Math.Round(Mean(_jlCpuMs[1]), 3),
                    maxRibbonVertices = _jlVertices,
                    trails = _jlTrailsDrawn,
                    shimmerCones = _jlShimmers,
                },
            };
            _jlTrails.Suppress = false;
            viewport.Scaling3DScale = 1.0f;
            viewport.Scaling3DMode = Viewport.Scaling3DModeEnum.Bilinear;
            ClearJetEngines();
            _jlTrails.Clear();
            _camera.ClearFreeView();
            _jlBody?.QueueFree();
            _jlBody = null;
            _phase = 8;
        }
    }
}
