// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Godot;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead;

/// <summary>
/// The <c>physics-rate</c> scenario (plans 1485 and 1494), run with <c>-install</c>, <c>-craft</c>, <c>-harness physics-rate</c> and the usual temp roots. It runs the player's own flight loop (real
/// frame times, the physics clock, the rate governor, the blend between ticks) with a driver, for <c>-rate-seconds</c> of real time (default 16) after the first physics tick, and writes
/// <c>harness-physics-rate.json</c>: the wall time per frame, the ticks per second, the profile scopes (<c>PERIAPSIS_FRAME_PROF=1</c>, so the cost of a tick and of a frame can be read), the
/// rate the session ran at and every change of it. <c>-rate-script</c> picks what the driver does:
/// <list type="bullet">
/// <item><c>launch</c> (default): full throttle on the first frame, one stage press on the second, nothing after;</item>
/// <item><c>idle</c>: no input;</item>
/// <item><c>runway</c>: the launch keys with <c>-site runway</c> and a plane (the Aeris 4A), until 340 m/s: reports the lift-off speed and time, the time to 100 m/s, the heading drift, the bounces and the
/// height before lift-off, to compare rates;</item>
/// <item><c>orbit</c>: no input for 6 s, the pitch key held for 0.5 s, no input again. Meant for <c>-site orbit</c>. Checks that the rate drops after the 3 s hold, goes up in the very frame the
/// key is read, and drops again after another 3 s; the scenario fails otherwise (it needs the two rates to differ).</item>
/// </list>
/// Measure a tick rate with <c>-physics-hz 30</c> (both rates, a fixed rate) or <c>-physics-hz-high</c> / <c>-physics-hz-low</c>. No frame cap is set: add <c>--max-fps 30</c> to the launch for a run that
/// does not measure frame time.
/// </summary>
public sealed class PhysicsRateCheck
{
    public const string Scenario = "physics-rate";

    private const int FramesBeforeShot = 3;
    private const double OrbitIdleSeconds = 6.0;
    private const double OrbitKeySeconds = 0.5;

    private readonly DemoFreePlaySession _session;
    private readonly string _outDir;
    private readonly Action<string> _saveShot;
    private readonly Action _finish;
    private readonly Action<string> _log;
    private readonly double _seconds;
    private readonly string _script;
    private readonly List<double> _frameMs = new();
    private readonly List<double> _wallMs = new();
    private readonly List<string> _failures = new();
    private bool _throttleSent;
    private bool _stageSent;
    // Plan 1799: the runway-brake script holds the brake once the craft is at 30 m/s; the speed is reported as the run's last speed.
    private bool _braking;
    private bool _started;
    private double _startUt;
    private double _elapsed;
    private long _startTicks;
    private int _frames;
    private int _gcStart0;
    private int _gcStart1;
    private int _gcStart2;
    private TimeSpan _gcPauseStart;
    private long _allocatedStart;
    private long _allocatedSeen;
    private int _gc0Seen;
    private int _gc2Seen;
    private double _gcPauseSeen;
    private double _jitSeenMs;
    private readonly List<string> _stretchEvents = new();
    private readonly List<string> _chuteLog = new();
    private readonly List<string> _gcEvents = new();
    private string _lastChutePhases = "";
    // Plan 2169: the first seconds of a run are the load's hitches and the JIT; the "steady" counts leave them out.
    private const double SteadyAfterSeconds = 5.0;
    private double _deltaMax;
    private int _deltaOver20;
    private int _deltaOver27;
    private int _deltaOver40;
    private int _deltaCount;
    private int _framesStretchedSteady;
    private int _framesSlowedSteady;
    private int _framesStretched;
    private int _framesSlowed;
    private int _ticksPerFrameMax;
    private int _shotFrames;
    private bool _done;

    /// <summary>True when a check failed (the process exits non-zero).</summary>
    public bool Failed => _failures.Count > 0;

    public bool Done => _done;

    public PhysicsRateCheck(DemoFreePlaySession session, string outDir, string script, double seconds, Action<string> saveShot, Action finish, Action<string> log)
    {
        _session = session;
        _outDir = outDir;
        _script = script;
        _seconds = seconds;
        _saveShot = saveShot;
        _finish = finish;
        _log = log;
    }

    private static readonly double StageEverySeconds = double.TryParse(System.Environment.GetEnvironmentVariable("PERIAPSIS_LAUNCH_STAGE_EVERY"),
        System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var every) ? every : 0.0;
    private int _extraStages;

    /// <summary>Plan 2169: <c>PERIAPSIS_RATE_BUSY_MS</c> spins this many milliseconds in every frame after the first tick (0: none), a synthetic frame cost for the 5x warp stress.</summary>
    private static readonly double BusyMilliseconds = double.TryParse(System.Environment.GetEnvironmentVariable("PERIAPSIS_RATE_BUSY_MS"),
        System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var busy) ? busy : 0.0;

