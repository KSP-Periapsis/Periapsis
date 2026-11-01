// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Periapsis.Sim.Math;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead.Map;

/// <summary>
/// Plan 331 measurements of the <c>map</c> scenario: the sunlight on the bodies (a day-side and a night-side pixel on the home body and on the moon) and, when the environment
/// variable <c>PERIAPSIS_MAP_PERF=1</c> is set, the frame cost of the map in several views against the flight scene (frame time, the renderer's own GPU and CPU time, where the map
/// update spends its milliseconds, the allocation per frame, the draw calls).
/// </summary>
public sealed partial class MapCheck
{
    private const int PerfSettleFrames = 45;
    private const int PerfSampleFrames = 150;
    /// <summary>The day side must be at least this many times as bright as the night side (the map's own ambient is low; a body lit by the sun is far brighter than one lit by the sky).</summary>
    private const double DayNightRatio = 3.0;

    private static bool PerfEnabled => System.Environment.GetEnvironmentVariable("PERIAPSIS_MAP_PERF") == "1";

    /// <summary><c>PERIAPSIS_MAP_PERF=pad</c>: only the frame-cost views, with the craft left where it stands (run with <c>-site pad</c>): the flight scene behind the map is then a pad, terrain and a rocket.</summary>
    public static bool PerfPadOnly => System.Environment.GetEnvironmentVariable("PERIAPSIS_MAP_PERF") == "pad";

    // ---- sunlight ------------------------------------------------------------------------------------------------------------------

    private int _lightBody = -1;
    private int _lightView;

    /// <summary>The views of the light phase: the body, and the angle (degrees) between the view direction and the sun (90 = half lit; 0 = the camera on the sun side, full day; 180 = night).</summary>
    private static readonly (bool Moon, double PhaseDegrees, string Name)[] LightViews =
    {
        (false, 90.0, "home"), (false, 0.0, "home-full-day"), (false, 180.0, "home-full-night"), (true, 90.0, "moon"),
        // Plan 1140: the moon seen from the sun side, first as the harness's own time has it, then at the time of its deepest eclipse (the home body between it and the star).
        (true, 0.0, "moon-lit"), (true, 0.0, "moon-eclipse"),
    };

    private double? _eclipseRestoreUt;

    /// <summary>Plan 1140: the universal time in the next two moon orbits when the moon sees least of the star (the shared <see cref="Periapsis.Sim.Resources.SunExposure"/> at its centre), and that share.</summary>
    private (double Ut, double Share) DeepestMoonEclipse()
    {
        var world = _session.World;
        var home = Home();
        var moon = Moon(home.Id);
        var period = Periapsis.Sim.Orbit.TwoBody.Period(home.Mu, moon.Ephemeris!.Value.Elements.SemiMajorAxis);
        var start = world.UniversalTime;
        var best = (Ut: start, Share: 2.0);
        for (var i = 0; i <= 4000; i++)
        {
            var ut = start + period * 2.0 * i / 4000.0;
            var positions = Periapsis.Sim.Bodies.BodyPropagator.ComputePositions(world.Bodies, ut);
            var share = Periapsis.Sim.Resources.SunExposure.At(positions, world.Bodies, positions[moon.Id], OrbitLines.StarBodyId, moon.Id);
            if (share < best.Share)
                best = (ut, share);
        }
        return best;
    }

    private void LightSample(double t)
    {
        if (t < _nextAt - 1e-9)
            return;
        if (_step == 30)
        {
            _lightView = 0;
            LightPrepare(LightViews[0]);
            _step = 31;
            _nextAt = t + 0.3;
            return;
        }
        var view = LightViews[_lightView];
        LightRead(view.Name, "map-light-" + view.Name + ".png", view.PhaseDegrees);
        _lightView++;
        if (_lightView >= LightViews.Length)
        {
            if (_eclipseRestoreUt is double back)
            {
                _session.World.SetUniversalTime(back);
                _eclipseRestoreUt = null;
            }
            if (_report.TryGetValue("light-moon-lit", out var litObj) && _report.TryGetValue("light-moon-eclipse", out var darkObj)
                && litObj is Dictionary<string, object?> lit && darkObj is Dictionary<string, object?> dark
                && lit["dayLuminance"] is double litL && dark["dayLuminance"] is double darkL)
            {
                _report["eclipse-check"] = new Dictionary<string, object?> { ["litLuminance"] = litL, ["eclipsedLuminance"] = darkL, ["ratio"] = Math.Round(darkL / Math.Max(litL, 1e-4), 4) };
                // The shadowed moon keeps only the map's ambient light, which is what the moon's own night side shows (the quarter view's night pixel).
                var nightL = _report.TryGetValue("light-moon", out var quarterObj) && quarterObj is Dictionary<string, object?> quarter && quarter["nightLuminance"] is double q ? q : 0.0;
                ((Dictionary<string, object?>)_report["eclipse-check"]!)["moonNightSideLuminance"] = nightL;
                if (darkL > 0.4 * litL || darkL > 1.7 * nightL)
                    Fail($"moon-eclipse: the moon in the home body's shadow is {darkL:F3} bright, lit it is {litL:F3}, its own night side {nightL:F3} (wanted under 40 % of lit and near the night side)");
            }
            _step = 11;
            _nextAt = t + 0.1;
            return;
        }
        LightPrepare(LightViews[_lightView]);
        _nextAt = t + 0.3;
    }

