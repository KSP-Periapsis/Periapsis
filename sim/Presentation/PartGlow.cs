// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Linq;
using Periapsis.Data.Model;
using Periapsis.Data.Parts;
using Periapsis.Sim.Curves;
using SysMath = System.Math;

namespace Periapsis.Sim.Presentation;

/// <summary>An emissive colour, components 0..1 (not clamped above 1: a clip may overdrive).</summary>
public readonly record struct GlowColor(float R, float G, float B);

/// <summary>What a part's glow animations read each frame (plan 295).</summary>
/// <param name="EngineRunning">The engine burned on the last step.</param>
/// <param name="ThrustFraction">Thrust over maximum, 0..1 (the vessel throttle for an engine that burns).</param>
/// <param name="HeatRatio">Part temperature over its limit (kelvin over limit, as the heat tint reads it).</param>
/// <param name="LightLevel">A light's brightness 0..1, already faded (plan 373); drives a <see cref="GlowDriverKind.LightSwitch"/> clip.</param>
/// <param name="SecondaryMode">The part runs its secondary engine mode (plan 501); a clip that names an engine (<c>engineName</c>) follows its own mode only.</param>
/// <param name="Scalars">Plan 1440: the part's module scalars by colour-animator id (a loop temperature or a resource level the sim worked out); drives a <see cref="GlowDriverKind.Scalar"/> channel.</param>
/// <param name="ModuleState">Plan 1403: the part's module state position 0..1 as the sim integrated it (<c>RenderPartSnapshot.ModuleState</c>); drives a <see cref="GlowDriverKind.ModuleState"/> clip.</param>
public readonly record struct GlowInputs(bool EngineRunning, double ThrustFraction, double HeatRatio, double LightLevel = 0.0, bool SecondaryMode = false, double ModuleState = 0.0, IReadOnlyDictionary<string, double>? Scalars = null);

/// <summary>
/// The runtime emissive glow of one part (plan 295): the animations its config declares (<see cref="PartGlowData"/>), each played at a position
/// that follows the engine's throttle or the part's temperature, sampled for the emissive colour of the model objects it drives. One instance per
/// part; the Unity and Godot heads own the materials and write the colours into them.
/// <para>
/// The rules (confidence in brackets; the config says which animation and how fast, the rest is project-chosen): a throttle animation's target
/// position is the thrust fraction while the engine runs and 0 otherwise [C: the module names both inputs]; an engine-state animation's target is
/// 1 while it runs and 0 otherwise [C]; the position approaches its target by an exponential lag whose rate is <c>responseSpeed</c> per 1/60 s tick
/// (<c>responseSpeed 0.001</c> is a time constant of 16.7 s) [H: the config gives the number, the unit is chosen]; a heat animation's position is
/// the heat tint's ramp, 0 up to half the temperature limit and 1 at the limit, unlagged because the temperature already is [H]; the clip is sampled
/// at position times its length [H: taken as the animation's normalised time]. Every authored <c>_EmissiveColor</c> in the stock models is black, so a
/// part at rest (position 0 on every clip) shows no glow.
/// </para>
/// </summary>
public sealed class PartGlow
{
    /// <summary>The unit of <c>responseSpeed</c>: ticks per second.</summary>
    public const double TicksPerSecond = 60.0;

    /// <summary>A clip that follows every engine mode of its part.</summary>
    public const int AnyEngineMode = -1;

    /// <summary>The material property the clips drive.</summary>
    public const string EmissiveProperty = "_EmissiveColor";

    /// <summary>The material property whose colour curves a clip may animate instead (plan 448: the Ion engine's glow plane).</summary>
    public const string ColorProperty = "_Color";

    /// <summary>One model object a glow clip drives.</summary>
    public sealed class Target
    {
        internal Target(string path, HermiteCurve?[] curves, bool drivesBaseColor = false)
        {
            Path = path;
            Curves = curves;
            DrivesBaseColor = drivesBaseColor;
        }

        /// <summary>The curve's target path, relative to the clip's owner object (empty: the owner itself).</summary>
        public string Path { get; }

