// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Config;

namespace Periapsis.Data.Parts;

/// <summary>
/// The speeds and helmet limits the person outside's part declares in its <c>KerbalEVA</c> module (plan 395). Every number is read from the install's
/// part config; none is chosen here. What each key means is a reading: the speeds are in the module's own scale (our walk is a different base, so only
/// their ratio is used), the helmet limits are the ambient pressure in atm and the air temperature in K at which the helmet may come off, and each has a
/// margin that this project reads as the hysteresis between "may come off" and "must go back on" <c>[H]</c>.
/// </summary>
/// <param name="WalkSpeed"><c>walkSpeed</c>.</param>
/// <param name="StrafeSpeed"><c>strafeSpeed</c>.</param>
/// <param name="RunSpeed"><c>runSpeed</c>.</param>
/// <param name="HelmetMinSafePressureAtm"><c>helmetOffMinSafePressureAtm</c>.</param>
/// <param name="HelmetMinSafeTempK"><c>helmetOffMinSafeTempK</c>.</param>
/// <param name="HelmetMaxSafeTempK"><c>helmetOffMaxSafeTempK</c>.</param>
/// <param name="HelmetPressureMarginAtm"><c>helmetOffMinSafePressureAtmMargin</c>.</param>
/// <param name="HelmetMinTempMarginK"><c>helmetOffMinSafeTempKMargin</c>.</param>
/// <param name="HelmetMaxTempMarginK"><c>helmetOffMaxSafeTempKMargin</c>.</param>
public readonly record struct EvaSuitSpec(
    double WalkSpeed,
    double StrafeSpeed,
    double RunSpeed,
    double HelmetMinSafePressureAtm,
    double HelmetMinSafeTempK,
    double HelmetMaxSafeTempK,
    double HelmetPressureMarginAtm,
    double HelmetMinTempMarginK,
    double HelmetMaxTempMarginK)
{
    /// <summary>Plan 442: <c>stumbleThreshold</c>, the impact speed (m/s, read as the closing speed along the surface normal) above which the person goes limp. [P]; the default is the install's 3.5.</summary>
    public double StumbleThreshold { get; init; } = 3.5;

    /// <summary>Plan 442: <c>recoverThreshold</c>, the speed (m/s) under which a limp person counts as at rest. [P]; the default is the install's 0.6.</summary>
    public double RecoverThreshold { get; init; } = 0.6;

    /// <summary>Plan 442: <c>recoverTime</c>, seconds at rest before they stand up. [P]; the default is the install's 3.</summary>
    public double RecoverTime { get; init; } = 3.0;

    /// <summary>The module's name in the part config.</summary>
    public const string ModuleName = "KerbalEVA";

    /// <summary>Run speed over walk speed.</summary>
    public double RunRatio => WalkSpeed > 0 ? RunSpeed / WalkSpeed : 1.0;

    /// <summary>
    /// True when the helmet may be taken off in air of <paramref name="pressureAtm"/> and <paramref name="temperatureK"/> (null: not known, taken as safe
    /// when the pressure is): the pressure is at least the minimum plus its margin and the temperature lies inside the range shrunk by its margins.
    /// </summary>
    public bool MayRemoveHelmet(double pressureAtm, double? temperatureK) =>
        pressureAtm >= HelmetMinSafePressureAtm + HelmetPressureMarginAtm
        && (temperatureK is not { } t || (t >= HelmetMinSafeTempK + HelmetMinTempMarginK && t <= HelmetMaxSafeTempK - HelmetMaxTempMarginK));

    /// <summary>True when the helmet must be on: the pressure is below the minimum or the temperature outside the range.</summary>
    public bool MustWearHelmet(double pressureAtm, double? temperatureK) =>
        pressureAtm < HelmetMinSafePressureAtm
        || (temperatureK is { } t && (t < HelmetMinSafeTempK || t > HelmetMaxSafeTempK));

    /// <summary>Why the helmet cannot come off now ("no air", "air too thin", "too cold", "too hot"); null when it can.</summary>
    public string? WhyNotRemoveHelmet(double pressureAtm, double? temperatureK)
    {
        if (pressureAtm <= 0)
            return "no air";
        if (pressureAtm < HelmetMinSafePressureAtm + HelmetPressureMarginAtm)
            return "air too thin";
        if (temperatureK is { } t)
        {
            if (t < HelmetMinSafeTempK + HelmetMinTempMarginK)
                return "too cold";
            if (t > HelmetMaxSafeTempK - HelmetMaxTempMarginK)
                return "too hot";
        }
        return null;
    }

    /// <summary>The keys from the first <c>kerbalEVA*</c> part (ordinal order) whose <c>KerbalEVA</c> module carries them all; false when none does.</summary>
    public static bool TryRead(IReadOnlyList<PartDefinition> parts, out EvaSuitSpec spec)
    {
        Guard.ThrowIfNull(parts);
        spec = default;
        foreach (var part in parts.Where(p => p.Name.StartsWith("kerbalEVA", StringComparison.Ordinal)).OrderBy(p => p.Name, StringComparer.Ordinal))
        {
            if (TryRead(part, out spec))
                return true;
        }
        return false;
    }

    /// <summary>The keys of one part's <c>KerbalEVA</c> module; false when it has none or a key is missing.</summary>
    public static bool TryRead(PartDefinition part, out EvaSuitSpec spec)
    {
        Guard.ThrowIfNull(part);
        spec = default;
        foreach (var node in part.SourceNode.Nodes)
        {
            if (!string.Equals(node.Name, "MODULE", StringComparison.Ordinal))
                continue;
            var names = node.GetValues("name");
            if (names.Count == 0 || !string.Equals(names[0], ModuleName, StringComparison.Ordinal))
                continue;
            if (Get(node, "walkSpeed", out var walk) && Get(node, "strafeSpeed", out var strafe) && Get(node, "runSpeed", out var run)
                && Get(node, "helmetOffMinSafePressureAtm", out var pressure) && Get(node, "helmetOffMinSafeTempK", out var minTemp)
                && Get(node, "helmetOffMaxSafeTempK", out var maxTemp) && Get(node, "helmetOffMinSafePressureAtmMargin", out var pressureMargin)
                && Get(node, "helmetOffMinSafeTempKMargin", out var minMargin) && Get(node, "helmetOffMaxSafeTempKMargin", out var maxMargin))
            {
                spec = new EvaSuitSpec(walk, strafe, run, pressure, minTemp, maxTemp, pressureMargin, minMargin, maxMargin);
                if (Get(node, "stumbleThreshold", out var stumble) && stumble > 0)
                    spec = spec with { StumbleThreshold = stumble };
                if (Get(node, "recoverThreshold", out var recoverSpeed) && recoverSpeed > 0)
                    spec = spec with { RecoverThreshold = recoverSpeed };
                if (Get(node, "recoverTime", out var recoverTime) && recoverTime > 0)
                    spec = spec with { RecoverTime = recoverTime };
                return true;
            }
        }
        return false;
    }

    private static bool Get(ConfigNode node, string key, out double value)
    {
        value = 0;
        var values = node.GetValues(key);
        return values.Count > 0 && double.TryParse(values[0], System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture, out value);
    }
}