    /// <summary>Plan 1574: run once at the first tick (the <c>star-node</c> script puts the craft on the star's orbit with a transfer node and opens the map).</summary>
    public Action? Setup { get; set; }

    /// <summary>
    /// Plan 1574: the craft on the star's orbit just outside the home body's sphere (the home body's own orbit, a little wider and ahead of it), coasting, with the transfer node
    /// to the planet of order <paramref name="targetRank"/> from the inside (0 = the innermost) planned by the transfer tool, or a retrograde node when the tool declines.
    /// Returns a line saying what was set up.
    /// </summary>
    public static string PlaceOnStarOrbit(DemoFreePlaySession session, int targetRank, bool phasing = false)
    {
        var world = session.World;
        var star = world.Bodies.First(b => b.ParentId is null);
        var planets = world.Bodies.Where(b => b.ParentId == star.Id && b.Ephemeris is not null)
            .OrderBy(b => b.Ephemeris!.Value.Elements.SemiMajorAxis).ToList();
        var home = world.Bodies.First(b => b.Id == session.PadBodyId);
        var homeElements = home.Ephemeris!.Value.Elements;
        var ut = session.UniversalTime;
        // 1.2 sphere radii behind the home body along its orbit, so its sphere is just left.
        var behind = 1.2 * home.SphereOfInfluenceRadius / homeElements.SemiMajorAxis;
        var el = new Periapsis.Sim.Orbit.OrbitalElements(homeElements.SemiMajorAxis * 1.0005, 0.001, homeElements.Inclination, homeElements.ArgumentOfPeriapsis,
            homeElements.LongitudeOfAscendingNode, homeElements.MeanAnomaly - behind, homeElements.Epoch, star.Id);
        if (phasing)
        {
            // Plan 1587: beside the target planet's own orbit (100 Mm wider, 3 radians behind it): the transfer is a phasing one that arrives turns after the burn.
            var targetElements = planets[Math.Min(targetRank, planets.Count - 1)].Ephemeris!.Value.Elements;
            el = targetElements with { SemiMajorAxis = targetElements.SemiMajorAxis + 1.0e8, MeanAnomaly = targetElements.MeanAnomaly + 3.0, BodyRefId = star.Id };
        }
        var state = Periapsis.Sim.Orbit.TwoBody.StateFromElements(star.Mu, el, ut);
        var rails = new Periapsis.Sim.Vessel.RailsVessel(star.Id, Periapsis.Sim.Orbit.TwoBody.ElementsFromState(star.Mu, state, ut, star.Id), ut, "Solar");
        world.ReplaceVessel(DemoFreePlaySession.PrimaryVesselIndex, rails);
        var target = planets[Math.Min(targetRank, planets.Count - 1)];
        string how;
        if (session.TryPlanHohmannTo(target.Id, out var why, out var wait, out var dv))
            how = $"transfer tool: wait {wait:F0} s, dv {dv:F0}";
        else
        {
            session.TryAddManoeuvreNodeAtUt(ut + 2.0e6, out _);
            session.SetManoeuvreNodeDeltaV(-1500.0, 0.0, 0.0);
            how = "tool declined (" + why + "), retrograde node 2e6 s ahead";
        }
        return $"star orbit a={rails.Elements.SemiMajorAxis:E3}, target {target.Name} ({target.Id}), {how}";
    }

    /// <summary>
    /// Plan 1578: the craft on the star's orbit (no node) with <paramref name="relays"/> more craft on circular orbits of the home body, a quarter of a turn apart (copies of the primary's
    /// record: its parts, so its antennas), and the network switched on. Returns a line saying what was set up.
    /// </summary>
    public static string PlaceOnStarOrbitWithRelays(DemoFreePlaySession session, int relays)
    {
        var world = session.World;
        var star = world.Bodies.First(b => b.ParentId is null);
        var home = world.Bodies.First(b => b.Id == session.PadBodyId);
        var homeElements = home.Ephemeris!.Value.Elements;
        var ut = session.UniversalTime;
        var behind = 1.2 * home.SphereOfInfluenceRadius / homeElements.SemiMajorAxis;
        var el = new Periapsis.Sim.Orbit.OrbitalElements(homeElements.SemiMajorAxis * 1.0005, 0.001, homeElements.Inclination, homeElements.ArgumentOfPeriapsis,
            homeElements.LongitudeOfAscendingNode, homeElements.MeanAnomaly - behind, homeElements.Epoch, star.Id);
        var state = Periapsis.Sim.Orbit.TwoBody.StateFromElements(star.Mu, el, ut);
        world.ReplaceVessel(DemoFreePlaySession.PrimaryVesselIndex,
            new Periapsis.Sim.Vessel.RailsVessel(star.Id, Periapsis.Sim.Orbit.TwoBody.ElementsFromState(star.Mu, state, ut, star.Id), ut, "Solar"));
        var template = world.Vessels[DemoFreePlaySession.PrimaryVesselIndex];
        var radius = (home.EquatorialRadius ?? 600000.0) + 2.0e6;
        for (var i = 0; i < relays; i++)
        {
            var relayElements = new Periapsis.Sim.Orbit.OrbitalElements(radius, 0.001, 0.3 * i, 0.0, 0.0, i * System.Math.PI / 2.0, ut, home.Id);
            var relay = new Periapsis.Sim.Vessel.RailsVessel(home.Id, relayElements, ut, "Relay " + (i + 1));
            world.AddVessel(template with { Vessel = relay, Pid = null, OnRails = true });
        }
        session.CommNetEnabled = true;
        return $"star orbit with {relays} relays around {home.Name} at {radius:F0} m, network on, {world.Vessels.Count} vessels";
    }

