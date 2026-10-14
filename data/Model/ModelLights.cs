// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Linq;

namespace Periapsis.Data.Model;

/// <summary>Light helpers over an extracted model (plan 124, docs/02 §8.8.3).</summary>
public static class ModelLights
{
    public const string IntensityProperty = "m_Intensity";

    /// <summary>
    /// The intensity a light has when lit. The stored tag-23 intensity is the authored base; a part whose light
    /// animation (the clip <paramref name="clipName"/>) carries an <c>m_Intensity</c> curve on the light's object
    /// dims it from that curve, so its lit value is the curve's final key. Falls back to the stored value when the
    /// clip is absent or has no such curve [H] (the gear lights are in that case: stored 0.65 to 0.80).
    /// </summary>
    public static float LitIntensity(ModelExtract model, string lightObjectName, string? clipName, float stored)
    {
        Guard.ThrowIfNull(model);
        if (string.IsNullOrEmpty(clipName) || string.IsNullOrEmpty(lightObjectName))
            return stored;
        foreach (var anim in model.Animations)
        foreach (var clip in anim.Clips)
        {
            if (!string.Equals(clip.Name, clipName, StringComparison.Ordinal))
                continue;
            foreach (var curve in clip.Curves)
            {
                if (curve.Kind != AnimationCurveKind.Component
                    || !string.Equals(curve.Property, IntensityProperty, StringComparison.Ordinal)
                    || curve.Keys.Count == 0)
                    continue;
                var target = curve.TargetPath.Split('/').Last();
                if (!string.Equals(target, lightObjectName, StringComparison.Ordinal))
                    continue;
                var last = curve.Keys[0];
                for (var i = 1; i < curve.Keys.Count; i++)
                    if (curve.Keys[i].Time >= last.Time) last = curve.Keys[i];
                return float.IsFinite(last.Value) ? last.Value : stored;
            }
        }
        return stored;
    }
}
