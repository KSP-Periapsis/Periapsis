// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;

namespace Periapsis.Sim.Contracts.Config.Expressions;

/// <summary>
/// Plan 1396: parser of the contract-config expression language (grammar and precedence from https://github.com/jrossignol/ContractConfigurator/wiki/Expressions, [P]; highest to lowest:
/// unary, <c>* / %</c>, <c>+ -</c>, relational, equality, <c>&amp;&amp;</c>, <c>||</c>, ternary). A recursive descent over the text. Parses are cached per text.
/// A text value ("Visit @targetBody now") is not one expression: <see cref="ParseTemplate"/> reads the <c>@</c> chains inside it.
/// </summary>
public sealed class ExprParser
{
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, (Expr? Tree, string? Error, int ErrorPos)> Cache = new(StringComparer.Ordinal);
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, IReadOnlyList<TemplatePart>> TemplateCache = new(StringComparer.Ordinal);

    private readonly string _s;
    private int _p;

    private ExprParser(string text) => _s = text;

    /// <summary>Parses <paramref name="text"/> as one expression. Throws <see cref="ExprException"/> when it is not one (a trailing word counts).</summary>
    public static Expr Parse(string text)
    {
        var (tree, error, pos) = Cache.GetOrAdd(text, t =>
        {
            try
            {
                var parser = new ExprParser(t);
                var e = parser.ParseTernary();
                parser.SkipWs();
                if (parser._p < t.Length)
                    throw new ExprException($"unexpected '{t[parser._p]}'", parser._p);
                return (e, null, -1);
            }
            catch (ExprException ex)
            {
                return (null, ex.Message, ex.Position);
            }
        });
        return tree ?? throw new ExprException(error ?? "parse error", pos);
    }

    /// <summary>True when <paramref name="text"/> is one whole expression; <paramref name="error"/> says why not.</summary>
    public static bool TryParse(string text, out Expr? tree, out string? error)
    {
        try
        {
            tree = Parse(text);
            error = null;
            return true;
        }
        catch (ExprException ex)
        {
            tree = null;
            error = ex.Message + (ex.Position >= 0 ? $" at {ex.Position}" : "");
            return false;
        }
    }

    /// <summary>
    /// Splits a text value into literal text and the <c>@</c> chains inside it (<c>@x</c>, <c>@Group:x.Print()</c>, <c>@/list.ElementAt(@i)</c>). An <c>@</c> chain that does not parse throws.
    /// A <c>.</c> after a chain that is not <c>.Name(</c> ends the chain (it is a full stop).
    /// </summary>
    public static IReadOnlyList<TemplatePart> ParseTemplate(string text) => TemplateCache.GetOrAdd(text, t =>
    {
        var parts = new List<TemplatePart>();
        var parser = new ExprParser(t);
        var literal = new System.Text.StringBuilder();
        while (parser._p < t.Length)
        {
            var c = t[parser._p];
            if (c == '@' && parser._p + 1 < t.Length && (char.IsLetter(t[parser._p + 1]) || t[parser._p + 1] is '_' or '/' or '.'))
            {
                if (literal.Length > 0)
                {
                    parts.Add(new TemplatePart(literal.ToString(), null));
                    literal.Clear();
                }
                parts.Add(new TemplatePart(null, parser.ParsePostfix()));
            }
            else
            {
                literal.Append(c);
                parser._p++;
            }
        }
        if (literal.Length > 0)
            parts.Add(new TemplatePart(literal.ToString(), null));
        return parts;
    });

    private void SkipWs()
    {
        while (_p < _s.Length && char.IsWhiteSpace(_s[_p]))
            _p++;
    }

    private bool At(string op)
    {
        SkipWs();
        return string.CompareOrdinal(_s, _p, op, 0, op.Length) == 0;
    }

    private bool Eat(string op)
    {
        if (!At(op))
            return false;
        _p += op.Length;
        return true;
    }

    private ExprException Fail(string message) => new(message, _p);

    private Expr ParseTernary()
    {
        SkipWs();
        var start = _p;
        var cond = ParseOr();
        if (Eat("?"))
        {
            var a = ParseTernary();
            if (!Eat(":"))
                throw Fail("expected ':' of the conditional");
            var b = ParseTernary();
            return new TernaryExpr(cond, a, b) { Pos = start };
        }
        return cond;
    }

    private Expr ParseOr()
    {
        var left = ParseAnd();
        while (Eat("||"))
            left = new BinaryExpr("||", left, ParseAnd()) { Pos = left.Pos };
        return left;
    }