        /// <summary>
        /// True when the curves animate the surface's base colour (<c>_Color</c>: the Ion engine's glow plane, plan 448) rather than the emissive colour. The
        /// surface is an unlit glow plane, so a head writes the colour as its unlit colour and draws it added to what is behind it [H].
        /// </summary>
        public bool DrivesBaseColor { get; }

        internal HermiteCurve?[] Curves { get; }
    }

    /// <summary>Where the project's own glow (plan 690) is drawn on a part whose model carries no glow clip.</summary>
    public enum OwnGlowRegion
    {
        /// <summary>The channel is the model's own clip.</summary>
        None,

        /// <summary>An engine: the meshes in the lowest <see cref="GlowDesign.NozzleRegionFraction"/> of the part (the bell).</summary>
        Nozzle,

        /// <summary>Any other part (a nose cone): every mesh.</summary>
        WholePart,
    }

    /// <summary>One animation of the part: its driver, clip, owner object and the objects it colours.</summary>
    public sealed class Channel
    {
        internal Channel(GlowDriverSpec spec, AnimationClip clip, string ownerPath, IReadOnlyList<Target> targets, int engineMode = AnyEngineMode, OwnGlowRegion own = OwnGlowRegion.None, ColourDriver? colour = null)
        {
            Colour = colour;
            Spec = spec;
            Clip = clip;
            OwnerPath = ownerPath;
            Targets = targets;
            EngineMode = engineMode;
            Own = own;
        }

        /// <summary>Not <see cref="OwnGlowRegion.None"/> for the project's own glow (plan 690): the model has no clip for this driver, so the channel carries a synthetic one (<see cref="GlowDesign.OwnClip"/>) and a head colours the region.</summary>
        public OwnGlowRegion Own { get; }

        /// <summary>The engine mode the clip follows: <see cref="AnyEngineMode"/>, 0 for the primary or 1 for the secondary (plan 501).</summary>
        public int EngineMode { get; }

        /// <summary>Plan 1403: the module colour this channel sets (a colour-changer module driven by part state), or null for a model clip. The channel then has one target with a synthetic clip one unit long and a head picks the surfaces by <see cref="ColourDriver.IncludedRenderer"/> and <see cref="ColourDriver.ExcludedRenderer"/>.</summary>
        public ColourDriver? Colour { get; }

        /// <summary>What drives it.</summary>
        public GlowDriverSpec Spec { get; }

        /// <summary>The clip.</summary>
        public AnimationClip Clip { get; }

        /// <summary>Hierarchy path of the object that carries the clip (the curve paths are relative to it).</summary>
        public string OwnerPath { get; }

        /// <summary>The objects whose emissive colour the clip animates.</summary>
        public IReadOnlyList<Target> Targets { get; }

        /// <summary>The clip position, 0..1.</summary>
        public double Position { get; internal set; }

        /// <summary>The colour of <paramref name="target"/> at the current position.</summary>
        public GlowColor ColorOf(Target target) => ColorAt(target, Position);

        // A curve may dip a hair below zero near its start (stock Skipper green: -0.011); a colour is not negative.
        private static float Component(HermiteCurve? curve, double time) => curve is null ? 0f : (float)SysMath.Max(0.0, curve.Evaluate(time));

        /// <summary>The colour of <paramref name="target"/> at clip position <paramref name="position"/> (0..1 of the clip's length).</summary>
        public GlowColor ColorAt(Target target, double position)
        {
            var time = SysMath.Clamp(position, 0.0, 1.0) * Clip.Duration;
            return new GlowColor(Component(target.Curves[0], time), Component(target.Curves[1], time), Component(target.Curves[2], time));
        }
    }

    /// <summary>A point light a motion clip animates (the jets' exhaust light, plan 501): intensity and colour curves of one model object.</summary>
    public sealed class LightTarget
    {
        internal LightTarget(string path, HermiteCurve? intensity, HermiteCurve?[] color)
        {
            Path = path;
            Intensity = intensity;
            Color = color;
        }

        /// <summary>The model object that carries the light, relative to the clip's owner object.</summary>
        public string Path { get; }

