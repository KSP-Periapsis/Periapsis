// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Text;
using System.Text.RegularExpressions;

namespace Periapsis.Sim.Diagnostics;

/// <summary>What the pause menu's "Report bug" knows about the running game (plan 641).</summary>
/// <param name="Version">The build's version (<see cref="BuildInfo.Display"/>).</param>
/// <param name="Scene">Where the player was: "flight", "space centre".</param>
/// <param name="OperatingSystem">The operating system's name and version.</param>
/// <param name="Gpu">The graphics adapter's name.</param>
/// <param name="Quality">The graphics quality preset's name.</param>
public sealed record BugReportInfo(string Version, string Scene, string OperatingSystem, string Gpu, string Quality);

/// <summary>
/// The pieces of the "Report bug" button (plan 641) that do not need the engine: the GitHub new-issue address, prefilled through its query string (no token, no credentials:
/// the browser's own login does the rest), the issue body, and the scrubbing that keeps a user name or a home folder out of anything that leaves the machine. The address is kept under
/// <see cref="MaxUrlLength"/> characters by dropping the oldest lines of the log tail first.
/// </summary>
public static class BugReport
{
    /// <summary>The repository the new-issue page is opened on unless the settings name another one.</summary>
    public const string DefaultRepositoryUrl = "https://github.com/KSP-Periapsis/Periapsis";

    /// <summary>The longest address the report opens (browsers and GitHub accept about 8 000; the margin is for the shell that hands it to the browser).</summary>
    public const int MaxUrlLength = 6000;

    /// <summary>The log lines the report saves to its folder.</summary>
    public const int SavedLogLines = 200;

    /// <summary>The longest log line kept in the issue body; longer ones are cut.</summary>
    public const int MaxLineLength = 160;

    private static readonly Regex GitHubToken = new(@"\b(?:github_pat_|gh[pousr]_)[A-Za-z0-9_]{16,}", RegexOptions.CultureInvariant);

