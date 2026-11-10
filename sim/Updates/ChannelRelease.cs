// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Sim.Updates;

/// <summary>
/// The newest release of one experimental channel (plan 1602), read from the releases list. <see cref="Info"/> is null until its <c>channel.json</c> was fetched (or when it was missing or
/// bad): the channel is then unlisted and shown by its id. <see cref="AssetUrl"/> is null when the release holds no archive for the platform asked about.
/// </summary>
public sealed record ChannelRelease(
    string Id, UpdateVersion Version, string Tag, string ReleaseTitle, string Notes, string PageUrl, DateTime? PublishedUtc,
    string? AssetName, string? AssetUrl, long AssetSize, string? ChecksumsUrl, string? ChannelJsonUrl, ChannelInfo? Info)
{
    /// <summary>True when the release has an archive for the running system.</summary>
    public bool AvailableForPlatform => !string.IsNullOrEmpty(AssetUrl) && !string.IsNullOrEmpty(AssetName);

    /// <summary>True when the channel asked to be shown in the picker (its <c>channel.json</c> says <c>listed: true</c>).</summary>
    public bool Listed => Info?.Listed == true;

    public bool Ended => Info?.Ended == true;

    public string Title => Info?.Title is { Length: > 0 } t ? t : Id;

    public ChannelRelease WithInfo(ChannelInfo? info) =>
        info is not null && string.Equals(info.Id, Id, StringComparison.Ordinal) ? this with { Info = info } : this;

    /// <summary>The install request for this release, or null when it has no archive for the platform.</summary>
    public UpdateOffer? ToOffer() =>
        AvailableForPlatform ? new UpdateOffer(Version, Tag, Title, Notes, PageUrl, AssetName!, AssetUrl!, AssetSize, ChecksumsUrl, Prerelease: true, Channel: Id) : null;
}
