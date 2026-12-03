// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Periapsis.Data.Parts;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead;

/// <summary>
/// The <c>glow</c> scenario (plan 295): do the engines glow with the throttle? Kerbal X on the pad (<c>-craft</c>): throttle 0 for the first second (nothing
/// glows), then staged at 1 s with full throttle until 21 s, half throttle until 41 s, and cut off until 61 s.
/// <para>
/// Three readings against the shared <see cref="PartGlow"/> rule, each worked out in this class on its own: (1) every frame, the position of every glow channel
/// against a reference integrated here from the same inputs, and the emission each driven material holds against the clip's colour at that position; (2) at the
/// end of each phase, the position of the engines that held one target for at least ten seconds against the closed form
/// <c>target + (start - target) e^(-responseSpeed 60 t)</c>; (3) at rest, every drawn surface of the whole craft: no emission above zero.
/// </para>
/// </summary>
public sealed class GlowCheck
{
    public const string Scenario = "glow";
    public const double StageAtSeconds = 1.0;
    public const double FullUntil = 21.0;
    public const double HalfUntil = 41.0;
    /// <summary>The scenario's length: 61 s, or PERIAPSIS_GLOW_SECONDS (plan 690: a shorter run to take the two pictures).</summary>
    public static readonly double ScenarioSeconds =
        double.TryParse(System.Environment.GetEnvironmentVariable("PERIAPSIS_GLOW_SECONDS"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var seconds) && seconds > 5 ? seconds : 61.0;

    private const int MotionKeyBase = 1000;
    private const double PositionTolerance = 1e-6;
    private const double EmissionTolerance = 1e-5;
    private const double ClosedFormMinSeconds = 10.0;

    public static bool IsScenario(string? scenario) => string.Equals(scenario, Scenario, StringComparison.OrdinalIgnoreCase);

    private static readonly (string Name, double At)[] Reads = { ("rest", 0.9), ("warm", StageAtSeconds + 4.0), ("full", FullUntil - 0.05), ("half", HalfUntil - 0.05), ("cutoff", ScenarioSeconds - 0.05) };

    /// <summary>Plan 690: the cool-down shot is taken this long after the last engine stopped burning (cut off or out of fuel), whenever that is.</summary>
    private const double CoolShotAfterSeconds = 4.0;
    private double _lastRunningAt = -1, _noneRunningSince = -1;

    private readonly DemoFreePlaySession _session;
    private readonly VesselNodes _vessel;
    private readonly OrbitCamera? _camera;
    private readonly Action<string> _saveShot;
    private readonly string _outDir;
    private bool _stageRequested;

    private sealed class Track
    {
        public string Part = "";
        public int Channel;
        public string Clip = "";
        public GlowDriverKind Kind;
        public double Speed;
        public double Reference;
        public double SegmentStart, SegmentTarget = double.NaN;
        public int SegmentFrames;
        public bool Running;
        public double Target;
        public double MaxPositionError;
        public double MaxEmissionError;
    }

    private readonly Dictionary<(string Id, int Channel), Track> _tracks = new();
    private readonly Dictionary<string, object> _reads = new();
    private readonly List<object> _trace = new();
    private readonly HashSet<string> _taken = new();
    private double _lastTrace = -10;
    private int _restSurfacesGlowing = -1, _restSlots, _restGlowParts;
    private double _restMaxEmission;
    private int _framesChecked;

    /// <summary>True when a measurement failed (the exit code is then 1).</summary>
    public bool Failed { get; private set; }

    public GlowCheck(DemoFreePlaySession session, VesselNodes vessel, OrbitCamera? camera, Action<string> saveShot, string outDir)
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
        var throttle = t < StageAtSeconds ? 0.0 : t < FullUntil ? 1.0 : t < HalfUntil ? 0.5 : 0.0;
        var held = _session.CurrentControls;
        _session.SetControls(new FlightControls(throttle, held.Attitude, 0.0, 0.0, 0.0, StageRequested: stageNow));
    }

    // Plan 1447: the look-at constraints (ModuleAdvancedLookAtConstraint) of the craft: the largest angle between each rotator's own +Z axis and the direction to its target, and, with
    // PERIAPSIS_LOOK_WIGGLE=1, how far the rotators turned when the targets were moved sideways at 3 s (they must follow).
    private int _lookPairs;
    private double _lookMaxErrorDeg, _lookTurnedDeg = -1, _lookRestTurnDeg;
    private readonly Dictionary<Node3D, Basis> _lookBefore = new();
    private static readonly bool LookWiggle = System.Environment.GetEnvironmentVariable("PERIAPSIS_LOOK_WIGGLE") == "1";

