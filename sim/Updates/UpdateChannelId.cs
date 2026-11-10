// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using System.Text.RegularExpressions;

namespace Periapsis.Sim.Updates;

/// <summary>
/// Channel ids (plan 1602). A player follows a channel: <c>stable</c>, <c>dev</c> (the two release lines) or a named experimental channel (<c>upscalers</c>, <c>pr-1234</c>). An experimental
/// id is lower-case letters, digits and hyphens (at most 32 characters, starting with a letter or digit); <c>stable</c> and <c>dev</c> are reserved. An experimental channel's release is tagged
/// <c>exp-&lt;id&gt;-&lt;yyyy&gt;.&lt;m&gt;.&lt;d&gt;.&lt;n&gt;</c>, which neither the plain tag rule (<see cref="UpdateVersion.TryParseTag"/>) nor the older, lenient pattern of builds already out there accepts, so
/// no Stable or Dev player is offered it.
/// </summary>
public static class UpdateChannelId
{
    public const string Stable = "stable";

    public const string Dev = "dev";

    /// <summary>The prefix of an experimental channel's release tag.</summary>
    public const string TagPrefix = "exp-";

    public const int MaxLength = 32;

    private static readonly Regex IdPattern = new(@"^[a-z0-9][a-z0-9\-]{0,31}$", RegexOptions.CultureInvariant);

    private static readonly Regex ExperimentalTag = new(@"^exp-([a-z0-9][a-z0-9\-]{0,31})-(\d{4})\.(\d{1,2})\.(\d{1,2})\.(\d{1,5})$", RegexOptions.CultureInvariant);

    /// <summary>True for <c>stable</c> and <c>dev</c> (ignoring case).</summary>
    public static bool IsReserved(string? id) =>
        string.Equals(id, Stable, StringComparison.OrdinalIgnoreCase) || string.Equals(id, Dev, StringComparison.OrdinalIgnoreCase);

    /// <summary>True for a well-formed experimental id (not reserved).</summary>
    public static bool IsExperimental(string? id) => id is not null && IdPattern.IsMatch(id) && !IsReserved(id);

    /// <summary>True for any id a settings file may hold: stable, dev or a well-formed experimental id.</summary>
    public static bool IsValid(string? id) => id is not null && IdPattern.IsMatch(id);

    /// <summary>What a file holds, as an id: trimmed, lower-case; "stable" for null, empty or malformed text. <c>stable</c> and <c>dev</c> stay as they are.</summary>
    public static string Normalize(string? text)
    {
        var id = (text ?? "").Trim().ToLowerInvariant();
        return IdPattern.IsMatch(id) ? id : Stable;
    }

    /// <summary>The typed channel code as an experimental id, or null when it is not one (empty, malformed, or a reserved name).</summary>
    public static string? FromCode(string? code)
    {
        var id = (code ?? "").Trim().ToLowerInvariant();
        return IsExperimental(id) ? id : null;
    }

    /// <summary>Parses <c>exp-&lt;id&gt;-&lt;yyyy&gt;.&lt;m&gt;.&lt;d&gt;.&lt;n&gt;</c>; false for any other tag or a reserved id.</summary>
    public static bool TryParseTag(string? tag, out string id, out UpdateVersion version)
    {
        id = "";
        version = default;
        if (tag is null)
            return false;
        var m = ExperimentalTag.Match(tag);
        if (!m.Success || IsReserved(m.Groups[1].Value))
            return false;
        if (!UpdateVersion.TryParse(
                string.Format(CultureInfo.InvariantCulture, "{0}.{1}.{2}.{3}", m.Groups[2].Value, m.Groups[3].Value, m.Groups[4].Value, m.Groups[5].Value), out version))
            return false;
        id = m.Groups[1].Value;
        return true;
    }

    /// <summary>The tag CI gives an experimental channel's release.</summary>
    public static string TagFor(string id, UpdateVersion version) => TagPrefix + id + "-" + version.ToString();
}
