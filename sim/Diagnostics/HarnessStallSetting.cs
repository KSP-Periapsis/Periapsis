// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;

namespace Periapsis.Sim.Diagnostics;

/// <summary>
/// The editor harness's stall watchdog limit (plan 1924): seconds of wall time with no frame before the run is ended. The
/// <c>-harness-stall &lt;seconds&gt;</c> argument wins over the <c>PERIAPSIS_HARNESS_STALL_S</c> environment variable, which wins over the
/// default of 90 s. A value that is not a positive finite number is ignored.
/// </summary>
public static class HarnessStallSetting
{
    /// <summary>The limit when neither the argument nor the environment variable gives a usable value.</summary>
    public const double DefaultSeconds = 90.0;

    /// <summary>The command-line argument that sets the limit.</summary>
    public const string ArgName = "-harness-stall";

    /// <summary>The environment variable that sets the limit.</summary>
    public const string EnvironmentName = "PERIAPSIS_HARNESS_STALL_S";

    /// <summary>The limit for a run, from its user arguments and the environment variable's text (null when unset).</summary>
    public static double Resolve(IReadOnlyList<string> args, string? environmentValue)
    {
        var fromArgs = ArgValue(args);
        if (TryParsePositive(fromArgs, out var seconds))
            return seconds;
        return TryParsePositive(environmentValue, out var fromEnvironment) ? fromEnvironment : DefaultSeconds;
    }

    /// <summary>Parses a positive, finite number in the invariant culture.</summary>
    public static bool TryParsePositive(string? text, out double seconds)
    {
        seconds = 0;
        if (string.IsNullOrWhiteSpace(text))
            return false;
        if (!double.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var value))
            return false;
        if (double.IsNaN(value) || double.IsInfinity(value) || value <= 0)
            return false;
        seconds = value;
        return true;
    }

    private static string? ArgValue(IReadOnlyList<string> args)
    {
        for (var i = 0; i < args.Count - 1; i++)
        {
            if (string.Equals(args[i], ArgName, System.StringComparison.OrdinalIgnoreCase))
                return args[i + 1];
        }
        return null;
    }
}