        internal HermiteCurve? Intensity { get; }

        internal HermiteCurve?[] Color { get; }

        /// <summary>True when the clip animates the light's colour as well as its intensity.</summary>
        public bool HasColor => Color[0] is not null && Color[1] is not null && Color[2] is not null;
    }

    /// <summary>
    /// One throttle or engine-state animation that moves the model (plan 501): the jets' nozzle and flap transforms and their exhaust light. The position
    /// follows the same lagged target as an emissive channel; a head samples <see cref="Clip"/> at <see cref="Position"/> times its length for the
    /// transforms (<see cref="ClipPose"/>) and reads the lights through <see cref="IntensityOf"/> and <see cref="ColorOf"/>.
    /// </summary>
    public sealed class MotionChannel
    {
        internal MotionChannel(GlowDriverSpec spec, AnimationClip clip, string ownerPath, int engineMode, bool movesTransforms, IReadOnlyList<LightTarget> lights, bool spins = false)
        {
            Spins = spins;
            Spec = spec;
            Clip = clip;
            OwnerPath = ownerPath;
            EngineMode = engineMode;
            MovesTransforms = movesTransforms;
            Lights = lights;
        }

        /// <summary>What drives it.</summary>
        public GlowDriverSpec Spec { get; }

        /// <summary>The clip.</summary>
        public AnimationClip Clip { get; }

        /// <summary>Hierarchy path of the object that carries the clip.</summary>
        public string OwnerPath { get; }

        /// <summary>The engine mode the clip follows: <see cref="AnyEngineMode"/>, 0 primary, 1 secondary.</summary>
        public int EngineMode { get; }

        /// <summary>True when the clip carries transform curves.</summary>
        public bool MovesTransforms { get; }

        /// <summary>The lights the clip animates.</summary>
        public IReadOnlyList<LightTarget> Lights { get; }

        /// <summary>
        /// True for a looping spin (plan 690: the turbofan's fan, <c>affectTime = false</c>): <see cref="Position"/> is the phase of the loop (wraps 0..1) and advances at
        /// <see cref="SpinSpeed"/> times <see cref="GlowDesign.FanSpinLoopsPerSecondAtFull"/> loops a second, instead of following the throttle.
        /// </summary>
        public bool Spins { get; }

        /// <summary>The spin's speed, 0..1 of full (a spin only).</summary>
        public double SpinSpeed { get; internal set; }

        /// <summary>The clip position, 0..1.</summary>
        public double Position { get; internal set; }

        /// <summary>The clip time of <see cref="Position"/> (position times the clip's length [H]).</summary>
        public double Time => SysMath.Clamp(Position, 0.0, 1.0) * Clip.Duration;

        /// <summary>The intensity of <paramref name="light"/> at the current position, or null when the clip animates none.</summary>
        public double? IntensityOf(LightTarget light) => light.Intensity is { } curve ? SysMath.Max(0.0, curve.Evaluate(Time)) : null;

        /// <summary>The colour of <paramref name="light"/> at the current position, or null when the clip animates none.</summary>
        public GlowColor? ColorOf(LightTarget light)
        {
            if (!light.HasColor)
                return null;
            var t = Time;
            return new GlowColor((float)light.Color[0]!.Evaluate(t), (float)light.Color[1]!.Evaluate(t), (float)light.Color[2]!.Evaluate(t));
        }
    }

    private readonly List<Channel> _channels;
    private readonly List<MotionChannel> _motions;

    private PartGlow(List<Channel> channels, List<MotionChannel> motions)
    {
        _channels = channels;
        _motions = motions;
    }

    /// <summary>The part's emissive glow animations (none for a part whose only clips move transforms, plan 501).</summary>
    public IReadOnlyList<Channel> Channels => _channels;

    /// <summary>The part's throttle animations that move its model and light (the jets' nozzles, plan 501).</summary>
    public IReadOnlyList<MotionChannel> Motions => _motions;