    private Expr ParseAnd()
    {
        var left = ParseEquality();
        while (Eat("&&"))
            left = new BinaryExpr("&&", left, ParseEquality()) { Pos = left.Pos };
        return left;
    }

    private Expr ParseEquality()
    {
        var left = ParseRelational();
        while (true)
        {
            string? op = At("==") ? "==" : At("!=") ? "!=" : null;
            if (op is null)
                return left;
            _p += 2;
            left = new BinaryExpr(op, left, ParseRelational()) { Pos = left.Pos };
        }
    }

    private Expr ParseRelational()
    {
        var left = ParseAdditive();
        while (true)
        {
            string? op = At("<=") ? "<=" : At(">=") ? ">=" : At("<") ? "<" : At(">") ? ">" : null;
            if (op is null)
                return left;
            _p += op.Length;
            left = new BinaryExpr(op, left, ParseAdditive()) { Pos = left.Pos };
        }
    }

    private Expr ParseAdditive()
    {
        var left = ParseMultiplicative();
        while (true)
        {
            string? op = At("+") ? "+" : At("-") ? "-" : null;
            if (op is null)
                return left;
            _p++;
            left = new BinaryExpr(op, left, ParseMultiplicative()) { Pos = left.Pos };
        }
    }

    private Expr ParseMultiplicative()
    {
        var left = ParseUnary();
        while (true)
        {
            string? op = At("*") ? "*" : At("/") ? "/" : At("%") ? "%" : null;
            if (op is null)
                return left;
            _p++;
            left = new BinaryExpr(op, left, ParseUnary()) { Pos = left.Pos };
        }
    }

    private Expr ParseUnary()
    {
        SkipWs();
        var start = _p;
        if (At("!") && !At("!="))
        {
            _p++;
            return new UnaryExpr("!", ParseUnary()) { Pos = start };
        }
        if (At("-"))
        {
            _p++;
            return new UnaryExpr("-", ParseUnary()) { Pos = start };
        }
        return ParsePostfix();
    }

    /// <summary>A primary followed by any number of <c>.Name(args)</c> calls. Stops before a <c>.</c> that does not start one.</summary>
    private Expr ParsePostfix()
    {
        var e = ParsePrimary();
        while (true)
        {
            var save = _p;
            SkipWs();
            if (_p + 1 >= _s.Length || _s[_p] != '.' || !(char.IsLetter(_s[_p + 1]) || _s[_p + 1] == '_'))
            {
                _p = save;
                return e;
            }
            _p++;
            var name = ReadIdent();
            SkipWs();
            if (_p >= _s.Length || _s[_p] != '(')
            {
                _p = save;
                return e;
            }
            _p++;
            var args = ParseArgs(')');
            e = new MethodExpr(e, name, args) { Pos = e.Pos };
        }
    }

    private List<Expr> ParseArgs(char close)
    {
        var args = new List<Expr>();
        SkipWs();
        if (_p < _s.Length && _s[_p] == close)
        {
            _p++;
            return args;
        }
        while (true)
        {
            args.Add(ParseArg());
            SkipWs();
            if (_p < _s.Length && _s[_p] == ',')
            {
                _p++;
                continue;
            }
            if (_p < _s.Length && _s[_p] == close)
            {
                _p++;
                return args;
            }
            throw Fail($"expected ',' or '{close}'");
        }
    }

    private Expr ParseArg()
    {
        SkipWs();
        var start = _p;
        if (_p < _s.Length && (char.IsLetter(_s[_p]) || _s[_p] == '_'))
        {
            var save = _p;
            var name = ReadIdent();
            if (Eat("=>"))
                return new LambdaExpr(name, ParseTernary()) { Pos = start };
            _p = save;
        }
        return ParseTernary();
    }

    private string ReadIdent()
    {
        var start = _p;
        while (_p < _s.Length && (char.IsLetterOrDigit(_s[_p]) || _s[_p] == '_'))
            _p++;
        return _s[start.._p];
    }

    /// <summary>
    /// Plan 1572 [P]: a bare word is a part, body or vessel name and part names carry hyphens (<c>scansat-radar-poseidon-3b-1</c>, which SCANsat's contracts write unquoted); read as one word, not as a difference. A hyphen
    /// joins when a letter follows at once (<c>a-b</c> with no spaces), and a digit joins only after such a hyphen (<c>-3b</c>, <c>-1</c>), so <c>Count-1</c> stays a subtraction. A hyphen with a space on either side is
    /// always the operator.
    /// </summary>
    private string ReadBareWord()
    {
        var start = _p;
        ReadIdent();
        var joined = false;
        while (_p + 1 < _s.Length && _s[_p] == '-' && (char.IsLetter(_s[_p + 1]) || joined && char.IsDigit(_s[_p + 1])))
        {
            _p++;
            joined = true;
            ReadIdent();
        }
        return _s[start.._p];
    }