    /// <summary>
    /// Plan 2169: the craft falling straight down at <paramref name="downSpeed"/> m/s (relative to the ground) from <paramref name="altitudeMetres"/> above the home body's equatorial radius, over the
    /// point it was above (a session started with <c>-site orbit</c> is on rails; its record is replaced). Returns a line saying what was set up.
    /// </summary>
    public static string PlaceInDescent(DemoFreePlaySession session, double altitudeMetres, double downSpeed, bool overPad = true)
    {
        var world = session.World;
        var home = world.Bodies.First(b => b.Id == session.PadBodyId);
        var ut = session.UniversalTime;
        var current = world.Vessels[DemoFreePlaySession.PrimaryVesselIndex].Vessel;
        var from = overPad && session.PadBodyFixedPosition.SqrMagnitude > 0.0
            ? Periapsis.Sim.Frames.BodyFixedFrame.ToInertial(session.PadBodyFixedPosition, home.RotationAngleAt(ut))
            : Periapsis.Sim.Orbit.TwoBody.StateFromElements(home.Mu, current.Elements, ut).Position;
        var up = from.Normalized;
        var position = up * ((home.EquatorialRadius ?? 600000.0) + altitudeMetres);
        var velocity = Periapsis.Sim.Frames.BodyFixedFrame.SurfaceVelocity(position, home.RotationPeriod) - up * downSpeed;
        var state = new Periapsis.Sim.Orbit.StateVector(position, velocity);
        var elements = Periapsis.Sim.Orbit.TwoBody.ElementsFromState(home.Mu, state, ut, home.Id);
        world.ReplaceVessel(DemoFreePlaySession.PrimaryVesselIndex, new Periapsis.Sim.Vessel.RailsVessel(home.Id, elements, ut, current.Name));
        return $"descent from {altitudeMetres:F0} m at {downSpeed:F0} m/s over {home.Name}";
    }

    /// <summary>The keys of this frame, from the script.</summary>
    public FlightKeyState Keys()
    {
        var keys = new FlightKeyState();
        switch (_script)
        {
            case "chute-descent":
                // Plan 2169: one stage press (the chute) once the descent is set up, nothing after.
                if (_started && !_stageSent)
                {
                    keys.Stage = true;
                    _stageSent = true;
                }
                break;
            case "orbit":
                if (_started && _elapsed >= OrbitIdleSeconds && _elapsed < OrbitIdleSeconds + OrbitKeySeconds)
                    keys.PitchNoseUp = true;
                break;
            case "idle":
            case "star-node":
            case "star-warp":
                break;
            case "runway-brake":
            case "runway-coast":
                // Plan 1799: the launch keys, then at 30 m/s the throttle off and the brake held: the wheels must stop the craft (report: lastSpeed).
                // runway-coast is the control: the same throttle cut with no brake.
                if (!_throttleSent)
                {
                    keys.ThrottleMax = true;
                    _throttleSent = true;
                }
                else if (!_stageSent)
                {
                    keys.Stage = true;
                    _stageSent = true;
                }
                else if (_braking || _lastSpeed >= 30.0)
                {
                    _braking = true;
                    keys.ThrottleCut = true;
                    keys.Brake = _script == "runway-brake";
                }
                break;
            case "wheel-hold":
            case "wheel-roll":
            case "wheel-steer":
                // Plan 1854: the wheel plane on the runway. Full throttle and one stage press; wheel-hold holds the brake the whole run (the plane must not move),
                // wheel-roll holds none (it must roll), wheel-steer cuts the throttle at 10 m/s and holds the steer input for 10 s (the heading must turn).
                if (!_throttleSent)
                {
                    keys.ThrottleMax = true;
                    _throttleSent = true;
                }
                else if (!_stageSent)
                {
                    keys.Stage = true;
                    _stageSent = true;
                }
                else if (_script == "wheel-hold")
                    keys.Brake = true;
                else if (_script == "wheel-steer" && (_braking || _lastSpeed >= 10.0))
                {
                    _braking = true;
                    keys.ThrottleCut = true;
                    keys.SteerPositive = true;
                }
                break;
            case "runway":
                // The launch keys, and the nose up from 150 m/s so that the plane leaves the runway.
                if (!_throttleSent)
                {
                    keys.ThrottleMax = true;
                    _throttleSent = true;
                }
                else if (!_stageSent)
                {
                    keys.Stage = true;
                    _stageSent = true;
                }
                keys.PitchNoseUp = _lastSpeed > 150.0;
                break;
            default:
                if (!_throttleSent)
                {
                    keys.ThrottleMax = true;
                    _throttleSent = true;
                }
                else if (!_stageSent)
                {
                    keys.Stage = true;
                    _stageSent = true;
                }
                else if (StageEverySeconds > 0 && _started && _elapsed >= StageEverySeconds * (_extraStages + 1))
                {
                    // Plan 1618: PERIAPSIS_LAUNCH_STAGE_EVERY presses stage again every that many seconds (a many-stage craft's climb, as the launch scenario does).
                    keys.Stage = true;
                    _extraStages++;
                }
                break;
        }
        return keys;
    }

