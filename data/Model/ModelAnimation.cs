// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;

namespace Periapsis.Data.Model;

/// <summary>
/// A decoded tag-2 animation chunk (docs/02 §8.10). Contains one or more named clips, each with
/// curves targeting transform paths and properties, plus the default clip name.
/// </summary>
public sealed class ModelAnimation
{
    public ModelAnimation(
        IReadOnlyList<AnimationClip> clips,
        string defaultClipName,
        string ownerPath = "")
    {
        Clips = clips ?? Array.Empty<AnimationClip>();
        DefaultClipName = defaultClipName ?? string.Empty;
        OwnerPath = ownerPath ?? string.Empty;
    }

    /// <summary>All clips decoded from the chunk.</summary>
    public IReadOnlyList<AnimationClip> Clips { get; }

    /// <summary>Default clip name (may be empty). The clip the model starts with.</summary>
    public string DefaultClipName { get; }

    /// <summary>
    /// Hierarchy path of the object that carries this animation chunk (docs/02 §8.10,
    /// docs/21 §8.9). Curve target paths are relative to this object. Empty means the
    /// chunk was carried by the root object.
    /// </summary>
    public string OwnerPath { get; }

    /// <summary>Find a clip by name (ordinal), or null.</summary>
    public AnimationClip? FindClip(string name)
    {
        for (var i = 0; i < Clips.Count; i++)
            if (string.Equals(Clips[i].Name, name, System.StringComparison.Ordinal))
                return Clips[i];
        return null;
    }
}

/// <summary>
/// A single animation clip: a name and a list of curves. Each curve targets a transform path
/// and property with time-keyed values.
/// </summary>
public sealed class AnimationClip
{
    public AnimationClip(
        string name,
        IReadOnlyList<AnimationCurve> curves)
    {
        Name = name ?? string.Empty;
        Curves = curves ?? Array.Empty<AnimationCurve>();
    }

    /// <summary>Clip name (e.g. "Deploy", "semiDeploySmall"). May be empty.</summary>
    public string Name { get; }

    /// <summary>Curves in this clip.</summary>
    public IReadOnlyList<AnimationCurve> Curves { get; }

    /// <summary>Last keyframe time across all curves, or 0 if no keys.</summary>
    public double Duration
    {
        get
        {
            var max = 0.0;
            for (var i = 0; i < Curves.Count; i++)
            {
                var keys = Curves[i].Keys;
                if (keys.Count > 0)
                {
                    var t = keys[keys.Count - 1].Time;
                    if (t > max) max = t;
                }
            }
            return max;
        }
    }
}

/// <summary>
/// Target kind of an animation curve (docs/21 §1.1). Word 0 of the per-curve 3-word block.
/// </summary>
public enum AnimationCurveKind : uint
{
    /// <summary>Transform curve: m_LocalRotation.*, m_LocalPosition.*, m_LocalScale.*.</summary>
    Transform = 0,

    /// <summary>Material property curve: _EmissiveColor.*, _Color.*, etc.</summary>
    Material = 1,

    /// <summary>Other component curve: m_Intensity, m_Enabled, m_Color.* (light, renderer).</summary>
    Component = 2,
}

/// <summary>
/// A single animation curve: targets a transform path and property with keyframes.
/// The target path is a hierarchy path relative to the animated object (may be empty = self).
/// The property is a Unity property string (e.g. "localScale.x", "_EmissiveColor.r").
/// </summary>
public sealed class AnimationCurve
{
    public AnimationCurve(
        string targetPath,
        string property,
        IReadOnlyList<AnimationKeyframe> keys,
        AnimationCurveKind kind = AnimationCurveKind.Transform)
    {
        TargetPath = targetPath ?? string.Empty;
        Property = property ?? string.Empty;
        Keys = keys ?? Array.Empty<AnimationKeyframe>();
        Kind = kind;
    }

    /// <summary>Hierarchy path of the target transform (empty = this object).</summary>
    public string TargetPath { get; }

    /// <summary>Property name (byte-matched literal from the .mu file).</summary>
    public string Property { get; }

    /// <summary>Keyframes in time order.</summary>
    public IReadOnlyList<AnimationKeyframe> Keys { get; }

    /// <summary>Target kind (word 0 of the 3-word block): transform, material or component.</summary>
    public AnimationCurveKind Kind { get; }
}

/// <summary>
/// A single keyframe in an animation curve. Five fields matching the Unity .mu format:
/// time, value, inSlope, outSlope, tangentMode.
/// </summary>
public readonly record struct AnimationKeyframe(
    float Time,
    float Value,
    float InSlope,
    float OutSlope,
    uint TangentMode);
