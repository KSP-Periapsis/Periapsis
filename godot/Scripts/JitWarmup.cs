// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Diagnostics;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace Periapsis.GodotHead;

/// <summary>
/// Plan 401: compiles the sim's, the data layer's and the head's methods on a background thread while the game loads, so the first press of the stage key does not wait for the JIT
/// (a stage press on a 600-part craft was 100 to 260 ms, of which the first was mostly the compiler). Nothing runs: <see cref="RuntimeHelpers.PrepareMethod(RuntimeMethodHandle)"/> only
/// compiles. Generic definitions and bodiless methods are skipped; a method that cannot be prepared is skipped silently. <c>PERIAPSIS_JIT_WARMUP=0</c> turns it off.
/// </summary>
public static class JitWarmup
{
    private static int _started;

    /// <summary>Methods prepared and the milliseconds it took, once done (the harness reads them); -1 while running or off.</summary>
    public static int Methods { get; private set; } = -1;
    public static double Milliseconds { get; private set; } = -1;

    public static void Start()
    {
        if (System.Environment.GetEnvironmentVariable("PERIAPSIS_JIT_WARMUP") == "0" || System.Threading.Interlocked.Exchange(ref _started, 1) != 0)
            return;
        var thread = new System.Threading.Thread(Run) { IsBackground = true, Name = "jit-warmup", Priority = System.Threading.ThreadPriority.BelowNormal };
        _thread = thread;
        thread.Start();
    }

    private static System.Threading.Thread? _thread;
    private static volatile bool _stop;

    /// <summary>
    /// Plan 450: asks the warm-up to stop and waits for it (at most a few seconds: it checks between types and each compile is short). A run that quits while the worker is still compiling
    /// (a harness scenario ends well inside the 30 s the pass may take) tore the runtime down under it and segfaulted at exit.
    /// </summary>
    public static void Stop()
    {
        _stop = true;
        if (_thread is { IsAlive: true } thread && !ReferenceEquals(thread, System.Threading.Thread.CurrentThread))
            thread.Join(5000);
    }

    private static void Run()
    {
        var watch = Stopwatch.StartNew();
        var count = 0;
        var assemblies = new[]
        {
            typeof(Periapsis.Sim.Math.Vec3).Assembly,
            typeof(Periapsis.Data.Parts.PartDefinition).Assembly,
            typeof(JitWarmup).Assembly,
        };
        const BindingFlags all = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
        foreach (var assembly in assemblies)
        {
            Type[] types;
            try
            {
                types = assembly.GetTypes();
            }
            catch (ReflectionTypeLoadException ex)
            {
                types = ex.Types.Where(t => t is not null).ToArray()!;
            }
            foreach (var type in types)
            {
                if (_stop)
                    return;
                if (type.ContainsGenericParameters)
                    continue;
                try
                {
                    foreach (var method in type.GetMethods(all))
                        count += Prepare(method);
                    foreach (var ctor in type.GetConstructors(all))
                        count += Prepare(ctor);
                }
                catch (Exception)
                {
                    // A type whose members cannot be reflected is skipped; the JIT will take it when it is first called.
                }
            }
        }
        // Plan 456: the types the recorded runs (the stage press of the 600-part craft and of the Kerbal X, with their HUD and sound) still compiled on the main thread after the passes below (the
        // enumerator a foreach over a list of structs makes, the override a LINQ call reaches, the implementation behind an interface call, the engine bindings the sound first touches), compiled
        // whole. Scanning for every such type was tried (9,000 closed generic types, a minute of compiling and a slower first minute of play); the list is what was actually used. A name that no
        // longer resolves is skipped. How to remake the list: <c>Data/jit-warm-types.txt</c>'s header.
        ListedTypes = PrepareListedTypes();
        // Second pass: the generic instantiations the first pass's methods call (a List of a struct of ours, a tuple dictionary, a LINQ query over our types). The first call of each is compiled
        // too, on the frame that needs it, and the stage press made 170 of them. Found by reading the call tokens of every method body; a token that is not a generic method or a method of a
        // generic type, or that does not resolve (the scan is by bytes), is skipped.
        var seen = new HashSet<MethodBase>();
        var generic = 0;
        foreach (var assembly in assemblies)
        {
            Type[] types;
            try
            {
                types = assembly.GetTypes();
            }
            catch (ReflectionTypeLoadException ex)
            {
                types = ex.Types.Where(t => t is not null).ToArray()!;
            }
            foreach (var type in types)
            {
                if (_stop)
                    return;
                if (type.ContainsGenericParameters)
                    continue;
                try
                {
                    foreach (var method in type.GetMethods(all))
                        generic +=PrepareGenericCallees(method, seen);
                    foreach (var ctor in type.GetConstructors(all))
                        generic += PrepareGenericCallees(ctor, seen);
                }
                catch (Exception)
                {
                }
                if (watch.Elapsed.TotalSeconds > 30)
                    break;
            }
        }
        GenericMethods = generic;
        Methods = count;
        Milliseconds = watch.Elapsed.TotalMilliseconds;
    }

