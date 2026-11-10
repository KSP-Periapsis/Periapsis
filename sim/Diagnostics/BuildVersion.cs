// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Sim.Diagnostics;

/// <summary>
/// The version string of a build (plan 641): calendar versioning, "YYYY.MM.DD.N" (the build's commit date and the number of commits made that day), then the short git
/// hash in brackets, with "-dirty" after the hash when the working tree had uncommitted changes: <c>2026.10.25.3 (a1b2c3d)</c>. The game's name is not in it. A build made
/// without git (a source archive, no git on the path) reads "dev". This is the pure formatting; <see cref="BuildInfo"/> holds the values the build generated.
/// </summary>
public static class BuildVersion
{
    /// <summary>What a build without git information is called.</summary>
    public const string Fallback = "dev";

    /// <summary>
    /// The display version. <paramref name="date"/> is the commit date as "yyyy-MM-dd" (anything else, or null, gives <see cref="Fallback"/>); <paramref name="count"/> is the number of
    /// commits of that day (below 1 counts as 1); <paramref name="hash"/> is the short hash (null or empty leaves it out).
    /// </summary>
    public static string Format(string? date, int count, string? hash, bool dirty)
    {
        var calendar = Calendar(date, count);
        if (calendar is null)
            return Fallback;
        var tag = string.IsNullOrWhiteSpace(hash) ? (dirty ? "dirty" : "") : hash!.Trim() + (dirty ? "-dirty" : "");
        return tag.Length == 0 ? calendar : calendar + " (" + tag + ")";
    }

    /// <summary>"YYYY.MM.DD.N" for a commit date "yyyy-MM-dd" and a day's commit count, or null when the date is not of that form.</summary>
    public static string? Calendar(string? date, int count)
    {
        if (!IsDate(date))
            return null;
        var d = date!.Trim();
        return d.Substring(0, 4) + "." + d.Substring(5, 2) + "." + d.Substring(8, 2) + "." + System.Math.Max(1, count).ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>True for "yyyy-MM-dd" with a month 1 to 12 and a day 1 to 31 (what the build's git query gives).</summary>
    public static bool IsDate(string? text)
    {
        if (text is null)
            return false;
        var d = text.Trim();
        if (d.Length != 10 || d[4] != '-' || d[7] != '-')
            return false;
        for (var i = 0; i < d.Length; i++)
        {
            if (i is 4 or 7)
                continue;
            if (d[i] is < '0' or > '9')
                return false;
        }
        var month = (d[5] - '0') * 10 + (d[6] - '0');
        var day = (d[8] - '0') * 10 + (d[9] - '0');
        return month is >= 1 and <= 12 && day is >= 1 and <= 31;
    }
}

/// <summary>The version of this build, from the values the build generated from git (<c>eng/BuildVersion.targets</c>).</summary>
public static class BuildInfo
{
    /// <summary>The display version, "2026.10.25.3 (a1b2c3d)" (with "-dirty" after the hash for uncommitted changes), or "dev" when the build had no git.</summary>
    public static string Display { get; } = BuildVersion.Format(GeneratedBuild.Date, GeneratedBuild.Count, GeneratedBuild.Hash, GeneratedBuild.Dirty);

    /// <summary>
    /// Plan 1602: the experimental channel this build was made for (<c>upscalers</c>), or "" for an ordinary build (the weekly line, whose Stable or Dev membership is the release's flag, and a local
    /// build). CI passes it as the <c>PeriapsisChannel</c> property (or the <c>PERIAPSIS_CHANNEL</c> environment variable); anything that is not a well-formed id is "".
    /// </summary>
    public static string Channel => GeneratedBuild.Channel;

    /// <summary>The display version with the channel after it when the build belongs to an experimental channel: "2026.11.12.3 (a1b2c3d), channel upscalers".</summary>
    public static string DisplayWithChannel => Channel.Length == 0 ? Display : Display + ", channel " + Channel;

    /// <summary>The calendar part alone ("2026.10.25.3"), or "dev".</summary>
    public static string Calendar { get; } = BuildVersion.Calendar(GeneratedBuild.Date, GeneratedBuild.Count) ?? BuildVersion.Fallback;

    /// <summary>The short git hash, or "" when the build had none.</summary>
    public static string Hash => GeneratedBuild.Hash;

    /// <summary>True when the working tree had uncommitted changes at build time.</summary>
    public static bool Dirty => GeneratedBuild.Dirty;

    /// <summary>
    /// Plan 718: the read-only repository token the updater sends while the repository is private, or "" (the update check is then anonymous). It comes from the CI secret
    /// <c>UPDATE_READ_TOKEN</c> at build time and is never committed; it is never logged, never stored in settings and is scrubbed from bug reports (<see cref="BugReport.ScrubPaths"/>).
    /// </summary>
    public static string UpdateToken => GeneratedBuild.UpdateToken;
}
