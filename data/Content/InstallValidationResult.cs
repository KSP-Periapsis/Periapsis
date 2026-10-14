// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Data.Content;

/// <summary>Result of a read-only reference-install structure check.</summary>
public sealed class InstallValidationResult
{
    public InstallValidationResult(
        InstallValidationCode code,
        string message,
        string? installRoot = null,
        string? gameDataPath = null)
    {
        Code = code;
        Message = message ?? throw new ArgumentNullException(nameof(message));
        InstallRoot = installRoot;
        GameDataPath = gameDataPath;
    }

    public InstallValidationCode Code { get; }

    public bool IsValid => Code == InstallValidationCode.Ok;

    /// <summary>Human-readable reason (safe for CLI stderr).</summary>
    public string Message { get; }

    /// <summary>Normalised install root when known.</summary>
    public string? InstallRoot { get; }

    /// <summary>Resolved <c>GameData</c> directory when validation succeeded.</summary>
    public string? GameDataPath { get; }

    public static InstallValidationResult Ok(string installRoot, string gameDataPath) =>
        new(InstallValidationCode.Ok, "ok", installRoot, gameDataPath);

    public static InstallValidationResult Fail(
        InstallValidationCode code,
        string message,
        string? installRoot = null) =>
        new(code, message, installRoot, gameDataPath: null);
}
