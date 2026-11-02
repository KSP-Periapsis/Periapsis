// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Sim.Contracts.Config.Expressions;

/// <summary>
/// Plan 1396: the syntax tree of one expression of a Contract-Configurator-style contract config. The grammar is the one the public wiki states
/// (https://github.com/jrossignol/ContractConfigurator/wiki/Expressions, values [P]): literals, <c>@</c> references, <c>$</c> data-store reads, calls, methods, lists, lambdas, unary and binary operators and the ternary.
/// </summary>
public abstract record Expr
{
    /// <summary>0-based offset of the node's first character in the expression text.</summary>
    public int Pos { get; init; }
}

/// <summary>A number, quoted string, <c>true</c> or <c>false</c>.</summary>
public sealed record LiteralExpr(object Value) : Expr;

/// <summary>A bare word: a lambda parameter when one of that name is in scope, else an enumeration constant, body, part or text that the context turns into a value (<see cref="BareWord"/>).</summary>
public sealed record IdentExpr(string Name) : Expr;

/// <summary>
/// A reference to another attribute: <c>@x</c> (this node), <c>@/x</c> (the contract's root), <c>@../x</c> (the parent, one <c>../</c> per level), <c>@Group:x</c> (a contract group), <c>@A/B/x</c> (a path through node names).
/// </summary>
public sealed record RefExpr(RefPath Path) : Expr;

/// <summary>A reference path, see <see cref="RefExpr"/>. <see cref="Segments"/> ends with the attribute (or node) name.</summary>
public sealed record RefPath(bool FromRoot, int Up, string? Group, IReadOnlyList<string> Segments)
{
    public string Key => Segments[^1];

    public override string ToString() => "@" + (FromRoot ? "/" : string.Concat(Enumerable.Repeat("../", Up))) + (Group is null ? "" : Group + ":") + string.Join('/', Segments);
}

/// <summary>A read of a persistent data-store value, <c>$name</c>.</summary>
public sealed record StoreExpr(string Name) : Expr;

/// <summary>A global function call, <c>Random(1, 5)</c>.</summary>
public sealed record CallExpr(string Name, IReadOnlyList<Expr> Args) : Expr;

/// <summary>A method call on a value, <c>list.Where(x =&gt; ...)</c>.</summary>
public sealed record MethodExpr(Expr Target, string Name, IReadOnlyList<Expr> Args) : Expr;

/// <summary>A list literal, <c>[a, b, c]</c>.</summary>
public sealed record ListExpr(IReadOnlyList<Expr> Items) : Expr;

/// <summary><c>-x</c> or <c>!x</c>.</summary>
public sealed record UnaryExpr(string Op, Expr Operand) : Expr;

/// <summary>A binary operator: <c>* / % + - &lt; &lt;= &gt; &gt;= == != &amp;&amp; ||</c>.</summary>
public sealed record BinaryExpr(string Op, Expr Left, Expr Right) : Expr;

/// <summary><c>c ? a : b</c>.</summary>
public sealed record TernaryExpr(Expr Condition, Expr Then, Expr Else) : Expr;

/// <summary><c>x =&gt; body</c>, valid as an argument of a list method.</summary>
public sealed record LambdaExpr(string Parameter, Expr Body) : Expr;

/// <summary>One piece of a text value: literal text or an embedded expression (<c>"Visit @targetBody"</c>).</summary>
public readonly record struct TemplatePart(string? Text, Expr? Expression);

/// <summary>An expression failed to parse or evaluate. <see cref="Position"/> is the 0-based offset in the text, or -1.</summary>
public class ExprException : Exception
{
    public ExprException(string message, int position = -1) : base(message) => Position = position;

    public int Position { get; }
}

/// <summary>A value that names something the context has to resolve: <c>Kerbin</c>, <c>Trivial</c>, <c>sensorAccelerometer</c>. Compared and converted by the type on the other side.</summary>
public sealed record BareWord(string Text)
{
    public override string ToString() => Text;
}

/// <summary>A member of an enumeration type (<c>Prestige</c>, <c>VesselType</c>, <c>Gender</c>, ...).</summary>
public sealed record EnumValue(string Type, string Name)
{
    public override string ToString() => Name;
}

/// <summary>A lambda handed to a list method: call it with one item.</summary>
public sealed class LambdaValue
{
    private readonly Func<object?, object?> _invoke;

    public LambdaValue(Func<object?, object?> invoke) => _invoke = invoke;

    public object? Invoke(object? item) => _invoke(item);
}
