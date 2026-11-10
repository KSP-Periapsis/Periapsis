// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using System.Text.RegularExpressions;

namespace Periapsis.Data.Settings;

/// <summary>
/// The updater's preferences (plan 718, 1602), kept in the Godot head's <see cref="HeadSettings"/> section under <c>updates.*</c> keys: whether the game checks for a newer build when it
/// starts (on by default; the opt-out), the channel followed (<c>stable</c> by default, <c>dev</c>, or the id of an experimental channel), the newest version the player declined (it is not asked
/// about again; a newer one is), and when the last check was made (a check is made at most every 12 hours). Pure data over <see cref="HeadSettings"/>; a hand-edited file cannot make an
/// unknown value: anything that is not a well-formed channel id reads as <c>stable</c>.
/// </summary>
public sealed class UpdateSettings
{
    /// <summary>The longest time between two start-up checks.</summary>
    public static readonly TimeSpan CheckInterval = TimeSpan.FromHours(12);

    private const string EnabledKey = "updates.enabled";
    private const string ChannelKey = "updates.channel";
    private const string DeclinedKey = "updates.declinedVersion";
    private const string LastCheckKey = "updates.lastCheckUtc";

    // The same shape as Periapsis.Sim.Updates.UpdateChannelId (the data layer cannot reference the sim): lower-case letters, digits and hyphens, at most 32 characters.
    private static readonly Regex ChannelPattern = new(@"^[a-z0-9][a-z0-9\-]{0,31}$", RegexOptions.CultureInvariant);

    /// <summary>True when the game checks for updates at start. On by default.</summary>
    public bool CheckAtStart { get; init; } = true;

    /// <summary>The channel followed: <c>stable</c> (the default), <c>dev</c> (every release, including pre-releases) or the id of an experimental channel.</summary>
    public string Channel { get; init; } = "stable";

    /// <summary>True for the dev channel. Kept for callers that only know the two release lines; use <see cref="Channel"/>.</summary>
    public bool DevChannel => Channel == "dev";

    /// <summary>True when an experimental channel is followed (neither <c>stable</c> nor <c>dev</c>).</summary>
    public bool ExperimentalChannel => Channel is not ("stable" or "dev");

    /// <summary>The newest version the player said No to, or "" for none.</summary>
    public string DeclinedVersion { get; init; } = "";

    /// <summary>When the last start-up check was made (UTC), or null.</summary>
    public DateTime? LastCheckUtc { get; init; }

    /// <summary>What a stored or typed channel text means: trimmed and lower-case; <c>stable</c> for empty or malformed text.</summary>
    public static string NormalizeChannel(string? text)
    {
        var id = (text ?? "").Trim().ToLowerInvariant();
        return ChannelPattern.IsMatch(id) ? id : "stable";
    }

    /// <summary>The preferences held by a head section (defaults for a missing one or a missing key).</summary>
    public static UpdateSettings FromHead(HeadSettings? head)
    {
        if (head is null)
            return new UpdateSettings();
        DateTime? last = null;
        if (DateTime.TryParse(head.Get(LastCheckKey), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var parsed))
            last = parsed;
        return new UpdateSettings
        {
            CheckAtStart = head.Get(EnabledKey) != "0",
            Channel = NormalizeChannel(head.Get(ChannelKey)),
            DeclinedVersion = head.Get(DeclinedKey) ?? "",
            LastCheckUtc = last,
        };
    }

    /// <summary>A copy with the start-up check switched on or off.</summary>
    public UpdateSettings WithCheckAtStart(bool on) => new() { CheckAtStart = on, Channel = Channel, DeclinedVersion = DeclinedVersion, LastCheckUtc = LastCheckUtc };

    /// <summary>A copy following the dev channel (true) or the stable one.</summary>
    public UpdateSettings WithDevChannel(bool dev) => WithChannel(dev ? "dev" : "stable");

    /// <summary>
    /// A copy following <paramref name="channel"/> (normalised: malformed text is <c>stable</c>). Changing the channel clears the declined version: declining a Dev build must not hide a build of the
    /// channel chosen next.
    /// </summary>
    public UpdateSettings WithChannel(string? channel)
    {
        var id = NormalizeChannel(channel);
        return new UpdateSettings { CheckAtStart = CheckAtStart, Channel = id, DeclinedVersion = id == Channel ? DeclinedVersion : "", LastCheckUtc = LastCheckUtc };
    }

    /// <summary>A copy that has declined <paramref name="version"/> (a calendar version text).</summary>
    public UpdateSettings WithDeclined(string version) => new() { CheckAtStart = CheckAtStart, Channel = Channel, DeclinedVersion = version, LastCheckUtc = LastCheckUtc };

    /// <summary>A copy with the time of the last check.</summary>
    public UpdateSettings WithLastCheck(DateTime utc) => new() { CheckAtStart = CheckAtStart, Channel = Channel, DeclinedVersion = DeclinedVersion, LastCheckUtc = utc };

    /// <summary>True when a start-up check is due: enabled, and none was made in the last <see cref="CheckInterval"/>.</summary>
    public bool CheckDue(DateTime nowUtc) => CheckAtStart && (LastCheckUtc is null || nowUtc - LastCheckUtc.Value >= CheckInterval || LastCheckUtc.Value > nowUtc);

    /// <summary><paramref name="head"/> with these preferences written into it, its other keys carried across.</summary>
    public HeadSettings ToHead(HeadSettings? head) => (head ?? HeadSettings.Empty)
        .With(EnabledKey, CheckAtStart ? "1" : "0")
        .With(ChannelKey, Channel)
        .With(DeclinedKey, DeclinedVersion)
        .With(LastCheckKey, LastCheckUtc is { } t ? t.ToString("o", CultureInfo.InvariantCulture) : "");
}
