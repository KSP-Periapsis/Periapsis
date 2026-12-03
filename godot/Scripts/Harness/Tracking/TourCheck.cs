// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using Godot;
using Periapsis.Data.Content;
using Periapsis.Data.Craft;
using Periapsis.Data.Scene;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead.Tracking;

/// <summary>
/// The <c>tour</c> scenario (plan 345): what a long session leaves behind. A new game opens the hub (the fresh baseline); the Kerbal X is launched and debug-landed on up to five bodies in turn
/// (the debug window's placement); the flight returns to the hub with the craft kept; the tracking station terminates the craft; the hub is back. At every step the head records the frame time
/// (wall and the renderer's CPU and GPU time over a window of frames, vsync off), the draw calls and objects, the node count of the whole tree, the terrain schedulers of every body (drawn, cached,
/// pending chunks), the other-vessel entries, the flags, the primary vessel's nodes and the process's memory. Held: the hub after the tour has a median frame time and a scene (Node3D) node count within 10 % of the fresh
/// hub. Writes <c>harness-tour.json</c>. Arguments as <c>hub</c> (<c>-install</c>, <c>-saves</c>, <c>-content-settings</c> required), <c>-out</c>; <c>-tour-bodies N</c> (default 5).
/// </summary>
public sealed partial class TourCheck : Node, IBootFlowCheck
{
    public const string Scenario = "tour";

    private const string GameName = "Tour harness game";
    private const string PadCraft = "Kerbal X";
    private const double Timeout = 1500.0;
    private const int WarmupFrames = 30;
    private const int SampleFrames = 150;

    private readonly List<Func<bool>> _steps = new();
    private readonly Dictionary<string, object?> _report = new();
    private readonly List<Dictionary<string, object?>> _table = new();
    private readonly List<string> _failures = new();
    private BootFlow _flow = null!;
    private string _outDir = "";
    private StartMenu? _menu;
    private int _index;
    private int _frames;
    private double _stepSeconds;
    private double _seconds;
    private bool _done;
    private bool _stepStarted;
    private int _bodyCount = 5;
    // Plan 1646: -tour-body-names a,b (the bodies landed on, by name, instead of the first with terrain) and -tour-drop <m> (each landing a drop from
    // that height, touching down by the flight's own contact; the touchdown is recorded against the sampled terrain in "landings").
    private string[]? _bodyNames;
    private double _dropMetres;
    private readonly List<Dictionary<string, object?>> _landings = new();
    private bool _probes;
    private bool _shots;
    private bool _bodyProbes;
    private bool _abProbes;
    private string? _abOnly;
    private int? _quality;
    private double? _shadowDistance;
    private (int Width, int Height)? _size;
    private string? _loadSlug;

    private bool _collecting;
    private Action? _revert;
    private const int ToggleCount = 40;

    /// <summary>Plan 466: how many base/off pairs each switch is measured with (<c>PERIAPSIS_AB_REPS</c>, default 4): a small effect needs more pairs on a shared GPU.</summary>
    private static int AbReps => int.TryParse(System.Environment.GetEnvironmentVariable("PERIAPSIS_AB_REPS"), out var n) && n > 0 ? n : 4; // plan 465: every switch of Boot.TourToggles (the steps are built before the scene exists, so an upper bound is written here; a switch number past the list is skipped)
    private readonly List<double> _wallMs = new();
    private readonly List<double> _gpuMs = new();
    private readonly List<double> _cpuMs = new();
    private readonly List<double> _calls = new();
    private readonly List<double> _objects = new();
    private readonly List<double> _prims = new();

    private Boot Flight => _flow.Flight!;
    private DemoFreePlaySession S => Flight.Session!;

    public static TourCheck? Create(BootFlow flow, string[] args)
    {
        var install = FlowCheckInput.Arg(args, "-install");
        var settings = FlowCheckInput.Arg(args, "-content-settings");
        var saves = FlowCheckInput.Arg(args, "-saves");
        if (string.IsNullOrWhiteSpace(install) || string.IsNullOrWhiteSpace(settings) || string.IsNullOrWhiteSpace(saves))
        {
            GD.PushError("-harness tour needs -install <dir>, -saves <dir> and -content-settings <file>: it never runs against the player's own settings or games.");
            return null;
        }
        if (!InstallValidator.Validate(install).IsValid)
        {
            GD.PushError($"-install '{install}' is not a valid install folder.");
            return null;
        }
        var check = new TourCheck { _flow = flow, _outDir = FlowCheckInput.Arg(args, "-out") ?? OS.GetUserDataDir() };
        if (int.TryParse(FlowCheckInput.Arg(args, "-tour-bodies"), out var n) && n > 0)
            check._bodyCount = n;
        if (FlowCheckInput.Arg(args, "-tour-body-names") is { Length: > 0 } names)
            check._bodyNames = names.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (double.TryParse(FlowCheckInput.Arg(args, "-tour-drop"), NumberStyles.Float, CultureInfo.InvariantCulture, out var drop) && drop > 0)
            check._dropMetres = drop;
        check._probes = FlowCheckInput.Arg(args, "-tour-probes") == "1";
        check._shots = FlowCheckInput.Arg(args, "-tour-shots") == "1";
        check._bodyProbes = FlowCheckInput.Arg(args, "-tour-body-probes") == "1";
        check._abProbes = FlowCheckInput.Arg(args, "-tour-ab") == "1";
        check._abOnly = FlowCheckInput.Arg(args, "-tour-ab-only");
        if (int.TryParse(FlowCheckInput.Arg(args, "-tour-quality"), out var quality))
            check._quality = quality;
        if (FlowCheckInput.Arg(args, "-tour-size") is { } size && size.Split('x') is { Length: 2 } parts && int.TryParse(parts[0], out var w) && int.TryParse(parts[1], out var h))
            check._size = (w, h);
        check._loadSlug = FlowCheckInput.Arg(args, "-tour-load");
        if (double.TryParse(FlowCheckInput.Arg(args, "-tour-shadow-distance"), NumberStyles.Float, CultureInfo.InvariantCulture, out var shadowDistance))
            check._shadowDistance = shadowDistance;
        Directory.CreateDirectory(check._outDir);
        Directory.CreateDirectory(saves);
        ContentRootSettingsStore.Save(ContentRootSettings.WithInstall(install), settings);
        check._report["savesRoot"] = Path.GetFullPath(saves);
        check.BuildSteps();
        return check;
    }

