// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Newtonsoft.Json.Linq;

namespace Periapsis.Sim.Updates;

/// <summary>
/// Picks the release to offer from the JSON GitHub's <c>releases</c> list returns (plan 718). Pure: no network. Drafts are skipped; the stable channel keeps releases that are not
/// pre-releases, the dev channel keeps all; a release without an archive for the platform does not count; of what is left the highest version wins (not the first listed), and only
/// when it is newer than the running build.
/// </summary>
public static class ReleaseSelector
{
    /// <summary>The longest release-notes text kept for the dialog.</summary>
    public const int MaxNotesLength = 1200;

    /// <summary>The name of the checksum file attached to every release.</summary>
    public const string ChecksumsName = "SHA256SUMS";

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
        if (string.IsNullOrWhiteSpace(json))
            return null;
        JArray releases;
        try
        {
            releases = JArray.Parse(json);
        }
        catch (Newtonsoft.Json.JsonException)
        {
            return null;
        }
        UpdateOffer? best = null;
        var suffix = UpdatePlatforms.AssetSuffix(platform);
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
            JObject? archive = null;
            JObject? sums = null;
            foreach (var asset in (release["assets"] as JArray)?.OfType<JObject>() ?? Enumerable.Empty<JObject>())
            {
                var name = asset.Value<string>("name") ?? "";
                if (archive is null && name.StartsWith("periapsis-", StringComparison.Ordinal) && name.EndsWith(suffix, StringComparison.Ordinal))
                    archive = asset;
                else if (sums is null && string.Equals(name, ChecksumsName, StringComparison.Ordinal))
                    sums = asset;
            }
            var archiveUrl = archive?.Value<string>("url");
            if (archive is null || string.IsNullOrEmpty(archiveUrl))
                continue;
            if (best is not null && version <= best.Version)
                continue;
            var notes = release.Value<string>("body") ?? "";
            if (notes.Length > MaxNotesLength)
                notes = notes.Substring(0, MaxNotesLength).TrimEnd() + "...";
            best = new UpdateOffer(
                version, tag, release.Value<string>("name") ?? tag, notes.Replace("\r\n", "\n"), release.Value<string>("html_url") ?? "",
                archive.Value<string>("name") ?? "", archiveUrl!, archive.Value<long?>("size") ?? 0, sums?.Value<string>("url"), prerelease);
        }
        return best;
    }
}