    /// <summary>The end of one rendered frame of the player's loop: <paramref name="realDelta"/> is the frame's time, <paramref name="processMs"/> what the loop spent in it.</summary>
    public void EndFrame(double realDelta, double processMs)
    {
        if (BusyMilliseconds > 0.0 && _started && !_done)
        {
            // Plan 2169 (a stand-in, labelled in the report): the work a player's frame has that this scripted one has not (a bigger view, a richer scene), spun in the frame, so a pause of the
            // collector or a first call lands on a frame that is already part of the way to the 20 ms the clock allows at 5x and 30 Hz.
            var spin = System.Diagnostics.Stopwatch.StartNew();
            while (spin.Elapsed.TotalMilliseconds < BusyMilliseconds)
            {
            }
        }
        if (PerfLog.Profiling)
        {
            // Plan 2169: allocation (KiB since the last frame's end), collections and their pause, and the time the main thread compiled, so a hitch can be told from a GC pause or a first-call compile.
            var allocated = GC.GetAllocatedBytesForCurrentThread();
            Periapsis.Sim.Diagnostics.FrameProfiler.Add("alloc.KiB-per-frame", (allocated - _allocatedSeen) / 1024.0);
            _allocatedSeen = allocated;
            var gc0 = GC.CollectionCount(0);
            var gc2 = GC.CollectionCount(2);
            Periapsis.Sim.Diagnostics.FrameProfiler.Add("gc.gen0-this-frame", gc0 - _gc0Seen);
            Periapsis.Sim.Diagnostics.FrameProfiler.Add("gc.gen2-this-frame", gc2 - _gc2Seen);
            if (gc0 != _gc0Seen && _gcEvents.Count < 40)
            {
                // What the last collection did: its generation, pause, what survived it and how many objects were pinned (a gen 0 pause is mostly survivors and pins).
                var info = GC.GetGCMemoryInfo(GCKind.Any);
                _gcEvents.Add($"frame {_frames}: gen {info.Generation}, pause {(info.PauseDurations.Length > 0 ? info.PauseDurations[0].TotalMilliseconds : 0):F1} ms, promoted {info.PromotedBytes / 1024.0:F0} KiB, pinned {info.PinnedObjectsCount}, " +
                    $"heap {info.HeapSizeBytes / 1048576.0:F0} MiB, gen sizes after {string.Join("/", info.GenerationInfo.ToArray().Select(g => (g.SizeAfterBytes / 1048576.0).ToString("F0")))} MiB, compacted {info.Compacted}, concurrent {info.Concurrent}");
            }
            _gc0Seen = gc0;
            _gc2Seen = gc2;
            var pause = GC.GetTotalPauseDuration().TotalMilliseconds;
            Periapsis.Sim.Diagnostics.FrameProfiler.Add("gc.pause-ms-this-frame", pause - _gcPauseSeen);
            _gcPauseSeen = pause;
            var jit = System.Runtime.JitInfo.GetCompilationTime(currentThread: true).TotalMilliseconds;
            Periapsis.Sim.Diagnostics.FrameProfiler.Add("jit.compile-ms-this-frame", jit - _jitSeenMs);
            _jitSeenMs = jit;
        }
        PerfLog.ProfileFrame();
        if (_done)
            return;
        if (!_started)
        {
            // Time starts at the first tick of the flight (the craft is held until the site's collision is built).
            if (_session.PhysicsTicksTotal < 1)
                return;
            _started = true;
            _startUt = _session.UniversalTime;
            _startTicks = _session.PhysicsTicksTotal;
            _gcStart0 = GC.CollectionCount(0);
            _gcStart1 = GC.CollectionCount(1);
            _gcStart2 = GC.CollectionCount(2);
            _gcPauseStart = GC.GetTotalPauseDuration();
            _allocatedStart = GC.GetAllocatedBytesForCurrentThread();
            Setup?.Invoke();
            return;
        }
        _elapsed += realDelta;
        _frames++;
        if (_script == "chute-descent" && _session.World.Vessels[DemoFreePlaySession.PrimaryVesselIndex].ParachuteStates is { Count: > 0 } chutes)
        {
            var phases = string.Join(",", chutes.Values.Select(c => c.Phase.ToString()));
            if (phases != _lastChutePhases)
            {
                _lastChutePhases = phases;
                _chuteLog.Add($"frame {_frames}, sim {_session.UniversalTime - _startUt:F1} s: {phases}");
            }
        }
        if (_session.PhysicsTicksStretched)
        {
            _framesStretched++;
            if (_elapsed > SteadyAfterSeconds)
                _framesStretchedSteady++;
        }
        if (_session.PhysicsTimeSlowed)
        {
            _framesSlowed++;
            if (_elapsed > SteadyAfterSeconds)
                _framesSlowedSteady++;
        }
        if ((_session.PhysicsTicksStretched || _session.PhysicsTimeSlowed) && _stretchEvents.Count < 60)
            _stretchEvents.Add($"frame {_frames}: real {realDelta * 1000.0:F1} ms, process {processMs:F1} ms, ticks {_session.PhysicsTicksLastFrame}, stretched {_session.PhysicsTicksStretched}, slowed {_session.PhysicsTimeSlowed}, warp {_session.PhysicsTargetRate:F0}");
        _ticksPerFrameMax = Math.Max(_ticksPerFrameMax, _session.PhysicsTicksLastFrame);
        if (_script is "runway" or "runway-brake" or "runway-coast" && SampleRunway())
        {
            Finish();
            return;
        }
        if (_script is "wheel-hold" or "wheel-roll" or "wheel-steer" && SampleWheels(realDelta))
        {
            Finish();
            return;
        }
        if (_elapsed > SteadyAfterSeconds)
        {
            // Plan 2169: the frame times the physics clock was fed after the first seconds: at 5x and 30 Hz a frame over about 20 ms owes more than three ticks (yellow), over about 40 ms drops time (red).
            var ms = realDelta * 1000.0;
            _deltaMax = Math.Max(_deltaMax, ms);
            _deltaOver20 += ms > 20.0 ? 1 : 0;
            _deltaOver27 += ms > 27.0 ? 1 : 0;
            _deltaOver40 += ms > 40.0 ? 1 : 0;
            _deltaCount++;
        }
        _wallMs.Add(realDelta * 1000.0);
        _frameMs.Add(processMs);
        if (_elapsed >= _seconds)
            Finish();
    }

