// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Sim.Contracts.Config.Expressions;

/// <summary>How the library stands towards a function or method name.</summary>
public enum LibrarySupport
{
    /// <summary>The name exists and has a body here.</summary>
    Implemented,

    /// <summary>The original has the name (public source) but nothing here answers it yet; the reason says what is missing. A contract that uses it is listed, never half-run.</summary>
    Unsupported,

    /// <summary>The name is not in the original's library as far as the published source shows (a typo, or another mod's function).</summary>
    Unknown,
}

/// <summary>
/// Plan 1396: the functions and methods of the expression language. The names, the receiver types and the argument counts are the ones the published source registers
/// (https://github.com/jrossignol/ContractConfigurator/tree/master/source/ContractConfigurator/ExpressionParser/Parsers, read 2026-11-02, values [P]); each body is written here over <see cref="ConfigWorld"/>.
/// Global functions are in <c>ExprLibrary.Globals.cs</c>, methods in <c>ExprLibrary.Methods.cs</c>. A name that exists in the original and has no body here is registered <see cref="LibrarySupport.Unsupported"/> with its reason.
/// </summary>
public static partial class ExprLibrary
{
    private sealed record GlobalDef(string Name, int Min, int Max, Func<ExprContext, object?[], object?>? Body, string? Unsupported);

    private sealed record MethodDef(string Name, string Receiver, Func<object?, bool> Accepts, int Min, int Max, Func<ExprContext, object?, object?[], object?>? Body, string? Unsupported);

    private static readonly Dictionary<string, List<GlobalDef>> GlobalDefs = new(StringComparer.Ordinal);
    private static readonly Dictionary<string, List<MethodDef>> MethodDefs = new(StringComparer.Ordinal);

    static ExprLibrary()
    {
        RegisterGlobals();
        RegisterMethods();
    }

    private static void G(string name, int min, int max, Func<ExprContext, object?[], object?> body) => AddGlobal(new GlobalDef(name, min, max, body, null));

    private static void GUnsupported(string name, string reason) => AddGlobal(new GlobalDef(name, 0, 99, null, reason));

    private static void AddGlobal(GlobalDef d)
    {
        if (!GlobalDefs.TryGetValue(d.Name, out var list))
            GlobalDefs[d.Name] = list = new List<GlobalDef>();
        list.Add(d);
    }

    private static void M<T>(string name, int min, int max, Func<ExprContext, T, object?[], object?> body) =>
        AddMethod(new MethodDef(name, typeof(T).Name, r => r is T, min, max, (c, r, a) => body(c, (T)r!, a), null));

    private static void MUnsupported<T>(string name, string reason) =>
        AddMethod(new MethodDef(name, typeof(T).Name, r => r is T, 0, 99, null, reason));

    private static void AddMethod(MethodDef d)
    {
        if (!MethodDefs.TryGetValue(d.Name, out var list))
            MethodDefs[d.Name] = list = new List<MethodDef>();
        list.Add(d);
    }

    /// <summary>The global function names, implemented or not, in name order.</summary>
    public static IReadOnlyList<string> GlobalNames => GlobalDefs.Keys.OrderBy(k => k, StringComparer.Ordinal).ToList();

    /// <summary>The method names, implemented or not, in name order. <c>Where</c> is among them.</summary>
    public static IReadOnlyList<string> MethodNames => MethodDefs.Keys.OrderBy(k => k, StringComparer.Ordinal).ToList();

    /// <summary>One overload of a global function (<paramref name="Receiver"/> is null) or method (the receiver type's name), for the modding reference (plan 1446).</summary>
    public sealed record LibraryEntry(string Name, string? Receiver, int MinArgs, int MaxArgs, bool Implemented, string? Reason);

    /// <summary>Every global function overload, in name order (implemented or not).</summary>
    public static IReadOnlyList<LibraryEntry> GlobalEntries =>
        GlobalDefs.OrderBy(p => p.Key, StringComparer.Ordinal).SelectMany(p => p.Value).Select(d => new LibraryEntry(d.Name, null, d.Min, d.Max, d.Body is not null, d.Unsupported)).ToList();

    /// <summary>Every method overload with its receiver type, in name order (implemented or not).</summary>
    public static IReadOnlyList<LibraryEntry> MethodEntries =>
        MethodDefs.OrderBy(p => p.Key, StringComparer.Ordinal).SelectMany(p => p.Value).Select(d => new LibraryEntry(d.Name, d.Receiver, d.Min, d.Max, d.Body is not null, d.Unsupported)).ToList();

