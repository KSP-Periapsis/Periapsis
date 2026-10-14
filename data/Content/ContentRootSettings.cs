// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Data.Content;

/// <summary>
/// User-local content root configuration (paths + derived mode).
/// The reference install path is never required; missing/empty = demo-only.
/// </summary>
/// <remarks>
/// Install is <b>read-only</b>: this type stores a path for consumers to open files;
/// it intentionally exposes no write helpers into the install tree.
/// </remarks>
public sealed class ContentRootSettings
{
    public const int CurrentSchemaVersion = 1;

    /// <summary>JSON schema version for the user settings file.</summary>
    public int SchemaVersion { get; init; } = CurrentSchemaVersion;

    /// <summary>
    /// Absolute path to the player-owned reference install root (directory that contains
    /// <c>GameData</c>), or null/empty for demo-only.
    /// </summary>
    public string? InstallPath { get; init; }

    /// <summary>Derived mode from <see cref="InstallPath"/>.</summary>
    public ContentRootMode Mode =>
        string.IsNullOrWhiteSpace(InstallPath)
            ? ContentRootMode.DemoOnly
            : ContentRootMode.InstallAndDemo;

    /// <summary>Demo-only defaults (no install path).</summary>
    public static ContentRootSettings DemoOnly { get; } = new()
    {
        SchemaVersion = CurrentSchemaVersion,
        InstallPath = null,
    };

    /// <summary>Settings with an install path (caller should validate before use).</summary>
    public static ContentRootSettings WithInstall(string installPath) => new()
    {
        SchemaVersion = CurrentSchemaVersion,
        InstallPath = string.IsNullOrWhiteSpace(installPath) ? null : installPath.Trim(),
    };
}