    private static IEnumerable<PartLookNodes> LooksUnder(Node node)
    {
        foreach (var child in node.GetChildren())
        {
            if (child is PartLookNodes look)
                yield return look;
            foreach (var inner in LooksUnder(child))
                yield return inner;
        }
    }

    private void SampleLooks(double t)
    {
        var looks = LooksUnder(_vessel.Root).ToList();
        if (looks.Count == 0)
            return;
        _lookPairs = looks.Sum(l => l.Count);
        if (t < 2.5)
            _lookRestTurnDeg = Math.Max(_lookRestTurnDeg, looks.Max(l => l.MaxTurnFromAuthoredDegrees));
        if (LookWiggle && t >= 2.9 && t < 3.0 && _lookBefore.Count == 0)
        {
            foreach (var look in looks)
                foreach (var (rotator, target) in look.Pairs)
                    _lookBefore[rotator] = rotator.GlobalBasis;
        }
        if (LookWiggle && t >= 3.0)
        {
            foreach (var look in looks)
                foreach (var (_, target) in look.Pairs)
                    target.Position += new Vector3(0.4f * (float)Math.Sin(t), 0f, 0f) * 0.02f;
        }
        var f = GodotFrames.ModelBasis;
        foreach (var look in looks)
            foreach (var (rotator, target) in look.Pairs)
            {
                var axis = (rotator.GlobalBasis * (f * new Vector3(0, 0, 1))).Normalized();
                var wanted = (target.GlobalPosition - rotator.GlobalPosition).Normalized();
                var err = Mathf.RadToDeg(axis.AngleTo(wanted));
                _lookMaxErrorDeg = Math.Max(_lookMaxErrorDeg, err);
                if (_lookBefore.TryGetValue(rotator, out var before) && t >= 3.5)
                    _lookTurnedDeg = Math.Max(_lookTurnedDeg, Mathf.RadToDeg((before.Inverse() * rotator.GlobalBasis).GetRotationQuaternion().GetAngle()));
            }
    }

    // Plan 1464: the rotors (WBIPropSpinner) of the craft: how many were built, whether any turned before the stage (it must not), the largest turn of any rotor and the most blurred discs shown at once.
    private int _spinRotors, _spinBlurredMax;
    private bool _spinMovedAtRest;
    private double _spinTurned;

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

    private void SampleSpins(double t)
    {
        var spins = SpinsUnder(_vessel.Root).ToList();
        if (spins.Count == 0)
            return;
        _spinRotors = spins.Sum(s => s.Count);
        var angles = spins.SelectMany(s => s.Angles).ToArray();
        if (t < StageAtSeconds)
            _spinMovedAtRest |= angles.Any(a => Math.Abs(a) > 1e-9);
        else
            _spinTurned = Math.Max(_spinTurned, angles.Length == 0 ? 0.0 : angles.Max(a => Math.Abs(a)));
        _spinBlurredMax = Math.Max(_spinBlurredMax, spins.Sum(s => s.BlurredCount));
    }

    // Plan 1633: the particles a mod's own code recorded (SmokeScreen from its DLL, ModParticleNodes) drawn under the craft's part holders: the most at once.
    private int _modParticlesMax, _modCloudsMax;

    private void SampleModParticles()
    {
        var clouds = _vessel.Root.FindChildren("ModParticles*", "MultiMeshInstance3D", true, false).OfType<MultiMeshInstance3D>().ToList();
        _modCloudsMax = Math.Max(_modCloudsMax, clouds.Count);
        _modParticlesMax = Math.Max(_modParticlesMax, clouds.Sum(c => c.Multimesh?.VisibleInstanceCount ?? 0));
    }

