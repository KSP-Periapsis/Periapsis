// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Reflection;
using System.Runtime.Loader;

namespace Periapsis.ModHost;

/// <summary>
/// The load context of one plugin assembly. Collectible, so <see cref="AssemblyLoadContext.Unload"/> frees the plugin's types once nothing refers to them.
/// <c>Periapsis.Api</c> is never loaded here: it resolves to the host's own loaded copy (not a lookup through the default context: Godot runs game code in a context of its own), so an <c>IPlugin</c> made in this context is the host's <c>IPlugin</c>.
/// A mod that ships its own <c>Periapsis.Api.dll</c> has it ignored.
/// </summary>
internal sealed class PluginLoadContext : AssemblyLoadContext
{
    private readonly AssemblyDependencyResolver _resolver;

    public PluginLoadContext(string pluginPath, string name) : base(name, isCollectible: true)
    {
        _resolver = new AssemblyDependencyResolver(pluginPath);
    }

    protected override Assembly? Load(AssemblyName assemblyName)
    {
        var api = typeof(Periapsis.Api.IPlugin).Assembly;
        if (assemblyName.Name == api.GetName().Name)
            return api; // the host's own copy, whichever load context the host itself runs in (the Godot head runs in its own, not the default one)
        var path = _resolver.ResolveAssemblyToPath(assemblyName);
        if (path is null)
            return null; // the framework and the host's own assemblies
        using var stream = new MemoryStream(File.ReadAllBytes(path));
        return LoadFromStream(stream);
    }
}
