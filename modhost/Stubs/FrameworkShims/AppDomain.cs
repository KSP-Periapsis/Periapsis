// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors

namespace System
{
    /// <summary>
    /// Plan 1635: the application domain a mod binds to, pointed here at load time like the binary formatter of plan 1631 (<c>ModAssemblyRewriter</c>;
    /// the type's name is a loader literal). The old framework's domain made dynamic assemblies (Contract Configurator builds its settings types that
    /// way); this runtime's domain no longer has that method, so a mod calling it stopped. The three members the corpus names (modsigs: Contract
    /// Configurator, ModuleManager) forward to this runtime: the domain's assemblies, and a dynamic assembly made by the assembly builder itself.
    /// A request to save the assembly to disk is run-only here [P: nothing of the corpus saves one].
    /// </summary>
    public sealed class AppDomain
    {
        private static readonly AppDomain Current = new AppDomain();

        public static AppDomain CurrentDomain => Current;

        // The framework's domain cannot be named here (this type has its name). Plan 1642: the domain a mod sees is its own mod set: the default context's
        // assemblies (the framework and the stand-ins) and those of the context that loaded the caller. Every context in the process was listed before, so
        // another provider's mods (another test's, a census) reached the autopilot mod's module scan and threw there [C].
        [Runtime.CompilerServices.MethodImpl(Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        public Reflection.Assembly[] GetAssemblies()
        {
            var caller = Runtime.Loader.AssemblyLoadContext.GetLoadContext(Reflection.Assembly.GetCallingAssembly());
            var defaults = Runtime.Loader.AssemblyLoadContext.Default.Assemblies;
            var listed = caller is null || caller == Runtime.Loader.AssemblyLoadContext.Default
                ? Linq.Enumerable.SelectMany(Runtime.Loader.AssemblyLoadContext.All, c => c.Assemblies)
                : Linq.Enumerable.Concat(defaults, caller.Assemblies);
            // Plan 1816: a PluginData DLL is not listed until its mod loads it (the original's state): the host has loaded it already, and a mod's
            // "is it already loaded?" check (TweakScaleCompanion's FS integrator: "The Assembly ... is already loaded!") must find nothing.
            return Linq.Enumerable.ToArray(Linq.Enumerable.Where(listed, a => !IsHiddenPluginData(a)));
        }

        // Plan 1816: the PluginData libraries a mod has loaded by name (Load below). Once the mod has loaded one, the domain lists it (its own type
        // search, TweakScale's scaler types, finds them there); before that a check of "already loaded?" finds nothing, as in the original.
        private static readonly System.Collections.Generic.HashSet<Reflection.Assembly> ModLoadedPluginData = new System.Collections.Generic.HashSet<Reflection.Assembly>();

        /// <summary>
        /// Plan 1973: a new world starts with no PluginData library loaded by a mod (the list is the host's per-world state; a world's default-context
        /// copies stay loaded, and are hidden again until the new world's mods load them). Without it a second world's "already loaded?" check found the
        /// first world's copy (TweakScale: "The Assembly Scale.PartDB.19x is already loaded!"), and its scaler was never created.
        /// </summary>
        public static void PeriapsisResetLoadedPluginData()
        {
            lock (ModLoadedPluginData)
                ModLoadedPluginData.Clear();
        }

        private static bool IsHiddenPluginData(Reflection.Assembly assembly)
        {
            lock (ModLoadedPluginData)
                return IsInPluginData(assembly) && !ModLoadedPluginData.Contains(assembly);
        }

        /// <summary>
        /// Plan 1816: the companion's loader (KSPe's <c>LoadAndStartup</c>) loads a PluginData library by name after its "already loaded?" check. The
        /// library is one this host loaded already, so the name answers with that copy (every context is searched, the PluginData ones included, unlike
        /// <see cref="GetAssemblies"/>); a name no context has is loaded by the framework (and fails there as it would).
        /// </summary>
        [Runtime.CompilerServices.MethodImpl(Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        public Reflection.Assembly Load(string assemblyString)
        {
            var wanted = new Reflection.AssemblyName(assemblyString).Name;
            // Plan 1973: the caller's own context answers first. A context of an earlier world (not collectible, so still listed) holds that world's copy of
            // the same library, and a mod asking for its library must get the copy of its own world.
            var caller = Runtime.Loader.AssemblyLoadContext.GetLoadContext(Reflection.Assembly.GetCallingAssembly());
            if (caller is not null)
                foreach (var assembly in caller.Assemblies)
                    if (string.Equals(assembly.GetName().Name, wanted, StringComparison.OrdinalIgnoreCase))
                        return Loaded(assembly);
            foreach (var context in Runtime.Loader.AssemblyLoadContext.All)
                foreach (var assembly in context.Assemblies)
                    if (string.Equals(assembly.GetName().Name, wanted, StringComparison.OrdinalIgnoreCase))
                        return Loaded(assembly);
            return Loaded(Reflection.Assembly.Load(assemblyString));
        }

        private static Reflection.Assembly Loaded(Reflection.Assembly assembly)
        {
            if (IsInPluginData(assembly))
                lock (ModLoadedPluginData)
                    ModLoadedPluginData.Add(assembly);
            return assembly;
        }

        private static bool IsInPluginData(Reflection.Assembly assembly)
        {
            var location = assembly.Location;
            return !string.IsNullOrEmpty(location)
                && (location.IndexOf("\\PluginData\\", StringComparison.OrdinalIgnoreCase) >= 0 || location.IndexOf("/PluginData/", StringComparison.OrdinalIgnoreCase) >= 0);
        }

        // Plan 1789: KSPe's static initialisers (its Assembly and Type helpers, the first thing TweakScale's watch dogs touch) subscribe to the domain's
        // AssemblyResolve. This domain had no such member, so the subscription threw a MissingMethodException and the helper's type never initialised.
        // The handlers run from the default context's Resolving event, the same point where the framework's own domain raises AssemblyResolve.
        private static ResolveEventHandler _assemblyResolve;
        private static bool _resolveHooked;

        public event ResolveEventHandler AssemblyResolve
        {
            add
            {
                HookResolving();
                _assemblyResolve += value;
            }
            remove => _assemblyResolve -= value;
        }

        private static void HookResolving()
        {
            if (_resolveHooked)
                return;
            _resolveHooked = true;
            Runtime.Loader.AssemblyLoadContext.Default.Resolving += (context, name) =>
            {
                var handlers = _assemblyResolve;
                if (handlers is null)
                    return null;
                foreach (var handler in handlers.GetInvocationList())
                    if (((ResolveEventHandler)handler)(null, new ResolveEventArgs(name.FullName)) is { } found)
                        return found;
                return null;
            };
        }

        public Reflection.Emit.AssemblyBuilder DefineDynamicAssembly(Reflection.AssemblyName name, Reflection.Emit.AssemblyBuilderAccess access) =>
            Reflection.Emit.AssemblyBuilder.DefineDynamicAssembly(name, Reflection.Emit.AssemblyBuilderAccess.Run); // any access asked for: run-only [P]
    }
}