    public void Sample(double t, RenderFrameSnapshot frame)
    {
        if (frame.Vessels.Count == 0 || frame.Vessels[0].Parts is not { } parts)
            return;
        SampleLooks(t);
        SampleSpins(t);
        SampleModParticles();
        var dt = Harness.FixedStepSeconds;
        var throttle = _session.CurrentControls.Throttle;
        var heat = _vessel.HeatRatios?.Invoke();
        var glowParts = new List<int>();
        var live = new HashSet<(string, int)>();
        for (var i = 0; i < parts.Count && i < _vessel.Glows.Count; i++)
        {
            if (_vessel.Glows[i] is not { } nodes || parts[i].PartInstanceId is not { } id)
                continue;
            glowParts.Add(i);
            var solid = _vessel.Plumes.Count > i && _vessel.Plumes[i]?.Style == PlumeStyle.Solid;
            var running = parts[i].EngineRunning;
            var thrust = running ? (solid ? 1.0 : throttle) : 0.0;
            var ratio = heat is not null && heat.TryGetValue(id, out var r) ? r : 0.0;
            for (var c = 0; c < nodes.Glow.Channels.Count; c++)
            {
                var channel = nodes.Glow.Channels[c];
                live.Add((id, c));
                if (!_tracks.TryGetValue((id, c), out var track))
                {
                    track = new Track { Part = parts[i].PartName, Channel = c, Clip = channel.Spec.ClipName, Kind = channel.Spec.Kind, Speed = channel.Spec.ResponseSpeed };
                    _tracks[(id, c)] = track;
                }
                // The reference: its own target and lag, not the rule's functions.
                double target;
                switch (channel.Spec.Kind)
                {
                    case GlowDriverKind.EngineThrottle: target = running ? Math.Clamp(thrust, 0.0, 1.0) : 0.0; break;
                    case GlowDriverKind.EngineState: target = running ? 1.0 : 0.0; break;
                    default: target = Math.Clamp((ratio - GlowDesign.HeatGlowStartRatio) / (1.0 - GlowDesign.HeatGlowStartRatio), 0.0, 1.0); break;
                }
                if (channel.Spec.Kind == GlowDriverKind.Heat)
                    track.Reference = target;
                else
                    track.Reference += (target - track.Reference) * (1.0 - Math.Exp(-GlowDesign.EffectiveSpeed(track.Speed, target > track.Reference) * 60.0 * dt));
                if (Math.Abs(target - track.SegmentTarget) > 1e-9 || double.IsNaN(track.SegmentTarget))
                {
                    track.SegmentTarget = target;
                    track.SegmentStart = channel.Position;
                    track.SegmentFrames = 0;
                }
                track.SegmentFrames++;
                track.Running = running;
                track.Target = target;
                track.MaxPositionError = Math.Max(track.MaxPositionError, Math.Abs(channel.Position - track.Reference));
            }
            // Plan 501: the throttle clips that move the nozzle and the exhaust light, each against a reference lag integrated here (mode aware).
            for (var m = 0; m < nodes.Glow.Motions.Count; m++)
            {
                var motion = nodes.Glow.Motions[m];
                if (motion.Spins || motion.Spec.Kind == GlowDriverKind.EngineMode)
                    continue;
                live.Add((id, MotionKeyBase + m));
                if (!_tracks.TryGetValue((id, MotionKeyBase + m), out var mtrack))
                {
                    mtrack = new Track { Part = parts[i].PartName, Channel = MotionKeyBase + m, Clip = motion.Spec.ClipName, Kind = motion.Spec.Kind, Speed = motion.Spec.ResponseSpeed };
                    _tracks[(id, MotionKeyBase + m)] = mtrack;
                }
                if (motion.Spec.Kind == GlowDriverKind.ModuleState)
                {
                    // Plan 1403: the clip position is the sim's module state (no lag of its own).
                    mtrack.Reference = Math.Clamp(parts[i].ModuleState, 0.0, 1.0);
                    mtrack.Target = mtrack.Reference;
                    mtrack.Running = running;
                    mtrack.MaxPositionError = Math.Max(mtrack.MaxPositionError, Math.Abs(motion.Position - mtrack.Reference));
                    continue;
                }
                var active = running && (motion.EngineMode < 0 || (motion.EngineMode == 1) == parts[i].EngineSecondaryMode);
                var mtarget = motion.Spec.Kind == GlowDriverKind.EngineThrottle ? (active ? Math.Clamp(thrust, 0.0, 1.0) : 0.0) : (active ? 1.0 : 0.0);
                mtrack.Reference += (mtarget - mtrack.Reference) * (1.0 - Math.Exp(-mtrack.Speed * 60.0 * dt));
                mtrack.Running = active;
                mtrack.Target = mtarget;
                mtrack.MaxPositionError = Math.Max(mtrack.MaxPositionError, Math.Abs(motion.Position - mtrack.Reference));
            }
            // The emission each driven material holds against the clip's colour at the position.
            foreach (var slot in nodes.Slots)
            {
                float er = 0, eg = 0, eb = 0;
                foreach (var (channel, target) in slot.Sources)
                {
                    var col = channel.ColorAt(target, channel.Position);
                    er += col.R; eg += col.G; eb += col.B;
                }
                var held = slot.BaseColor ? slot.MaterialCopy.AlbedoColor : slot.MaterialCopy.Emission;
                var error = Math.Max(Math.Abs(held.R - Math.Min(er, 1f)), Math.Max(Math.Abs(held.G - Math.Min(eg, 1f)), Math.Abs(held.B - Math.Min(eb, 1f))));
                foreach (var (channel, _) in slot.Sources)
                {
                    var id2 = id;
                    var idx = nodes.Glow.Channels.ToList().IndexOf(channel);
                    if (idx >= 0 && _tracks.TryGetValue((id2, idx), out var tr))
                        tr.MaxEmissionError = Math.Max(tr.MaxEmissionError, error);
                }
            }
        }
        _framesChecked++;

        if (_camera is not null)
            PlaceCamera(glowParts);
        if (t - _lastTrace >= 2.0 - 1e-9 && glowParts.Count > 0)
        {
            _lastTrace = t;
            // The first engine that burns now (the stack's upper stage waits), else the first with a glow.
            var first = glowParts.FirstOrDefault(i => parts[i].EngineRunning, glowParts[0]);
            var nodes = _vessel.Glows[first]!;
            _trace.Add(new { t = Math.Round(t, 2), throttle, part = parts[first].PartName, running = parts[first].EngineRunning, position = nodes.Glow.Channels.Select(ch => Math.Round(ch.Position, 5)).ToArray() });
        }
        if (parts.Any(p => p.EngineRunning))
        {
            _lastRunningAt = t;
            _noneRunningSince = -1;
        }
        else if (_lastRunningAt >= 0 && _noneRunningSince < 0)
            _noneRunningSince = t;
        if (_noneRunningSince >= 0 && t >= _noneRunningSince + CoolShotAfterSeconds && _taken.Add("cool4"))
        {
            _reads["cool4"] = Read("cool4", parts, frame, throttle, glowParts);
            _saveShot(System.IO.Path.Combine(_outDir, "glow-cool4.png"));
        }
        foreach (var (name, at) in Reads)
        {
            if (t >= at - 1e-9 && _taken.Add(name))
            {
                _reads[name] = Read(name, parts, frame, throttle, glowParts);
                _saveShot(System.IO.Path.Combine(_outDir, $"glow-{name}.png"));
            }
        }
    }

