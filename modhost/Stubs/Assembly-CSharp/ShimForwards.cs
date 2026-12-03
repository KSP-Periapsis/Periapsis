// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
extern alias shims;

// Plan 1635: a mod's reference to System.AppDomain is pointed at this assembly (ModAssemblyRewriter); the name is forwarded to the framework shims,
// where the domain keeps the dynamic-assembly method this runtime dropped. A forwarded name is not a type of this assembly, so projects that reference
// the game stand-in still see only the framework's AppDomain.
[assembly: System.Runtime.CompilerServices.TypeForwardedTo(typeof(shims::System.AppDomain))]

namespace Periapsis.ModHost.Native.Shims
{
    /// <summary>Plan 1973: the host's per-world reset of the framework shims' state (the runtime project cannot name the shim type; this assembly can).</summary>
    public static class ShimHostState
    {
        /// <summary>Forgets the PluginData libraries a previous world's mods loaded (<c>AppDomain</c> in the shims).</summary>
        public static void ResetForWorld() => shims::System.AppDomain.PeriapsisResetLoadedPluginData();
    }
}
