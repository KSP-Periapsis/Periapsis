// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Presentation;

/// <summary>How a crew member feels, from what the vessel does to them (plan 352). `[H]`: the thresholds are our choice.</summary>
public enum CrewMood
{
    Calm = 0,
    Strained = 1,
    Afraid = 2,
    Panicked = 3,
}

/// <summary>What one animation layer of a portrait should play: a clip (null: nothing, the layer fades out), whether it loops, the crossfade, and whether to restart a clip already playing.</summary>
public readonly record struct CrewLayerRequest(string? Clip, bool Loop, double FadeSeconds, bool Restart = false);

/// <summary>The three layers of a portrait figure: the body over the rest pose, the head over it, the face over both.</summary>
public readonly record struct CrewPortraitRequest(CrewLayerRequest Body, CrewLayerRequest Head, CrewLayerRequest Face, CrewMood Mood);

/// <summary>
/// The in-cockpit figure's clip table (plan 352, `[H]`, <c>docs/30</c> section 9 question 5 for the in-cockpit rigs): which non-legacy clip goes with which state. The data does not say; these are
/// choices by clip name, kept in one place. A clip the figure lacks is skipped (the female rig has no <c>head_faceExp_*</c> clips, so no fear face).
/// </summary>
public static class CrewPortraitTable
{
    /// <summary>The body layer's base: a 21 s loop that moves the whole upper body a little (breathing, blinking).</summary>
    public const string BodyBase = "head_idle";

    /// <summary>When <see cref="BodyBase"/> is missing.</summary>
    public const string BodyFallback = "idle_animNull";

    /// <summary>Body one-shots now and then (each about 4 s).</summary>
    public static readonly string[] BodyVariants =
    {
        "idle_animB", "idle_animC", "idle_animE", "idle_animG", "idle_animH", "idle_animI", "idle_animJ", "idle_animK", "idle_animA", "idle_animD", "idle_animF",
    };

    /// <summary>Head look-arounds, played once, when calm.</summary>
    public static readonly string[] LookArounds =
    {
        "head_rotation_a", "head_rotation_leanLeft", "head_rotation_longLookLeft", "head_rotation_b", "head_rotation_leanRight", "head_rotation_longLookRight",
        "head_rotation_idleSwing", "head_rotation_longLookUp", "head_rotation_zigzagMotion", "head_rotation_staringUp",
    };

    /// <summary>Faces now and then when calm, played once.</summary>
    public static readonly string[] CalmFaces =
    {
        "facialExp_happy_a", "head_faceExp_happy_smirkLeft", "facialExp_happy_c", "head_faceExp_happy_b", "facialExp_excited_a", "head_faceExp_happy_smirkRight",
        "facialExp_excited_b", "head_faceExp_amazed_b", "head_faceExp_fun_ohAh",
    };

    /// <summary>The head clip held while <paramref name="mood"/> lasts (looped): a quick look up, then shakes. Null when calm.</summary>
    public static string? HeadFor(CrewMood mood) => mood switch
    {
        CrewMood.Strained => "head_rotation_panicLookingUp",
        CrewMood.Afraid => "head_rotation_panicShakeFront",
        CrewMood.Panicked => "head_rotation_panicShakeCircle",
        _ => null,
    };

    /// <summary>The face clip held while <paramref name="mood"/> lasts (looped): the three stages of the male rig's fear faces. Null when calm.</summary>
    public static string? FaceFor(CrewMood mood) => mood switch
    {
        CrewMood.Strained => "head_faceExp_panic_smallAmount",
        CrewMood.Afraid => "head_faceExp_panic_halfOpen",
        CrewMood.Panicked => "head_faceExp_panic_extremeVar2",
        _ => null,
    };

    public const double FadeBody = 0.4;
    public const double FadeLayer = 0.25;
    public const double FadeMood = 0.15;
}

/// <summary>The g-load and spin thresholds of <see cref="CrewMood"/> (`[H]`) and the g-load of a force snapshot.</summary>
public static class CrewPortraitRules
{
    /// <summary>Standard gravity, m/s squared: the unit of a g-load.</summary>
    public const double StandardGravity = 9.80665;

    /// <summary>Entering each mood: a g-load at or above the first, or a spin rate (rad/s) at or above the second.</summary>
    public static readonly (double G, double Spin)[] Enter =
    {
        (0.0, 0.0),
        (3.0, 1.0),
        (5.0, 2.5),
        (8.0, 5.0),
    };