    /// <summary>Generic instantiations prepared by the second pass (the harness reads it).</summary>
    public static int GenericMethods { get; private set; } = -1;

    /// <summary>Types of the recorded list (<c>Data/jit-warm-types.txt</c>) that resolved and were prepared whole.</summary>
    public static int ListedTypes { get; private set; } = -1;

    private const BindingFlags AllDeclared = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

    private static int PrepareListedTypes()
    {
        var resolved = 0;
        string[] lines;
        try
        {
            using var stream = typeof(JitWarmup).Assembly.GetManifestResourceStream("jit-warm-types.txt");
            if (stream is null)
                return 0;
            using var reader = new StreamReader(stream);
            lines = reader.ReadToEnd().Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        }
        catch (Exception)
        {
            return 0;
        }
        foreach (var line in lines)
        {
            if (line.StartsWith('#'))
                continue;
            try
            {
                var index = 0;
                var type = ParseTypeName(line, ref index);
                if (type is null || type.ContainsGenericParameters)
                {
                    if (System.Environment.GetEnvironmentVariable("PERIAPSIS_JIT_LOG") == "1")
                        Godot.GD.Print($"[JitWarmup] list entry not resolved: {line}");
                    continue;
                }
                foreach (var method in type.GetMethods(AllDeclared))
                    Prepare(method);
                foreach (var ctor in type.GetConstructors(AllDeclared))
                    Prepare(ctor);
                // PrepareMethod leaves some of a collection's small methods (Count, the indexer, Contains, the explicit interface implementations) uncompiled; calling them compiles them.
                if (type.IsGenericType && !type.IsAbstract && (type.Assembly == typeof(object).Assembly || type.Assembly == typeof(System.Linq.Enumerable).Assembly))
                    InvokeAll(type);
                resolved++;
            }
            catch (Exception ex)
            {
                // A name that does not parse or resolve, or a type that cannot be reflected, is left to the JIT.
                if (System.Environment.GetEnvironmentVariable("PERIAPSIS_JIT_LOG") == "1")
                    Godot.GD.Print($"[JitWarmup] list entry failed ({ex.GetType().Name}): {line}");
            }
        }
        return resolved;
    }

    /// <summary>
    /// Calls every method of a runtime collection type on an empty, uninitialised instance (or a default struct) with default arguments, so that its code exists before the frame that needs it.
    /// Exceptions are the expected outcome of most calls and are ignored; a method with a by-ref-like parameter cannot be called by reflection and is left to the JIT.
    /// </summary>
    private static void InvokeAll(Type type)
    {
        object? instance;
        try
        {
            instance = type.IsValueType ? Activator.CreateInstance(type) : System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(type);
        }
        catch (Exception)
        {
            return;
        }
        foreach (var method in type.GetMethods(AllDeclared))
        {
            if (method.IsAbstract || method.ContainsGenericParameters || method.IsGenericMethodDefinition)
                continue;
            if (method.Name is "Wait" or "Sleep" or "Join" or "Dispose" or "Finalize")
                continue;
            try
            {
                var parameters = method.GetParameters();
                var args = new object?[parameters.Length];
                for (var i = 0; i < parameters.Length; i++)
                {
                    var parameterType = parameters[i].ParameterType;
                    if (parameterType.IsByRef)
                        parameterType = parameterType.GetElementType()!;
                    args[i] = parameterType.IsValueType && !parameterType.IsByRefLike ? Activator.CreateInstance(parameterType) : null;
                }
                method.Invoke(method.IsStatic ? null : instance, args);
            }
            catch (Exception)
            {
                // Expected: an empty or uninitialised collection refuses most calls, after its code has been compiled.
            }
        }
    }

