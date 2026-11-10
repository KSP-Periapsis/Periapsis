// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using System.Text.RegularExpressions;

namespace Periapsis.Sim.Updates;

/// <summary>
/// A build's calendar version (plan 641, plan 718): <c>YYYY.MM.DD.N</c>, the commit date and the number of commits made that day. Parsed from a release tag
/// (<c>v2026.10.25.3</c>, <c>v2026.10.25.3-a1b2c3d</c>) or from the build's display string (<c>2026.10.25.3 (a1b2c3d)</c>); the hash is ignored. Ordered by the four numbers.
/// </summary>
public readonly struct UpdateVersion : IComparable<UpdateVersion>, IEquatable<UpdateVersion>
{
    private static readonly Regex Pattern = new(@"^\s*v?(\d{4})\.(\d{1,2})\.(\d{1,2})\.(\d{1,5})(?:[\s\-\(].*)?$", RegexOptions.CultureInvariant);

    private static readonly Regex TagPattern = new(@"^v(\d{4})\.(\d{1,2})\.(\d{1,2})\.(\d{1,5})$", RegexOptions.CultureInvariant);

    /// <summary>
    /// Parses a release tag strictly: exactly <c>v&lt;yyyy&gt;.&lt;m&gt;.&lt;d&gt;.&lt;n&gt;</c> and nothing else. A tag with any suffix (<c>v2026.11.12.3-upscalers</c>) or another shape
    /// (<c>exp-upscalers-2026.11.12.3</c>) is not a plain release and is never offered on the Stable or Dev channel (plan 1602): a build from an experimental branch must not reach
    /// players who did not choose it. Use <see cref="TryParse"/> for the build's own display string, which carries a hash.
    /// </summary>
    public static bool TryParseTag(string? tag, out UpdateVersion version)
    {
        version = default;
        if (tag is null || !TagPattern.IsMatch(tag))
            return false;
        return TryParse(tag, out version);
    }

    public UpdateVersion(int year, int month, int day, int count)
    {
        Year = year;
        Month = month;
        Day = day;
        Count = count;
    }

    public int Year { get; }

    public int Month { get; }

    public int Day { get; }

    public int Count { get; }

    /// <summary>Parses a tag or display string; false for "dev", empty text and anything else not of the form.</summary>
    public static bool TryParse(string? text, out UpdateVersion version)
    {
        version = default;
        if (string.IsNullOrWhiteSpace(text))
            return false;
        var m = Pattern.Match(text);
        if (!m.Success)
            return false;
        var year = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
        var month = int.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture);
        var day = int.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture);
        var count = int.Parse(m.Groups[4].Value, CultureInfo.InvariantCulture);
        if (month is < 1 or > 12 || day is < 1 or > 31)
            return false;
        version = new UpdateVersion(year, month, day, count);
        return true;
    }

    /// <summary>True when the running build may be offered updates: it has a calendar version and no uncommitted changes (a "dev" or "-dirty" build is a developer's own).</summary>
    public static bool IsUpdatable(string? display) =>
        TryParse(display, out _) && display!.IndexOf("dirty", StringComparison.OrdinalIgnoreCase) < 0;

    public int CompareTo(UpdateVersion other)
    {
        var c = Year.CompareTo(other.Year);
        if (c != 0)
            return c;
        c = Month.CompareTo(other.Month);
        if (c != 0)
            return c;
        c = Day.CompareTo(other.Day);
        return c != 0 ? c : Count.CompareTo(other.Count);
    }

    public bool Equals(UpdateVersion other) => CompareTo(other) == 0;

    public override bool Equals(object? obj) => obj is UpdateVersion v && Equals(v);

    public override int GetHashCode() => HashCode.Combine(Year, Month, Day, Count);

    public static bool operator >(UpdateVersion a, UpdateVersion b) => a.CompareTo(b) > 0;

    public static bool operator <(UpdateVersion a, UpdateVersion b) => a.CompareTo(b) < 0;

    public static bool operator >=(UpdateVersion a, UpdateVersion b) => a.CompareTo(b) >= 0;

    public static bool operator <=(UpdateVersion a, UpdateVersion b) => a.CompareTo(b) <= 0;

    public static bool operator ==(UpdateVersion a, UpdateVersion b) => a.CompareTo(b) == 0;

    public static bool operator !=(UpdateVersion a, UpdateVersion b) => a.CompareTo(b) != 0;

    /// <summary>"YYYY.MM.DD.N", month and day padded to two digits.</summary>
    public override string ToString() =>
        string.Format(CultureInfo.InvariantCulture, "{0:D4}.{1:D2}.{2:D2}.{3}", Year, Month, Day, Count);
}

/// <summary>The channel the player follows: stable releases only, or every release including pre-releases (dev).</summary>
public enum UpdateChannel
{
    Stable = 0,
    Dev = 1,
}

/// <summary>The three desktop platforms a build is made for (ADR-015).</summary>
public enum UpdatePlatform
{
    Windows = 0,
    Linux = 1,
    MacOS = 2,
}

/// <summary>Per-platform facts of the release assets.</summary>
public static class UpdatePlatforms
{
    /// <summary>The platform this process runs on.</summary>
    public static UpdatePlatform Current =>
        System.Runtime.InteropServices.RuntimeInformation.IsOSPlatform(System.Runtime.InteropServices.OSPlatform.Windows) ? UpdatePlatform.Windows
        : System.Runtime.InteropServices.RuntimeInformation.IsOSPlatform(System.Runtime.InteropServices.OSPlatform.OSX) ? UpdatePlatform.MacOS
        : UpdatePlatform.Linux;

    /// <summary>The ending of the release asset for a platform: <c>periapsis-&lt;version&gt;-windows.zip</c>, <c>-linux.tar.gz</c>, <c>-macos.zip</c>.</summary>
    public static string AssetSuffix(UpdatePlatform platform) => platform switch
    {
        UpdatePlatform.Windows => "-windows.zip",
        UpdatePlatform.Linux => "-linux.tar.gz",
        _ => "-macos.zip",
    };

    /// <summary>The platform's name in <c>update-manifest.json</c>.</summary>
    public static string ManifestName(UpdatePlatform platform) => platform switch
    {
        UpdatePlatform.Windows => "windows",
        UpdatePlatform.Linux => "linux",
        _ => "macos",
    };

    /// <summary>The file name of the main executable inside the install folder (macOS: the bundle's folder name, the unit that is replaced).</summary>
    public static string MainExecutable(UpdatePlatform platform) => platform switch
    {
        UpdatePlatform.Windows => "Periapsis.exe",
        UpdatePlatform.Linux => "Periapsis.x86_64",
        _ => "Periapsis.app",
    };
}
