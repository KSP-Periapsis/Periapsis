// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Sim.Updates;

/// <summary>What a row of the channel picker stands for.</summary>
public enum ChannelRowKind
{
    Stable,
    Dev,
    Experimental,
}

/// <summary>
/// One row of the channel picker (plan 1602). <see cref="Offer"/> is what a switch to the row installs (null when the channel has no build for this system, or none at all); <see cref="Available"/>
/// is false then, and the row is shown greyed with "not available on this system". <see cref="Title"/> and <see cref="Description"/> are empty for Stable and Dev (the head has localised text).
/// </summary>
public sealed record ChannelRow(
    string Id, ChannelRowKind Kind, string Title, string Description, UpdateVersion? Version, DateTime? PublishedUtc, long Size, bool Ended, bool Available, bool Current, UpdateOffer? Offer);

/// <summary>What choosing a channel does (plan 1602).</summary>
public enum ChannelSwitchKind
{
    /// <summary>Nothing: the player already follows it and has its build.</summary>
    None,

    /// <summary>Only the preference changes (Stable and Dev are one release line; a plain build is not replaced by choosing between them: the next check offers what is newer).</summary>
    Preference,

    /// <summary>The build is replaced: download and install the channel's newest build, ignoring "newer than installed" (a downgrade is possible).</summary>
    Install,
}

/// <summary>
/// What a check for updates learned about the channels (plan 1602): the newest Stable and Dev release for this system and the newest release of every experimental channel (with its
/// <c>channel.json</c> when it was fetched). Pure data; the picker's rows are made from it.
/// </summary>
public sealed record ChannelListing(UpdateOffer? Stable, UpdateOffer? Dev, IReadOnlyList<ChannelRelease> Channels)
{
    public static readonly ChannelListing Empty = new(null, null, Array.Empty<ChannelRelease>());

    /// <summary>
    /// The picker's rows: Stable, Dev, then the experimental channels that are listed (their <c>channel.json</c> says so), by build date, newest first; and the channel the player follows even if it
    /// is unlisted, and <paramref name="codeId"/> (a channel looked up by its code) even if it is unlisted. A channel that is not in the releases at all is not a row (a code that finds nothing makes none).
    /// </summary>
    /// <param name="current">The channel the player follows (<c>stable</c>, <c>dev</c> or an id).</param>
    /// <param name="codeId">An experimental id the player typed and found, or null.</param>
    public IReadOnlyList<ChannelRow> Rows(string current, string? codeId = null)
    {
        current = UpdateChannelId.Normalize(current);
        var rows = new List<ChannelRow>
        {
            FromOffer(UpdateChannelId.Stable, ChannelRowKind.Stable, Stable, current),
            FromOffer(UpdateChannelId.Dev, ChannelRowKind.Dev, Dev, current),
        };
        foreach (var channel in Channels)
        {
            if (channel.Listed || channel.Id == current || channel.Id == codeId)
                rows.Add(FromChannel(channel, current));
        }
        return rows;
    }

    /// <summary>The release of an experimental channel by the code a player typed (case and space ignored), listed or not; null for a code that is not an id or finds nothing.</summary>
    public ChannelRelease? Find(string? code)
    {
        var id = UpdateChannelId.FromCode(code);
        return id is null ? null : Channels.FirstOrDefault(c => c.Id == id);
    }

    /// <summary>The release of an experimental channel by id, or null.</summary>
    public ChannelRelease? Channel(string? id) => Channels.FirstOrDefault(c => string.Equals(c.Id, id, StringComparison.Ordinal));

    /// <summary>The install request for a channel id (Stable, Dev or an experimental one), or null when there is none for this system.</summary>
    public UpdateOffer? OfferFor(string id) => UpdateChannelId.Normalize(id) switch
    {
        UpdateChannelId.Stable => Stable,
        UpdateChannelId.Dev => Dev,
        var x => Channel(x)?.ToOffer(),
    };

    /// <summary>A copy in which the channel's entry carries <paramref name="updated"/> (for example after its <c>channel.json</c> was fetched on demand).</summary>
    public ChannelListing WithChannel(ChannelRelease updated) =>
        this with { Channels = Channels.Select(c => c.Id == updated.Id ? updated : c).ToList() };

    /// <summary>
    /// What choosing <paramref name="target"/> does. <paramref name="installed"/> is the channel the installed build belongs to ("" for an ordinary weekly build, which is Stable or Dev by what the
    /// player follows); <paramref name="followed"/> is the channel setting.
    /// </summary>
    public static ChannelSwitchKind Decide(string installed, string followed, string target)
    {
        installed = (installed ?? "").Trim().ToLowerInvariant();
        followed = UpdateChannelId.Normalize(followed);
        target = UpdateChannelId.Normalize(target);
        if (UpdateChannelId.IsExperimental(target))
            return installed == target ? (followed == target ? ChannelSwitchKind.None : ChannelSwitchKind.Preference) : ChannelSwitchKind.Install;
        if (UpdateChannelId.IsExperimental(installed))
            return ChannelSwitchKind.Install;
        return followed == target ? ChannelSwitchKind.None : ChannelSwitchKind.Preference;
    }

    private static ChannelRow FromOffer(string id, ChannelRowKind kind, UpdateOffer? offer, string current) =>
        new(id, kind, "", "", offer?.Version, null, offer?.AssetSize ?? 0, false, offer is not null, current == id, offer);

    private static ChannelRow FromChannel(ChannelRelease c, string current) =>
        new(c.Id, ChannelRowKind.Experimental, c.Title, c.Info?.Description ?? "", c.Version, c.PublishedUtc, c.AssetSize, c.Ended, c.AvailableForPlatform, c.Id == current, c.ToOffer());
}