    // ---- runway script (plan 1494): a plane from the runway to Mach 1 at a fixed rate, for the 30 against 50 Hz comparison ----
    private const double MachOneMetresPerSecond = 340.0;
    private double _ground = double.NaN;
    private double _headingAt30 = double.NaN;
    private double _maxHeadingDeviation;
    private double _maxHeightBeforeLiftOff;
    private double _liftOffSpeed = double.NaN;
    private double _liftOffTime = double.NaN;
    private double _timeTo100 = double.NaN;
    // Plan 1799: the runway-brake script's times: when the brake was first held and when the craft is below 0.5 m/s after it.
    private double _brakeAt = double.NaN;
    private double _stoppedAt = double.NaN;
    private double _maxSpeed;
    private int _bounces;
    private bool _wasLifted;

    /// <summary>Samples the HUD each frame of the runway run; true when Mach 1 was reached (or the craft crashed).</summary>
    private bool SampleRunway()
    {
        if (_session.BuildFlightHudSnapshot() is not { } hud)
            return false;
        var speed = hud.SurfaceSpeedMetresPerSecond;
        _lastSpeed = speed;
        _maxSpeed = Math.Max(_maxSpeed, speed);
        if (double.IsNaN(_timeTo100) && speed >= 100.0)
            _timeTo100 = _elapsed;
        if (_braking && double.IsNaN(_brakeAt))
            _brakeAt = _elapsed;
        if (_braking && double.IsNaN(_stoppedAt) && speed < 0.5)
            _stoppedAt = _elapsed;
        if (double.IsNaN(_ground) && speed < 3.0)
            _ground = hud.RadarAltitudeMetres; // the radar reads the centre of mass: its height on the wheels is the ground level of this run
        if (double.IsNaN(_ground))
            return false;
        if (double.IsNaN(_headingAt30) && speed >= 30.0)
            _headingAt30 = hud.HeadingDegrees;
        if (!double.IsNaN(_headingAt30))
        {
            var d = Math.Abs(((hud.HeadingDegrees - _headingAt30 + 540.0) % 360.0) - 180.0);
            _maxHeadingDeviation = Math.Max(_maxHeadingDeviation, d);
        }
        // Lift-off: the first time the centre of mass is 0.3 m above its height on the wheels, above 50 m/s. Each later rise after touching down again is a bounce.
        var height = hud.RadarAltitudeMetres - _ground;
        _maxHeightBeforeLiftOff = Math.Max(_maxHeightBeforeLiftOff, height);
        var up = height > 0.3 && speed > 50.0;
        if (up && !_wasLifted)
        {
            if (double.IsNaN(_liftOffSpeed))
            {
                _liftOffSpeed = speed;
                _liftOffTime = _elapsed;
            }
            else
                _bounces++;
        }
        _wasLifted = up;
        if (_session.IsCrashed)
        {
            _failures.Add("crashed");
            return true;
        }
        return speed >= MachOneMetresPerSecond || (!double.IsNaN(_liftOffTime) && _elapsed - _liftOffTime > 6.0);
    }

