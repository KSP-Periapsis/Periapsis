using Periapsis.Data.Model;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Curves;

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
    /// is the name or ends in <c>/name</c>.
    /// </summary>
    public static (double X, double Y, double Z) SampleScale(
        AnimationClip clip, string targetName, double fraction, (double X, double Y, double Z) restScale)
    {
        var x = restScale.X;
        var y = restScale.Y;
        var z = restScale.Z;
        var time = clip.Duration * System.Math.Max(0.0, System.Math.Min(1.0, fraction));
        foreach (var curve in clip.Curves)
        {
            if (!TargetMatches(curve.TargetPath, targetName) || curve.Keys.Count == 0)
                continue;
            var value = Evaluate(curve, time);
            switch (curve.Property)
            {
                case LocalScaleX: x = value; break;
                case LocalScaleY: y = value; break;
                case LocalScaleZ: z = value; break;
            }
        }
        return (x, y, z);
    }

    private static bool TargetMatches(string path, string name) =>
        string.Equals(path, name, System.StringComparison.Ordinal)
        || path.EndsWith("/" + name, System.StringComparison.Ordinal);

    private static double Evaluate(AnimationCurve curve, double time)
    {
        var keys = new Keyframe[curve.Keys.Count];
        for (var i = 0; i < keys.Length; i++)
        {
            var k = curve.Keys[i];
            // A non-finite slope marks a stepped key; read it as flat (hold) — our choice, [H].
            var inSlope = float.IsFinite(k.InSlope) ? k.InSlope : 0.0;
            var outSlope = float.IsFinite(k.OutSlope) ? k.OutSlope : 0.0;
            keys[i] = Keyframe.Explicit(k.Time, k.Value, inSlope, outSlope);
        }
        return new HermiteCurve(keys).Evaluate(time);
    }
}
