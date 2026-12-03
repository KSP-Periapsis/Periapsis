// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Data.Mods;

/// <summary>
/// Plan 1729: the patch guard every mod folder that ships a plugin DLL gets, with no mod named. A plugin mod may carry its own aerodynamic
/// model (a replacement for the stock lift, control and cargo-bay modules); our aerodynamics flies the craft from the stock modules and keys
/// the mod's patches delete or zero. The guard holds those statements back by rule, so a craft keeps the lift our model reads. The lists are the
/// modules and part keys our sim and data layer read (<c>sim/Aero</c>, <c>data/Parts/LiftingSurfaceData</c>, the parachute and the drag keys);
/// a mod's own modules are still added and its other settings still applied. A folder with no plugin is a configuration mod and is never guarded;
/// a stock folder is never guarded (<see cref="Periapsis.Data.Content.ModFolderReport.StockFolders"/>).
/// </summary>
public static class ModelPatchGuard
{
    /// <summary>The stock modules our aerodynamics and parachute code read: lifting surface (wings), control surface, aero surface, cargo bay (shielding) and parachute.</summary>
    public static readonly IReadOnlyList<string> KeptModules = new[] { "ModuleLiftingSurface", "ModuleControlSurface", "ModuleAeroSurface", "ModuleCargoBay", "ModuleParachute" };

    /// <summary>The part keys our aerodynamics reads: the drag fallbacks, the wing lift and control-surface numbers, the part class and the parachute sounds.</summary>
    public static readonly IReadOnlyList<string> KeptPartKeys = new[]
    {
        "module", "maximum_drag", "minimum_drag", "angularDrag", "dragCoeff", "deflectionLiftCoeff", "ctrlSurfaceRange", "ctrlSurfaceArea",
        "sound_parachute_open", "sound_parachute_single",
    };

    /// <summary>The guard of the mod folder <paramref name="folder"/> (a top-level <c>GameData</c> name) that ships a plugin.</summary>
    public static PatchGuard For(string folder) => new(folder, KeptModules, KeptPartKeys);
}
