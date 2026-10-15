// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Model;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Curves;
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Presentation;

/// <summary>Which deploy clip a canopy is posed from (plan 054).</summary>
public enum ChuteCanopyClip
{
    /// <summary>Canopy hidden; no clip.</summary>
    None = 0,

    /// <summary>The module's <c>semiDeployedAnimation</c>.</summary>
    Semi = 1,

    /// <summary>The module's <c>fullyDeployedAnimation</c>.</summary>
    Full = 2,
}

/// <summary>
/// Pure presentation of one chute from its sim state (plan 054): whether the cap and canopy show,
/// and which clip the canopy is posed from at what fraction of its length. Unity-free, so the phase
/// table is tested here and the renderer only applies it.
/// </summary>
/// <param name="CapVisible">The cap shows only while the chute is packed.</param>
/// <param name="CanopyVisible">The canopy shows from the start of semi-deploy until cut.</param>
/// <param name="Clip">The clip that poses the canopy.</param>
/// <param name="ClipFraction">0..1 through <paramref name="Clip"/>; 1 in the settled phases.</param>
public readonly record struct ChuteCanopyPose(
    bool CapVisible,
    bool CanopyVisible,
    ChuteCanopyClip Clip,
    double ClipFraction)
{
    /// <summary>
    /// The plan's phase table. <see cref="ParachuteState.DeployFraction"/> maps linearly onto clip
    /// time; that mapping is our own choice (plan 054 Risk), the sim's timing is plan 050's.
    /// </summary>
    public static ChuteCanopyPose From(ParachuteState state)
    {
        var f = state.DeployFraction;
        if (f < 0) f = 0;
        if (f > 1) f = 1;
        return state.Phase switch
        {
            ParachutePhase.SemiDeploying => new ChuteCanopyPose(false, true, ChuteCanopyClip.Semi, f),
            ParachutePhase.SemiDeployed => new ChuteCanopyPose(false, true, ChuteCanopyClip.Semi, 1.0),
            ParachutePhase.Deploying => new ChuteCanopyPose(false, true, ChuteCanopyClip.Full, f),
            ParachutePhase.Deployed => new ChuteCanopyPose(false, true, ChuteCanopyClip.Full, 1.0),
            ParachutePhase.Cut => new ChuteCanopyPose(false, false, ChuteCanopyClip.None, 0.0),
            _ => new ChuteCanopyPose(true, false, ChuteCanopyClip.None, 0.0),
        };
    }

    /// <summary>Byte-matched property literals the chute clips carry (docs/02 §8.10).</summary>
    public const string LocalScaleX = "m_LocalScale.x";
    public const string LocalScaleY = "m_LocalScale.y";
    public const string LocalScaleZ = "m_LocalScale.z";

    /// <summary>
    /// Sample the local scale a clip gives the transform named <paramref name="targetName"/> at
    /// <paramref name="fraction"/> of the clip's length, on our own Hermite evaluator. Components the
    /// clip does not animate keep <paramref name="restScale"/>. A curve matches when its target path
    /// is the name or ends in <c>/name</c>. Delegates to <see cref="ClipPose.SampleScale"/>.
    /// </summary>
    public static (double X, double Y, double Z) SampleScale(
        AnimationClip clip, string targetName, double fraction, (double X, double Y, double Z) restScale)
        => ClipPose.SampleScale(clip, targetName, fraction, restScale);

    /// <summary>Below this airspeed the canopy holds its last direction (m/s).</summary>
    public const double HoldBelowAirspeed = 1.0;

    /// <summary>Airflow smoothing rate, 1/s (exponential).</summary>
    public const double TurnRate = 4.0;

    /// <summary>
    /// The direction the open canopy trails (plan 054, moved here by plan 265): the surface-relative airflow, smoothed by an
    /// exponential slerp, held below <see cref="HoldBelowAirspeed"/>. Null until the first usable airflow.
    /// </summary>
    /// <param name="previous">The trail direction of the last frame, or null.</param>
    /// <param name="airflow">Direction the air moves past the vessel (any frame, the result stays in it), or null.</param>
    /// <param name="airspeed">Surface-relative airspeed, m/s.</param>
    /// <param name="deltaTime">Frame time, s.</param>
    public static Vec3? TrailDirection(Vec3? previous, Vec3? airflow, double airspeed, double deltaTime)
    {
        if (airflow is not { } raw || airspeed < HoldBelowAirspeed || raw.SqrMagnitude <= 1e-6)
            return previous;
        var flow = raw.Normalized;
        if (previous is not { } last)
            return flow;
        var k = 1.0 - System.Math.Exp(-TurnRate * System.Math.Max(0.0, deltaTime));
        return Slerp(last, flow, k).Normalized;
    }

    /// <summary>Spherical interpolation of two unit vectors.</summary>
    public static Vec3 Slerp(Vec3 a, Vec3 b, double t)
    {
        var dot = System.Math.Clamp(Vec3.Dot(a, b), -1.0, 1.0);
        var omega = System.Math.Acos(dot);
        if (omega < 1e-6)
            return b;
        var s = System.Math.Sin(omega);
        return (a * System.Math.Sin((1.0 - t) * omega) + b * System.Math.Sin(t * omega)) / s;
    }
}
