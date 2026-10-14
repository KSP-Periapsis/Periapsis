// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using System.Text;

namespace Periapsis.Data.Config;

/// <summary>
/// Emits configuration container text per docs/01 §12.
/// UTF-8 no BOM, CRLF, <c>key = value</c>, Title-case booleans when typed as bool,
/// one tab per nesting depth, NAME / { / body / } each on its own line.
/// Structural round-trip is the bar — not byte-identical stock emission.
/// </summary>
public static class ConfigWriter
{
    private const string Newline = "\r\n";

    public static string WriteToString(ConfigFile file)
    {
        Guard.ThrowIfNull(file);
        var sb = new StringBuilder();
        WriteElements(sb, file.Elements, depth: 0);
        return sb.ToString();
    }

    public static void Write(ConfigFile file, Stream stream, bool leaveOpen = false)
    {
        Guard.ThrowIfNull(file);
        Guard.ThrowIfNull(stream);

        var encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
        // StreamWriter disposes the stream unless leaveOpen; we control that.
        using var writer = new StreamWriter(stream, encoding, bufferSize: 4096, leaveOpen: leaveOpen);
        writer.NewLine = Newline;
        WriteElements(writer, file.Elements, depth: 0);
        writer.Flush();
    }

    public static void WriteFile(ConfigFile file, string path)
    {
        Guard.ThrowIfNull(file);
        Guard.ThrowIfNull(path);
        using var fs = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.Read);
        Write(file, fs, leaveOpen: false);
    }

    /// <summary>
    /// Format a boolean for emission: Title-case True/False (docs/01 §12.2).
    /// </summary>
    public static string FormatBool(bool value) => value ? "True" : "False";

    /// <summary>
    /// Format an integer with invariant culture (docs/01 §12.3).
    /// </summary>
    public static string FormatInt(long value) => value.ToString(CultureInfo.InvariantCulture);

    /// <summary>
    /// Format a float with round-trip-safe general format, invariant culture (docs/01 §12.3).
    /// </summary>
    public static string FormatFloat(double value)
    {
        // "G17" is enough for float64 round-trip in invariant culture.
        return value.ToString("G17", CultureInfo.InvariantCulture);
    }

    private static void WriteElements(StringBuilder sb, IList<ConfigElement> elements, int depth)
    {
        foreach (var el in elements)
        {
            switch (el)
            {
                case ConfigPair pair:
                    WriteIndent(sb, depth);
                    WritePair(sb, pair);
                    sb.Append(Newline);
                    break;
                case ConfigNode node:
                    WriteNode(sb, node, depth);
                    break;
                default:
                    throw new InvalidOperationException($"Unknown element type: {el.GetType().Name}");
            }
        }
    }

    private static void WriteElements(TextWriter writer, IList<ConfigElement> elements, int depth)
    {
        foreach (var el in elements)
        {
            switch (el)
            {
                case ConfigPair pair:
                    WriteIndent(writer, depth);
                    WritePair(writer, pair);
                    writer.Write(Newline);
                    break;
                case ConfigNode node:
                    WriteNode(writer, node, depth);
                    break;
                default:
                    throw new InvalidOperationException($"Unknown element type: {el.GetType().Name}");
            }
        }
    }

    private static void WriteNode(StringBuilder sb, ConfigNode node, int depth)
    {
        // Writer must emit balanced braces (docs/01 §12.7 W7).
        if (node.Name.Contains('{') || node.Name.Contains('}') || node.Name.Contains('='))
            throw new InvalidOperationException($"Node name contains forbidden characters: '{node.Name}'");

        WriteIndent(sb, depth);
        sb.Append(node.Name);
        sb.Append(Newline);
        WriteIndent(sb, depth);
        sb.Append('{');
        sb.Append(Newline);
        WriteElements(sb, node.Children, depth + 1);
        WriteIndent(sb, depth);
        sb.Append('}');
        sb.Append(Newline);
    }

    private static void WriteNode(TextWriter writer, ConfigNode node, int depth)
    {
        if (node.Name.Contains('{') || node.Name.Contains('}') || node.Name.Contains('='))
            throw new InvalidOperationException($"Node name contains forbidden characters: '{node.Name}'");

        WriteIndent(writer, depth);
        writer.Write(node.Name);
        writer.Write(Newline);
        WriteIndent(writer, depth);
        writer.Write('{');
        writer.Write(Newline);
        WriteElements(writer, node.Children, depth + 1);
        WriteIndent(writer, depth);
        writer.Write('}');
        writer.Write(Newline);
    }

    private static void WritePair(StringBuilder sb, ConfigPair pair)
    {
        ValidatePair(pair);
        // Always emit "key = value"; empty value → "key = " (docs/01 §12.2).
        sb.Append(pair.Key);
        sb.Append(" = ");
        sb.Append(pair.Value);
    }

    private static void WritePair(TextWriter writer, ConfigPair pair)
    {
        ValidatePair(pair);
        writer.Write(pair.Key);
        writer.Write(" = ");
        writer.Write(pair.Value);
    }

    private static void ValidatePair(ConfigPair pair)
    {
        if (string.IsNullOrEmpty(pair.Key))
            throw new InvalidOperationException("Pair key must be non-empty.");
        if (pair.Key.Contains('='))
            throw new InvalidOperationException($"Pair key must not contain '=': '{pair.Key}'");
        // Must not put '//' inside a value (docs/01 §2.2, §12.2).
        if (pair.Value.Contains("//", StringComparison.Ordinal))
            throw new InvalidOperationException("Pair value must not contain '//' (comment introducer).");
    }

    private static void WriteIndent(StringBuilder sb, int depth)
    {
        for (var i = 0; i < depth; i++)
            sb.Append('\t');
    }

    private static void WriteIndent(TextWriter writer, int depth)
    {
        for (var i = 0; i < depth; i++)
            writer.Write('\t');
    }
}