    /// <summary>
    /// Builds the glow of a part from its config and its model's animations, or returns null when no declared animation exists in the model or none of them
    /// animates an emissive colour (a clip that only moves a nozzle, a clip the model does not carry).
    /// </summary>
    public static PartGlow? Create(PartDefinition definition, IReadOnlyList<ModelAnimation> animations) =>
        Create(definition, animations, PartGlowData.Parse(definition));

    /// <summary>
    /// The glow of a light part's own animation (plan 373: <c>ModuleLight</c> <c>animationName</c>, the lens colour of a lamp), or null when the part has none or the clip animates
    /// no emissive colour. Its channels follow <see cref="GlowInputs.LightLevel"/>.
    /// </summary>
    public static PartGlow? CreateForLight(PartDefinition definition, IReadOnlyList<ModelAnimation> animations) =>
        Create(definition, animations, PartGlowData.ParseLights(definition), withMotion: false);

    private static PartGlow? Create(PartDefinition definition, IReadOnlyList<ModelAnimation> animations, IReadOnlyList<GlowDriverSpec> specs, bool withMotion = true)
    {
        Guard.ThrowIfNull(definition);
        Guard.ThrowIfNull(animations);
        List<Channel>? channels = null;
        List<MotionChannel>? motions = null;
        foreach (var spec in specs)
        {
            // Plan 1403: a module colour (no model clip): one synthetic channel whose curves are the module's.
            if (spec.Colour is { } colour)
            {
                if (withMotion)
                    (channels ??= new List<Channel>()).Add(ColourChannel(spec, colour, EngineModeOf(definition, spec)));
                continue;
            }
            var found = false;
            foreach (var animation in animations)
            {
                var clip = animation.FindClip(spec.ClipName);
                if (clip is null)
                    continue;
                found = true;
                var mode = EngineModeOf(definition, spec);
                var targets = TargetsOf(clip);
                if (targets.Count > 0)
                    (channels ??= new List<Channel>()).Add(new Channel(spec, clip, animation.OwnerPath, targets, mode));
                if (withMotion && spec.PlaysByPosition && spec.Kind is GlowDriverKind.EngineThrottle or GlowDriverKind.EngineState or GlowDriverKind.ModuleState or GlowDriverKind.EngineMode)
                {
                    var moves = clip.Curves.Any(c => c.Kind == AnimationCurveKind.Transform && c.Keys.Count > 0);
                    var lights = LightsOf(clip);
                    if (moves || lights.Count > 0)
                        (motions ??= new List<MotionChannel>()).Add(new MotionChannel(spec, clip, animation.OwnerPath, mode, moves, lights));
                }
                else if (withMotion && !spec.PlaysByPosition && spec.Kind is GlowDriverKind.EngineThrottle or GlowDriverKind.EngineState
                    && clip.Curves.Any(c => c.Kind == AnimationCurveKind.Transform && c.Keys.Count > 0))
                {
                    // Plan 690: a clip that sets a speed and not a position (the turbofan's fan) loops at a speed that follows the throttle.
                    (motions ??= new List<MotionChannel>()).Add(new MotionChannel(spec, clip, animation.OwnerPath, mode, true, Array.Empty<LightTarget>(), spins: true));
                }
                break;
            }
            // Plan 690: the model has no clip of that name (eight stock parts): the part gets the project's own glow, driven the same way.
            // A light's clip (withMotion false) is not replaced.
            if (!found && withMotion && spec.PlaysByPosition && spec.Kind is not (GlowDriverKind.ModuleState or GlowDriverKind.EngineMode))
            {
                var region = IsEngine(definition) ? OwnGlowRegion.Nozzle : OwnGlowRegion.WholePart;
                var own = GlowDesign.OwnClip();
                (channels ??= new List<Channel>()).Add(new Channel(spec, own, string.Empty, TargetsOf(own), EngineModeOf(definition, spec), region));
            }
        }
        return channels is null && motions is null ? null : new PartGlow(channels ?? new List<Channel>(), motions ?? new List<MotionChannel>());
    }