    /// <summary>A mood is left when the load falls below this fraction of its entry value (the hysteresis).</summary>
    public const double LeaveFraction = 0.8;

    /// <summary>
    /// Proper acceleration of the vessel in g: the sum of thrust, drag and lift (forces on the whole vessel, newtons, world frame) over its mass. Gravity is not in it (a body in free fall feels 0 g),
    /// and a contact force is not either (the load of a landing is a moment, not a mood).
    /// </summary>
    public static double GLoad(in VesselForceSnapshot forces, double massKg)
    {
        if (massKg <= 1e-9)
            return 0.0;
        var net = forces.ThrustAcceleration + forces.DragForce + forces.LiftForce;
        return net.Magnitude / massKg / StandardGravity;
    }

    private static CrewMood LevelOf(double g, double spin)
    {
        var level = CrewMood.Calm;
        for (var i = 1; i < Enter.Length; i++)
        {
            if (g >= Enter[i].G || spin >= Enter[i].Spin)
                level = (CrewMood)i;
        }
        return level;
    }

    /// <summary>The mood after <paramref name="current"/> given the load now: up at once when a higher entry value is reached, down only when under <see cref="LeaveFraction"/> of the current one's.</summary>
    public static CrewMood NextMood(CrewMood current, double gLoad, double spinRate)
    {
        var up = LevelOf(gLoad, spinRate);
        if (up > current)
            return up;
        var held = LevelOf(gLoad / LeaveFraction, spinRate / LeaveFraction);
        return held >= current ? current : held;
    }

    /// <summary>The label a details view shows for a mood.</summary>
    public static string Label(CrewMood mood) => mood switch
    {
        CrewMood.Strained => "strained",
        CrewMood.Afraid => "afraid",
        CrewMood.Panicked => "panicking",
        _ => "calm",
    };
}

/// <summary>
/// Chooses the clips of a crew portrait (plan 352). Pure and deterministic for one seed: the same mood sequence and time steps give the same requests. Three layers:
/// <list type="bullet">
/// <item>Body: <see cref="CrewPortraitTable.BodyBase"/> looped; every 6 to 12 s one of <see cref="CrewPortraitTable.BodyVariants"/> once, then back.</item>
/// <item>Head: calm, a look-around from <see cref="CrewPortraitTable.LookArounds"/> every 4 to 9 s after the last ended; otherwise the mood's looped head clip.</item>
/// <item>Face: calm, one of <see cref="CrewPortraitTable.CalmFaces"/> every 8 to 16 s after the last ended; otherwise the mood's looped fear face, if the figure has one.</item>
/// </list>
/// A layer with nothing to play asks for <c>null</c> and fades out. A clip the figure lacks is never chosen.
/// </summary>
public sealed class CrewPortraitController
{
    private sealed class Layer
    {
        public string? Clip;
        public bool Loop;
        public double Remaining;
        public double NextIn;
        public int Cursor;
    }

    private readonly Func<string, double> _lengthOf;
    private readonly Layer _body = new();
    private readonly Layer _head = new();
    private readonly Layer _face = new();
    private uint _state;
    private CrewMood _mood = CrewMood.Calm;
    private bool _started;
    private string _baseClip = "";

    /// <param name="lengthOf">The figure's clip length by name, seconds; 0 (or less) for a clip it does not have.</param>
    /// <param name="seed">Seeds the timings (the person's name hash), so two people do not blink in step.</param>
    public CrewPortraitController(Func<string, double> lengthOf, int seed)
    {
        _lengthOf = lengthOf;
        _state = (uint)seed * 2654435761u + 0x9E3779B9u;
        if (_state == 0)
            _state = 1;
        _body.NextIn = Between(4.0, 9.0);
        _head.NextIn = Between(1.5, 5.0);
        _face.NextIn = Between(4.0, 10.0);
        _head.Cursor = (int)(NextUint() % (uint)CrewPortraitTable.LookArounds.Length);
        _face.Cursor = (int)(NextUint() % (uint)CrewPortraitTable.CalmFaces.Length);
        _body.Cursor = (int)(NextUint() % (uint)CrewPortraitTable.BodyVariants.Length);
    }

    /// <summary>The mood used by the last update.</summary>
    public CrewMood Mood => _mood;

    /// <summary>The clip each layer asks for now (null: none).</summary>
    public string? BodyClip => _body.Clip;
    public string? HeadClip => _head.Clip;
    public string? FaceClip => _face.Clip;

