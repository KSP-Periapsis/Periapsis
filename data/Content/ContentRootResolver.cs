// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Data.Content;

/// <summary>
/// Resolves reference install path (read-only).
/// No copy/extract helpers — install bytes stay in place (ADR-015).
/// </summary>
public static class ContentRootResolver
{
    /// <summary>
    /// Build resolved roots from settings. Install path is required.
    /// </summary>
    public static ContentRoots Resolve(
        ContentRootSettings? settings = null,
        string? currentDirectory = null,
        string? assemblyBaseDirectory = null)
    {
        settings ??= ContentRootSettings.DemoOnly;

        if (string.IsNullOrWhiteSpace(settings.InstallPath))
        {
            return new ContentRoots(
                installRoot: null,
                installValidation: null,
                mode: ContentRootMode.DemoOnly);
        }

        var validation = InstallValidator.Validate(settings.InstallPath);
        return new ContentRoots(
            installRoot: validation.IsValid ? validation.InstallRoot : settings.InstallPath.Trim(),
            installValidation: validation,
            mode: ContentRootMode.InstallAndDemo);
    }
}

/// <summary>Resolved content roots for a session.</summary>
public sealed class ContentRoots
{
    public ContentRoots(
        string? installRoot,
        InstallValidationResult? installValidation,
        ContentRootMode mode)
    {
        InstallRoot = installRoot;
        InstallValidation = installValidation;
        Mode = mode;
    }

    /// <summary>Reference install root when configured (may be invalid until checked).</summary>
    public string? InstallRoot { get; }

    /// <summary>
    /// Install validation when an install path was configured; null in demo-only mode.
    /// </summary>
    public InstallValidationResult? InstallValidation { get; }

    public ContentRootMode Mode { get; }

    /// <summary>True when install is configured and validation passed.</summary>
    public bool IsReady => InstallValidation is { IsValid: true };

    /// <summary>Multi-line summary for CLI stderr.</summary>
    public string FormatSummary()
    {
        var install = string.IsNullOrWhiteSpace(InstallRoot)
            ? "(none)"
            : InstallRoot!;
        var validation = InstallValidation is null
            ? "n/a"
            : InstallValidation.IsValid
                ? $"ok ({InstallValidation.GameDataPath})"
                : $"{InstallValidation.Code}: {InstallValidation.Message}";

        return string.Join(Environment.NewLine, new[]
        {
            "content-roots:",
            $"  mode={Mode}",
            $"  install={install}",
            $"  validation={validation}",
            "  policy=install is read-only; no copy/extract",
        });
    }
}
