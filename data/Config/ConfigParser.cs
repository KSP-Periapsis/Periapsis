// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Text;

namespace Periapsis.Data.Config;

/// <summary>
/// Parses the configuration container format (docs/01 §2–§3, §10).
/// One parser for .cfg, .craft, .sfs, and .loadmeta.
/// </summary>
public static class ConfigParser
{
    public static ConfigParseResult Parse(string text)
    {
        Guard.ThrowIfNull(text);

        // Tolerate and discard a leading UTF-8 BOM if present as a char (docs/01 §2.1).
        if (text.Length > 0 && text[0] == '\uFEFF')
            text = text[1..];

        var parser = new Parser(text);
        return parser.ParseFile();
    }

    public static ConfigParseResult Parse(Stream stream, Encoding? encoding = null)
    {
        Guard.ThrowIfNull(stream);
        encoding ??= new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: false);

        using var reader = new StreamReader(stream, encoding, detectEncodingFromByteOrderMarks: true, bufferSize: 4096, leaveOpen: true);
        var text = reader.ReadToEnd();
        return Parse(text);
    }

    public static ConfigParseResult ParseFile(string path)
    {
        Guard.ThrowIfNull(path);
        var bytes = System.IO.File.ReadAllBytes(path);
        return Parse(bytes);
    }

    public static ConfigParseResult Parse(ReadOnlySpan<byte> utf8Bytes)
    {
        var span = utf8Bytes;
        if (span.Length >= 3 && span[0] == 0xEF && span[1] == 0xBB && span[2] == 0xBF)
            span = span[3..];

        var text = Encoding.UTF8.GetString(span);
        return Parse(text);
    }

    private sealed class Parser
    {
        private readonly string _text;
        private int _pos;
        private int _line = 1;
        private int _column = 1;
        private readonly List<ConfigDiagnostic> _diagnostics = new();
        private readonly List<ConfigDroppedBlock> _droppedBlocks = new();
        private readonly List<ConfigDroppedBlock> _skippedNameless = new();
        private int _orphanDepth; // inside a skipped nameless block: nested nameless blocks go with it, unreported
        // Nodes whose closing brace was never reached (the file ended inside them). Only the outermost of them can be a file-scope node.
        private readonly HashSet<ConfigNode> _openAtEof = new(ReferenceEqualityComparer.Instance);

        public Parser(string text)
        {
            _text = text;
        }

        public ConfigParseResult ParseFile()
        {
            var elements = new List<ConfigElement>();
            try
            {
                ParseElements(elements, atFileScope: true);
                SkipTrivia();
                if (!IsEof)
                {
                    // Tolerate trailing junk that we can skip (commas already trivia).
                    Error($"Unexpected content at end of file near '{PeekSnippet()}'.");
                }
            }
            catch (ParseException ex)
            {
                Error(ex.Message);
                return new ConfigParseResult(null, _diagnostics);
            }

            var hasError = _diagnostics.Any(d => d.Severity == ConfigDiagnosticSeverity.Error);
            return new ConfigParseResult(hasError ? null : new ConfigFile(elements), _diagnostics, _droppedBlocks, _skippedNameless);
        }

        /// <summary>
        /// Parse elements until EOF (file scope) or a closing brace (node body).
        /// Surplus '}' at file scope is warned and ignored (docs/01 §10.2).
        /// A top-level block the file ends inside is dropped with a warning, and the nodes before it are kept (owner decision, 2026-11-18).
        /// Its contents are parsed only to find where the file ends; they are not kept.
        /// </summary>
        private void ParseElements(List<ConfigElement> into, bool atFileScope)
        {
            while (true)
            {
                SkipTrivia();
                if (IsEof)
                    return;

                if (Peek() == '}')
                {
                    if (atFileScope)
                    {
                        var (line, col) = (_line, _column);
                        Advance();
                        _diagnostics.Add(new ConfigDiagnostic(
                            ConfigDiagnosticSeverity.Warning,
                            "Surplus closing brace ignored (unmatched '}' at file scope).",
                            line,
                            col));
                        continue;
                    }
                    return;
                }

                var element = ParseElement();
                if (atFileScope && element is ConfigNode open && _openAtEof.Contains(open))
                {
                    _droppedBlocks.Add(new ConfigDroppedBlock(open.Name, open.Line));
                    _diagnostics.Add(new ConfigDiagnostic(
                        ConfigDiagnosticSeverity.Warning,
                        $"Block '{open.Name}' is not closed before end of file: the block is not loaded (the nodes before it are kept).",
                        open.Line,
                        1));
                    continue;
                }

                if (element is not null)
                    into.Add(element);
            }
        }

        private ConfigElement? ParseElement()
        {
            SkipTrivia();
            if (IsEof || Peek() == '}')
                return null;

            // Opening brace without a name is invalid.
            if (Peek() == '{')
            {
                // Plan 2108 (owner decision, 2026-11-30): a nameless block is skipped (balanced braces, nested blocks with it), everything before and after it is kept,
                // and one warning names its line. A block that never closes is not skipped: where it ends is unknown, so the file is refused.
                var (orphanLine, orphanCol) = (_line, _column);
                Advance();
                var orphan = new List<ConfigElement>();
                _orphanDepth++;
                ParseElements(orphan, atFileScope: false);
                _orphanDepth--;
                SkipTrivia();
                if (IsEof)
                {
                    Error($"Opening brace without a preceding node name (line {orphanLine}) is never closed.");
                    return null;
                }
                Advance(); // '}'
                if (_orphanDepth == 0)
                {
                    _skippedNameless.Add(new ConfigDroppedBlock("", orphanLine));
                    Warn("Opening brace without a preceding node name: the block is skipped (the rest of the file is kept).", orphanLine, orphanCol);
                }
                return null;
            }

            var startLine = _line;
            var startCol = _column;

            // Read a line-fragment until brace or newline. Do not stop at '//' here so that
            // keys may contain 'https://…' (common in modded LoaderInfo assembly keys).
            // Comment handling is applied after deciding pair vs name (docs/01 §2.2 spirit).
            var fragment = ReadLineFragment();

            // Pair if the fragment contains '=' (first '=' is the separator — docs/01 §3.1). Plan 1757: a '=' inside a trailing comment is not one
            // (a ModuleManager header `@PART[x]:NEEDS[A,B] // KSP >= 1.5` was read as the pair `@PART[x]... KSP >` and its brace orphaned).
            var eq = fragment.IndexOf('=');
            if (eq >= 0 && CommentStart(fragment) is var comment && (comment < 0 || eq < comment))
            {
                var key = fragment[..eq].Trim();
                var rawValue = fragment[(eq + 1)..];
                var value = StripLineComment(rawValue).Trim();

                // Stock ships a rare `==` line (empty key). Grammar says non-empty key, but
                // the format-in-practice tolerates it (docs/01 §10.2 spirit). Keep as warning.
                if (key.Length == 0)
                {
                    Warn("Empty key before '=' (tolerated).", startLine, startCol);
                }

                // Consume the newline that ended the fragment (if any).
                ConsumeNewline();
                return new ConfigPair(key, value) { Line = startLine };
            }

            // Not a pair: treat as node name (comment may trail the name: `NAME// note`).
            var name = StripLineComment(fragment).Trim();

            if (name.Length == 0)
            {
                // Fragment was only a comment or whitespace; newline already at end.
                ConsumeNewline();
                return null;
            }

            // Same-line open brace: `MODEL {`
            SkipSpacesAndTabs();
            if (!IsEof && Peek() == '{')
                return WithLine(ParseNodeBody(name), startLine);

            // Name on its own line; brace may follow after trivia/newlines.
            var savedPos = _pos;
            var savedLine = _line;
            var savedCol = _column;
            // If we stopped at newline, consume it so SkipTrivia can find the next line's '{'.
            ConsumeNewline();
            SkipTrivia();

            if (!IsEof && Peek() == '{')
                return WithLine(ParseNodeBody(name), startLine);

            // Bare token with no '=' and no following '{' — stock data occasionally has
            // orphaned keys (e.g. incomplete `fxOriginalOffset`). Warn and skip; do not fail
            // the whole file (authored-data tolerance, docs/01 §10.2 spirit).
            _pos = savedPos;
            _line = savedLine;
            _column = savedCol;
            Warn(
                $"Ignoring unexpected text '{Truncate(name, 80)}' (expected '=' for a pair or '{{' for a node).",
                startLine,
                startCol);
            ConsumeNewline();
            return null;
        }

        private static ConfigNode WithLine(ConfigNode node, int line)
        {
            node.Line = line;
            return node;
        }

        private ConfigNode ParseNodeBody(string name)
        {
            if (IsEof || Peek() != '{')
                throw new ParseException($"Expected '{{' to open node '{name}'.", _line, _column);

            Advance(); // '{'
            var children = new List<ConfigElement>();
            ParseElements(children, atFileScope: false);

            SkipTrivia();
            if (IsEof)
            {
                // Not an error by itself: a file-scope node is dropped by ParseElements; a nested one goes with its outermost open block.
                var open = new ConfigNode(name, children);
                _openAtEof.Add(open);
                return open;
            }

            if (Peek() != '}')
            {
                Error($"Expected '}}' to close node '{name}', found '{PeekSnippet()}'.");
                return new ConfigNode(name, children);
            }

            Advance(); // '}'
            return new ConfigNode(name, children);
        }

        /// <summary>
        /// Read characters until '{', '}', newline, or EOF. Does not consume the terminator.
        /// Allows '//' inside the fragment so keys may contain URL-like substrings.
        /// </summary>
        private string ReadLineFragment()
        {
            var sb = new StringBuilder();
            while (!IsEof)
            {
                var c = Peek();
                if (c == '{' || c == '}')
                    break;
                if (c == '\r' || c == '\n')
                    break;
                sb.Append(c);
                Advance();
            }
            return sb.ToString();
        }

        /// <summary>
        /// Strip from the first '//' to end (docs/01 §2.2). Applied to values and bare names,
        /// not used to pre-truncate keys before finding '='.
        /// </summary>
        private static string StripLineComment(string text)
        {
            var idx = text.IndexOf("//", StringComparison.Ordinal);
            return idx >= 0 ? text[..idx] : text;
        }

        /// <summary>
        /// Plan 1757: the index of a comment that starts a trailing comment of a line (a '//' at the start or after a blank), or -1. A '//' inside a word
        /// (a key such as <c>https://…</c>) does not start one.
        /// </summary>
        private static int CommentStart(string text)
        {
            for (var i = 0; i + 1 < text.Length; i++)
            {
                if (text[i] == '/' && text[i + 1] == '/' && (i == 0 || IsBlank(text[i - 1])))
                    return i;
            }
            return -1;
        }

        private static string Truncate(string s, int max) =>
            s.Length <= max ? s : s[..max] + "…";

        private void SkipTrivia()
        {
            while (!IsEof)
            {
                var c = Peek();
                if (c == '\r' || c == '\n' || IsBlank(c))
                {
                    Advance();
                    continue;
                }
                // Trailing commas after nodes appear in some stock content (e.g. CometDefs).
                if (c == ',')
                {
                    Advance();
                    continue;
                }
                if (c == '/' && PeekAhead(1) == '/')
                {
                    SkipToEndOfLine();
                    ConsumeNewline();
                    continue;
                }
                break;
            }
        }

        private void SkipSpacesAndTabs()
        {
            while (!IsEof)
            {
                var c = Peek();
                if (IsBlank(c))
                    Advance();
                else
                    break;
            }
        }

        /// <summary>
        /// Plan 1388: a blank is any Unicode whitespace but a line break, not only space and tab. The original reads a line and trims it with the platform's string trim,
        /// which removes a no-break space (U+00A0) too; <c>NearFutureSolar/Localization/it-it.cfg</c> indents with them and the brace line was read as a nameless node.
        /// </summary>
        private static bool IsBlank(char c) => c == ' ' || c == '\t' || (c != '\r' && c != '\n' && char.IsWhiteSpace(c));

        private void SkipToEndOfLine()
        {
            while (!IsEof)
            {
                var c = Peek();
                if (c == '\r' || c == '\n')
                    break;
                Advance();
            }
        }

        private void ConsumeNewline()
        {
            if (IsEof) return;
            if (Peek() == '\r')
            {
                Advance();
                if (!IsEof && Peek() == '\n')
                    Advance();
            }
            else if (Peek() == '\n')
            {
                Advance();
            }
        }

        private bool IsEof => _pos >= _text.Length;

        private char Peek() => _pos < _text.Length ? _text[_pos] : '\0';

        private char PeekAhead(int n)
        {
            var i = _pos + n;
            return i < _text.Length ? _text[i] : '\0';
        }

        private void Advance()
        {
            if (_pos >= _text.Length) return;
            var c = _text[_pos++];
            if (c == '\n')
            {
                _line++;
                _column = 1;
            }
            else if (c == '\r')
            {
                if (_pos >= _text.Length || _text[_pos] != '\n')
                {
                    _line++;
                    _column = 1;
                }
            }
            else
            {
                _column++;
            }
        }

        private string PeekSnippet()
        {
            if (IsEof) return "<eof>";
            var c = Peek();
            if (c == '\r' || c == '\n') return "<newline>";
            return c.ToString();
        }

        private void Error(string message, int? line = null, int? col = null)
        {
            _diagnostics.Add(new ConfigDiagnostic(
                ConfigDiagnosticSeverity.Error,
                message,
                line ?? _line,
                col ?? _column));
        }

        private void Warn(string message, int? line = null, int? col = null)
        {
            _diagnostics.Add(new ConfigDiagnostic(
                ConfigDiagnosticSeverity.Warning,
                message,
                line ?? _line,
                col ?? _column));
        }

        private sealed class ParseException : Exception
        {
            public ParseException(string message, int line, int column) : base(message)
            {
                Line = line;
                Column = column;
            }

            public int Line { get; }
            public int Column { get; }
        }
    }
}