    /// <summary>The synthetic clip of a module colour: curves on a time axis 0..1, so the clip is one unit long and the channel position is the curves' time.</summary>
    private static readonly AnimationClip UnitClip = new("periapsis-module-colour", new[]
    {
        new AnimationCurve(string.Empty, EmissiveProperty + ".r", new[] { new AnimationKeyframe(0f, 0f, 0f, 0f, 0), new AnimationKeyframe(1f, 0f, 0f, 0f, 0) }, AnimationCurveKind.Material),
    });

    private static Channel ColourChannel(GlowDriverSpec spec, ColourDriver colour, int engineMode)
    {
        var target = new Target(string.Empty, new[] { colour.Red, colour.Green, colour.Blue }, colour.DrivesBaseColor);
        return new Channel(spec, UnitClip, string.Empty, new[] { target }, engineMode, OwnGlowRegion.None, colour);
    }

    private static bool IsEngine(PartDefinition definition)
    {
        foreach (var node in definition.SourceNode.Nodes)
        {
            if (string.Equals(node.Name, "MODULE", StringComparison.Ordinal) && node.GetValues("name") is { Count: > 0 } names
                && names[0].Trim().StartsWith("ModuleEngines", StringComparison.Ordinal))
                return true;
        }
        return false;
    }

    /// <summary>
    /// The engine mode a driver follows (plan 501): its <c>engineName</c> read against the part's <c>MultiModeEngine</c> ids, 0 primary, 1 secondary.
    /// A part with one engine, or a module without <c>engineName</c>, follows whatever runs.
    /// </summary>
    private static int EngineModeOf(PartDefinition definition, GlowDriverSpec spec)
    {
        if (spec.EngineName is not { } name || !Periapsis.Sim.Craft.EngineModes.TryReadMultiMode(definition, out var multi) || multi is null)
            return AnyEngineMode;
        if (string.Equals(multi.PrimaryEngineId, name, StringComparison.Ordinal))
            return 0;
        return string.Equals(multi.SecondaryEngineId, name, StringComparison.Ordinal) ? 1 : AnyEngineMode;
    }

    private static List<LightTarget> LightsOf(AnimationClip clip)
    {
        var byPath = new Dictionary<string, (HermiteCurve? Intensity, HermiteCurve?[] Color)>(StringComparer.Ordinal);
        var order = new List<string>();
        foreach (var curve in clip.Curves)
        {
            if (curve.Kind != AnimationCurveKind.Component || curve.Keys.Count == 0)
                continue;
            var channel = curve.Property switch { "m_Intensity" => 3, "m_Color.r" => 0, "m_Color.g" => 1, "m_Color.b" => 2, _ => -1 };
            if (channel < 0)
                continue;
            if (!byPath.TryGetValue(curve.TargetPath, out var entry))
            {
                entry = (null, new HermiteCurve?[3]);
                order.Add(curve.TargetPath);
            }
            var built = ClipPose.BuildCurve(curve);
            if (channel == 3)
                entry.Intensity = built;
            else
                entry.Color[channel] = built;
            byPath[curve.TargetPath] = entry;
        }
        var result = new List<LightTarget>(order.Count);
        foreach (var path in order)
            result.Add(new LightTarget(path, byPath[path].Intensity, byPath[path].Color));
        return result;
    }

    /// <summary>True when an engine that runs in the given mode drives a clip that follows <paramref name="engineMode"/>.</summary>
    public static bool ModeMatches(int engineMode, bool secondaryMode) => engineMode == AnyEngineMode || (engineMode == 1) == secondaryMode;

    private static List<Target> TargetsOf(AnimationClip clip)
    {
        var byPath = new Dictionary<(string, bool), HermiteCurve?[]>();
        var order = new List<(string, bool)>();
        foreach (var curve in clip.Curves)
        {
            if (curve.Kind != AnimationCurveKind.Material || curve.Keys.Count == 0)
                continue;
            var baseColor = curve.Property.StartsWith(ColorProperty + ".", StringComparison.Ordinal);
            var component = curve.Property switch
            {
                EmissiveProperty + ".r" or ColorProperty + ".r" => 0,
                EmissiveProperty + ".g" or ColorProperty + ".g" => 1,
                EmissiveProperty + ".b" or ColorProperty + ".b" => 2,
                _ => -1,
            };
            if (component < 0)
                continue;
            var key = (curve.TargetPath, baseColor);
            if (!byPath.TryGetValue(key, out var curves))
            {
                curves = new HermiteCurve?[3];
                byPath[key] = curves;
                order.Add(key);
            }
            curves[component] = ClipPose.BuildCurve(curve);
        }
        var targets = new List<Target>(order.Count);
        foreach (var key in order)
            targets.Add(new Target(key.Item1, byPath[key], key.Item2));
        return targets;
    }

