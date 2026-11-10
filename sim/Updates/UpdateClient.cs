// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using Txt = Periapsis.Data.Localization.OwnText;
using Periapsis.Sim.Diagnostics;

namespace Periapsis.Sim.Updates;

/// <summary>What a check for updates came to.</summary>
public enum UpdateCheckStatus
{
    /// <summary>A newer release exists (<see cref="UpdateCheckResult.Offer"/>).</summary>
    Offer,

    /// <summary>The running build is the newest for the channel, or the releases hold nothing for this platform.</summary>
    UpToDate,

    /// <summary>The check failed (no network, an HTTP error, a rate limit, a repository that cannot be read); <see cref="UpdateCheckResult.Message"/> says why.</summary>
    Failed,
}

/// <summary>Why the experimental channel a player follows is no longer there (plan 1602).</summary>
public enum ChannelEndKind
{
    /// <summary>Its newest release says <c>ended: true</c>.</summary>
    Ended,

    /// <summary>It is no longer in the releases at all (deleted).</summary>
    Gone,
}

/// <summary>The followed experimental channel has ended or vanished; <see cref="Successor"/> is <c>stable</c> or <c>dev</c>, where the player is offered to return.</summary>
public sealed record ChannelEnd(string ChannelId, ChannelEndKind Kind, string Successor);

/// <summary>
/// The result of <see cref="UpdateClient.CheckAsync"/>. <see cref="Listing"/> is what the check learned about every channel (null when it failed); <see cref="End"/> is set when the experimental channel
/// the player follows has ended or vanished: <see cref="Offer"/> is then the build of its successor (a switch back, ignoring "newer").
/// </summary>
public sealed record UpdateCheckResult(UpdateCheckStatus Status, UpdateOffer? Offer, string Message, int HttpStatus = 0, ChannelListing? Listing = null, ChannelEnd? End = null);

/// <summary>
/// The updater's HTTP side (plan 718): the releases list, the checksum file and the archive of a GitHub repository. While the repository is private a read-only token is sent as
/// <c>Authorization: Bearer</c> on the requests to the API host; with no token the requests are anonymous, which is all a public repository needs. The token is never put into a message,
/// is never sent to another host (the archive's redirect to the storage host is followed without it) and never leaves this class.
/// </summary>
public sealed class UpdateClient : IDisposable
{
    /// <summary>GitHub's API host.</summary>
    public const string DefaultApiBase = "https://api.github.com";

    private const int MaxRedirects = 5;

    private readonly HttpClient _http;
    private readonly string? _token;
    private readonly string _userAgent;
    private readonly Uri _apiBase;