    private static readonly Regex WindowsUserFolder = new(@"[A-Za-z]:[\\/]+Users[\\/]+[^\\/\s""'<>|]+", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex UnixUserFolder = new(@"(?<![A-Za-z0-9_.])/(?:Users|home)/[^/\s""'<>|]+", RegexOptions.CultureInvariant);

    /// <summary>
    /// The new-issue page of a GitHub repository ("https://github.com/owner/name/issues/new"), or null when <paramref name="repository"/> is not a github.com repository address.
    /// A ".git" ending, a trailing slash and any "user@" part of the address (what <c>git remote get-url</c> may show) are dropped; only "https://github.com/owner/name" comes out.
    /// </summary>
    public static string? NewIssueBase(string? repository)
    {
        if (string.IsNullOrWhiteSpace(repository) || !Uri.TryCreate(repository!.Trim(), UriKind.Absolute, out var uri))
            return null;
        if (!string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase) || !string.Equals(uri.Host, "github.com", StringComparison.OrdinalIgnoreCase))
            return null;
        var parts = uri.AbsolutePath.Trim('/').Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 2)
            return null;
        var name = parts[1].EndsWith(".git", StringComparison.OrdinalIgnoreCase) ? parts[1].Substring(0, parts[1].Length - 4) : parts[1];
        if (parts[0].Length == 0 || name.Length == 0)
            return null;
        return "https://github.com/" + Uri.EscapeDataString(parts[0]) + "/" + Uri.EscapeDataString(name) + "/issues/new";
    }

    /// <summary>
    /// Text with every user folder replaced by "&lt;home&gt;" (<c>C:\Users\name</c>, <c>/Users/name</c>, <c>/home/name</c>, forward or back slashes) and every string of
    /// <paramref name="personal"/> (the home folder, the user name, the machine name; anything shorter than 3 characters is ignored) replaced by "&lt;home&gt;" or "&lt;user&gt;".
    /// </summary>
    public static string ScrubPaths(string text, IEnumerable<string?>? personal = null)
    {
        if (string.IsNullOrEmpty(text))
            return text;
        var result = text;
        if (personal is not null)
        {
            // Longest first, so a home folder goes before the user name inside it.
            var values = personal.Where(p => !string.IsNullOrWhiteSpace(p) && p!.Trim().Length >= 3).Select(p => p!.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).OrderByDescending(p => p.Length).ToList();
            foreach (var value in values)
            {
                var isPath = value.IndexOf('/') >= 0 || value.IndexOf('\\') >= 0;
                result = Regex.Replace(result, Regex.Escape(value), isPath ? "<home>" : "<user>", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
                if (value.IndexOf('\\') >= 0)
                    result = Regex.Replace(result, Regex.Escape(value.Replace("\\", "/")), "<home>", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            }
        }
        // Plan 718: a repository token never leaves the machine: the build's own, and anything shaped like a GitHub token.
        if (BuildInfo.UpdateToken.Length >= 20)
            result = result.Replace(BuildInfo.UpdateToken, "<token>");
        result = GitHubToken.Replace(result, "<token>");
        result = WindowsUserFolder.Replace(result, "<home>");
        result = UnixUserFolder.Replace(result, "<home>");
        return result;
    }

    /// <summary>The issue body up to the log: the build facts and the headings the reporter fills in.</summary>
    /// <param name="sections">Plan 2019: extra sections (the mods, the warnings and errors), each ending in a blank line, written before "What happened".</param>
    public static string BuildBodyHead(BugReportInfo info, string? sections = null) =>
        "**Version:** " + info.Version + "\n"
        + "**Scene:** " + info.Scene + "\n"
        + "**OS:** " + info.OperatingSystem + "\n"
        + "**GPU:** " + info.Gpu + "\n"
        + "**Quality preset:** " + info.Quality + "\n\n"
        + (string.IsNullOrEmpty(sections) ? "" : sections)
        + "### What happened\n\n\n"
        + "### Steps to reproduce\n\n1. \n\n"
        + "### Expected\n\n\n"
        + "_The pause menu's Report bug button saved a screenshot and the log to a folder it opened: please drag the screenshot into this issue._\n\n";

    /// <summary>
    /// The new-issue address with the title and body filled in (null when <paramref name="repository"/> is not a GitHub address). The body is <paramref name="bodyHead"/>, then the
    /// log tail in a code block: as many of the newest <paramref name="logLines"/> as keep the whole address within <paramref name="maxLength"/> characters (each line cut to
    /// <see cref="MaxLineLength"/>). With no room for any line the log block is left out, and a head that is too long by itself is cut.
    /// </summary>
    public static string? BuildUrl(string? repository, string title, string bodyHead, IReadOnlyList<string> logLines, int maxLength = MaxUrlLength)
    {
        var baseUrl = NewIssueBase(repository);
        if (baseUrl is null)
            return null;
        var prefix = baseUrl + "?title=" + Uri.EscapeDataString(title) + "&body=";
        var budget = maxLength - prefix.Length;
        var head = bodyHead;
        const string logOpen = "### Log tail\n\n```\n";
        const string logClose = "\n```\n";
        var headLength = Encoded(head);
        if (headLength > budget)
        {
            // Cut the head by characters until it fits; nothing else can be kept.
            int low = 0, high = head.Length;
            while (low < high)
            {
                var mid = (low + high + 1) / 2;
                if (Encoded(head.Substring(0, mid)) <= budget)
                    low = mid;
                else
                    high = mid - 1;
            }
            return prefix + Uri.EscapeDataString(head.Substring(0, low));
        }
        budget -= headLength + Encoded(logOpen) + Encoded(logClose);
        var kept = new List<string>();
        var used = 0;
        for (var i = logLines.Count - 1; i >= 0; i--)
        {
            var line = Truncate(logLines[i]);
            var cost = Encoded(line) + Encoded("\n");
            if (used + cost > budget)
                break;
            used += cost;
            kept.Add(line);
        }
        if (kept.Count == 0)
            return prefix + Uri.EscapeDataString(head);
        kept.Reverse();
        return prefix + Uri.EscapeDataString(head + logOpen + string.Join("\n", kept) + logClose);
    }

    /// <summary>The newest <paramref name="count"/> lines of <paramref name="lines"/>, each scrubbed with <see cref="ScrubPaths"/>.</summary>
    public static List<string> ScrubbedTail(IReadOnlyList<string> lines, int count, IEnumerable<string?>? personal = null)
    {
        var start = System.Math.Max(0, lines.Count - System.Math.Max(0, count));
        var tail = new List<string>(lines.Count - start);
        for (var i = start; i < lines.Count; i++)
            tail.Add(ScrubPaths(lines[i], personal));
        return tail;
    }

    private static string Truncate(string line)
    {
        var flat = line.Replace("\r", "").Replace("\n", " ");
        return flat.Length <= MaxLineLength ? flat : flat.Substring(0, MaxLineLength - 1) + "…";
    }

    private static int Encoded(string text) => EncodedLength(text);

    /// <summary>The length of <paramref name="text"/> once it is URL-encoded (what the address budget counts; plan 2019 sizes its sections with it).</summary>
    public static int EncodedLength(string text) => Uri.EscapeDataString(text).Length;
}