    /// <summary>The position a driver's input asks for (before the lag).</summary>
    public static double TargetPosition(GlowDriverKind kind, in GlowInputs inputs) => kind switch
    {
        GlowDriverKind.EngineThrottle => inputs.EngineRunning ? SysMath.Clamp(inputs.ThrustFraction, 0.0, 1.0) : 0.0,
        GlowDriverKind.EngineState => inputs.EngineRunning ? 1.0 : 0.0,
        GlowDriverKind.LightSwitch => SysMath.Clamp(inputs.LightLevel, 0.0, 1.0),
        GlowDriverKind.ModuleState => SysMath.Clamp(inputs.ModuleState, 0.0, 1.0),
        GlowDriverKind.EngineMode => inputs.SecondaryMode ? 1.0 : 0.0,
        GlowDriverKind.Scalar => 0.0, // TargetOf reads it: it needs the driver's scalar id
        _ => HeatPosition(inputs.HeatRatio),
    };

    // Plan 1403: the target of one channel. A mode clip is at its start in the mode named at time zero (engineMode: 0 primary, 1 secondary) and at its end in the other.
    private static double TargetOf(GlowDriverKind kind, int engineMode, in GlowInputs inputs, string? scalarId = null)
    {
        // Plan 1440: a colour animator's position is its module scalar (a loop temperature or a resource level the sim worked out), by animator id.
        if (kind == GlowDriverKind.Scalar)
            return scalarId is not null && inputs.Scalars is { } scalars && scalars.TryGetValue(scalarId, out var scalar) ? SysMath.Clamp(scalar, 0.0, 1.0) : 0.0;
        if (kind != GlowDriverKind.EngineMode)
            return TargetPosition(kind, inputs with { EngineRunning = inputs.EngineRunning && ModeMatches(engineMode, inputs.SecondaryMode) });
        var secondary = inputs.SecondaryMode;
        return engineMode == AnyEngineMode ? (secondary ? 1.0 : 0.0) : (secondary == (engineMode == 1) ? 0.0 : 1.0);
    }

    private static bool Unlagged(GlowDriverKind kind) => kind is GlowDriverKind.Heat or GlowDriverKind.LightSwitch or GlowDriverKind.ModuleState or GlowDriverKind.Scalar;

    /// <summary>The heat animation position for a temperature ratio: 0 up to <see cref="GlowDesign.HeatGlowStartRatio"/> (owner design, plan 690), 1 at the limit.</summary>
    public static double HeatPosition(double ratio) =>
        SysMath.Clamp((ratio - GlowDesign.HeatGlowStartRatio) / (1.0 - GlowDesign.HeatGlowStartRatio), 0.0, 1.0);

    /// <summary>One lag step: the position moves toward the target by <c>1 - exp(-responseSpeed * 60 * dt)</c> of the gap.</summary>
    public static double Approach(double position, double target, double responseSpeed, double deltaSeconds)
    {
        if (deltaSeconds <= 0.0)
            return position;
        var k = 1.0 - SysMath.Exp(-responseSpeed * TicksPerSecond * deltaSeconds);
        return position + (target - position) * k;
    }

    /// <summary>Plan 1447: a colour animator's smoothing: the position moves toward the target at <paramref name="ratePerSecond"/> units a second, linearly, and stops exactly on it (the published colour changers step the same way).</summary>
    public static double MoveLinear(double position, double target, double ratePerSecond, double deltaSeconds)
    {
        var step = ratePerSecond * deltaSeconds;
        return SysMath.Abs(target - position) <= step ? target : position + SysMath.Sign(target - position) * step;
    }