    private double _lastSpeed;

    // ---- wheel scripts (plan 1854): the wheel plane's run on the runway, 10 s from the start of the phase that is measured ----
    private const double WheelSeconds = 10.0;
    private double _wheelSpeedAtStart = double.NaN;
    private double _wheelHeadingAtStart = double.NaN;
    private double _wheelHeadingNow = double.NaN;
    private double _wheelDistance;
    private double _wheelEndSpeed = double.NaN;
    private double _wheelMaxSpeed;
    private double _wheelStartedAt = double.NaN;

    /// <summary>
    /// Samples the HUD each frame of a wheel run; the measured phase starts at the first sample after the keys allow it (wheel-steer: the 10 m/s throttle cut).
    /// The distance is the speed integrated over the phase; the heading change is the signed difference from the phase's first heading (-180..180).
    /// True when the phase has run <see cref="WheelSeconds"/> or the craft crashed.
    /// </summary>
    private bool SampleWheels(double realDelta)
    {
        if (_session.BuildFlightHudSnapshot() is not { } hud)
            return false;
        var speed = hud.SurfaceSpeedMetresPerSecond;
        _lastSpeed = speed;
        if (_session.IsCrashed)
        {
            _failures.Add("crashed");
            return true;
        }
        if (_script == "wheel-steer" && !_braking)
            return false;
        if (double.IsNaN(_wheelStartedAt))
        {
            _wheelStartedAt = _elapsed;
            _wheelSpeedAtStart = speed;
            _wheelHeadingAtStart = hud.HeadingDegrees;
        }
        var phase = _elapsed - _wheelStartedAt;
        _wheelDistance += speed * realDelta;
        _wheelMaxSpeed = Math.Max(_wheelMaxSpeed, speed);
        _wheelEndSpeed = speed;
        _wheelHeadingNow = Math.IEEERemainder(hud.HeadingDegrees - _wheelHeadingAtStart, 360.0);
        return phase >= WheelSeconds;
    }

    private object? WheelReport() => _script is not ("wheel-hold" or "wheel-roll" or "wheel-steer") ? null : new
    {
        seconds = WheelSeconds,
        speedAtStart = Rounded(_wheelSpeedAtStart, 2),
        endSpeed = Rounded(_wheelEndSpeed, 2),
        maxSpeed = Rounded(_wheelMaxSpeed, 2),
        distanceMetres = Rounded(_wheelDistance, 2),
        headingChangeDeg = Rounded(_wheelHeadingNow, 2),
        steerHeldAtStart = _script == "wheel-steer" && _braking,
        brakeHeld = _script == "wheel-hold",
    };

    /// <summary>Plan 1577: the part-window sun readout of each solar panel of the primary vessel.</summary>
    private IEnumerable<SolarPanelExposure> PanelExposures()
    {
        if (_session.EcSnapshot is not { } snapshot)
            yield break;
        foreach (var gen in snapshot.VariableGenerators)
            if (_session.GetSolarPanelExposure(DemoFreePlaySession.PrimaryVesselIndex, gen.PartInstanceId) is { } e)
                yield return e;
    }

    private static double? Rounded(double value, int digits) => double.IsNaN(value) || double.IsInfinity(value) ? null : Math.Round(value, digits);

