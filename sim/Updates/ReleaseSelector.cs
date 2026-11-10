// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using Newtonsoft.Json.Linq;

namespace Periapsis.Sim.Updates;

/// <summary>
/// Picks the release to offer from the JSON GitHub's <c>releases</c> list returns (plan 718). Pure: no network. Drafts are skipped; the stable channel keeps releases that are not
/// pre-releases, the dev channel keeps all plain calendar tags; a release without an archive for the platform does not count; of what is left the highest version wins (not the first listed), and
/// only when it is newer than the running build. Plan 1602: an experimental channel's release (tag <c>exp-&lt;id&gt;-&lt;calendar&gt;</c>) is never a Stable or Dev release; <see cref="ListChannels"/>
/// reads those, the newest per id.
/// </summary>
public static class ReleaseSelector
{
    /// <summary>The longest release-notes text kept for the dialog.</summary>
    public const int MaxNotesLength = 1200;

    /// <summary>The name of the checksum file attached to every release.</summary>
    public const string ChecksumsName = "SHA256SUMS";

    /// <summary>The name of the file that describes an experimental channel (<see cref="ChannelInfo"/>).</summary>
    public const string ChannelFileName = "channel.json";

    /// <summary>The newest release for the channel and platform, or null when there is none or it is not newer than <paramref name="current"/>. Malformed JSON gives null.</summary>
    public static UpdateOffer? Select(string? json, UpdateChannel channel, UpdatePlatform platform, string? current)
    {
        if (!UpdateVersion.IsUpdatable(current) || !UpdateVersion.TryParse(current, out var running))
            return null;
        var latest = Latest(json, channel, platform);
        return latest is not null && latest.Version > running ? latest : null;
    }

    /// <summary>The highest-version release for the channel and platform whatever the running build is (null when none or the JSON is malformed).</summary>
    public static UpdateOffer? Latest(string? json, UpdateChannel channel, UpdatePlatform platform)
    {
        var releases = Parse(json);
        if (releases is null)
            return null;
        UpdateOffer? best = null;
        foreach (var release in releases.OfType<JObject>())
        {
            if (release.Value<bool?>("draft") == true)
                continue;
            var prerelease = release.Value<bool?>("prerelease") == true;
            if (channel == UpdateChannel.Stable && prerelease)
                continue;
            var tag = release.Value<string>("tag_name") ?? "";
            if (!UpdateVersion.TryParseTag(tag, out var version))
                continue;
            if (best is not null && version <= best.Version)
                continue;
            var assets = FindAssets(release, platform);
            if (assets.Archive is null || string.IsNullOrEmpty(assets.Archive.Value<string>("url")))
                continue;
            best = new UpdateOffer(
                version, tag, release.Value<string>("name") ?? tag, Notes(release), release.Value<string>("html_url") ?? "",
                assets.Archive.Value<string>("name") ?? "", assets.Archive.Value<string>("url")!, assets.Archive.Value<long?>("size") ?? 0, assets.Sums?.Value<string>("url"), prerelease,
                channel == UpdateChannel.Stable ? UpdateChannelId.Stable : UpdateChannelId.Dev);
        }
        return best;
    }