    /// <summary>Focuses a body and turns the camera so that the view direction makes the view's angle with the sun.</summary>
    private void LightPrepare((bool Moon, double PhaseDegrees, string Name) view)
    {
        var bodyId = view.Moon ? Moon(Home().Id).Id : Home().Id;
        if (view.Name == "moon-eclipse")
        {
            var (ut, share) = DeepestMoonEclipse();
            _eclipseRestoreUt = _session.World.UniversalTime;
            _report["eclipse-time"] = new Dictionary<string, object?> { ["ut"] = ut, ["sunShareAtMoonCentre"] = Math.Round(share, 6) };
            _session.World.SetUniversalTime(ut);
        }
        _lightBody = bodyId;
        _map.FocusBody(bodyId);
        var world = _session.World;
        var radius = 1.0;
        foreach (var b in world.Bodies)
        {
            if (b.Id == bodyId)
                radius = b.EquatorialRadius ?? 1.0;
        }
        _map.Camera.OrbitMetres = radius * 5.0;
        var toSun = GodotFrames.Direction(world.BodyPositions[OrbitLines.StarBodyId] - world.BodyPositions[bodyId]).Normalized();
        // The camera's offset is (sin yaw, 0, cos yaw) at zero pitch. A quarter phase: at right angles to the sun, sin(yaw) * sx + cos(yaw) * sz = 0.
        var sunYaw = Math.Atan2(toSun.X, toSun.Z);
        _map.Camera.Yaw = sunYaw + (view.PhaseDegrees >= 89.0 && view.PhaseDegrees <= 91.0 ? Math.PI / 2.0 : Mathf.DegToRad(view.PhaseDegrees));
        _map.Camera.Pitch = 0.0;
    }

    /// <summary>Mean luminance (0..1) of a small block of the last rendered frame around a screen position.</summary>
    private static double Luminance(Image image, Vector2 at)
    {
        double sum = 0;
        var n = 0;
        for (var dx = -3; dx <= 3; dx++)
        {
            for (var dy = -3; dy <= 3; dy++)
            {
                var x = (int)at.X + dx;
                var y = (int)at.Y + dy;
                if (x < 0 || y < 0 || x >= image.GetWidth() || y >= image.GetHeight())
                    continue;
                var c = image.GetPixel(x, y);
                sum += 0.2126 * c.R + 0.7152 * c.G + 0.0722 * c.B;
                n++;
            }
        }
        return n > 0 ? sum / n : 0.0;
    }