    private object? RunwayReport() => _script is not ("runway" or "runway-brake" or "runway-coast") ? null : new
    {
        liftOffSpeed = Rounded(_liftOffSpeed, 1),
        liftOffTime = Rounded(_liftOffTime, 2),
        timeTo100 = Rounded(_timeTo100, 2),
        maxSpeed = Math.Round(_maxSpeed, 1),
        lastSpeed = Math.Round(_lastSpeed, 2),
        brakeAt = Rounded(_brakeAt, 2),
        stoppedAt = Rounded(_stoppedAt, 2),
        maxHeadingDeviationDeg = Math.Round(_maxHeadingDeviation, 2),
        maxHeightAboveWheels = Math.Round(_maxHeightBeforeLiftOff, 2),
        bounces = _bounces,
        reachedMach1 = _maxSpeed >= MachOneMetresPerSecond,
    };

    private static double Percentile(List<double> values, double fraction)
    {
        if (values.Count == 0)
            return double.NaN;
        var sorted = values.OrderBy(v => v).ToList();
        return sorted[(int)Math.Min(sorted.Count - 1, Math.Floor(sorted.Count * fraction))];
    }

    private void Finish()
    {
        _done = true;
        Engine.MaxFps = 0;
        var transitions = _session.PhysicsRateTransitions;
        if (_script == "orbit")
            CheckOrbit(transitions);
        // Plan 1702: an engine error (a node read outside the tree, a null or freed object) is a head bug, never a finding: the run fails on any.
        if (LogRing.EngineErrorTotal > 0)
            _failures.Add($"{LogRing.EngineErrorTotal} engine error(s) logged, first: " + LogRing.EngineErrorSummary().First());
        var ticks = _session.PhysicsTicksTotal - _startTicks;
        // Skip the first 5 s: the load's hitches and the JIT warm-up are not the loop.
        var skip = Math.Min(_wallMs.Count / 2, (int)(_wallMs.Count * Math.Min(0.4, 5.0 / Math.Max(_elapsed, 1e-6))));
        var steady = _wallMs.Skip(skip).ToList();
        var steadyProcess = _frameMs.Skip(skip).ToList();
        var report = new
        {
            scenario = Scenario,
            script = _script,
            highHz = _session.PhysicsHighHz,
            lowHz = _session.PhysicsLowHz,
            finalRateHz = _session.PhysicsRateHz,
            finalRateReasons = _session.PhysicsRateReasons.ToString(),
            ticksStretchedAtEnd = _session.PhysicsTicksStretched,
            timeSlowedAtEnd = _session.PhysicsTimeSlowed,
            actualRateAtEnd = Math.Round(_session.PhysicsActualRate, 3),
            gcCollectionsGen0 = GC.CollectionCount(0) - _gcStart0,
            gcCollectionsGen1 = GC.CollectionCount(1) - _gcStart1,
            gcCollectionsGen2 = GC.CollectionCount(2) - _gcStart2,
            gcPauseMsTotal = Math.Round((GC.GetTotalPauseDuration() - _gcPauseStart).TotalMilliseconds, 1),
            managedHeapMiBAtEnd = Math.Round(GC.GetTotalMemory(false) / 1048576.0, 1),
            allocatedMiBInRun = Math.Round((GC.GetAllocatedBytesForCurrentThread() - _allocatedStart) / 1048576.0, 1),
            framesTicksStretched = _framesStretched,
            framesTimeSlowed = _framesSlowed,
            syntheticBusyMsPerFrame = BusyMilliseconds,
            frameTimesAfter5s = new { frames = _deltaCount, maxMs = Math.Round(_deltaMax, 1), over20Ms = _deltaOver20, over27Ms = _deltaOver27, over40Ms = _deltaOver40 },
            framesTicksStretchedAfter5s = _framesStretchedSteady,
            framesTimeSlowedAfter5s = _framesSlowedSteady,
            stretchEvents = _stretchEvents,
            chuteLog = _chuteLog,
            gcEvents = _gcEvents,
            ticksPerFrameMax = _ticksPerFrameMax,
            droppedSeconds = Math.Round(_session.PhysicsClock.DroppedSeconds, 3),
            passed = !Failed,
            failures = _failures,
            realSeconds = Math.Round(_elapsed, 3),
            simSeconds = Math.Round(_session.UniversalTime - _startUt, 3),
            frames = _frames,
            ticks,
            ticksPerRealSecond = Math.Round(ticks / Math.Max(_elapsed, 1e-6), 2),
            wallFrameMeanMs = Math.Round(steady.Count > 0 ? steady.Average() : double.NaN, 3),
            wallFrameP95Ms = Math.Round(Percentile(steady, 0.95), 3),
            processFrameMeanMs = Math.Round(steadyProcess.Count > 0 ? steadyProcess.Average() : double.NaN, 3),
            processFrameP95Ms = Math.Round(Percentile(steadyProcess, 0.95), 3),
            transitions = transitions.Select(t => new { ut = Math.Round(t.UniversalTime - _startUt, 3), hz = t.Hz, reasons = t.Reasons.ToString() }).ToArray(),
            transitionCount = _session.PhysicsRateTransitionCount,
            runway = RunwayReport(),
            wheels = WheelReport(),
            starNode = _script != "star-node" ? null : new
            {
                chainHits = _session.ChainCache.Hits,
                chainMisses = _session.ChainCache.Misses,
                landingAidsComputes = _session.LandingAidsComputes,
            },
            // Plan 1577: the solar panels the craft's own parts shade, and how many times their rays were cast (the cost is the profile scope ec.panel-shade).
            solarPanels = _session.EcSnapshot?.VariableGenerators.Count ?? 0,
            shadedPanels = _session.ShadedPanels.Count,
            shadedPanelBlockers = _session.ShadedPanels.Select(p => p.Key + " <- " + p.Value).ToArray(),
            // Plan 1677: the panels a part covers only in part, with the share of their face that sees the sun.
            partlyShadedPanels = _session.PartlyShadedPanels.Select(p => p.Key + " " + p.Value.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)).ToArray(),
            panelsBlockedFacingSun =PanelExposures().Count(e => e.BlockedBy is not null),
            panelsMakingPower = PanelExposures().Count(e => e.Fraction > 0.0),
            panelShadeMeasurements = _session.PanelShadeMeasurements,
            panelOutputEcPerSecond = Math.Round(_session.LastEcGenerationRate, 3),
            profileHitches = PerfLog.Profiling ? PerfLog.ProfileHitches() : null,
            profileMsPerFrame = PerfLog.Profiling ? PerfLog.ProfileReport() : null,
            profileTotalMs = PerfLog.Profiling ? PerfLog.ProfileReportCumulative() : null,
        };
        Directory.CreateDirectory(_outDir);
        var json = HarnessJson.Serialize(report, new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(Path.Combine(_outDir, "harness-physics-rate.json"), json + "\n");
        _log($"[Periapsis.Godot] physics-rate ({_script}): {(Failed ? "FAILED " + string.Join("; ", _failures) : "passed")}; {ticks} ticks in {_elapsed:F1} s, {_frames} frames, " +
            $"wall {report.wallFrameMeanMs} ms/frame (p95 {report.wallFrameP95Ms}), rate changes {_session.PhysicsRateTransitionCount}");
    }

