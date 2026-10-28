// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;

namespace Periapsis.Data.Settings;

/// <summary>
/// The updater's preferences (plan 718), kept in the Godot head's <see cref="HeadSettings"/> section under <c>updates.*</c> keys: whether the game checks for a newer build when it
/// starts (on by default; the opt-out), the channel followed (stable by default, or dev), the newest version the player declined (it is not asked about again; a newer one is), and when the
/// last check was made (a check is made at most every 12 hours). Pure data over <see cref="HeadSettings"/>; a hand-edited file cannot make an unknown value.
/// </summary>
public sealed class UpdateSettings
{
    /// <summary>The longest time between two start-up checks.</summary>
    public static readonly TimeSpan CheckInterval = TimeSpan.FromHours(12);

    private const string EnabledKey = "updates.enabled";
    private const string ChannelKey = "updates.channel";
    private const string DeclinedKey = "updates.declinedVersion";
    private const string LastCheckKey = "updates.lastCheckUtc";

    /// <summary>True when the game checks for updates at start. On by default.</summary>
    public bool CheckAtStart { get; init; } = true;

    /// <summary>True for the dev channel (every release, including pre-releases); false for stable. Stable by default.</summary>
    public bool DevChannel { get; init; }

    /// <summary>The newest version the player said No to, or "" for none.</summary>
    public string DeclinedVersion { get; init; } = "";

    /// <summary>When the last start-up check was made (UTC), or null.</summary>
    public DateTime? LastCheckUtc { get; init; }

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
            DevChannel = string.Equals(head.Get(ChannelKey), "dev", StringComparison.OrdinalIgnoreCase),
            DeclinedVersion = head.Get(DeclinedKey) ?? "",
            LastCheckUtc = last,
        };
    }

    /// <summary>A copy with the start-up check switched on or off.</summary>
    public UpdateSettings WithCheckAtStart(bool on) => new() { CheckAtStart = on, DevChannel = DevChannel, DeclinedVersion = DeclinedVersion, LastCheckUtc = LastCheckUtc };

    /// <summary>A copy following the dev channel (true) or the stable one.</summary>
    public UpdateSettings WithDevChannel(bool dev) => new() { CheckAtStart = CheckAtStart, DevChannel = dev, DeclinedVersion = DeclinedVersion, LastCheckUtc = LastCheckUtc };

    /// <summary>A copy that has declined <paramref name="version"/> (a calendar version text).</summary>
    public UpdateSettings WithDeclined(string version) => new() { CheckAtStart = CheckAtStart, DevChannel = DevChannel, DeclinedVersion = version, LastCheckUtc = LastCheckUtc };

    /// <summary>A copy with the time of the last check.</summary>
    public UpdateSettings WithLastCheck(DateTime utc) => new() { CheckAtStart = CheckAtStart, DevChannel = DevChannel, DeclinedVersion = DeclinedVersion, LastCheckUtc = utc };

    /// <summary>True when a start-up check is due: enabled, and none was made in the last <see cref="CheckInterval"/>.</summary>
    public bool CheckDue(DateTime nowUtc) => CheckAtStart && (LastCheckUtc is null || nowUtc - LastCheckUtc.Value >= CheckInterval || LastCheckUtc.Value > nowUtc);

    /// <summary><paramref name="head"/> with these preferences written into it, its other keys carried across.</summary>
    public HeadSettings ToHead(HeadSettings? head) => (head ?? HeadSettings.Empty)
        .With(EnabledKey, CheckAtStart ? "1" : "0")
        .With(ChannelKey, DevChannel ? "dev" : "stable")
        .With(DeclinedKey, DeclinedVersion)
        .With(LastCheckKey, LastCheckUtc is { } t ? t.ToString("o", CultureInfo.InvariantCulture) : "");
}
