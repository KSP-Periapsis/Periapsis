# Plan 1816: TweakScale Companion's "already loaded" warning (PluginData libraries loaded once)

Status: implemented on branch `1816-tweakscale-companion` (from `experimental-native-modssupport`). Continues `1806-mod-plugindata-dlls.md`.
Target `experimental-native-modssupport`, never `main`.

## Problem (owner, all mods)

With all 51 mod folders loaded, the log shows `[modhost-native] The Assembly TweakScalerFSBuoyancyIntegrator is already loaded!` when the
companion's FS (buoyancy) addon starts in a flight or the hub. Plan 1806 left it open: the host loads the `PluginData` DLL itself, so the
companion's check finds it.

## Cause (measured)

- The message is not in the companion's own DLLs. It is in KSPe.Light (`KSPe.Light.TweakScale.dll`, `KSPe.Light.Recall.dll`), the helper library
  the companion calls through `KSPe.Util.SystemTools.Assembly.LoadAndStartup(name)`.
- The companion checks the mod's view of the domain. The host's `AppDomain` shim (`modhost/Stubs/FrameworkShims/AppDomain.cs`) lists every
  assembly of the caller's load context, which includes the `PluginData` DLLs the host loaded (plan 1806 hid them from `AssemblyLoader.loadedAssemblies`
  only, so TweakScale's check passed and the companion's did not). The original's state is that a `PluginData` library is not loaded until its mod
  loads it.
- Once the check passes, `LoadAndStartup` calls `AppDomain.CurrentDomain.Load(name)`. The shim had no `Load(string)`: the first run after the
  first fix threw `MissingMethodException: Method not found: 'System.Reflection.Assembly System.AppDomain.Load(System.String)'` from
  `FS.Buoyancy.Startup.Awake`. So the companion's load path is by name, not `LoadFrom`.
- Duplicate files: none. `TweakScalerFSBuoyancyIntegrator.dll` exists once in the install (`TweakScaleCompanion/FS/Plugins/PluginData/`).
- Name collisions in the host's context: the `KSPBurst.zRetooled.dll` duplicate is a separate, already-reported case (plan 1806).

## Change (generic, no mod names in core)

- `modhost/Runtime/NativeModLoader.cs`:
  - A `PluginData` DLL is loaded once into the **default** context (`NativeModLoadContext.LoadHidden` -> `DefaultCopyOf`, cached by full path), not
    into the mod context. A DLL that needs the framework-name rewrite keeps the mod context (its rewritten copy).
  - The default context's `Resolving` answers the mod set's DLL names with the mod context's copy (`NativeModLoadContext.Current`), so a
    `PluginData` library's references (`KSPe.Light.TweakScale`, `Scale`, `Firespitter`) resolve to the one copy of each DLL. The engine name
    `UnityEngine` gets its forwarder (as in `Load`); the stand-in of another simple name is rejected by the runtime (`0x80131509`).
  - `LoadMod` returns the default copy for a path already loaded there, so a mod-context reference to such a DLL is not a second copy.
- `modhost/Stubs/FrameworkShims/AppDomain.cs`:
  - `GetAssemblies` does not list a `PluginData` assembly until a mod has loaded it by name (`Load` below): the original's state, and the reason the
    companion's "already loaded?" check finds nothing before its own load.
  - `Load(string)` (new): returns the already-loaded assembly of that name from any context (the `PluginData` ones included), else the framework's `Load`;
    a `PluginData` assembly it returns is then listed.
- `modhost/Tests/PluginDataDllsTests.cs`: `A_PluginData_DLL_is_loaded_once_and_the_mods_own_load_of_the_file_gets_that_copy`.
- `godot/Scripts/Harness/Editor/EditorCheck.TweakScale.cs`: `PERIAPSIS_TWEAKSCALE_PART` names the scaled part (default `fuelTank`), so the
  `-mods-tweakscale` check can scale a companion-supported part (the Firespitter float `FSfloatStrut`, whose `FSbuoyancy` the FS integrator serves).

## Outcome

Install: a copy of `KSP-modtest` at `C:\tmp\tsc-1816-install` (plus `PartDatabase.cfg` from the reference install, which the modtest copy lacks).
All 51 mod folders (every GameData folder but `Squad` and `SquadExpansion`), `-harness hub`, `--max-fps 30`, foreground-equivalent runs.

- **The warning, before and after.** Parent build (`7fa43af`, worktree `C:\tmp\tsc-1816-base`): `The Assembly TweakScalerFSBuoyancyIntegrator is already loaded!`
  printed once, when the companion's FS addon starts (`TweakScaleCompanion.FS.Buoyancy.Startup.Awake`). This branch: 0 such lines. The one remaining
  "already loaded" line is the `KSPBurst.zRetooled.dll` duplicate report of plan 1806, unchanged.
- **Where the message comes from:** `KSPe.Light.TweakScale.dll` and `KSPe.Light.Recall.dll` (metadata strings); the companion calls it through
  `KSPe.Util.SystemTools.Assembly.LoadAndStartup(name)`, which checks the domain's assemblies and then calls `AppDomain.CurrentDomain.Load(name)`.
- **Single copy:** `PluginDataDllsTests.A_PluginData_DLL_is_loaded_once_and_the_mods_own_load_of_the_file_gets_that_copy` (two set loads and an
  `Assembly.LoadFrom` of the file return the same instance). Measured: 10 of 10 non-install `PluginDataDllsTests` pass (the new one included).