    private void CheckOrbit(IReadOnlyList<PhysicsRateTransition> transitions)
    {
        if (_session.PhysicsHighHz - _session.PhysicsLowHz < 1e-9)
        {
            _failures.Add("the orbit script needs a low rate under the high one (not -physics-hz)");
            return;
        }
        var relative = transitions.Select(t => (Ut: t.UniversalTime - _startUt, t.Hz, t.Reasons)).ToList();
        var firstDrop = relative.FirstOrDefault(t => t.Hz < _session.PhysicsHighHz - 1e-9);
        if (firstDrop.Hz == 0.0)
            _failures.Add("the rate never dropped to the low rate in empty space");
        else if (firstDrop.Ut < PhysicsRateGovernor.HoldSeconds - 0.2 || firstDrop.Ut > PhysicsRateGovernor.HoldSeconds + 1.5)
            _failures.Add($"the first drop came at {firstDrop.Ut:F2} s of sim time, not about {PhysicsRateGovernor.HoldSeconds:F0} s after the start");
        var rise = relative.FirstOrDefault(t => t.Hz > _session.PhysicsLowHz + 1e-9 && t.Ut > OrbitIdleSeconds - 0.5);
        if (rise.Hz == 0.0)
            _failures.Add("the rate did not go up when the key was held");
        else
        {
            if (!rise.Reasons.HasFlag(PhysicsRateReason.Input))
                _failures.Add($"the rise at {rise.Ut:F2} s was for {rise.Reasons}, not for the input");
            if (rise.Ut < OrbitIdleSeconds - 0.3 || rise.Ut > OrbitIdleSeconds + 0.5)
                _failures.Add($"the rise came at {rise.Ut:F2} s, the key went down at about {OrbitIdleSeconds:F1} s");
        }
        var secondDrop = relative.LastOrDefault(t => t.Hz < _session.PhysicsHighHz - 1e-9);
        if (secondDrop.Ut < OrbitIdleSeconds + OrbitKeySeconds + PhysicsRateGovernor.HoldSeconds - 0.3 || secondDrop.Hz == 0.0)
            _failures.Add("the rate did not drop again after the key was released");
    }

    /// <summary>Takes the shot and quits once finished (a few frames later, so the screenshot sees a drawn frame).</summary>
    public void Tail()
    {
        if (!_done)
            return;
        if (++_shotFrames == FramesBeforeShot)
            _saveShot(Path.Combine(_outDir, "harness-physics-rate.png"));
        else if (_shotFrames > FramesBeforeShot)
            _finish();
    }
}