    /// <summary>Advances every channel by <paramref name="deltaSeconds"/> under the inputs.</summary>
    public void Step(double deltaSeconds, in GlowInputs inputs)
    {
        foreach (var channel in _channels)
        {
            // Plan 501: a clip that names an engine follows that engine's mode only (a jet's Wet heat clip does not glow in Dry mode).
            var target = TargetOf(channel.Spec.Kind, channel.EngineMode, inputs, channel.Spec.ScalarId);
            // A heat animation has no response speed: the temperature is already smooth.
            // Plan 690 (owner design): the lag is the config's, warmed up and cooled down at the design's scales.
            channel.Position = channel.Spec.Kind == GlowDriverKind.Scalar && channel.Spec.AnimRate > 0.0
                ? MoveLinear(channel.Position, target, channel.Spec.AnimRate, deltaSeconds) // plan 1447: the colour animator's own animRate
                : Unlagged(channel.Spec.Kind)
                ? target
                : Approach(channel.Position, target, GlowDesign.EffectiveSpeed(channel.Spec.ResponseSpeed, target > channel.Position), deltaSeconds);
        }
        foreach (var motion in _motions)
        {
            var own = inputs with { EngineRunning = inputs.EngineRunning && ModeMatches(motion.EngineMode, inputs.SecondaryMode) };
            if (motion.Spins)
            {
                // Plan 690 (owner design): the fan idles while the engine runs and spins up with the throttle; the phase loops.
                var wanted = own.EngineRunning ? SysMath.Max(GlowDesign.FanSpinIdleFraction, SysMath.Clamp(own.ThrustFraction, 0.0, 1.0)) : 0.0;
                var tau = wanted > motion.SpinSpeed ? GlowDesign.FanSpinUpSeconds : GlowDesign.FanSpinDownSeconds;
                motion.SpinSpeed = Approach(motion.SpinSpeed, wanted, 1.0 / (tau * TicksPerSecond), deltaSeconds);
                if (motion.SpinSpeed < 1e-4)
                    motion.SpinSpeed = 0.0;
                var phase = motion.Position + motion.SpinSpeed * GlowDesign.FanSpinLoopsPerSecondAtFull * deltaSeconds;
                motion.Position = phase - SysMath.Floor(phase);
                continue;
            }
            var motionTarget = TargetOf(motion.Spec.Kind, motion.EngineMode, inputs, motion.Spec.ScalarId);
            motion.Position = Unlagged(motion.Spec.Kind) ? motionTarget : Approach(motion.Position, motionTarget, motion.Spec.ResponseSpeed, deltaSeconds);
        }
    }

    /// <summary>The clip positions of the glow channels, then of the motion channels, in order; a head keeps them across a rebuild of the vessel's nodes (staging) and hands them back with <see cref="Restore"/>.</summary>
    public double[] Positions
    {
        get
        {
            var result = new double[_channels.Count + _motions.Count];
            for (var i = 0; i < _channels.Count; i++)
                result[i] = _channels[i].Position;
            for (var i = 0; i < _motions.Count; i++)
                result[_channels.Count + i] = _motions[i].Position;
            return result;
        }
    }

    /// <summary>Sets the channel positions saved from an earlier instance of the same part; ignored when the count differs.</summary>
    public void Restore(IReadOnlyList<double> positions)
    {
        if (positions.Count != _channels.Count + _motions.Count)
            return;
        for (var i = 0; i < _channels.Count; i++)
            _channels[i].Position = SysMath.Clamp(positions[i], 0.0, 1.0);
        for (var i = 0; i < _motions.Count; i++)
            _motions[i].Position = SysMath.Clamp(positions[_channels.Count + i], 0.0, 1.0);
    }

    /// <summary>True while any channel is off its start (a part that is dark everywhere needs no material write).</summary>
    public bool AnyActive
    {
        get
        {
            foreach (var channel in _channels)
            {
                if (channel.Position > 1e-6)
                    return true;
            }
            return false;
        }
    }
}
