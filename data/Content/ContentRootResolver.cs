namespace Periapsis.Data.Content;

/// <summary>
/// Resolves demo content directory and optional reference install (read-only).
/// No copy/extract helpers — install bytes stay in place (ADR-015).
/// </summary>
public static class ContentRootResolver
{
    /// <summary>Marker file under committed <c>content/</c> used to confirm a demo root.</summary>
    public const string DemoMarkerFileName = "demo-bodies.cfg";

    /// <summary>
    /// Resolve the demo <c>content/</c> directory by walk-up from cwd / assembly base
    /// (same strategy as Headless content discovery).
    /// </summary>
    /// <returns>Absolute path to the <c>content</c> directory, or null if not found.</returns>
    public static string? ResolveDemoRoot(
        string? currentDirectory = null,
        string? assemblyBaseDirectory = null)
    {
        foreach (var candidate in EnumerateDemoRootCandidates(currentDirectory, assemblyBaseDirectory))
        {
            var marker = Path.Combine(candidate, DemoMarkerFileName);
            if (File.Exists(marker))
                return Path.GetFullPath(candidate);
        }

        return null;
    }

    /// <summary>
    /// Candidate <c>content/</c> directories (may not exist). Order matches Headless walk-up.
    /// </summary>
    public static IEnumerable<string> EnumerateDemoRootCandidates(
        string? currentDirectory = null,
        string? assemblyBaseDirectory = null)
    {
        var cwd = currentDirectory ?? Directory.GetCurrentDirectory();
        var baseDir = assemblyBaseDirectory ?? AppContext.BaseDirectory;

        yield return Path.Combine(cwd, "content");
        yield return Path.GetFullPath(Path.Combine(baseDir, "content"));
        yield return Path.GetFullPath(Path.Combine(baseDir, "..", "..", "..", "..", "..", "content"));
        yield return Path.GetFullPath(Path.Combine(baseDir, "..", "..", "..", "..", "content"));

        var dir = new DirectoryInfo(cwd);
        while (dir is not null)
        {
            yield return Path.Combine(dir.FullName, "content");
            dir = dir.Parent;
        }
    }

    /// <summary>
    /// Candidate file paths under demo roots for a given file name
    /// (e.g. <c>demo-bodies.cfg</c>).
    /// </summary>
    public static IEnumerable<string> EnumerateDemoContentCandidates(
        string fileName,
        string? currentDirectory = null,
        string? assemblyBaseDirectory = null)
    {
        foreach (var root in EnumerateDemoRootCandidates(currentDirectory, assemblyBaseDirectory))
            yield return Path.Combine(root, fileName);
    }

    /// <summary>
    /// Build resolved roots from settings. Demo is always attempted; install is optional.
    /// When install path is non-empty it is validated (structure only).
    /// </summary>
    public static ContentRoots Resolve(
        ContentRootSettings? settings = null,
        string? currentDirectory = null,
        string? assemblyBaseDirectory = null)
    {
        settings ??= ContentRootSettings.DemoOnly;
        var demo = ResolveDemoRoot(currentDirectory, assemblyBaseDirectory);

        if (string.IsNullOrWhiteSpace(settings.InstallPath))
        {
            return new ContentRoots(
                demoRoot: demo,
                installRoot: null,
                installValidation: null,
                mode: ContentRootMode.DemoOnly);
        }

        var validation = InstallValidator.Validate(settings.InstallPath);
        return new ContentRoots(
            demoRoot: demo,
            installRoot: validation.IsValid ? validation.InstallRoot : settings.InstallPath.Trim(),
            installValidation: validation,
            mode: ContentRootMode.InstallAndDemo);
    }
}

/// <summary>Resolved content roots for a session (demo + optional install).</summary>
public sealed class ContentRoots
{
    public ContentRoots(
        string? demoRoot,
        string? installRoot,
        InstallValidationResult? installValidation,
        ContentRootMode mode)
    {
        DemoRoot = demoRoot;
        InstallRoot = installRoot;
        InstallValidation = installValidation;
        Mode = mode;
    }

    /// <summary>Committed synthetic <c>content/</c> directory, if found.</summary>
    public string? DemoRoot { get; }

    /// <summary>Reference install root when configured (may be invalid until checked).</summary>
    public string? InstallRoot { get; }

    /// <summary>
    /// Install validation when an install path was configured; null in demo-only mode.
    /// </summary>
    public InstallValidationResult? InstallValidation { get; }

    public ContentRootMode Mode { get; }

    /// <summary>True when install is configured and validation passed (or demo-only).</summary>
    public bool IsReady =>
        Mode == ContentRootMode.DemoOnly
        || InstallValidation is { IsValid: true };

    /// <summary>Multi-line summary for CLI stderr (<c>--print-content-roots</c>).</summary>
    public string FormatSummary()
    {
        var demo = DemoRoot ?? "(not found)";
        var install = Mode == ContentRootMode.DemoOnly || string.IsNullOrWhiteSpace(InstallRoot)
            ? "(none)"
            : InstallRoot!;
        var validation = Mode == ContentRootMode.DemoOnly
            ? "n/a (demo-only)"
            : InstallValidation is null
                ? "n/a"
                : InstallValidation.IsValid
                    ? $"ok ({InstallValidation.GameDataPath})"
                    : $"{InstallValidation.Code}: {InstallValidation.Message}";

        return string.Join(Environment.NewLine, new[]
        {
            "content-roots:",
            $"  mode={Mode}",
            $"  demo={demo}",
            $"  install={install}",
            $"  validation={validation}",
            "  policy=install is read-only; no copy/extract",
        });
    }
}
