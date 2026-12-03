// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

namespace Periapsis.ModHost.Native;

/// <summary>
/// Plan 2008: which mod folders reference which. A folder depends on another folder when one of its DLLs references an assembly the other folder defines;
/// the load order keeps a dependent after its library (the resolver) and the native loader sorts a folder's DLLs the same way.
/// </summary>
public static class ModDependencies
{
    /// <summary>The assembly name a DLL defines and the assembly names it references, from its metadata (null name when unreadable or not an assembly).</summary>
    public static ModDependencyOrder.Item ItemOf(string path)
    {
        string? name = null;
        var references = new List<string>();
        try
        {
            using var pe = new PEReader(File.OpenRead(path));
            if (pe.HasMetadata)
            {
                var md = PEReaderExtensions.GetMetadataReader(pe);
                if (md.IsAssembly)
                    name = md.GetString(md.GetAssemblyDefinition().Name);
                foreach (var h in md.AssemblyReferences)
                    references.Add(md.GetString(md.GetAssemblyReference(h).Name));
            }
        }
        catch (Exception)
        {
            // unreadable: the load reports it
        }
        return new ModDependencyOrder.Item(path, name, references);
    }

    /// <summary>
    /// For each folder of <paramref name="folders"/> (a folder under <paramref name="gameData"/>, or a DLL file directly in it): the other folders of the list it
    /// needs, in list order; and the assembly names each folder defines (what a load-order rule may match by).
    /// </summary>
    public static (IReadOnlyDictionary<string, IReadOnlyList<string>> DependsOn, IReadOnlyDictionary<string, IReadOnlyList<string>> AssemblyNames)
        Read(string gameData, IReadOnlyList<string> folders)
    {
        var defines = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        var references = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var folder in folders)
        {
            defines[folder] = new List<string>();
            references[folder] = new List<string>();
            foreach (var dll in NativeModLoader.PluginDlls(gameData, folder))
            {
                var item = ItemOf(dll);
                if (item.Assembly is { } own)
                    defines[folder].Add(own);
                references[folder].AddRange(item.References);
            }
        }

        var owner = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var folder in folders)
        {
            foreach (var name in defines[folder])
                owner.TryAdd(name, folder);
        }

        var dependsOn = new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var folder in folders)
        {
            var needs = references[folder]
                .Where(r => owner.TryGetValue(r, out var o) && !string.Equals(o, folder, StringComparison.OrdinalIgnoreCase))
                .Select(r => owner[r])
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            dependsOn[folder] = needs;
        }
        var names = defines.ToDictionary(p => p.Key, p => (IReadOnlyList<string>)p.Value, StringComparer.OrdinalIgnoreCase);
        return (dependsOn, names);
    }
}