    /// <summary>A close shot of the engines from the side and slightly below, fresh each frame (the craft climbs).</summary>
    private void PlaceCamera(List<int> glowParts)
    {
        var up = (_vessel.RadialUpProvider?.Invoke() ?? Vector3.Up).Normalized();
        if (up.LengthSquared() < 0.5 || glowParts.Count == 0)
            return;
        // The engines of the stack that is lowest: the aim point is the lowest glowing part's mount, a little below it.
        var lowest = glowParts.OrderBy(i => _vessel.PartNodes[i].GlobalPosition.Dot(up)).First();
        var target = _vessel.PartNodes[lowest].GlobalPosition - up * 1.2f;
        var side = up.Cross(_vessel.Root.GlobalBasis * GodotFrames.Direction(Periapsis.Sim.Math.Vec3.UnitX)).Normalized();
        if (side.LengthSquared() < 0.5)
            side = up.Cross(Vector3.Right).Normalized();
        var back = side.Cross(up).Normalized();
        // PERIAPSIS_GLOW_CAM_DIST: how far to the side the camera stands (default 11 m; plan 690 uses a close one for a single engine).
        var distance = float.TryParse(System.Environment.GetEnvironmentVariable("PERIAPSIS_GLOW_CAM_DIST"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var d) && d > 0 ? d : 11.0f;
        _camera!.SetFreeView(target + side * distance + back * (distance * 0.36f) + up * (distance * 0.09f), target, up);
    }

    private object Read(string phase, IReadOnlyList<RenderPartSnapshot> parts, RenderFrameSnapshot frame, double throttle, List<int> glowParts)
    {
        // All drawn surfaces of the craft (as plan 284's heat reading): emission on and above black.
        int emissiveSurfaces = 0, glowingSurfaces = 0;
        double maxAll = 0;
        void Visit(Node node)
        {
            if (node is MeshInstance3D { Mesh: { } mesh } instance)
            {
                for (var s = 0; s < mesh.GetSurfaceCount(); s++)
                {
                    if ((instance.GetSurfaceOverrideMaterial(s) ?? mesh.SurfaceGetMaterial(s)) is StandardMaterial3D { EmissionEnabled: true } material)
                    {
                        emissiveSurfaces++;
                        var level = Math.Max(material.Emission.R, Math.Max(material.Emission.G, material.Emission.B));
                        if (level > 0f)
                            glowingSurfaces++;
                        maxAll = Math.Max(maxAll, level);
                    }
                }
            }
            foreach (var child in node.GetChildren())
                Visit(child);
        }
        Visit(_vessel.Root);

        var rows = new List<object>();
        double maxSlot = 0;
        foreach (var i in glowParts)
        {
            var nodes = _vessel.Glows[i]!;
            var id = parts[i].PartInstanceId!;
            for (var c = 0; c < nodes.Glow.Channels.Count; c++)
            {
                var channel = nodes.Glow.Channels[c];
                var track = _tracks[(id, c)];
                // Closed form for a part that held its target for a while: target + (start - target) e^(-k n dt).
                double? closed = null;
                if (channel.Spec.Kind != GlowDriverKind.Heat && (track.SegmentFrames - 1) * Harness.FixedStepSeconds >= ClosedFormMinSeconds)
                    closed = track.SegmentTarget + (track.SegmentStart - track.SegmentTarget) * Math.Exp(-GlowDesign.EffectiveSpeed(track.Speed, track.SegmentTarget > track.SegmentStart) * 60.0 * (track.SegmentFrames - 1) * Harness.FixedStepSeconds);
                var slotColors = nodes.Slots.Where(sl => sl.Sources.Any(src => ReferenceEquals(src.Channel, channel))).Select(sl => sl.BaseColor ? sl.MaterialCopy.AlbedoColor : sl.MaterialCopy.Emission).ToList();
                var brightest = slotColors.Count == 0 ? new Color(0, 0, 0) : slotColors.OrderByDescending(col => col.R + col.G + col.B).First();
                maxSlot = Math.Max(maxSlot, Math.Max(brightest.R, Math.Max(brightest.G, brightest.B)));
                var colourAtPosition = nodes.Glow.Channels[c].Targets.Select(tg => nodes.Glow.Channels[c].ColorAt(tg, channel.Position)).OrderByDescending(col => col.R + col.G + col.B).First();
                rows.Add(new
                {
                    part = parts[i].PartName,
                    clip = track.Clip,
                    kind = track.Kind.ToString(),
                    responseSpeed = track.Speed,
                    running = track.Running,
                    target = Math.Round(track.Target, 4),
                    position = Math.Round(channel.Position, 6),
                    referencePosition = Math.Round(track.Reference, 6),
                    closedFormPosition = closed is null ? (double?)null : Math.Round(closed.Value, 6),
                    closedFormError = closed is null ? (double?)null : Math.Round(Math.Abs(closed.Value - channel.Position), 9),
                    brightestMaterialEmission = new[] { Math.Round(brightest.R, 4), Math.Round(brightest.G, 4), Math.Round(brightest.B, 4) },
                    clipColourAtPosition = new[] { Math.Round(colourAtPosition.R, 4), Math.Round(colourAtPosition.G, 4), Math.Round(colourAtPosition.B, 4) },
                    materials = slotColors.Count,
                });
            }
        }
        var motionRows = new List<object>();
        foreach (var i in glowParts)
        {
            var id = parts[i].PartInstanceId!;
            foreach (var slot in _vessel.Glows[i]!.MotionSlots)
            {
                var index = _vessel.Glows[i]!.Glow.Motions.ToList().IndexOf(slot.Source);
                _tracks.TryGetValue((id, MotionKeyBase + index), out var mt);
                var nodeScale = slot.TargetNodes.Count > 0 ? GodotFrames.ToModelTrs(slot.TargetNodes[0].Transform).Scale : (Vector3?)null;
                var light = slot.LightNodes.Count > 0 ? slot.LightNodes[0].Node : null;
                motionRows.Add(new
                {
                    part = parts[i].PartName,
                    clip = slot.Source.Spec.ClipName,
                    engineMode = slot.Source.EngineMode,
                    secondaryMode = parts[i].EngineSecondaryMode,
                    responseSpeed = slot.Source.Spec.ResponseSpeed,
                    target = mt is null ? 0.0 : Math.Round(mt.Target, 4),
                    position = Math.Round(slot.Source.Position, 6),
                    referencePosition = mt is null ? 0.0 : Math.Round(mt.Reference, 6),
                    firstNodeModelScale = nodeScale is null ? null : new[] { Math.Round(nodeScale.Value.X, 4), Math.Round(nodeScale.Value.Y, 4), Math.Round(nodeScale.Value.Z, 4) },
                    lightEnergy = light is null ? (double?)null : Math.Round(light.LightEnergy, 4),
                    lightVisible = light?.Visible,
                });
            }
        }
        if (phase == "rest")
        {
            _restSurfacesGlowing = glowingSurfaces;
            _restSlots = glowParts.Sum(i => _vessel.Glows[i]!.Slots.Count);
            _restGlowParts = glowParts.Count;
            _restMaxEmission = maxAll;
        }
        return new
        {
            phase,
            sceneSeconds = Math.Round(_session.UniversalTime, 2),
            throttle,
            glowParts = glowParts.Count,
            emissiveSurfaces,
            glowingSurfaces,
            maxEmissionOverAllSurfaces = Math.Round(maxAll, 5),
            maxEmissionOverGlowMaterials = Math.Round(maxSlot, 5),
            engines = rows,
            motions = motionRows,
        };
    }

    /// <summary>The scenario's JSON object.</summary>
    public object Report()
    {
        var maxPosition = _tracks.Values.Select(tr => tr.MaxPositionError).DefaultIfEmpty(0).Max();
        var maxEmission = _tracks.Values.Select(tr => tr.MaxEmissionError).DefaultIfEmpty(0).Max();
        var problems = new List<string>();
        if (_restGlowParts == 0) problems.Add("no part with a glow was drawn at rest");
        if (_restSurfacesGlowing != 0) problems.Add($"surfaces glowing at rest: {_restSurfacesGlowing}");
        if (maxPosition > PositionTolerance) problems.Add($"glow position differs from the reference by {maxPosition}");
        if (maxEmission > EmissionTolerance) problems.Add($"material emission differs from the clip colour by {maxEmission}");
        double maxClosed = 0, fullBrightest = 0, cutoffBrightest = 0, halfBrightest = 0;
        foreach (var (name, read) in _reads)
        {
            foreach (var engine in Engines(read))
            {
                if (engine.ClosedError is { } e)
                    maxClosed = Math.Max(maxClosed, e);
            }
            var level = (double)read.GetType().GetProperty("maxEmissionOverGlowMaterials")!.GetValue(read)!;
            if (name == "full") fullBrightest = level;
            if (name == "half") halfBrightest = level;
            if (name == "cutoff") cutoffBrightest = level;
        }
        if (maxClosed > 1e-5) problems.Add($"closed form error {maxClosed}");
        if (fullBrightest <= 0.05) problems.Add($"no engine glows at full throttle (brightest {fullBrightest})");
        Failed = problems.Count > 0;
        return new
        {
            framesChecked = _framesChecked,
            glowPartsAtRest = _restGlowParts,
            glowMaterialsAtRest = _restSlots,
            glowingSurfacesAtRest = _restSurfacesGlowing,
            maxEmissionAtRest = _restMaxEmission,
            maxPositionError = maxPosition,
            maxEmissionError = maxEmission,
            maxClosedFormError = maxClosed,
            lookConstraints = _lookPairs,
            lookMaxAimErrorDegrees = _lookMaxErrorDeg,
            lookRestTurnFromAuthoredDegrees = _lookRestTurnDeg,
            lookRotatorTurnedDegrees = _lookTurnedDeg,
            spinRotors = _spinRotors,
            spinMovedAtRest = _spinMovedAtRest,
            spinTurnedDegrees = _spinTurned,
            spinBlurredMax = _spinBlurredMax,
            modParticleCloudsMax = _modCloudsMax,
            modParticlesMax = _modParticlesMax,
            brightestAtFull = fullBrightest,
            brightestAtHalf = halfBrightest,
            brightestAfterCutoff = cutoffBrightest,
            reads = _reads.OrderBy(kv => Array.FindIndex(Reads, rd => rd.Name == kv.Key)).Select(kv => kv.Value).ToList(),
            trace = _trace,
            problems,
            failed = Failed,
        };
    }

    private static IEnumerable<(double? ClosedError, string Part)> Engines(object read)
    {
        var engines = (System.Collections.IEnumerable)read.GetType().GetProperty("engines")!.GetValue(read)!;
        foreach (var row in engines)
        {
            var t = row.GetType();
            yield return ((double?)t.GetProperty("closedFormError")!.GetValue(row), (string)t.GetProperty("part")!.GetValue(row)!);
        }
    }
}