    private static readonly Assembly[] NameAssemblies =
    {
        typeof(object).Assembly,
        typeof(System.Linq.Enumerable).Assembly,
        typeof(HashSet<>).Assembly,
        typeof(System.Collections.Concurrent.ConcurrentDictionary<,>).Assembly,
        typeof(Periapsis.Sim.Math.Vec3).Assembly,
        typeof(Periapsis.Data.Parts.PartDefinition).Assembly,
        typeof(JitWarmup).Assembly,
        typeof(Godot.Node).Assembly,
    };

    /// <summary>
    /// Reads a type as the runtime's JIT events print it (<c>System.Collections.Generic.List`1+Enumerator[Periapsis.Sim.Physics.PartBox]</c>, <c>System.__Canon</c> for any reference type):
    /// a name, and in square brackets its type arguments, themselves in that form. Null when a name is not in the runtime, the sim, the data layer or the engine bindings.
    /// </summary>
    private static Type? ParseTypeName(string text, ref int index)
    {
        var start = index;
        while (index < text.Length && text[index] != '[' && text[index] != ',' && text[index] != ']')
            index++;
        var name = text.Substring(start, index - start);
        List<Type>? args = null;
        if (index < text.Length && text[index] == '[')
        {
            index++;
            args = new List<Type>();
            while (true)
            {
                var arg = ParseTypeName(text, ref index) ?? throw new InvalidOperationException("argument");
                args.Add(arg);
                if (index < text.Length && text[index] == ',')
                {
                    index++;
                    continue;
                }
                if (index < text.Length && text[index] == ']')
                {
                    index++;
                    break;
                }
                throw new InvalidOperationException("bracket");
            }
        }
        if (name == "System.__Canon")
            return typeof(object);
        Type? definition = null;
        foreach (var assembly in NameAssemblies)
        {
            definition = assembly.GetType(name, throwOnError: false);
            if (definition is not null)
                break;
        }
        if (definition is null)
            return null;
        return args is null ? definition : definition.MakeGenericType(args.ToArray());
    }

    private static int PrepareGenericCallees(MethodBase method, HashSet<MethodBase> seen, int depth = 0)
    {
        if (method.IsAbstract || method.ContainsGenericParameters || method.IsGenericMethodDefinition)
            return 0;
        byte[]? il;
        try
        {
            il = method.GetMethodBody()?.GetILAsByteArray();
        }
        catch (Exception)
        {
            return 0;
        }
        if (il is null)
            return 0;
        var module = method.Module;
        var prepared = 0;
        // The generic arguments of the method's own type and of the method, so the tokens in the body of an instantiation (a LINQ operator over one of our structs) resolve to
        // closed methods: the iterator classes such an operator makes are generic instantiations too.
        Type[]? typeArgs = null;
        Type[]? methodArgs = null;
        try
        {
            if (method.DeclaringType is { IsGenericType: true } declaring)
                typeArgs = declaring.GetGenericArguments();
            if (method.IsGenericMethod)
                methodArgs = method.GetGenericArguments();
        }
        catch (Exception)
        {
            return 0;
        }
        for (var i = 0; i + 4 < il.Length && !_stop; i++)
        {
            var op = il[i];
            if (op != 0x28 && op != 0x6F && op != 0x73)
                continue;
            var table = il[i + 4];
            if (table != 0x0A && table != 0x2B && table != 0x06)
                continue;
            MethodBase? callee;
            try
            {
                callee = module.ResolveMethod(BitConverter.ToInt32(il, i + 1), typeArgs, methodArgs);
            }
            catch (Exception)
            {
                continue;
            }
            if (callee is null || callee.IsAbstract || callee.ContainsGenericParameters)
                continue;
            if (!callee.IsGenericMethod && !(callee.DeclaringType?.IsGenericType ?? false))
                continue;
            lock (seen)
            {
                if (!seen.Add(callee))
                    continue;
            }
            prepared += Prepare(callee);
            if (depth < 3)
                prepared += PrepareGenericCallees(callee, seen, depth + 1);
        }
        return prepared;
    }

    private static int Prepare(MethodBase method)
    {
        if (method.IsAbstract || method.ContainsGenericParameters || method.IsGenericMethodDefinition)
            return 0;
        try
        {
            var impl = method.GetMethodImplementationFlags();
            if ((impl & MethodImplAttributes.InternalCall) != 0 || (impl & MethodImplAttributes.Runtime) != 0)
                return 0;
            RuntimeHelpers.PrepareMethod(method.MethodHandle);
            return 1;
        }
        catch (Exception)
        {
            return 0;
        }
    }
}
