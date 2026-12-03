// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Reflection;
using Periapsis.ModHost.Native.Game;

/// <summary>
/// Plan 1768: what a mod's <c>Assembly.Location</c> and <c>Assembly.CodeBase</c> calls answer. <c>ModAssemblyRewriter</c> retargets those calls in a
/// mod DLL to an instance method of a stand-in class (<see cref="ConfigNode"/>, <see cref="PartModule"/>) that forwards here, so the receiver is the
/// Assembly the mod named and the call's signature is unchanged.
/// <para>
/// The stand-in game assembly is loaded from memory and has no path. Its real file is <c>KSP_x64_Data/Managed/Assembly-CSharp.dll</c> under the
/// install, so a mod's walk up from that location (KSPe's install root) finds the install's <c>GameData</c>. A mod assembly loaded from a rewritten
/// copy reports the file it came from (<c>GameHooks.AssemblyPaths</c>). Any other assembly reports its own location.
/// </para>
/// </summary>
public static class StandInAssemblyLocation
{
    /// <summary>The location a mod's <c>Assembly.Location</c> call reads.</summary>
    public static string Location(Assembly assembly)
    {
        // Plan 1925: the mods' root (the run's overlay for a protected install), so a walk up from here finds the GameData the mods write to, not the corpus.
        // Plan 1930: the file must exist there too (ModuleManager reads its version), so ReadThrough copies it in from the install the first time.
        if (assembly == typeof(KSPUtil).Assembly && GameHooks.InstallRoot is { Length: > 0 } root)
            return ModWriteOverlay.ReadThrough(root, System.IO.Path.Combine("KSP_x64_Data", "Managed", "Assembly-CSharp.dll"));
        if (GameHooks.AssemblyPaths.TryGetValue(assembly, out var original))
            return original;
        return assembly.Location;
    }

    /// <summary>The location a mod's <c>Assembly.CodeBase</c> call reads: the location as a file URI.</summary>
    public static string CodeBase(Assembly assembly)
    {
        var location = Location(assembly);
        return location.Length == 0 ? location : "file:///" + location.Replace('\\', '/');
    }
}