- **Companion integrators:** `TweakScalerFSBuoyancyIntegrator` (Firespitter's `FSbuoyancy`) loads. `TweakScalerTestFlightCoreRescalable`,
  `TweakScalerWaterfallFXIntegrator` and `TweakScalerLoadableSupportKISAPIv1` are held back with "needs X, which is not installed" (TestFlightCore,
  Waterfall and KIS are not in the set): the intended hold-back, not a load failure.
- **Not verified: scaling a companion-supported part in the editor.** `-harness editor-part-mods -mods-tweakscale` (with
  `PERIAPSIS_TWEAKSCALE_PART=FSfloatStrut`) did not finish: the scaling check on the stock fuel tank and on the FS float both stall in the VAB with
  the same errors on the parent build (`base7`) and this branch (`run8`): 7 `TweakScale.TweakScale.Setup` NullReferenceExceptions at the VAB's part
  awake, and `MeshRayCast` "Matrix determinant is zero" every frame. The harness never writes its report and was stopped. Also present on both builds:
  `TweakScalerFSbuoyancy.InitModule` throws. So this plan does not show that the FS integrator's scale works on a part. Open.
- **Changed by the first two attempts, now fixed (recorded for the next reader):** hiding the `PluginData` DLLs from the domain without loading them once
  made the companion's `AppDomain.Load(string)` fail (`MissingMethodException`, the shim had no such member); loading them once into the default context
  without the `UnityEngine` forwarder gave `0x80131509` for `Scale.PartDB.14x` and `15x`; and hiding them forever made TweakScale's own scaler lookup
  find nothing (`An Add'On Support DLL was not loaded. Missing type : TweakScale.PartDB.StandardPartScaler`). The shim now lists a `PluginData`
  library once a mod has loaded it by name.
- **Tests:** quick tier `dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`: ModHost 123 of 123, Data 1335 of 1335, Sim 6188 of 6189 (1 skipped),
  all `Passed!`. Builds `dotnet build Periapsis.sln --no-incremental` and `godot/Periapsis.Godot.csproj --no-incremental`: 0 warnings, 0 errors.

## The tour's "Houston, we have a Problem!" dialog (plan 1806's fix was not enough on the tour path)

`-harness tour -tour-bodies 1`, all 51 mods, the same harness and install on both builds:

- `7fa43af9` (the parent, plan 1806 merged): the dialog shows on the space centre screen, "Missing Class: The Assembly Scale.PartDB.19x
  is already loaded!" (`tour-base/hub-view.png`). The tour's hub-after-tour screen is the one the Kopernicus agent saw.
- `c48bb365` (this branch, commit `ad280407` and after): no dialog (`tour-br/hub-view.png`, the space centre with no popup).

So it is not a harness setup difference (same run settings), and not a regression from a later commit: 1806 hid the PluginData
library from the mods' load list, but the watch dog's check reads the domain's assemblies, which listed it. Commit `ad280407` makes
the domain list a PluginData library only after a mod has loaded it by name.

Frame-time check of the tour (its "hub after the tour takes X% of the fresh hub's median, held to 110 %"): it fails on both builds
under this machine's load (`7fa43af9`: 133% and passed at 74% on the first run; the branch: 160%, 128%). Not a regression of this branch.

## Not done / open

- **The VAB stall, measured in a second pass (branch `1816-tweakscale-companion`, after commit `ad280407`).**
  - The "Matrix determinant is zero" errors come from the editor's ray cast inverting the transform of a mesh with a zero scale. A part the
    TweakScale module left collapsed does this every frame. Fixed in `godot/Scripts/MeshRayCast.cs` (a singular transform is skipped). With the
    guard: 0 such errors (before: 4 per log, one per frame).
  - The stall is the frame rate, not a hang: each failing TweakScale part throws every frame, and the scenario's waits advance per frame. The
    report (`harness-tweakscale-checkpoint.json`) is written after the VAB's first checks; in the runs this pass the VAB reached "interior ready"
    and then no checkpoint within 10 minutes. Not resolved.
  - The NullReferenceExceptions are the B9 family (`B9_Adapter_*`, `B9_Aero_*`, `B9_Body_*`, `B9_Engine_*`, ...) and a DMagic and Firespitter set
    (`dm*`, `FS*`). Their TweakScale module reads `ScaleType` = null and `scaler` = null in `Setup` (a reflection dump of the module's fields,
    temporary, not committed). The `ScaleType` `stack` is defined in TweakScale's own `patches/010_ScaleTypes.cfg`, so the lookup fails for another
    reason. Removing `TweakScale/Deprecating/patches/B9_Aerospace` from the copy removes the B9 errors and the ray cast errors; the other sets still
    throw `InvalidOperationException: Sequence contains no elements` (a `First()` in TweakScale's `Awake`). Not resolved.
  - Two config parse errors from TweakScale's own files (`patches/Squad/Science.cfg` at 60:2, `patches/020_ScaleExponents.cfg` at 748, an unclosed
    block) are the parser's, and their blocks are NEEDS-gated on mods that are not installed. Not the cause, not fixed.
- The editor scale check on a companion-supported part (above). The stall is pre-existing on the parent build with this install.
- The hub scenario still fails at the pad hover (`hovering the pad's projected point must hover 'LaunchPad'`), as on the parent branch (plan 1803).
- Kopernicus's and KSPTextureLoader's type-load warnings are unchanged (29 `TypeInitializationException` lines before and after).
- The companion's FS, Waterfall and KIAS `SanityCheck` coroutines throw NullReferenceException on both builds (the Waterfall and KIAS ones with their mods absent).