    /// <summary>
    /// The newest release of every experimental channel in the list (plan 1602): not a draft, a pre-release, tagged <c>exp-&lt;id&gt;-&lt;calendar&gt;</c> with a valid id that is not <c>stable</c> or
    /// <c>dev</c>. A channel whose newest release has no archive for the platform is still listed (<see cref="ChannelRelease.AvailableForPlatform"/> false). <see cref="ChannelRelease.Info"/>
    /// is null here: <c>channel.json</c> is a separate asset the client fetches (<see cref="ChannelRelease.ChannelJsonUrl"/>). Ordered by build date, newest first. Malformed JSON gives an empty list.
    /// </summary>
    public static IReadOnlyList<ChannelRelease> ListChannels(string? json, UpdatePlatform platform)
    {
        var releases = Parse(json);
        if (releases is null)
            return Array.Empty<ChannelRelease>();
        var best = new Dictionary<string, ChannelRelease>(StringComparer.Ordinal);
        foreach (var release in releases.OfType<JObject>())
        {
            if (release.Value<bool?>("draft") == true || release.Value<bool?>("prerelease") != true)
                continue;
            var tag = release.Value<string>("tag_name") ?? "";
            if (!UpdateChannelId.TryParseTag(tag, out var id, out var version))
                continue;
            if (best.TryGetValue(id, out var have) && version <= have.Version)
                continue;
            var assets = FindAssets(release, platform);
            DateTime? published = DateTime.TryParse(release.Value<string>("published_at"), CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var p) ? p : null;
            var archiveUrl = assets.Archive?.Value<string>("url");
            var hasArchive = assets.Archive is not null && !string.IsNullOrEmpty(archiveUrl);
            best[id] = new ChannelRelease(
                id, version, tag, release.Value<string>("name") ?? tag, Notes(release), release.Value<string>("html_url") ?? "", published,
                hasArchive ? assets.Archive!.Value<string>("name") : null, hasArchive ? archiveUrl : null, hasArchive ? assets.Archive!.Value<long?>("size") ?? 0 : 0,
                assets.Sums?.Value<string>("url"), assets.ChannelFile?.Value<string>("url"), null);
        }
        return best.Values.OrderByDescending(c => c.PublishedUtc ?? DateTime.MinValue).ThenByDescending(c => c.Version).ThenBy(c => c.Id, StringComparer.Ordinal).ToList();
    }

    /// <summary>
    /// The install request for a chosen channel (plan 1602), whatever the running build is: the highest release of Stable or Dev, or the newest release of an experimental id. Null when the
    /// channel has no release or none with an archive for the platform. Switching channel is explicit and never goes through "newer than installed".
    /// </summary>
    public static UpdateOffer? ForChannel(string? json, string channelId, UpdatePlatform platform)
    {
        var id = UpdateChannelId.Normalize(channelId);
        if (id == UpdateChannelId.Stable)
            return Latest(json, UpdateChannel.Stable, platform);
        if (id == UpdateChannelId.Dev)
            return Latest(json, UpdateChannel.Dev, platform);
        return ListChannels(json, platform).FirstOrDefault(c => c.Id == id)?.ToOffer();
    }

    private static JArray? Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
            return null;
        try
        {
            return JArray.Parse(json);
        }
        catch (Newtonsoft.Json.JsonException)
        {
            return null;
        }
    }

    private static string Notes(JObject release)
    {
        var notes = release.Value<string>("body") ?? "";
        if (notes.Length > MaxNotesLength)
            notes = notes.Substring(0, MaxNotesLength).TrimEnd() + "...";
        return notes.Replace("\r\n", "\n");
    }

    private static (JObject? Archive, JObject? Sums, JObject? ChannelFile) FindAssets(JObject release, UpdatePlatform platform)
    {
        var suffix = UpdatePlatforms.AssetSuffix(platform);
        JObject? archive = null;
        JObject? sums = null;
        JObject? channelFile = null;
        foreach (var asset in (release["assets"] as JArray)?.OfType<JObject>() ?? Enumerable.Empty<JObject>())
        {
            var name = asset.Value<string>("name") ?? "";
            if (archive is null && name.StartsWith("periapsis-", StringComparison.Ordinal) && name.EndsWith(suffix, StringComparison.Ordinal))
                archive = asset;
            else if (sums is null && string.Equals(name, ChecksumsName, StringComparison.Ordinal))
                sums = asset;
            else if (channelFile is null && string.Equals(name, ChannelFileName, StringComparison.Ordinal))
                channelFile = asset;
        }
        return (archive, sums, channelFile);
    }
}