    private void LightRead(string name, string shot, double phaseDegrees)
    {
        var world = _session.World;
        var camera = _map.Camera;
        var toSun = GodotFrames.Direction(world.BodyPositions[OrbitLines.StarBodyId] - world.BodyPositions[_lightBody]).Normalized();
        var toCamera = camera.GlobalPosition.Normalized();
        // Two points on the sphere facing the camera, 0.6 of the radius to the sun side and to the night side of the disc's centre (the surface normal's angle to the sun is 53 degrees and 127 degrees).
        var radius = 1.0;
        foreach (var b in world.Bodies)
        {
            if (b.Id == _lightBody)
                radius = (b.EquatorialRadius ?? 1.0) * MapView.MapScale;
        }
        // Points on the sphere facing the camera, above the disc's middle row (the markers and labels sit on it): the quarter phase takes one on the sun side and one on the night side
        // (the surface normal 53 and 127 degrees from the sun); full day and full night take one straight ahead and above.
        var up = Vector3.Up;
        var quarter = phaseDegrees >= 89.0 && phaseDegrees <= 91.0;
        var dayNormal = quarter ? (toSun * 0.6f + toCamera * 0.5f + up * 0.6f).Normalized() : (toCamera * 0.8f + up * 0.6f).Normalized();
        var nightNormal = quarter ? (-toSun * 0.6f + toCamera * 0.5f + up * 0.6f).Normalized() : (toCamera * 0.8f + up * 0.6f).Normalized();
        var dayAt = camera.UnprojectPosition(dayNormal * (float)radius);
        var nightAt = camera.UnprojectPosition(nightNormal * (float)radius);
        var image = Viewport.GetTexture().GetImage();
        var day = Luminance(image, dayAt);
        var night = Luminance(image, nightAt);
        var ratio = day / Math.Max(night, 1e-4);
        _report["light-" + name] = new Dictionary<string, object?>
        {
            ["dayPixel"] = new[] { Math.Round(dayAt.X, 1), Math.Round(dayAt.Y, 1) },
            ["nightPixel"] = new[] { Math.Round(nightAt.X, 1), Math.Round(nightAt.Y, 1) },
            ["dayLuminance"] = Math.Round(day, 4),
            ["nightLuminance"] = Math.Round(night, 4),
            ["ratio"] = Math.Round(ratio, 2),
            ["minimumRatio"] = DayNightRatio,
            ["lightDirectionToSun"] = new[] { Math.Round(_map.SunDirection.X, 4), Math.Round(_map.SunDirection.Y, 4), Math.Round(_map.SunDirection.Z, 4) },
            ["expectedToSun"] = new[] { Math.Round(toSun.X, 4), Math.Round(toSun.Y, 4), Math.Round(toSun.Z, 4) },
        };
        if (quarter && ratio < DayNightRatio)
            Fail($"{name}: the sun side is {day:F3} bright, the night side {night:F3} (ratio {ratio:F2}, wanted {DayNightRatio})");
        if (quarter && _map.SunDirection.Dot(toSun) < 0.999)
            Fail($"{name}: the map light points {_map.SunDirection} toward the sun, expected {toSun}");
        _log("[Periapsis.Godot] map light " + name + ": " + _map.LightDebug());
        _saveShot(System.IO.Path.Combine(_outDir, shot));
    }

    // ---- frame cost ----------------------------------------------------------------------------------------------------------------

    private sealed class PerfView
    {
        public string Name = "";
        public bool MapOn;
        public Action Setup = () => { };
        public Action Teardown = () => { };
    }

    private readonly List<PerfView> _perfViews = new();
    private readonly List<double> _wall = new(), _gpu = new(), _cpuRender = new(), _pose = new();
    private readonly List<(double Sample, double Bodies, double Lines, double Overlay, double Total)> _mapMs = new();
    private readonly List<double> _mainObjects = new(), _mainCalls = new(), _mainShadowCalls = new();
    private readonly List<double> _submit = new(), _points = new(), _lineMath = new();
    private readonly List<double> _alloc = new(), _drawCalls = new(), _objects = new(), _primitives = new(), _process = new(), _physics = new();
    private readonly Dictionary<string, object?> _perfReport = new();
    private int _ghostAtStart, _vesselMissAtStart;
    private int _perfIndex;
    private int _perfFrame;
    private double _perfLastUsec;
    private long _perfLastAlloc;