    /// <param name="apiBase">The API's base address (a test points it at a local server).</param>
    /// <param name="token">The read-only token, or null/empty for anonymous requests.</param>
    /// <param name="userAgent">The User-Agent header (GitHub requires one).</param>
    /// <param name="handler">A message handler for tests; null makes the real one (redirects are followed by this class, not the handler).</param>
    public UpdateClient(string apiBase, string? token, string userAgent, HttpMessageHandler? handler = null)
    {
        _apiBase = new Uri(apiBase.TrimEnd('/') + "/");
        _token = string.IsNullOrWhiteSpace(token) ? null : token!.Trim();
        _userAgent = userAgent;
        _http = handler is null
            ? new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }) { Timeout = Timeout.InfiniteTimeSpan }
            : new HttpClient(handler, disposeHandler: false) { Timeout = Timeout.InfiniteTimeSpan };
    }

    /// <summary>True when requests carry a token (the harness and the tests read this; the token itself is not readable).</summary>
    public bool HasToken => _token is not null;

    /// <summary>"owner/repo" of a GitHub repository address (<c>https://github.com/owner/repo</c>), or null when it is not one.</summary>
    public static string? RepositorySlug(string? repositoryUrl)
    {
        if (!Uri.TryCreate(repositoryUrl, UriKind.Absolute, out var uri) || !string.Equals(uri.Host, "github.com", StringComparison.OrdinalIgnoreCase))
            return null;
        var parts = uri.AbsolutePath.Trim('/').Split('/');
        if (parts.Length < 2 || parts[0].Length == 0 || parts[1].Length == 0)
            return null;
        var repo = parts[1].EndsWith(".git", StringComparison.OrdinalIgnoreCase) ? parts[1].Substring(0, parts[1].Length - 4) : parts[1];
        return parts[0] + "/" + repo;
    }

    /// <summary>How many releases one check reads. The weekly lines and the newest release of each experimental channel (only the latest of a channel is kept) fit in it.</summary>
    public const int ReleasesPerPage = 30;

    /// <summary>How many experimental channels' <c>channel.json</c> a check fetches (the followed one first, then the newest); the rest are fetched when a player types their code.</summary>
    public const int MaxChannelInfoFetches = 8;

    /// <summary>Asks the repository's releases for the one to offer on the Stable or Dev line. Never throws: every failure is a <see cref="UpdateCheckStatus.Failed"/> result.</summary>
    public Task<UpdateCheckResult> CheckAsync(string repoSlug, UpdateChannel channel, UpdatePlatform platform, string currentVersion, CancellationToken ct) =>
        CheckAsync(repoSlug, channel == UpdateChannel.Dev ? UpdateChannelId.Dev : UpdateChannelId.Stable, platform, currentVersion, ct);

    /// <summary>
    /// Asks the repository's releases (one request) for the build to offer to a player following <paramref name="channelId"/> (<c>stable</c>, <c>dev</c> or an experimental id), and for what the
    /// picker lists (plan 1602); the <c>channel.json</c> of the followed and the newest experimental channels is fetched too. Never throws: every failure is a <see cref="UpdateCheckStatus.Failed"/> result.
    /// </summary>
    public async Task<UpdateCheckResult> CheckAsync(string repoSlug, string channelId, UpdatePlatform platform, string currentVersion, CancellationToken ct)
    {
        try
        {
            using var response = await SendAsync(new Uri(_apiBase, "repos/" + repoSlug + "/releases?per_page=" + ReleasesPerPage), "application/vnd.github+json", ct).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
                return new UpdateCheckResult(UpdateCheckStatus.Failed, null, Describe(response.StatusCode), (int)response.StatusCode);
            var json = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
            var followed = UpdateChannelId.Normalize(channelId);
            var listing = new ChannelListing(
                ReleaseSelector.Latest(json, UpdateChannel.Stable, platform), ReleaseSelector.Latest(json, UpdateChannel.Dev, platform), ReleaseSelector.ListChannels(json, platform));
            listing = await WithChannelInfoAsync(listing, followed, ct).ConfigureAwait(false);
            UpdateOffer? offer;
            ChannelEnd? end = null;
            if (UpdateChannelId.IsExperimental(followed))
            {
                var mine = listing.Channel(followed);
                // A reply that is not a list (an error object) says nothing about the channel: it is not "gone".
                if ((mine is null && json.TrimStart().StartsWith("[", StringComparison.Ordinal)) || mine?.Ended == true)
                {
                    var successor = mine?.Info?.Successor ?? UpdateChannelId.Stable;
                    end = new ChannelEnd(followed, mine is null ? ChannelEndKind.Gone : ChannelEndKind.Ended, successor);
                    offer = listing.OfferFor(successor) ?? listing.OfferFor(UpdateChannelId.Stable);
                }
                else
                {
                    offer = mine is not null && UpdateVersion.IsUpdatable(currentVersion) && UpdateVersion.TryParse(currentVersion, out var running) && mine.Version > running ? mine.ToOffer() : null;
                }
            }
            else
            {
                offer = ReleaseSelector.Select(json, followed == UpdateChannelId.Dev ? UpdateChannel.Dev : UpdateChannel.Stable, platform, currentVersion);
            }
            return offer is null
                ? new UpdateCheckResult(UpdateCheckStatus.UpToDate, null, Txt.Get("#PERI_upd_newest"), Listing: listing, End: end)
                : new UpdateCheckResult(UpdateCheckStatus.Offer, offer, Txt.Get("#PERI_upd_available", offer.Version.ToString()), Listing: listing, End: end);
        }
        catch (OperationCanceledException)
        {
            return new UpdateCheckResult(UpdateCheckStatus.Failed, null, Txt.Get("#PERI_upd_timed_out"));
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or UriFormatException)
        {
            return new UpdateCheckResult(UpdateCheckStatus.Failed, null, Txt.Get("#PERI_upd_unreachable"));
        }
    }

    /// <summary>
    /// Fills in the <c>channel.json</c> of the experimental channels of a listing: the followed channel first, then the newest, at most <see cref="MaxChannelInfoFetches"/>. A file that cannot be
    /// fetched, is too big or is not valid leaves its channel without info (unlisted, shown by its id); it never fails the check. The requests go through <see cref="SendAsync"/> like every other.
    /// </summary>
    private async Task<ChannelListing> WithChannelInfoAsync(ChannelListing listing, string followed, CancellationToken ct)
    {
        var order = listing.Channels.Where(c => c.ChannelJsonUrl is not null).OrderBy(c => c.Id == followed ? 0 : 1).Take(MaxChannelInfoFetches).ToList();
        foreach (var channel in order)
            listing = listing.WithChannel(await FetchChannelInfoAsync(channel, ct).ConfigureAwait(false));
        return listing;
    }

    /// <summary>
    /// The release with its <c>channel.json</c> read (the same release when it has none, the file cannot be fetched or is not valid). Used for a channel whose code the player typed and whose
    /// file was not fetched at the check. Never throws except for cancellation.
    /// </summary>
    public async Task<ChannelRelease> FetchChannelInfoAsync(ChannelRelease channel, CancellationToken ct)
    {
        if (channel.ChannelJsonUrl is null || Uri.TryCreate(channel.ChannelJsonUrl, UriKind.Absolute, out _) == false)
            return channel;
        try
        {
            using var response = await SendAsync(new Uri(channel.ChannelJsonUrl), "application/octet-stream", ct).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode || response.Content.Headers.ContentLength > ChannelInfo.MaxFileLength)
                return channel;
            var text = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
            return channel.WithInfo(ChannelInfo.Parse(text));
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or UriFormatException)
        {
            return channel;
        }
    }

    /// <summary>The text of a release asset (the checksum file). Throws <see cref="UpdateException"/> on any failure.</summary>
    public async Task<string> GetAssetTextAsync(string assetUrl, CancellationToken ct)
    {
        using var response = await SendOrThrowAsync(new Uri(assetUrl), "application/octet-stream", ct).ConfigureAwait(false);
        return await response.Content.ReadAsStringAsync().ConfigureAwait(false);
    }

    /// <summary>
    /// Downloads a release asset to <paramref name="destination"/> (replacing it), reporting (bytes so far, total bytes or 0). A size different from <paramref name="expectedSize"/>
    /// (when it is above 0) deletes the file and throws. Throws <see cref="UpdateException"/> on any failure.
    /// </summary>
    public async Task DownloadAssetAsync(string assetUrl, string destination, long expectedSize, IProgress<(long Done, long Total)>? progress, CancellationToken ct)
    {
        using var response = await SendOrThrowAsync(new Uri(assetUrl), "application/octet-stream", ct).ConfigureAwait(false);
        var total = response.Content.Headers.ContentLength ?? expectedSize;
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(destination))!);
        long done = 0;
        try
        {
            using (var source = await response.Content.ReadAsStreamAsync().ConfigureAwait(false))
            using (var target = new FileStream(destination, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                var buffer = new byte[81920];
                int read;
                while ((read = await source.ReadAsync(buffer, 0, buffer.Length, ct).ConfigureAwait(false)) > 0)
                {
                    await target.WriteAsync(buffer, 0, read, ct).ConfigureAwait(false);
                    done += read;
                    progress?.Report((done, total));
                }
            }
            if (expectedSize > 0 && done != expectedSize)
                throw new UpdateException(Txt.Get("#PERI_upd_incomplete", done.ToString(System.Globalization.CultureInfo.InvariantCulture), expectedSize.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        }
        catch (Exception ex) when (ex is IOException or HttpRequestException)
        {
            TryDelete(destination);
            throw new UpdateException(Txt.Get("#PERI_upd_download_failed"), ex);
        }
        catch
        {
            TryDelete(destination);
            throw;
        }
    }

    public void Dispose() => _http.Dispose();

    private async Task<HttpResponseMessage> SendOrThrowAsync(Uri uri, string accept, CancellationToken ct)
    {
        HttpResponseMessage response;
        try
        {
            response = await SendAsync(uri, accept, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException)
        {
            throw new UpdateException(Txt.Get("#PERI_upd_unreachable"), ex);
        }
        if (!response.IsSuccessStatusCode)
        {
            var status = response.StatusCode;
            response.Dispose();
            throw new UpdateException(Describe(status));
        }
        return response;
    }

    // One GET with redirects followed by hand: the token goes only to the first request, which is on the API host. The storage host the archive redirects to gets none.
    private async Task<HttpResponseMessage> SendAsync(Uri uri, string accept, CancellationToken ct)
    {
        for (var hop = 0; hop <= MaxRedirects; hop++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, uri);
            request.Headers.UserAgent.ParseAdd(_userAgent);
            request.Headers.Accept.ParseAdd(accept);
            request.Headers.TryAddWithoutValidation("X-GitHub-Api-Version", "2022-11-28");
            if (hop == 0 && _token is not null && SameHost(uri, _apiBase))
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _token);
            var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
            var code = (int)response.StatusCode;
            if (code is 301 or 302 or 303 or 307 or 308 && response.Headers.Location is { } location)
            {
                response.Dispose();
                uri = location.IsAbsoluteUri ? location : new Uri(uri, location);
                continue;
            }
            return response;
        }
        throw new HttpRequestException("Too many redirects.");
    }

    private static bool SameHost(Uri a, Uri b) =>
        string.Equals(a.Host, b.Host, StringComparison.OrdinalIgnoreCase) && a.Port == b.Port;

    private static string Describe(HttpStatusCode status) => (int)status switch
    {
        401 or 403 or 404 => Txt.Get("#PERI_upd_not_available"),
        429 => Txt.Get("#PERI_upd_busy"),
        >= 500 => Txt.Get("#PERI_upd_server_problem"),
        _ => Txt.Get("#PERI_upd_check_failed", ((int)status).ToString(System.Globalization.CultureInfo.InvariantCulture)),
    };

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}

/// <summary>An update step that failed for a reason the player can be told (the message never holds a token or a personal path).</summary>
public sealed class UpdateException : Exception
{
    public UpdateException(string message)
        : base(BugReport.ScrubPaths(message))
    {
    }

    public UpdateException(string message, Exception inner)
        : base(BugReport.ScrubPaths(message), inner)
    {
    }
}
