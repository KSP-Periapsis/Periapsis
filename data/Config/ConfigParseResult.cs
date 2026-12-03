// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Data.Config;

/// <summary>
/// Outcome of parsing a configuration container document.
/// </summary>
public sealed class ConfigParseResult
{
    public ConfigParseResult(ConfigFile? file, IReadOnlyList<ConfigDiagnostic> diagnostics, IReadOnlyList<ConfigDroppedBlock>? droppedBlocks = null, IReadOnlyList<ConfigDroppedBlock>? skippedNamelessBlocks = null)
    {
        File = file;
        Diagnostics = diagnostics;
        DroppedBlocks = droppedBlocks ?? Array.Empty<ConfigDroppedBlock>();
        SkippedNamelessBlocks = skippedNamelessBlocks ?? Array.Empty<ConfigDroppedBlock>();
    }

    public ConfigFile? File { get; }
    public IReadOnlyList<ConfigDiagnostic> Diagnostics { get; }

    /// <summary>
    /// The top-level blocks left out of <see cref="File"/> because the file ended before they were closed (owner decision, 2026-11-18). Empty for a file closed in full.
    /// </summary>
    public IReadOnlyList<ConfigDroppedBlock> DroppedBlocks { get; }

    /// <summary>Plan 2108 (owner decision, 2026-11-30): the nameless <c>{ ... }</c> blocks mid-file that were skipped (balanced braces, nested ones with them); the rest of the file is kept. Header is empty, Line is the line of the opening brace.</summary>
    public IReadOnlyList<ConfigDroppedBlock> SkippedNamelessBlocks { get; }

    /// <summary>
    /// True when a tree was produced and there are no error-severity diagnostics.
    /// Warnings (e.g. surplus '}' per docs/01 §10.2, a dropped unclosed block) still count as success.
    /// </summary>
    public bool Success => File is not null && Diagnostics.All(d => d.Severity != ConfigDiagnosticSeverity.Error);

    public bool HasWarnings => Diagnostics.Any(d => d.Severity == ConfigDiagnosticSeverity.Warning);
}

/// <summary>
/// A top-level block that was not loaded because the file reached its end inside it. <see cref="Header"/> is the block's name line as written, <see cref="Line"/> its line.
/// Only the block's own header is kept: its contents are not read into the tree.
/// </summary>
public sealed record ConfigDroppedBlock(string Header, int Line);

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
