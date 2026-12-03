// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Scene;

namespace Periapsis.ModHost.Native.Bodies;

/// <summary>
/// Plan 1730: registers the native host's body sources (planet packs and visual overlays) with the core's body hooks, when the native layer is on
/// (<see cref="NativeModules.Enabled"/>). Nothing is registered otherwise, so the default build reads the stock system unchanged. Idempotent.
/// </summary>
public static class NativeBodySources
{
    private static readonly object Gate = new();
    private static bool _installed;

    /// <summary>
    /// Registers the sources when the native layer is on (<see cref="NativeModules.Enabled"/>) and a mod is enabled (plan 1781: the layer is on by default,
    /// so the planet packs still follow the enabled set; <see cref="NativeModuleProvider.ResolveFolders"/>).
    /// </summary>
    public static void InstallIfEnabled(IEnumerable<string>? enabledMods = null)
    {
        if (NativeModules.Enabled && NativeModuleProvider.ResolveFolders(enabledMods, NativeModuleProvider.FoldersOverride).Count > 0)
            Install();
    }

    /// <summary>Registers <see cref="KopernicusBodies"/> (bodies, surfaces, science, asteroid fields) and <see cref="EveOverlays"/> (clouds, night lights), once.</summary>
    public static void Install()
    {
        lock (Gate)
        {
            if (_installed)
                return;
            _installed = true;
        }
        BodySystemSources.Register(new KopernicusBodies());
        BodyOverlays.Register(new EveOverlays());
    }
}