    private uint NextUint()
    {
        _state ^= _state << 13;
        _state ^= _state >> 17;
        _state ^= _state << 5;
        return _state;
    }

    private double Between(double low, double high) => low + (NextUint() % 10000u) / 10000.0 * (high - low);

    private bool Has(string clip) => _lengthOf(clip) > 1e-6;

    /// <summary>Advances by <paramref name="deltaSeconds"/> in <paramref name="mood"/> and returns what each layer should play.</summary>
    public CrewPortraitRequest Update(double deltaSeconds, CrewMood mood)
    {
        var dt = System.Math.Max(deltaSeconds, 0.0);
        var moodChanged = mood != _mood;
        _mood = mood;

        var first = !_started;
        UpdateBody(dt);
        if (mood == CrewMood.Calm)
        {
            UpdateOneShots(_head, CrewPortraitTable.LookArounds, dt, 4.0, 9.0, moodChanged);
            UpdateOneShots(_face, CrewPortraitTable.CalmFaces, dt, 8.0, 16.0, moodChanged);
        }
        else
        {
            UpdateHeld(_head, CrewPortraitTable.HeadFor(mood), moodChanged);
            UpdateHeld(_face, CrewPortraitTable.FaceFor(mood), moodChanged);
        }
        _started = true;

        var fadeMood = mood == CrewMood.Calm ? CrewPortraitTable.FadeLayer : CrewPortraitTable.FadeMood;
        return new CrewPortraitRequest(
            new CrewLayerRequest(_body.Clip, true, first ? 0.0 : CrewPortraitTable.FadeBody),
            new CrewLayerRequest(_head.Clip, mood != CrewMood.Calm, fadeMood),
            new CrewLayerRequest(_face.Clip, mood != CrewMood.Calm, fadeMood),
            mood);
    }

    private void UpdateBody(double dt)
    {
        if (_baseClip.Length == 0)
            _baseClip = Has(CrewPortraitTable.BodyBase) ? CrewPortraitTable.BodyBase : (Has(CrewPortraitTable.BodyFallback) ? CrewPortraitTable.BodyFallback : "");
        if (_body.Clip is null)
            _body.Clip = _baseClip.Length == 0 ? null : _baseClip;
        if (_body.Clip != _baseClip)
        {
            _body.Remaining -= dt;
            if (_body.Remaining <= 0.0)
            {
                _body.Clip = _baseClip.Length == 0 ? null : _baseClip;
                _body.NextIn = Between(6.0, 12.0);
            }
            return;
        }
        // Not while afraid: the body keeps to its base.
        if (_mood != CrewMood.Calm)
            return;
        _body.NextIn -= dt;
        if (_body.NextIn > 0.0)
            return;
        for (var tries = 0; tries < CrewPortraitTable.BodyVariants.Length; tries++)
        {
            var clip = CrewPortraitTable.BodyVariants[_body.Cursor++ % CrewPortraitTable.BodyVariants.Length];
            if (Has(clip))
            {
                _body.Clip = clip;
                _body.Remaining = _lengthOf(clip);
                return;
            }
        }
        _body.NextIn = Between(6.0, 12.0);
    }

    private void UpdateOneShots(Layer layer, string[] pool, double dt, double minGap, double maxGap, bool moodChanged)
    {
        if (moodChanged)
        {
            // Back to calm: whatever fear clip was held stops; the next one-shot comes after a short rest.
            layer.Clip = null;
            layer.Loop = false;
            layer.NextIn = Between(1.0, 3.0);
        }
        if (layer.Clip is not null)
        {
            layer.Remaining -= dt;
            if (layer.Remaining <= 0.0)
            {
                layer.Clip = null;
                layer.NextIn = Between(minGap, maxGap);
            }
            return;
        }
        layer.NextIn -= dt;
        if (layer.NextIn > 0.0)
            return;
        for (var tries = 0; tries < pool.Length; tries++)
        {
            var clip = pool[layer.Cursor++ % pool.Length];
            if (Has(clip))
            {
                layer.Clip = clip;
                layer.Remaining = _lengthOf(clip);
                return;
            }
        }
        layer.NextIn = Between(minGap, maxGap);
    }

    private void UpdateHeld(Layer layer, string? clip, bool moodChanged)
    {
        _ = moodChanged;
        layer.Clip = clip is not null && Has(clip) ? clip : null;
        layer.Loop = true;
    }
}