    private Expr ParsePrimary()
    {
        SkipWs();
        if (_p >= _s.Length)
            throw Fail("unexpected end of expression");
        var start = _p;
        var c = _s[_p];
        if (char.IsDigit(c))
            return ParseNumber();
        switch (c)
        {
            case '"':
            {
                _p++;
                var end = _s.IndexOf('"', _p);
                if (end < 0)
                    throw Fail("unterminated string");
                var text = _s[_p..end];
                _p = end + 1;
                return new LiteralExpr(text) { Pos = start };
            }
            case '(':
            {
                _p++;
                var inner = ParseTernary();
                if (!Eat(")"))
                    throw Fail("expected ')'");
                return inner;
            }
            case '[':
            {
                _p++;
                var items = ParseArgs(']');
                return new ListExpr(items) { Pos = start };
            }
            case '@':
                return ParseRef();
            case '$':
            {
                _p++;
                var name = ReadIdent();
                if (name.Length == 0)
                    throw Fail("expected a name after '$'");
                return new StoreExpr(name) { Pos = start };
            }
        }
        if (char.IsLetter(c) || c == '_')
        {
            var name = ReadBareWord();
            SkipWs();
            if (_p < _s.Length && _s[_p] == '(')
            {
                _p++;
                return new CallExpr(name, ParseArgs(')')) { Pos = start };
            }
            if (name == "true")
                return new LiteralExpr(true) { Pos = start };
            if (name == "false")
                return new LiteralExpr(false) { Pos = start };
            return new IdentExpr(name) { Pos = start };
        }
        throw Fail($"unexpected '{c}'");
    }

    private Expr ParseNumber()
    {
        var start = _p;
        while (_p < _s.Length && char.IsDigit(_s[_p]))
            _p++;
        if (_p + 1 < _s.Length && _s[_p] == '.' && char.IsDigit(_s[_p + 1]))
        {
            _p++;
            while (_p < _s.Length && char.IsDigit(_s[_p]))
                _p++;
        }
        var value = double.Parse(_s.AsSpan(start, _p - start), NumberStyles.Float, CultureInfo.InvariantCulture);
        // a duration literal (10d, 2m, 4h, 1y): the unit letter follows at once and no identifier character after it. Kerbin's calendar: a day is 6 hours, a year 426 days [P: the packs write them where a duration is expected]
        if (_p < _s.Length && _s[_p] is 'y' or 'd' or 'h' or 'm' or 's' && (_p + 1 >= _s.Length || !(char.IsLetterOrDigit(_s[_p + 1]) || _s[_p + 1] == '_')))
        {
            var unit = _s[_p++];
            var seconds = unit switch { 's' => 1.0, 'm' => 60.0, 'h' => 3600.0, 'd' => 21600.0, _ => 426 * 21600.0 };
            return new LiteralExpr(new DurationValue(value * seconds)) { Pos = start };
        }
        return new LiteralExpr(value) { Pos = start };
    }

    /// <summary><c>@</c> then <c>/</c> or <c>../</c> repeated, an optional <c>Group:</c>, a name and <c>/name</c> segments. A <c>/</c> followed by a digit, space or <c>@</c> is a division, not a path step.</summary>
    private Expr ParseRef()
    {
        var start = _p;
        _p++;
        var fromRoot = false;
        var up = 0;
        if (_p < _s.Length && _s[_p] == '/')
        {
            fromRoot = true;
            _p++;
        }
        else
        {
            while (string.CompareOrdinal(_s, _p, "../", 0, 3) == 0)
            {
                up++;
                _p += 3;
            }
        }
        var first = ReadIdent();
        if (first.Length == 0)
            throw Fail("expected a name after '@'");
        string? group = null;
        if (_p + 1 < _s.Length && _s[_p] == ':' && (char.IsLetter(_s[_p + 1]) || _s[_p + 1] == '_'))
        {
            group = first;
            _p++;
            first = ReadIdent();
        }
        var segments = new List<string> { first };
        while (_p + 1 < _s.Length && _s[_p] == '/' && (char.IsLetter(_s[_p + 1]) || _s[_p + 1] == '_'))
        {
            _p++;
            segments.Add(ReadIdent());
        }
        return new RefExpr(new RefPath(fromRoot, up, group, segments)) { Pos = start };
    }
}
