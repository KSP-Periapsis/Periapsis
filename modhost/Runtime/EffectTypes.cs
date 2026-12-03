// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Reflection;

namespace Periapsis.ModHost.Native;

/// <summary>
/// Plan 1631: the effect behaviour classes of the loaded mods by the config node name their <see cref="EffectDefinition"/> gives (SmokeScreen's
/// <c>MODEL_MULTI_SHURIKEN_PERSIST</c>). Read from the stand-in's assembly list (<c>AssemblyLoader.loadedAssemblies</c>), rebuilt when it changes.
/// </summary>
public static class EffectTypes
{
    private static Dictionary<string, Type> _byNode = new(StringComparer.Ordinal);
    private static int _builtFor = -1;

    /// <summary>True when some loaded mod defines an effect kind.</summary>
    public static bool Any
    {
        get
        {
            Refresh();
            return _byNode.Count > 0;
        }
    }

    /// <summary>The class an effect node of this name makes, or null.</summary>
    public static Type? Resolve(string nodeName)
    {
        Refresh();
        return nodeName is not null && _byNode.TryGetValue(nodeName, out var t) ? t : null;
    }

    private static void Refresh()
    {
        var list = AssemblyLoader.loadedAssemblies;
        var stamp = list.Aggregate(list.Count, (h, a) => unchecked(h * 31 + (a.assembly?.GetHashCode() ?? a.name.GetHashCode())));
        if (stamp == _builtFor)
            return;
        var map = new Dictionary<string, Type>(StringComparer.Ordinal);
        list.TypeOperation(t =>
        {
            if (!typeof(EffectBehaviour).IsAssignableFrom(t) || t.IsAbstract)
                return;
            IEnumerable<EffectDefinition> attrs;
            try
            {
                attrs = t.GetCustomAttributes<EffectDefinition>(false);
            }
            catch (Exception)
            {
                return;
            }
            foreach (var a in attrs)
                if (!string.IsNullOrEmpty(a.nodeName))
                    map.TryAdd(a.nodeName, t);
        });
        _byNode = map;
        _builtFor = stamp;
    }
}
