// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.ModHost.Native;

/// <summary>
/// Plan 2008: the order a mod's DLLs load in when one references another's assembly. A DLL loads after every DLL whose assembly it references; anything else
/// keeps the order it was given (a stable depth-first pass). Pure: the caller reads the assembly names and references from the metadata.
/// </summary>
public static class ModDependencyOrder
{
    /// <summary>One DLL: its key (the caller's name for it), the assembly name it defines (null when unreadable) and the assembly names it references.</summary>
    public readonly record struct Item(string Key, string? Assembly, IReadOnlyList<string> References);

    /// <summary>The keys in load order: each after the DLLs it references (within <paramref name="items"/>), cycles broken where they close.</summary>
    public static IReadOnlyList<string> Order(IReadOnlyList<Item> items)
    {
        var byAssembly = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < items.Count; i++)
        {
            if (items[i].Assembly is { } name)
                byAssembly.TryAdd(name, i);
        }

        var result = new List<string>(items.Count);
        var state = new int[items.Count]; // 0 new, 1 on the stack, 2 done

        void Visit(int i)
        {
            if (state[i] != 0)
                return;
            state[i] = 1;
            foreach (var reference in items[i].References)
            {
                if (byAssembly.TryGetValue(reference, out var j) && j != i)
                    Visit(j);
            }
            state[i] = 2;
            result.Add(items[i].Key);
        }

        for (var i = 0; i < items.Count; i++)
            Visit(i);
        return result;
    }
}
