// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Data.Config;

/// <summary>
/// Outcome of parsing a configuration container document.
/// </summary>
public sealed class ConfigParseResult
{
    public ConfigParseResult(ConfigFile? file, IReadOnlyList<ConfigDiagnostic> diagnostics)
    {
        File = file;
        Diagnostics = diagnostics;
    }

    public ConfigFile? File { get; }
    public IReadOnlyList<ConfigDiagnostic> Diagnostics { get; }

    /// <summary>
    /// True when a tree was produced and there are no error-severity diagnostics.
    /// Warnings (e.g. surplus '}' per docs/01 §10.2) still count as success.
    /// </summary>
    public bool Success => File is not null && Diagnostics.All(d => d.Severity != ConfigDiagnosticSeverity.Error);

    public bool HasWarnings => Diagnostics.Any(d => d.Severity == ConfigDiagnosticSeverity.Warning);
}

public enum ConfigDiagnosticSeverity
{
    Warning,
    Error,
}

public sealed class ConfigDiagnostic
{
    public ConfigDiagnostic(ConfigDiagnosticSeverity severity, string message, int line = 0, int column = 0)
    {
        Severity = severity;
        Message = message;
        Line = line;
        Column = column;
    }

    public ConfigDiagnosticSeverity Severity { get; }
    public string Message { get; }
    public int Line { get; }
    public int Column { get; }

    public override string ToString() =>
        Line > 0
            ? $"{Severity} ({Line}:{Column}): {Message}"
            : $"{Severity}: {Message}";
}