    public void OnScreen(Control screen)
    {
        if (screen is StartMenu menu)
            _menu = menu;
    }

    public override void _Process(double delta)
    {
        if (_done)
            return;
        _frames++;
        _seconds += delta;
        _stepSeconds += delta;
        try
        {
            if (_collecting && _flow.Flight is { } flight)
            {
                var rid = flight.GetViewport().GetViewportRid();
                _wallMs.Add(delta * 1000.0);
                _gpuMs.Add(RenderingServer.ViewportGetMeasuredRenderTimeGpu(rid));
                _cpuMs.Add(RenderingServer.ViewportGetMeasuredRenderTimeCpu(rid));
                _calls.Add(RenderingServer.ViewportGetRenderInfo(rid, RenderingServer.ViewportRenderInfoType.Visible, RenderingServer.ViewportRenderInfo.DrawCallsInFrame));
                _prims.Add(RenderingServer.ViewportGetRenderInfo(rid, RenderingServer.ViewportRenderInfoType.Visible, RenderingServer.ViewportRenderInfo.PrimitivesInFrame));
                _objects.Add(RenderingServer.ViewportGetRenderInfo(rid, RenderingServer.ViewportRenderInfoType.Visible, RenderingServer.ViewportRenderInfo.ObjectsInFrame));
            }
            if (_seconds > Timeout)
            {
                Fail($"the scenario timed out at step {_index}");
                return;
            }
            if (_index >= _steps.Count)
            {
                Finish();
                return;
            }
            if (_steps[_index]())
            {
                _index++;
                _frames = 0;
                _stepSeconds = 0;
                _stepStarted = false;
            }
        }
        catch (Exception ex)
        {
            GD.PushError($"[Periapsis.Godot] tour scenario step {_index} failed: {ex}");
            Fail($"step {_index} threw {ex.GetType().Name}: {ex.Message}");
        }
    }

    // ---- step helpers ------------------------------------------------------------------------------------------------------------

    private void Do(Action action) => _steps.Add(() =>
    {
        action();
        return true;
    });

    private void DoThenWait(Action action, int frames = 3) => _steps.Add(() =>
    {
        if (!_stepStarted)
        {
            _stepStarted = true;
            action();
            return false;
        }
        return _frames >= frames;
    });

    private void WaitSeconds(double seconds) => _steps.Add(() => _stepSeconds >= seconds);

    private void WaitUntil(Func<bool> ready, double timeoutSeconds, string what) => _steps.Add(() =>
    {
        if (ready())
            return true;
        if (_stepSeconds > timeoutSeconds)
        {
            Fail($"timed out waiting for {what}");
            return true;
        }
        return false;
    });

    private static void Press(BaseButton? button) => button?.EmitSignal(BaseButton.SignalName.Pressed);

    private static void PressKey(Key key)
    {
        FlowCheckInput.Key(key, true);
        FlowCheckInput.Key(key, false);
    }

    private void Fail(string what)
    {
        _failures.Add(what);
        Finish();
    }

    private static double Mean(List<double> values) => values.Count == 0 ? 0 : values.Average();

    private static double Percentile(List<double> values, double p)
    {
        if (values.Count == 0)
            return 0;
        var sorted = values.OrderBy(v => v).ToList();
        return sorted[Math.Min(sorted.Count - 1, (int)(p * sorted.Count))];
    }

