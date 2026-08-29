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
/// failing — the corpus is a machine-local prerequisite, not a repository artefact.
/// </remarks>
public static class KspCorpus
{
    /// <summary>Environment variable naming the install root, if the caller wants to override discovery.</summary>
    public const string InstallEnvironmentVariable = "PERIAPSIS_KSP_INSTALL";

    private static readonly Lazy<string?> Located = new(Locate);

    /// <summary>The install's <c>KSP_x64_Data</c> directory, or <c>null</c> when no install is present.</summary>
    public static string? KspDataDirectory => Located.Value;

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