    private void PerfStart()
    {
        // Frame times mean something only when the frame rate is not held at the display's.
        DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled);
        Engine.MaxFps = 0;
        RenderingServer.ViewportSetMeasureRenderTime(Viewport.GetViewportRid(), true);
        var home = Home();
        var radius = home.EquatorialRadius ?? 0;
        if (!PerfPadOnly)
            SetEllipse(radius + HomePeriapsisAltitude, radius + HomeApoapsisAltitude, 0.7);
        var camera = _map.Camera;
        _perfViews.Add(new PerfView { Name = "flight", MapOn = false });
        if (PerfPadOnly)
        {
            _perfViews.Add(new PerfView
            {
                Name = "map-vessel-pad",
                MapOn = true,
                Setup = () =>
                {
                    _map.FocusVessel(DemoFreePlaySession.PrimaryVesselIndex);
                    camera.OrbitMetres = 2.0e6;
                },
            });
            _perfViews.Add(new PerfView
            {
                Name = "map-home-body-pad",
                MapOn = true,
                Setup = () =>
                {
                    _map.FocusBody(home.Id);
                    camera.OrbitMetres = 2.0e7;
                },
            });
            _perfIndex = -1;
            _step = 40;
            PerfNextView();
            return;
        }
        _perfViews.Add(new PerfView
        {
            Name = "map-vessel-4e6",
            MapOn = true,
            Setup = () =>
            {
                _map.FocusVessel(DemoFreePlaySession.PrimaryVesselIndex);
                camera.OrbitMetres = 4.0e6;
                camera.Yaw = 0.6;
                camera.Pitch = 0.5;
            },
        });
        _perfViews.Add(new PerfView
        {
            Name = "map-vessel-two-nodes",
            MapOn = true,
            Setup = () =>
            {
                _map.FocusVessel(DemoFreePlaySession.PrimaryVesselIndex);
                camera.OrbitMetres = 4.0e6;
                var vessel = _session.World.Vessels[DemoFreePlaySession.PrimaryVesselIndex].Vessel;
                var period = Periapsis.Sim.Orbit.TwoBody.Period(home.Mu, vessel.Elements.SemiMajorAxis);
                _session.TryAddManoeuvreNode(250.0, 0.0, 0.0, out _);
                _session.TryAddManoeuvreNodeAtUt(_session.UniversalTime + period * 0.7, out _);
                _session.SetManoeuvreNodeDeltaV(120.0, 40.0, 0.0);
            },
            Teardown = () =>
            {
                while (_session.ManoeuvrePlan.Count > 0)
                    _session.RemoveSelectedManoeuvre();
            },
        });
        _perfViews.Add(new PerfView
        {
            Name = "map-home-body-2e7",
            MapOn = true,
            Setup = () =>
            {
                _map.FocusBody(home.Id);
                camera.OrbitMetres = 2.0e7;
            },
        });
        _perfViews.Add(new PerfView
        {
            Name = "map-system-2e11",
            MapOn = true,
            Setup = () =>
            {
                _map.FocusBody(OrbitLines.StarBodyId);
                camera.OrbitMetres = 2.0e11;
                camera.Pitch = 0.9;
            },
        });
        _perfViews.Add(new PerfView
        {
            Name = "map-transfer-patched",
            MapOn = true,
            Setup = () =>
            {
                StartTransfer();
                _map.FocusVessel(DemoFreePlaySession.PrimaryVesselIndex);
            },
        });
        _perfIndex = -1;
        _step = 40;
        PerfNextView();
    }

    private void PerfNextView()
    {
        if (_perfIndex >= 0)
            PerfFinishView();
        _perfIndex++;
        if (_perfIndex >= _perfViews.Count)
        {
            _report["perf"] = _perfReport;
            _done = true;
            _finish();
            return;
        }
        var view = _perfViews[_perfIndex];
        if (_map.Active != view.MapOn)
            Key(Godot.Key.M);
        view.Setup();
        _perfFrame = 0;
        _wall.Clear(); _gpu.Clear(); _cpuRender.Clear(); _pose.Clear(); _mapMs.Clear(); _alloc.Clear(); _drawCalls.Clear(); _objects.Clear(); _primitives.Clear(); _process.Clear(); _physics.Clear(); _mainObjects.Clear(); _mainCalls.Clear(); _mainShadowCalls.Clear(); _submit.Clear(); _points.Clear(); _lineMath.Clear();
        _perfLastUsec = Time.GetTicksUsec();
        _perfLastAlloc = GC.GetAllocatedBytesForCurrentThread();
    }

    private void PerfSample(double t)
    {
        _perfFrame++;
        var now = (double)Time.GetTicksUsec();
        var alloc = GC.GetAllocatedBytesForCurrentThread();
        if (_perfFrame == PerfSettleFrames)
        {
            _ghostAtStart = _map.GhostRebuilds;
            _vesselMissAtStart = _map.VesselCacheMisses;
        }
        if (_perfFrame > PerfSettleFrames)
        {
            var rid = Viewport.GetViewportRid();
            _wall.Add((now - _perfLastUsec) / 1000.0);
            _gpu.Add(RenderingServer.ViewportGetMeasuredRenderTimeGpu(rid));
            _cpuRender.Add(RenderingServer.ViewportGetMeasuredRenderTimeCpu(rid));
            _pose.Add(Boot.LastPoseMs);
            if (_map.Active)
                _mapMs.Add(_map.LastUpdateMs);
            _alloc.Add((alloc - _perfLastAlloc) / 1024.0);
            _drawCalls.Add(Performance.GetMonitor(Performance.Monitor.RenderTotalDrawCallsInFrame));
            _objects.Add(Performance.GetMonitor(Performance.Monitor.RenderTotalObjectsInFrame));
            _primitives.Add(Performance.GetMonitor(Performance.Monitor.RenderTotalPrimitivesInFrame));
            _mainObjects.Add(RenderingServer.ViewportGetRenderInfo(rid, RenderingServer.ViewportRenderInfoType.Visible, RenderingServer.ViewportRenderInfo.ObjectsInFrame));
            _mainCalls.Add(RenderingServer.ViewportGetRenderInfo(rid, RenderingServer.ViewportRenderInfoType.Visible, RenderingServer.ViewportRenderInfo.DrawCallsInFrame));
            _mainShadowCalls.Add(RenderingServer.ViewportGetRenderInfo(rid, RenderingServer.ViewportRenderInfoType.Shadow, RenderingServer.ViewportRenderInfo.DrawCallsInFrame));
            _submit.Add(OrbitLineNodes.SubmitUsec / 1000.0);
            _lineMath.Add(OrbitLineNodes.MathUsec / 1000.0);
            _points.Add(OrbitLineNodes.PointsBuilt);
            _process.Add(Performance.GetMonitor(Performance.Monitor.TimeProcess) * 1000.0);
            _physics.Add(Performance.GetMonitor(Performance.Monitor.TimePhysicsProcess) * 1000.0);
        }
        _perfLastUsec = now;
        _perfLastAlloc = alloc;
        if (_perfFrame >= PerfSettleFrames + PerfSampleFrames)
            PerfNextView();
    }

    private static double P95(List<double> v)
    {
        var sorted = v.OrderBy(x => x).ToArray();
        return sorted.Length == 0 ? 0 : sorted[Math.Min(sorted.Length - 1, (int)(sorted.Length * 0.95))];
    }

    private void PerfFinishView()
    {
        var view = _perfViews[_perfIndex];
        var section = new Dictionary<string, object?>
        {
            ["frames"] = _wall.Count,
            ["wallMsMean"] = Math.Round(_wall.Average(), 3),
            ["wallMsP95"] = Math.Round(P95(_wall), 3),
            ["wallMsMax"] = Math.Round(_wall.Max(), 3),
            ["fpsMean"] = Math.Round(1000.0 / _wall.Average(), 1),
            ["gpuMsMean"] = Math.Round(_gpu.Average(), 3),
            ["rendererCpuMsMean"] = Math.Round(_cpuRender.Average(), 3),
            ["flightPoseMsMean"] = Math.Round(_pose.Average(), 3),
            ["allocKiBPerFrame"] = Math.Round(_alloc.Average(), 1),
            ["drawCalls"] = Math.Round(_drawCalls.Average(), 0),
            ["objectsInFrame"] = Math.Round(_objects.Average(), 0),
            ["primitivesInFrame"] = Math.Round(_primitives.Average(), 0),
            ["mainViewportObjects"] = Math.Round(_mainObjects.Average(), 0),
            ["mainViewportDrawCalls"] = Math.Round(_mainCalls.Average(), 0),
            ["mainViewportShadowDrawCalls"] = Math.Round(_mainShadowCalls.Average(), 0),
            ["engineProcessMs"] = Math.Round(_process.Average(), 3),
            ["enginePhysicsMs"] = Math.Round(_physics.Average(), 3),
        };
        if (_mapMs.Count > 0)
        {
            section["mapUpdateMs"] = new Dictionary<string, object?>
            {
                ["total"] = Math.Round(_mapMs.Average(m => m.Total), 3),
                ["sampler"] = Math.Round(_mapMs.Average(m => m.Sample), 3),
                ["bodies"] = Math.Round(_mapMs.Average(m => m.Bodies), 3),
                ["lineMeshes"] = Math.Round(_mapMs.Average(m => m.Lines), 3),
                ["overlay"] = Math.Round(_mapMs.Average(m => m.Overlay), 3),
                ["lineMath"] = Math.Round(_lineMath.Average(), 3),
                ["lineMeshSubmit"] = Math.Round(_submit.Average(), 3),
                ["linePointsBuilt"] = Math.Round(_points.Average(), 0),
            };
            section["linesDrawn"] = _map.LineNodes.DrawnCount;
            section["plannedOrbitRebuildsInWindow"] = _map.GhostRebuilds - _ghostAtStart;
            section["vesselPathRebuildsInWindow"] = _map.VesselCacheMisses - _vesselMissAtStart;
        }
        _perfReport[view.Name] = section;
        _log($"[Periapsis.Godot] map perf {view.Name}: wall {_wall.Average():F2} ms (p95 {P95(_wall):F2}), gpu {_gpu.Average():F2} ms, renderer cpu {_cpuRender.Average():F2} ms, "
            + $"pose {_pose.Average():F2} ms, map update {(_mapMs.Count > 0 ? _mapMs.Average(m => m.Total) : 0):F2} ms, alloc {_alloc.Average():F0} KiB/frame, draw calls {_drawCalls.Average():F0}");
        view.Teardown();
    }
}
