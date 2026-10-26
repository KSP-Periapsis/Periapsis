// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Data.Physics;

/// <summary>
/// Plan 668: the crew g-load keys of <c>Physics.cfg</c> (each with the key's own comment), [C] as config values. The formula that joins them is not in the data; the sim's
/// <c>CrewGLoadRules</c> states it and labels it. Defaults are the reference install's values, used by a config (a fixture) that does not carry the keys.
/// </summary>
/// <param name="Offset"><c>kerbalGOffset</c> (900): "the offset to the G increment for kerbals".</param>
/// <param name="Power"><c>kerbalGPower</c> (4): "the exponent applied to the current G force".</param>
/// <param name="DecayPower"><c>kerbalGDecayPower</c> (2): "the further exponent applied to the increment when it is negative".</param>
/// <param name="Clamp"><c>kerbalGClamp</c> (20): "G forces above this are clamped to this for kerbal Gs".</param>
/// <param name="BraveMultiplier"><c>kerbalGBraveMult</c> (1.5): "the multiplier to thresholds based on kerbal courage".</param>
/// <param name="BadassMultiplier"><c>kerbalGBadMult</c> (1.5): "the multiplier to thresholds based on kerbal badS".</param>
/// <param name="WarnThreshold"><c>kerbalGThresholdWarn</c> (30000): "the threshold beyond which a warning is shown".</param>
/// <param name="LossThreshold"><c>kerbalGThresholdLOC</c> (60000): "the threshold beyond which the kerbal loses consciousness".</param>
/// <param name="LossBaseSeconds"><c>kerbalGLOCBaseTime</c> (3): "the base time in seconds a kerbal loses consciousness".</param>
/// <param name="LossTimeMultiplier"><c>kerbalGLOCTimeMult</c> (0.0001): "multiplier to the current G experienced increment applied to unconscious time".</param>
/// <param name="LossMaxTimeIncrement"><c>kerbalGLOCMaxTimeIncrement</c> (1.5): "maximum time per second a kerbal's unconscious time can be incremented".</param>
/// <param name="ClampGExperienced"><c>kerbalGClampGExperienced</c> (True): g experienced is clamped to the loss threshold and unconscious time builds up.</param>
public sealed record KerbalGSettings(
    double Offset = 900.0,
    double Power = 4.0,
    double DecayPower = 2.0,
    double Clamp = 20.0,
    double BraveMultiplier = 1.5,
    double BadassMultiplier = 1.5,
    double WarnThreshold = 30000.0,
    double LossThreshold = 60000.0,
    double LossBaseSeconds = 3.0,
    double LossTimeMultiplier = 0.0001,
    double LossMaxTimeIncrement = 1.5,
    bool ClampGExperienced = true)
{
    /// <summary>Reads the keys through <paramref name="read"/> (key, default), the file reader of <see cref="PhysicsConfig"/>.</summary>
    public static KerbalGSettings FromReader(System.Func<string, double, double> read, bool? clampGExperienced)
    {
        var d = new KerbalGSettings();
        return new KerbalGSettings(
            read("kerbalGOffset", d.Offset), read("kerbalGPower", d.Power), read("kerbalGDecayPower", d.DecayPower), read("kerbalGClamp", d.Clamp),
            read("kerbalGBraveMult", d.BraveMultiplier), read("kerbalGBadMult", d.BadassMultiplier), read("kerbalGThresholdWarn", d.WarnThreshold),
            read("kerbalGThresholdLOC", d.LossThreshold), read("kerbalGLOCBaseTime", d.LossBaseSeconds), read("kerbalGLOCTimeMult", d.LossTimeMultiplier),
            read("kerbalGLOCMaxTimeIncrement", d.LossMaxTimeIncrement), clampGExperienced ?? d.ClampGExperienced);
    }
}
