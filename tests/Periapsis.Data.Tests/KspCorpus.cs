// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Data.Tests;

/// <summary>
/// Locates the read-only reference install for corpus-backed tests.
/// </summary>
/// <remarks>
/// Per <c>CLAUDE.md</c> the install path is never hardcoded. It is taken from the
/// <c>PERIAPSIS_KSP_INSTALL</c> environment variable when set, otherwise found by walking up from the
/// test binary looking for a directory containing <c>KSP_x64_Data/sharedassets9.assets</c> (the
/// reference install normally sits alongside this repository). When neither locates an install,
/// <see cref="KspDataDirectory"/> is <c>null</c> and corpus-backed tests return early rather than
/// failing (a one-line note on stderr, see <c>Note</c>, makes that visible) — the corpus is a machine-local prerequisite, not a repository artefact.
/// </remarks>
public static class KspCorpus
{
    /// <summary>Environment variable naming the install root, if the caller wants to override discovery.</summary>
    public const string InstallEnvironmentVariable = "PERIAPSIS_KSP_INSTALL";

    private static readonly Lazy<string?> Located = new(Locate);

    private static int _skippedLookups;

    /// <summary>The install's <c>KSP_x64_Data</c> directory, or <c>null</c> when no install is present.</summary>
    public static string? KspDataDirectory => Note(Located.Value);

    /// <summary>
    /// Plan 292: a lookup that finds no install is a silently skipped install-backed test, which once let
    /// worktree runs outside the KSP folder report green without running them. Say so once, up front, and
    /// again with the count when the test process exits.
    /// </summary>
    private static string? Note(string? found)
    {
        if (found != null)
            return found;
        if (Interlocked.Increment(ref _skippedLookups) == 1)
        {
            Console.Error.WriteLine(
                $"[Periapsis] NOTE: no reference install found - install-backed tests are SKIPPED (returning early, reported as passed). Set {InstallEnvironmentVariable} to the install root to run them.");
            AppDomain.CurrentDomain.ProcessExit += (_, _) =>
                Console.Error.WriteLine(
                    $"[Periapsis] NOTE: {Volatile.Read(ref _skippedLookups)} install-backed lookup(s) found no install; those tests did not exercise the corpus.");
        }
        return null;
    }

    /// <summary>
    /// The install root — the directory holding <c>GameData</c>, <c>Physics.cfg</c> and friends — or
    /// <c>null</c> when no install is present.
    /// </summary>
    /// <remarks>
    /// <see cref="Qualify"/> accepts either an install root containing <c>KSP_x64_Data</c> or a
    /// <c>KSP_x64_Data</c> directory given directly, so this steps up one level only in the first
    /// case rather than assuming a fixed shape.
    /// </remarks>
    public static string? InstallRoot
    {
        get
        {
            var data = Note(Located.Value);
            if (data == null)
                return null;

            var name = new DirectoryInfo(data).Name;
            return string.Equals(name, "KSP_x64_Data", StringComparison.OrdinalIgnoreCase)
                ? Path.GetDirectoryName(data)
                : data;
        }
    }

    private static string? Locate()
    {
        var fromEnv = Environment.GetEnvironmentVariable(InstallEnvironmentVariable);
        if (!string.IsNullOrWhiteSpace(fromEnv))
        {
            var candidate = Qualify(fromEnv!);
            if (candidate != null)
                return candidate;
        }

        var dir = AppContext.BaseDirectory;
        while (!string.IsNullOrEmpty(dir))
        {
            var direct = Qualify(dir);
            if (direct != null)
                return direct;

            foreach (var sub in SafeEnumerateDirectories(dir))
            {
                var candidate = Qualify(sub);
                if (candidate != null)
                    return candidate;
            }

            dir = Path.GetDirectoryName(dir);
        }

        return null;
    }

    private static string? Qualify(string installRoot)
    {
        var data = Path.Combine(installRoot, "KSP_x64_Data");
        if (File.Exists(Path.Combine(data, "sharedassets9.assets")))
            return data;
        if (File.Exists(Path.Combine(installRoot, "sharedassets9.assets")))
            return installRoot;
        return null;
    }

    private static IEnumerable<string> SafeEnumerateDirectories(string dir)
    {
        try
        {
            return Directory.EnumerateDirectories(dir);
        }
        catch (IOException)
        {
            return Array.Empty<string>();
        }
        catch (UnauthorizedAccessException)
        {
            return Array.Empty<string>();
        }
    }
}
