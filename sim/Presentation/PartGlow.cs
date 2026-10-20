// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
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
public readonly record struct GlowInputs(bool EngineRunning, double ThrustFraction, double HeatRatio, double LightLevel = 0.0);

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

    /// <summary>One animation of the part: its driver, clip, owner object and the objects it colours.</summary>
    public sealed class Channel
    {
        internal Channel(GlowDriverSpec spec, AnimationClip clip, string ownerPath, IReadOnlyList<Target> targets)
        {
            Spec = spec;
            Clip = clip;
            OwnerPath = ownerPath;
            Targets = targets;
        }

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

    private readonly List<Channel> _channels;

    private PartGlow(List<Channel> channels) => _channels = channels;

    /// <summary>The part's glow animations (at least one).</summary>
    public IReadOnlyList<Channel> Channels => _channels;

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
        Create(definition, animations, PartGlowData.ParseLights(definition));

    private static PartGlow? Create(PartDefinition definition, IReadOnlyList<ModelAnimation> animations, IReadOnlyList<GlowDriverSpec> specs)
    {
        Guard.ThrowIfNull(definition);
        Guard.ThrowIfNull(animations);
        List<Channel>? channels = null;
        foreach (var spec in specs)
        {
            foreach (var animation in animations)
            {
                var clip = animation.FindClip(spec.ClipName);
                if (clip is null)
                    continue;
                var targets = TargetsOf(clip);
                if (targets.Count > 0)
                    (channels ??= new List<Channel>()).Add(new Channel(spec, clip, animation.OwnerPath, targets));
                break;
            }
        }
        return channels is null ? null : new PartGlow(channels);
    }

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
        _ => HeatPosition(inputs.HeatRatio),
    };

    /// <summary>The heat animation position for a temperature ratio: 0 up to <see cref="HeatTint.ThresholdRatio"/>, 1 at the limit.</summary>
    public static double HeatPosition(double ratio) =>
        SysMath.Clamp((ratio - HeatTint.ThresholdRatio) / (1.0 - HeatTint.ThresholdRatio), 0.0, 1.0);

    /// <summary>One lag step: the position moves toward the target by <c>1 - exp(-responseSpeed * 60 * dt)</c> of the gap.</summary>
    public static double Approach(double position, double target, double responseSpeed, double deltaSeconds)
    {
        if (deltaSeconds <= 0.0)
            return position;
        var k = 1.0 - SysMath.Exp(-responseSpeed * TicksPerSecond * deltaSeconds);
        return position + (target - position) * k;
    }

    /// <summary>Advances every channel by <paramref name="deltaSeconds"/> under the inputs.</summary>
    public void Step(double deltaSeconds, in GlowInputs inputs)
    {
        foreach (var channel in _channels)
        {
            var target = TargetPosition(channel.Spec.Kind, inputs);
            // A heat animation has no response speed: the temperature is already smooth.
            channel.Position = channel.Spec.Kind is GlowDriverKind.Heat or GlowDriverKind.LightSwitch
                ? target
                : Approach(channel.Position, target, channel.Spec.ResponseSpeed, deltaSeconds);
        }
    }

    /// <summary>The clip positions of the channels, in order; a head keeps them across a rebuild of the vessel's nodes (staging) and hands them back with <see cref="Restore"/>.</summary>
    public double[] Positions
    {
        get
        {
            var result = new double[_channels.Count];
            for (var i = 0; i < result.Length; i++)
                result[i] = _channels[i].Position;
            return result;
        }
    }

    /// <summary>Sets the channel positions saved from an earlier instance of the same part; ignored when the count differs.</summary>
    public void Restore(IReadOnlyList<double> positions)
    {
        if (positions.Count != _channels.Count)
            return;
        for (var i = 0; i < positions.Count; i++)
            _channels[i].Position = SysMath.Clamp(positions[i], 0.0, 1.0);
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