    /// <summary>What the library says of a global function name; the reason when it is <see cref="LibrarySupport.Unsupported"/>.</summary>
    public static LibrarySupport GlobalSupport(string name, out string? reason)
    {
        reason = null;
        if (!GlobalDefs.TryGetValue(name, out var defs))
            return LibrarySupport.Unknown;
        if (defs.Any(d => d.Body is not null))
            return LibrarySupport.Implemented;
        reason = defs[0].Unsupported;
        return LibrarySupport.Unsupported;
    }

    /// <summary>What the library says of a method name (on any receiver).</summary>
    public static LibrarySupport MethodSupport(string name, out string? reason)
    {
        reason = null;
        if (!MethodDefs.TryGetValue(name, out var defs))
            return LibrarySupport.Unknown;
        if (defs.Any(d => d.Body is not null))
            return LibrarySupport.Implemented;
        reason = defs[0].Unsupported;
        return LibrarySupport.Unsupported;
    }

    /// <summary>Calls a global function. Unknown name, unsupported name and a wrong argument count throw.</summary>
    public static object? Call(string name, object?[] args, ExprContext c, int pos = -1)
    {
        if (!GlobalDefs.TryGetValue(name, out var defs))
            throw new ExprException($"unknown function {name}()", pos);
        var def = defs.FirstOrDefault(d => d.Body is not null && args.Length >= d.Min && args.Length <= d.Max);
        if (def is null)
        {
            var unsupported = defs.FirstOrDefault(d => d.Body is null);
            throw new ExprException(unsupported is not null ? $"{name}() is not supported: {unsupported.Unsupported}" : $"{name}() does not take {args.Length} argument(s)", pos);
        }
        return def.Body!(c, args);
    }

    /// <summary>
    /// Calls a method on a value. A null receiver gives null (a list method treats it as the empty list), as the original's methods answer defaults for null.
    /// </summary>
    public static object? CallMethod(string name, object? receiver, object?[] args, ExprContext c, int pos = -1)
    {
        if (name == "GetChildren")
            name = "Children";
        if (!MethodDefs.TryGetValue(name, out var defs))
            throw new ExprException($"unknown method .{name}()", pos);
        if (receiver is null)
        {
            if (defs.All(d => d.Receiver != typeof(List<object?>).Name))
                return null;
            receiver = new List<object?>();
        }
        var typed = defs.Where(d => d.Accepts(receiver)).ToList();
        if (typed.Count == 0 && receiver is BareWord word)
        {
            // [P] a bare word on its own (Mun.Parent(), BaseRover.CelestialBody()) is the value the method asks for: a body, a part, a defined vessel, a kerbal or an experiment of that name
            var resolved = ResolveBare(word, c, defs);
            if (resolved is not null)
            {
                receiver = resolved;
                typed = defs.Where(d => d.Accepts(receiver)).ToList();
            }
        }
        if (typed.Count == 0 && receiver is not List<object?> && defs.Any(d => d.Receiver == typeof(List<object?>).Name))
        {
            // [P] a single value stands for a one-element list where a list method is asked of it (@targetBody.First() with an iterator's single body)
            receiver = new List<object?> { receiver };
            typed = defs.Where(d => d.Accepts(receiver)).ToList();
        }
        if (typed.Count == 0)
            throw new ExprException($".{name}() does not apply to {ExprValues.Describe(receiver)}", pos);
        var def = typed.FirstOrDefault(d => d.Body is not null && args.Length >= d.Min && args.Length <= d.Max);
        if (def is null)
        {
            var unsupported = typed.FirstOrDefault(d => d.Body is null);
            throw new ExprException(unsupported is not null ? $".{name}() is not supported: {unsupported.Unsupported}" : $".{name}() does not take {args.Length} argument(s)", pos);
        }
        return def.Body!(c, receiver, args);
    }

    private static object? ResolveBare(BareWord word, ExprContext c, List<MethodDef> defs)
    {
        object?[] candidates =
        {
            c.World.Body(word.Text),
            c.World.DefinedVessel?.Invoke(word.Text),
            c.World.Parts.FirstOrDefault(p => p.Name == word.Text),
            c.World.Kerbals.FirstOrDefault(k => k.Name == word.Text),
            c.World.Experiments.FirstOrDefault(e => e.Id == word.Text),
        };
        return candidates.FirstOrDefault(x => x is not null && defs.Any(d => d.Accepts(x)));
    }

    private static bool Pred(object? lambda, object? item) =>
        lambda is LambdaValue l ? ExprValues.ToBool(l.Invoke(item)) : throw new ExprException("expected a lambda like x => ...");

    private static double D(object?[] a, int i) => ExprValues.ToDouble(a[i]);

    private static string S(object?[] a, int i) => ExprValues.Text(a[i]);
}