    /// <summary>Takes the measurements of one step: a warm-up, then a window of frames.</summary>
    private void Sample(string label, int? toggle = null, Func<Action>? custom = null, int warmup = WarmupFrames, int count = SampleFrames, bool nameAfterIndex = false, bool apply = true)
    {
        _steps.Add(() =>
        {
            if (!_stepStarted)
            {
                _stepStarted = true;
                // Plan 1497: a scene change (the tracking station, the hub again) puts the player's vertical sync back; a 16.7 ms cap read as 3.3 times the fresh hub. Every sample holds it off.
                if (DisplayServer.WindowGetVsyncMode() != DisplayServer.VSyncMode.Disabled)
                    DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled);
                if (custom is not null)
                    _revert = custom();
                if (toggle is { } index)
                {
                    var toggles = Flight.TourToggles();
                    if (index >= toggles.Count)
                        return true;
                    // Plan 343: -tour-ab-only <text> measures only the switches whose name holds the text (the fresh hub too, not only a saved game); the others are skipped, unrecorded.
                    if (_abOnly is not null && !toggles[index].Name.Contains(_abOnly, StringComparison.OrdinalIgnoreCase))
                        return true;
                    label = nameAfterIndex ? label.Replace("|N|", "|" + toggles[index].Name + "|") : label + toggles[index].Name;
                    if (apply)
                        _revert = toggles[index].Off();
                }
                _collecting = false;
                _wallMs.Clear();
                _gpuMs.Clear();
                _cpuMs.Clear();
                _calls.Clear();
                _objects.Clear();
                _prims.Clear();
            }
            if (_frames == warmup)
                _collecting = true;
            if (_frames < warmup + count)
                return false;
            _collecting = false;
            _revert?.Invoke();
            _revert = null;
            Record(label);
            return true;
        });
    }

    /// <summary>
    /// Plan 501 (<c>PERIAPSIS_TOUR_BAKE_DIFF=1</c>): the same view with the baked ground off (the full ground shader on every chunk) and on, two pictures (<c>bake-&lt;view&gt;-off.png</c>, <c>-on.png</c>) and what
    /// differs between them: the mean absolute difference per channel (0 to 255), the 99th and 99.9th percentile of a pixel's largest channel difference and the share of pixels differing by more than 8.
    /// The interface and the buildings are identical in both, so they count as zero.
    /// </summary>
    private void BakeDiff(string view)
    {
        var offPath = Path.Combine(_outDir, $"bake-{view}-off.png");
        var onPath = Path.Combine(_outDir, $"bake-{view}-on.png");
        DoThenWait(() => Flight.TourSetBakeOn(false), 8);
        Do(() => _flow.SaveShot(offPath));
        DoThenWait(() => Flight.TourSetBakeOn(true), 8);
        Do(() =>
        {
            _flow.SaveShot(onPath);
            _report[$"bakeDiff.{view}"] = ImageCompare.Compare(offPath, onPath, Path.Combine(_outDir, $"bake-{view}-diff-x16.png"));
        });
    }

    /// <summary>
    /// Every feature switched off against the same scene, alternating (plan 345): four times a short window with the feature on, then one with it off. The GPU is shared with other
    /// processes whose load drifts from one minute to the next, so only measurements taken a few seconds apart can be compared; the table is the mean of the four ratios.
    /// </summary>
    private void AbProbes()
    {
        for (var t = 0; t < ToggleCount; t++)
        {
            for (var rep = 0; rep < AbReps; rep++)
            {
                Sample($"ab|N|{rep}|base", t, null, 15, 45, true, false);
                Sample($"ab|N|{rep}|off", t, null, 15, 45, true);
            }
        }
    }

    /// <summary>
    /// Plan 471 (<c>PERIAPSIS_TOUR_UPSCALE=1</c>): the same view drawn natively, with FSR 1 and with FSR 2.2 at 67 %, alternating (<c>PERIAPSIS_AB_REPS</c> rounds): the renderer's GPU time of each, a still picture
    /// and a picture while the camera turns (<c>up-&lt;phase&gt;-&lt;name&gt;[-moving].png</c>). The table's rows are <c>up|phase|name|rep</c>.
    /// </summary>
    private void UpscaleMatrix(string phase)
    {
        var configs = new (string Name, float Scale, int Upscaler)[]
        {
            ("native", 1.0f, Periapsis.Data.Settings.GodotGraphicsSettings.UpscalerOff),
            ("fsr1-67", 0.67f, Periapsis.Data.Settings.GodotGraphicsSettings.UpscalerFsr1),
            ("fsr2-67", 0.67f, Periapsis.Data.Settings.GodotGraphicsSettings.UpscalerFsr2),
        };
        for (var rep = 0; rep < AbReps; rep++)
        {
            foreach (var config in configs)
            {
                var c = config;
                var r = rep;
                Sample($"up|{phase}|{c.Name}|{r}", null, () => Flight.TourSetUpscaler(c.Scale, c.Upscaler), 40, 90);
            }
        }
        foreach (var config in configs)
        {
            var c = config;
            var restore = (Action?)null;
            DoThenWait(() => restore = Flight.TourSetUpscaler(c.Scale, c.Upscaler), 60);
            Do(() => _flow.SaveShot(Path.Combine(_outDir, $"up-{phase}-{c.Name}.png")));
            _steps.Add(() =>
            {
                Flight.TourNudgeCamera(0.8f);
                if (_frames < 45)
                    return false;
                _flow.SaveShot(Path.Combine(_outDir, $"up-{phase}-{c.Name}-moving.png"));
                return true;
            });
            DoThenWait(() => restore?.Invoke(), 3);
        }
    }

    /// <summary>
    /// Plan 482 (<c>PERIAPSIS_TOUR_FSR2_STALL=1</c>): the stall a switch of the upscaler causes. FSR 1 at 67 % is the start; then FSR 2.2, back to FSR 1, FSR 2.2 again. For each switch: the call itself (ms) and the
    /// longest frame in the 40 frames after it (the renderer builds its targets and pipelines on the next frame). Rows go to <c>fsr2Stall</c> in the JSON.
    /// </summary>
    private void Fsr2StallMatrix(string phase)
    {
        if (!_report.TryGetValue("fsr2Stall", out var existing) || existing is not List<Dictionary<string, object?>> rows)
            _report["fsr2Stall"] = rows = new List<Dictionary<string, object?>>();
        var sequence = new (string Name, float Scale, int Upscaler)[]
        {
            ("fsr1-67 (start)", 0.67f, Periapsis.Data.Settings.GodotGraphicsSettings.UpscalerFsr1),
            ("fsr2-67 first", 0.67f, Periapsis.Data.Settings.GodotGraphicsSettings.UpscalerFsr2),
            ("fsr1-67 back", 0.67f, Periapsis.Data.Settings.GodotGraphicsSettings.UpscalerFsr1),
            ("fsr2-67 second", 0.67f, Periapsis.Data.Settings.GodotGraphicsSettings.UpscalerFsr2),
        };
        foreach (var config in sequence)
        {
            var c = config;
            double callMs = 0;
            _steps.Add(() =>
            {
                if (!_stepStarted)
                {
                    _stepStarted = true;
                    _wallMs.Clear();
                    var watch = System.Diagnostics.Stopwatch.StartNew();
                    // The stored-settings path (what the settings window's Apply does), so every listener of a settings change is in the measurement.
                    var settings = Flight.Settings!;
                    settings.SetGraphics(settings.Graphics.WithUpscaler(c.Upscaler).WithRenderScale(c.Scale));
                    callMs = watch.Elapsed.TotalMilliseconds;
                    _collecting = true;
                    return false;
                }
                if (_frames < 40)
                    return false;
                _collecting = false;
                rows.Add(new Dictionary<string, object?>
                {
                    ["phase"] = phase, ["switch"] = c.Name, ["callMs"] = Math.Round(callMs, 1), ["longestFrameMs"] = Math.Round(_wallMs.Max(), 1),
                    ["framesOver100ms"] = _wallMs.Count(m => m > 100), ["totalOver16msMs"] = Math.Round(_wallMs.Where(m => m > 33).Sum(m => m - 16.7), 1),
                });
                return true;
            });
            WaitSeconds(1.5);
        }
    }

    /// <summary>One sample for each body hidden in turn (which sphere is the expensive one).</summary>
    private void BodyProbes()
    {
        for (var slot = 0; slot < 17; slot++)
        {
            var id = slot + 1;
            Sample("1b body " + id + " hidden", null, () =>
            {
                var node = Flight.TourBodyNode(id);
                if (node is null)
                    return () => { };
                var was = node.Visible;
                node.Visible = false;
                return () => { node.Visible = was; };
            });
        }
    }

    /// <summary>One sample for each feature switched off in turn (the cost table).</summary>
    private void Probes(string phase)
    {
        for (var i = 0; i < ToggleCount; i++)
            Sample(phase + "without ", i);
    }

    private void Record(string label)
    {
        var flight = Flight;
        var stats = flight.TourStats();
        var process = Process.GetCurrentProcess();
        var wall = Mean(_wallMs);
        var row = new Dictionary<string, object?>
        {
            ["step"] = label,
            ["frameMs"] = Math.Round(wall, 2),
            ["frameMsMedian"] = Math.Round(Percentile(_wallMs, 0.5), 2),
            ["frameMsP95"] = Math.Round(Percentile(_wallMs, 0.95), 2),
            ["fps"] = Math.Round(wall > 0 ? 1000.0 / wall : 0, 1),
            ["window"] = $"{(int)flight.GetViewport().GetVisibleRect().Size.X}x{(int)flight.GetViewport().GetVisibleRect().Size.Y} (window {DisplayServer.WindowGetSize().X}x{DisplayServer.WindowGetSize().Y})",
            ["gpuMs"] = Math.Round(Mean(_gpuMs), 2),
            ["gpuMsMedian"] = Math.Round(Percentile(_gpuMs, 0.5), 2),
            ["cpuRenderMs"] = Math.Round(Mean(_cpuMs), 2),
            ["drawCalls"] = Math.Round(Mean(_calls)),
            ["objects"] = Math.Round(Mean(_objects)),
            ["primitives"] = Math.Round(Mean(_prims)),
            ["nodes"] = Boot.CountNodes(flight.GetTree().Root),
            ["nodes3D"] = Boot.CountNodes3D(flight.GetTree().Root),
            ["nodesByRoot"] = flight.GetChildren().Select(c => $"{c.Name}: {Boot.CountNodes(c)}").ToArray(),
            ["nodes3DByRoot"] = flight.GetChildren().Select(c => $"{c.Name}: {Boot.CountNodes3D(c)}").Where(s => !s.EndsWith(": 0", StringComparison.Ordinal)).ToArray(),
            ["rootChildren3D"] = flight.GetTree().Root.GetChildren().Select(c => $"{c.Name}: {Boot.CountNodes3D(c)}").ToArray(),
            ["nodes3DByType"] = TallyByType(flight.GetTree().Root),
            ["nodes3DByPath"] = TallyByPath(flight.GetTree().Root),
            ["vesselNodes"] = stats.PrimaryVesselNodes,
            ["primaryVisible"] = stats.PrimaryVisible,
            ["otherEntries"] = stats.OtherVesselEntries,
            ["otherVisible"] = stats.OtherVesselsVisible,
            ["flags"] = stats.Flags,
            ["vessels"] = S.VesselCount,
            ["schedulers"] = stats.Terrain.Count(t => t.HasTerrain),
            ["visibleTerrains"] = stats.Terrain.Count(t => t.HasTerrain && t.TerrainVisible),
            ["chunksDrawn"] = stats.Terrain.Sum(t => t.Drawn),
            ["chunksCached"] = stats.Terrain.Sum(t => t.Cached),
            ["chunksPending"] = stats.Terrain.Sum(t => t.Pending),
            ["homeChunkLevels"] = flight.TourHomeTerrainLevels(),
            ["terrainView"] = flight.TourViewStats(),
            ["terrainByBody"] = stats.Terrain.Where(t => t.HasTerrain).Select(t => $"{t.Name}: {(t.TerrainVisible ? "on" : "off")} drawn {t.Drawn} cached {t.Cached} pending {t.Pending}").ToArray(),
            ["workingSetMB"] = Math.Round(process.WorkingSet64 / 1048576.0),
            ["managedMB"] = Math.Round(GC.GetTotalMemory(false) / 1048576.0),
            ["engineStaticMB"] = Math.Round(OS.GetStaticMemoryUsage() / 1048576.0),
            // Plan 501: what the renderer holds in video memory (the working set above is a process-wide number that moves by 100 MB between two identical runs).
            ["videoTextureMB"] = Math.Round(RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TextureMemUsed) / 1048576.0, 1),
            ["videoBufferMB"] = Math.Round(RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.BufferMemUsed) / 1048576.0, 1),
            ["videoTotalMB"] = Math.Round(RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.VideoMemUsed) / 1048576.0, 1),
        };
        // Plan 461: what the managed heap holds once the garbage is gone (the figure above counts uncollected arrays: a few of the install's 500 MB files were read and dropped on the way), and the
        // process's working set after it.
        foreach (var (key, value) in flight.TourTerrainBakeStats())
            row[key] = value;
        if (System.Environment.GetEnvironmentVariable("PERIAPSIS_TOUR_FACILITIES") == "1")
            row["facilities"] = flight.TourFacilityStats();
        // Plan 1509: what the building level-of-detail pass cost once (meshes converted, triangles at full detail and at the coarsest level, milliseconds).
        row["buildingLod"] = $"{MeshLod.Totals.Meshes} meshes, {MeshLod.Totals.BaseTriangles} -> {MeshLod.Totals.CoarsestTriangles} triangles, {MeshLod.Totals.Ms:F0} ms (enabled {MeshLod.Enabled})";
        row["managedLiveMB"] = Math.Round(GC.GetTotalMemory(true) / 1048576.0);
        row["workingSetAfterGcMB"] = Math.Round(Process.GetCurrentProcess().WorkingSet64 / 1048576.0);
        _table.Add(row);
        GD.Print($"[Periapsis.Godot] tour {label}: {row["frameMs"]} ms ({row["fps"]} fps), gpu {row["gpuMs"]} ms, calls {row["drawCalls"]}, nodes {row["nodes"]}, "
            + $"schedulers {row["schedulers"]} (visible {row["visibleTerrains"]}), chunks {row["chunksDrawn"]}/{row["chunksCached"]}, others {row["otherEntries"]}, memory {row["workingSetMB"]} MB, managed {row["managedMB"]} MB, live {row["managedLiveMB"]} MB, after collection {row["workingSetAfterGcMB"]} MB");
    }

    /// <summary>Plan 450: the Node3D count per node class, largest first (what survives a scene switch is found by comparing two rows).</summary>
    private static string[] TallyByType(Node root)
    {
        var counts = new Dictionary<string, int>();
        void Walk(Node n)
        {
            if (n is Node3D)
                counts[n.GetClass()] = counts.GetValueOrDefault(n.GetClass()) + 1;
            foreach (var c in n.GetChildren())
                Walk(c);
        }
        Walk(root);
        return counts.OrderByDescending(kv => kv.Value).Select(kv => $"{kv.Key}: {kv.Value}").ToArray();
    }

    /// <summary>Plan 450: the Node3D count per path of the first five levels (names with digits stripped), largest first.</summary>
    private static string[] TallyByPath(Node root)
    {
        var counts = new Dictionary<string, int>();
        void Walk(Node n, string path, int depth)
        {
            if (depth <= 5)
                path = path + "/" + System.Text.RegularExpressions.Regex.Replace(n.Name.ToString(), "[0-9@]+", "#");
            if (n is Node3D)
                counts[path] = counts.GetValueOrDefault(path) + 1;
            foreach (var c in n.GetChildren())
                Walk(c, path, depth + 1);
        }
        Walk(root, "", 0);
        return counts.OrderByDescending(kv => kv.Value).Take(40).Select(kv => $"{kv.Key}: {kv.Value}").ToArray();
    }

    /// <summary>The ground's sheen in the hub at a low sun, before (the old roughness) and after (matte): two pictures.</summary>
    private void AddShots()
    {
        DoThenWait(() => Flight.TourWarpToMorning(), 2);
        WaitUntil(() => Flight.HubSkipTargetUt is null, 60, "the morning");
        WaitSeconds(2.0);
        DoThenWait(() => Flight.TourSetMatte(false), 6);
        Do(() => _flow.SaveShot(Path.Combine(_outDir, "hub-sheen-before.png")));
        DoThenWait(() => Flight.TourSetMatte(true), 6);
        Do(() => _flow.SaveShot(Path.Combine(_outDir, "hub-sheen-after.png")));
    }

    /// <summary>
    /// Plan 1646: a dropped landing's outcome: landed or splashed, not crashed, the craft's height over the drawn terrain (the readout's own, |r| minus the
    /// terrain radius) against its clearance below the centre, and the terrain height the sampler gives there. A picture of each.
    /// </summary>
    private void RecordLanding(int slot)
    {
        var bodies = TourBodies();
        if (slot >= bodies.Count)
            return;
        var id = bodies[slot];
        var body = S.World.Bodies.First(b => b.Id == id);
        if (S.BuildFlightHudSnapshot() is not { } hud)
        {
            _failures.Add($"no flight readout after the dropped landing on {body.Name}");
            return;
        }
        double? terrain = null;
        // The readout's latitude and longitude are not the elevation map's: through the body-fixed direction (as the debug placement does).
        var (mapLat, mapLon, _) = Periapsis.Sim.Frames.BodyFixedFrame.ToElevationSpherical(
            Periapsis.Sim.Frames.BodyFixedFrame.ToCartesian(hud.LatitudeDegrees * System.Math.PI / 180.0, hud.LongitudeDegrees * System.Math.PI / 180.0, 1.0));
        if (S.ElevationSampler is { } sampler && sampler.TryGetElevationMetres(id, mapLat, mapLon, out var h))
            terrain = h;
        var row = new Dictionary<string, object?>
        {
            ["body"] = body.Name,
            ["displayName"] = body.DisplayName,
            ["dropMetres"] = _dropMetres,
            ["landed"] = S.IsLanded,
            ["crashed"] = S.IsCrashed,
            ["splashed"] = S.IsSplashed,
            ["situation"] = hud.Situation.ToString(),
            ["aboveTerrainMetres"] = hud.AboveTerrainMetres,
            ["radarAltitudeMetres"] = hud.RadarAltitudeMetres,
            ["seaLevelAltitudeMetres"] = hud.SeaLevelAltitudeMetres,
            ["sampledTerrainMetres"] = terrain,
            ["surfaceSpeed"] = hud.SurfaceSpeedMetresPerSecond,
            ["latitude"] = hud.LatitudeDegrees,
            ["longitude"] = hud.LongitudeDegrees,
            ["oceanBody"] = Periapsis.Data.Geometry.TerrainDisplayRule.IsOceanBody(id),
        };
        _landings.Add(row);
        _report["landings"] = _landings;
        if (S.IsCrashed)
            _failures.Add($"the dropped landing on {body.Name} crashed");
        else if (!S.IsLanded && !S.IsSplashed)
            _failures.Add($"the dropped landing on {body.Name} did not touch down (above terrain {hud.AboveTerrainMetres:F1} m)");
        _flow.SaveShot(Path.Combine(_outDir, $"landing-{body.Name}.png"));
    }

    private List<int> TourBodies()
    {
        if (_bodyNames is { } names)
            return names.SelectMany(n => S.World.Bodies.Where(b => b.Name == n || b.DisplayName == n).Take(1)).Select(b => b.Id).Take(_bodyCount).ToList();
        var home = S.PadBodyId;
        return S.DebugBodies()
            .Where(b => b.Id != home && b.Id != 1 && b.EquatorialRadius is > 0 && (S.ElevationSampler?.HasTerrain(b.Id) ?? BodyElevationSampler.BodyMapNames.ContainsKey(b.Id)))
            .Select(b => b.Id)
            .Take(_bodyCount)
            .ToList();
    }

    // ---- the script --------------------------------------------------------------------------------------------------------------

    private void BuildSteps()
    {
        _steps.Add(() =>
        {
            if (_menu is null || _frames < 6)
                return false;
            if (_loadSlug is not null)
                _menu.Load(_loadSlug, "persistent");
            else
                _menu.CreateGame(GameName);
            return true;
        });
        if (_loadSlug is not null)
        {
            // A saved game (a copy of the player's, in the -saves folder): the hub is measured as it opens; a save with a craft in it opens in flight, so the flight menu's Space Centre is used.
            WaitUntil(() => _flow.Flight is { Site.Done: true } || _flow.Flight is { HubActive: true }, 600, "the saved game");
            WaitSeconds(12.0);
            DoThenWait(() => { if (Flight is { HubActive: false }) PressKey(Key.Escape); }, 3);
            DoThenWait(() => { if (Flight is { HubActive: false }) Press(Flight.OpenPauseMenuWindow?.SpaceCentreButton); }, 6);
        }
        WaitUntil(() => _flow.Flight is { HubActive: true, Site.Done: true, TerrainSettled: true }, 420, "the hub");
        Do(() =>
        {
            // Frame times are read without the display's vertical sync (a 16.7 ms cap hides everything under it) and the renderer times the frame.
            DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled);
            if (_size is { } size)
                DisplayApplier.ApplyWindowSize(size.Width, size.Height);
            if (_quality is { } preset)
                Flight.TourSetQuality(preset);
            if (_shadowDistance is { } shadowMetres)
                Flight.Settings?.SetShadowDistance(shadowMetres);
            RenderingServer.ViewportSetMeasureRenderTime(Flight.GetViewport().GetViewportRid(), true);
            _report["window"] = $"{(int)Flight.GetViewport().GetVisibleRect().Size.X}x{(int)Flight.GetViewport().GetVisibleRect().Size.Y}";
        });
        // Plan 501: the terrain's ground bake runs in the background after the chunks are built (and again after a preset change); a measurement waits for it so it reads the settled hub.
        WaitUntil(() => Flight.TourTerrainBakeIdle(), 240, "the terrain ground bake");
        WaitSeconds(2.0);
        Sample(_loadSlug is null ? "1 fresh hub" : "1 hub of the saved game");
        Do(() => _flow.SaveShot(Path.Combine(_outDir, "hub-view.png"))); // plan 466: the before and after picture of the hub view
        if (System.Environment.GetEnvironmentVariable("PERIAPSIS_TOUR_BAKE_DIFF") == "1")
            BakeDiff("hub");
        // Plan 1537: pictures taken by two builds are compared afterwards: PERIAPSIS_TOUR_COMPARE="a.png|b.png;c.png|d.png" writes each pair's difference (noise floor and change) into the report.
        if (System.Environment.GetEnvironmentVariable("PERIAPSIS_TOUR_COMPARE") is { Length: > 0 } pairs)
        {
            Do(() =>
            {
                var index = 0;
                foreach (var pair in pairs.Split(';', StringSplitOptions.RemoveEmptyEntries))
                {
                    var files = pair.Split('|');
                    if (files.Length == 2)
                        _report[$"compare.{index++}.{Path.GetFileName(Path.GetDirectoryName(files[0]))}-{Path.GetFileName(Path.GetDirectoryName(files[1]))}"] = ImageCompare.Compare(files[0], files[1]);
                }
            });
        }
        if (_loadSlug is not null)
        {
            if (_probes)
                Probes("1p saved hub ");
            if (_bodyProbes)
                BodyProbes();
            if (_abProbes)
                AbProbes();
            return;
        }
        if (_shots)
            AddShots();
        if (_probes)
            Probes("1p fresh hub ");
        if (_abOnly is not null)
        {
            AbProbes();
            return;
        }
        if (System.Environment.GetEnvironmentVariable("PERIAPSIS_TOUR_FSR2_STALL") == "1")
        {
            Fsr2StallMatrix("hub");
            DoThenWait(() => Flight.LaunchCraft(new CraftListEntry(PadCraft, Path.Combine(_flow.InstallRoot, "Ships", "VAB", PadCraft + ".craft"), CraftSource.Install, CraftFacility.Vab, DateTime.UtcNow), SpawnSite.Pad), 2);
            WaitUntil(() => Flight is { HubActive: false } && S.VesselCount == 1, 90, "the launch");
            WaitSeconds(3.0);
            Fsr2StallMatrix("flight");
            return;
        }
        if (System.Environment.GetEnvironmentVariable("PERIAPSIS_TOUR_UPSCALE") == "1")
        {
            UpscaleMatrix("hub");
            DoThenWait(() => Flight.LaunchCraft(new CraftListEntry(PadCraft, Path.Combine(_flow.InstallRoot, "Ships", "VAB", PadCraft + ".craft"), CraftSource.Install, CraftFacility.Vab, DateTime.UtcNow), SpawnSite.Pad), 2);
            WaitUntil(() => Flight is { HubActive: false } && S.VesselCount == 1, 90, "the launch");
            WaitSeconds(3.0);
            UpscaleMatrix("flight");
            return;
        }

        DoThenWait(() => Flight.LaunchCraft(new CraftListEntry(PadCraft, Path.Combine(_flow.InstallRoot, "Ships", "VAB", PadCraft + ".craft"), CraftSource.Install, CraftFacility.Vab, DateTime.UtcNow), SpawnSite.Pad), 2);
        WaitUntil(() => Flight is { HubActive: false } && S.VesselCount == 1, 90, "the launch");
        WaitSeconds(3.0);
        Sample("2 flight on the pad");

        for (var i = 0; i < _bodyCount; i++)
        {
            var slot = i;
            DoThenWait(() =>
            {
                var bodies = TourBodies();
                if (slot >= bodies.Count)
                    return;
                var id = bodies[slot];
                var name = S.World.Bodies.First(b => b.Id == id).Name ?? id.ToString();
                var ok = S.DebugLandOnSurface(id, 10 + 7 * slot, 20 + 30 * slot, out var message, _dropMetres);
                if (!ok)
                    _failures.Add($"landing on {name} refused: {message}");
                // As the debug window's placement does (Boot.AfterDebugPlacement).
                Flight.AfterDebugPlacementForHarness();
            }, 12);
            if (_dropMetres > 0)
            {
                // A small moon's fall is slow (a 40 m drop on a 26 km moon takes about a minute): wait for the touchdown, then let the craft settle.
                WaitUntil(() => S.IsLanded || S.IsSplashed || S.IsCrashed, 240, "the dropped landing's touchdown");
                WaitSeconds(5.0);
                Do(() => RecordLanding(slot));
            }
            else
            {
                WaitSeconds(7.0);
            }
            Sample("3." + (i + 1) + " landed, flight");
        }

        DoThenWait(() => PressKey(Key.Escape), 3);
        DoThenWait(() => Press(Flight.OpenPauseMenuWindow?.SpaceCentreButton), 6);
        WaitUntil(() => Flight is { HubActive: true }, 30, "the hub with the craft kept");
        WaitSeconds(3.0);
        Sample("4 hub, craft kept");

        DoThenWait(() => Flight.EnterTrackingStation(), 5);
        WaitUntil(() => _flow.Flight is { TrackingActive: true, Tracking.View.Visible: true }, 30, "the station");
        WaitSeconds(2.0);
        Sample("5 tracking station");
        DoThenWait(() =>
        {
            var key = Flight.Tracking!.KeyOf(0);
            if (key is null || !Flight.Tracking.View.RowButtons.TryGetValue(key, out var row))
            {
                _failures.Add("no row for the craft in the station");
                return;
            }
            Press(row);
        }, 5);
        DoThenWait(() => Press(Flight.Tracking!.View.TerminateButton), 4);
        DoThenWait(() => Press(Flight.Tracking!.OpenConfirm?.ConfirmButton), 5);
        Do(() =>
        {
            if (S.VesselCount != 0)
                _failures.Add($"the craft was not terminated ({S.VesselCount} vessels left)");
        });
        DoThenWait(() => Press(Flight.Tracking!.View.BackButton), 3);
        WaitUntil(() => Flight is { HubActive: true, TrackingActive: false }, 30, "the hub after the station");
        WaitSeconds(4.0);
        Sample("6 hub after the tour");
        if (_probes)
            Probes("6p tour hub ");
    }

    private void Finish()
    {
        if (_done)
            return;
        _done = true;
        if (_table.Count >= 2)
        {
            var fresh = _table[0];
            var after = _table.LastOrDefault(r => r["step"]?.ToString()?.StartsWith("6 ", StringComparison.Ordinal) == true) ?? _table[^1];
            double F(Dictionary<string, object?> r, string k) => Convert.ToDouble(r[k], CultureInfo.InvariantCulture);
            var frameRatio = F(after, "frameMsMedian") / Math.Max(0.001, F(fresh, "frameMsMedian"));
            var nodeRatio = F(after, "nodes3D") / Math.Max(1.0, F(fresh, "nodes3D"));
            _report["afterOverFreshNodesAll"] = Math.Round(F(after, "nodes") / Math.Max(1.0, F(fresh, "nodes")), 3);
            _report["afterOverFreshFrame"] = Math.Round(frameRatio, 3);
            _report["afterOverFreshNodes"] = Math.Round(nodeRatio, 3);
            if (after["step"]?.ToString()?.StartsWith("6 ", StringComparison.Ordinal) == true)
            {
                if (frameRatio > 1.10)
                    _failures.Add($"the hub after the tour takes {frameRatio:P0} of the fresh hub's median frame time (held to 110 %)");
                if (nodeRatio > 1.10)
                    _failures.Add($"the hub after the tour holds {nodeRatio:P0} of the fresh hub's scene nodes (held to 110 %)");
            }
        }
        var ab = _table.Where(r => r["step"]?.ToString()?.StartsWith("ab|", StringComparison.Ordinal) == true).Select(r => (Parts: r["step"]!.ToString()!.Split('|'), Row: r)).ToList();
        if (ab.Count > 0)
        {
            var summary = new List<object?>();
            foreach (var feature in ab.Select(x => x.Parts[1]).Distinct())
            {
                var rows = ab.Where(x => x.Parts[1] == feature).ToList();
                var ratiosGpu = new List<double>();
                var ratiosWall = new List<double>();
                var baseGpu = new List<double>();
                var offGpu = new List<double>();
                for (var rep = 0; rep < AbReps; rep++)
                {
                    var b = rows.FirstOrDefault(x => x.Parts[2] == rep.ToString(CultureInfo.InvariantCulture) && x.Parts[3] == "base").Row;
                    var o = rows.FirstOrDefault(x => x.Parts[2] == rep.ToString(CultureInfo.InvariantCulture) && x.Parts[3] == "off").Row;
                    if (b is null || o is null)
                        continue;
                    baseGpu.Add(Convert.ToDouble(b["gpuMs"], CultureInfo.InvariantCulture));
                    offGpu.Add(Convert.ToDouble(o["gpuMs"], CultureInfo.InvariantCulture));
                    ratiosGpu.Add(Convert.ToDouble(o["gpuMs"], CultureInfo.InvariantCulture) / Math.Max(0.001, Convert.ToDouble(b["gpuMs"], CultureInfo.InvariantCulture)));
                    ratiosWall.Add(Convert.ToDouble(o["frameMsMedian"], CultureInfo.InvariantCulture) / Math.Max(0.001, Convert.ToDouble(b["frameMsMedian"], CultureInfo.InvariantCulture)));
                }
                summary.Add(new Dictionary<string, object?>
                {
                    ["feature"] = feature, ["gpuRatioMean"] = Math.Round(ratiosGpu.DefaultIfEmpty(0).Average(), 3), ["gpuRatioMin"] = Math.Round(ratiosGpu.DefaultIfEmpty(0).Min(), 3),
                    ["gpuRatioMax"] = Math.Round(ratiosGpu.DefaultIfEmpty(0).Max(), 3), ["frameRatioMean"] = Math.Round(ratiosWall.DefaultIfEmpty(0).Average(), 3),
                    // Plan 501: the median of the pair ratios and the ratio of the sums resist the pairs a foreign process on the GPU spoiled; the means are the GPU ms of the two sides.
                    ["gpuRatioMedian"] = Math.Round(Percentile(ratiosGpu, 0.5), 3), ["gpuRatioOfSums"] = Math.Round(offGpu.Sum() / Math.Max(0.001, baseGpu.Sum()), 3),
                    ["gpuMsBaseMean"] = Math.Round(baseGpu.DefaultIfEmpty(0).Average(), 2), ["gpuMsOffMean"] = Math.Round(offGpu.DefaultIfEmpty(0).Average(), 2), ["pairs"] = ratiosGpu.Count,
                });
            }
            _report["abSummary"] = summary;
        }
        // Plan 471: the upscaler matrix, mean GPU and wall time per phase and configuration, and each one over native in the same run.
        var up = _table.Where(r => r["step"]?.ToString()?.StartsWith("up|", StringComparison.Ordinal) == true).Select(r => (Parts: r["step"]!.ToString()!.Split('|'), Row: r)).ToList();
        if (up.Count > 0)
        {
            var summary = new List<object?>();
            foreach (var phase in up.Select(x => x.Parts[1]).Distinct())
            {
                var native = up.Where(x => x.Parts[1] == phase && x.Parts[2] == "native").Select(x => Convert.ToDouble(x.Row["gpuMs"], CultureInfo.InvariantCulture)).DefaultIfEmpty(0).Average();
                foreach (var name in up.Where(x => x.Parts[1] == phase).Select(x => x.Parts[2]).Distinct())
                {
                    var rows = up.Where(x => x.Parts[1] == phase && x.Parts[2] == name).Select(x => x.Row).ToList();
                    var gpu = rows.Select(r => Convert.ToDouble(r["gpuMs"], CultureInfo.InvariantCulture)).Average();
                    summary.Add(new Dictionary<string, object?>
                    {
                        ["phase"] = phase, ["config"] = name, ["gpuMs"] = Math.Round(gpu, 2), ["gpuOverNative"] = Math.Round(gpu / Math.Max(0.001, native), 3),
                        ["frameMsMedian"] = Math.Round(rows.Select(r => Convert.ToDouble(r["frameMsMedian"], CultureInfo.InvariantCulture)).Average(), 2), ["rounds"] = rows.Count,
                    });
                }
            }
            _report["upscaleSummary"] = summary;
        }
        _report["table"] = _table;
        _report["failures"] = _failures.ToArray();
        _report["passed"] = _failures.Count == 0;
        File.WriteAllText(Path.Combine(_outDir, "harness-tour.json"), HarnessJson.Serialize(_report, new JsonSerializerOptions { WriteIndented = true }));
        GD.Print($"[Periapsis.Godot] tour scenario {(_failures.Count == 0 ? "passed" : "FAILED: " + string.Join("; ", _failures))}: {_outDir}");
        _flow.GetTree().Quit(_failures.Count == 0 ? 0 : 1);
    }
}
