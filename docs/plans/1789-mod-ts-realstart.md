# Plan 1789: TweakScale through a real start, round 1 (ModuleManager listed, dialogs that wrap)

Status: partly done. Branch `mod-ts-realstart` (from `c560ea84`). Target `experimental-native-modssupport`, never `main`.
Continues `1768-mod-tweakscale-7.md`.

## Goal

Four steps, found by starting the head with the modtest install (`-install`, all 51 mod folders) rather than by the test process:
(b) ModuleManager is presented as a loaded assembly (TweakScale's watch dog said "There's no Module Manager on this KSP installation!");
(c) a dialog's long message wraps inside its window and the window grows to hold it, and its frame is opaque;
(a) KSPe's `Version`1` static constructor throws in the head (open, see below);
and the live rescale of a part in the editor (open, plan step 3 of the working session).

## Outcome so far

### (b) ModuleManager listed (done, test passes)

- `modhost/Stubs/Assembly-CSharp/Loader.cs`: `AssemblyLoader.loadedAssemblies` gets an entry for ModuleManager when the game has its DLL in
  GameData and no loaded assembly is it. The DLL is loaded for its metadata only (a load runs no code of it; no type is used), so the entry's
  assembly, name and version come from that DLL. The highest version wins. Its `assembly` is non-null (TweakScale's check reads its name; a null
  one threw a NullReferenceException in the check).
- Test: `TweakScaleFromDllTests.ModuleManager_is_listed_from_its_dll` (install-backed, `TweakScaleCorpusFact`).

### (c) Dialog wraps, opaque frame (done in code, test passes, NOT verified by picture)

- `modhost/Stubs/Assembly-CSharp/GameUi.cs`: a canvas dialog's rows are a vertical layout group over the window with a size fitter, so the
  window's height follows its rows. The message is a `Message` text; a child layout object of default size (100 units) had cut long lines at its
  edge. A row's height is its wrapped lines (not a 100-unit default).
- `modhost/Stubs/UnityEngine.UI/CanvasUiRecorder.cs`: a text that wraps is measured as the head measures it (`MeasureText`, set by the head) and
  split into lines (`WrappedLines`, the longest prefix that fits, broken at a space); `TextHeight` is lines times 1.25 of the font size plus 4.
  Layout (`PreferredAt`, `GroupPreferred`) takes a wrapped text's height at the width its group gives it. The label element is drawn one line
  per wrapped line.
- `godot/Scripts/Ui/ExternalGuiLayer.cs`: `_Ready` hands the head's font measure to `NativeModuleProvider.TextMeasure`; the window background is
  drawn opaque (at 0.95 an earlier dialog showed through the one in front of it).
- Test: `CanvasUiTests.A_long_dialog_message_wraps_inside_the_window_and_grows_it`.

### Supporting changes

- `modhost/Runtime/NativeModuleProvider.cs`: every provider entry that runs mod code takes an `InstallFolderScope` (the scope is nestable: an
  inner one changes nothing). `RunInInstallFolder` lets a test run mod code in the same scope. Without it KSPe's icon path is relative and the
  `Icons` initialiser throws (measured from the test folder).
- `modhost/Runtime/EffectTypes.cs`: the loaded-assembly stamp uses the name when an entry has no assembly (ModuleManager's listed entry).
- `modhost/Stubs/UnityEngine.CoreModule/Camera.cs`: a comment only.
- `modhost/Tests/TweakScaleFromDllTests.cs`: the icons test runs inside the install-folder scope; new ModuleManager test.

### (a) KSPe's static constructors throw in the head (done in step 2, hub run checked)

Measured in a hub run (`-harness hub`, `-mods all`, the modtest install), the head logged
`MissingMethodException: Method not found: 'Void System.AppDomain.add_AssemblyResolve(System.ResolveEventHandler)'` from
`KSPe.Util.SystemTools.Assembly..cctor()`, reached through `TweakScaleCompanion.Frameworks.Waterfall.Startup.Awake`. The cause is the
framework shim `modhost/Stubs/FrameworkShims/AppDomain.cs`: a mod's `System.AppDomain` is this stand-in (plan 1635), and it had no
`AssemblyResolve` event, so KSPe's subscription threw and its helper type never initialised. The `Version`1` and `Hierarchy`1` failures
were the same helpers' static constructors reached from another entry.

Change: the stand-in gets an `AssemblyResolve` event whose subscriptions are kept and run from the default context's `Resolving` event
(the first subscription hooks it). Hub run: the `Method not found` line is gone and the run logs no `modhost-native` exception (the earlier
run logged the KSPe and Unity.Jobs warnings). No Houston dialog appears in the hub overview picture (`hub-overview.png`).

The `Unity.Jobs.IJob` load warnings from `GetDefinedTypes` remain in the earlier runs (a type of UnityEngine.CoreModule the stand-ins do not
carry); they are caught by KSPe and do not reach a dialog. [H: not a dialog cause, not investigated further.]

Hub scenario result in this run: it progressed to the runway step and failed there (Aeris 4A's heading 87.68 degrees, must be 90 within 1).
The run before this change failed earlier, at the pad hover, so this is not measured against a baseline; not investigated in this plan.

### Verification

- Quick tier (`dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`, three `Passed!` lines): Data 1318 of 1318, ModHost 107 of 107,
  Sim 6187 of 6188 (1 skipped by design). One Sim test, `A_prediction_on_a_star_orbit_costs_next_to_nothing_and_finds_no_landing`, failed once
  under the shared machine's load (10.4 ms a call against a 5 ms bound; `sim/` is not changed on this branch) and passed in the next run.
- Quick tier after (a) (2026-11-18): Data 1318 of 1318, ModHost 109 of 109, Sim 6187 of 6188 (1 skipped by design).
- The modhost tests with `PERIAPSIS_MOD_CORPUS=<modtest copy>` and `PERIAPSIS_KSP_INSTALL=<modtest copy>`: TweakScale, canvas, editor DLL action and
  ModuleManager tests 28 of 29 before the fix below, 29 of 29 after it. `ModuleManagerLoaderTests` failed (the patching thread threw
  `FileNotFoundException` for `KSP_x64_Data/Managed/Assembly-CSharp.dll`, which the test's install copy lacks; ModuleManager reads that file for the
  game version). Fixed in the test: the test copies the stand-in's own Assembly-CSharp file into that place. Not a product change.
- The same run's build warning (xUnit2031, `ModExceptionCapTests`, from plan 1790) is fixed by `Assert.Single(collection, predicate)`.
- Builds with 0 warnings (`--no-incremental`): `godot/Periapsis.Godot.csproj` and `modhost/Tests/Periapsis.ModHost.Native.Tests.csproj`.
- Found in the test run: `CanvasLayoutTests.A_sprite_image_is_a_picture...` failed by 1.5 units because a single-line text grew to its line height;
  a text is now measured as wrapped only when it wraps to more than one line (`CanvasUiRecorder.PreferredAt`).

### (d) Live rescale in the editor (round 2, 2026-11-18: done, harness-verified)

- Cause of "the slider sets nothing" [C, measured]: KSPe's `Type.Find.ByQualifiedName` (run from TweakScale.GUI.Icons' initialiser, reached
  from a throwaway part's Awake) calls `GetTypes()` in the default load context. That context could not bind the stand-in names
  `Assembly-CSharp` and `UnityEngine.CoreModule` (only the mod context answered them), so the scan threw ReflectionTypeLoadException, Icons
  never initialised, TweakScale's Setup threw a NullReferenceException, and its rescale never ran. Fix (generic): `NativeModLoadContext`'s
  default-context `Resolving` handler answers every `StandIns` name with the stand-in assembly (`modhost/Runtime/NativeModLoader.cs`).
  After the fix the Icons failure line is gone from the run log.
- Drawn size: `EditorPartModels.Instance` takes `sizeRatio` and scales the part's copy; `EditorScene.Rebuild` passes `SizeRatioOf(entry)`
  (the provider's `PartScale` ratio, only for a part with saved modules). Before, every part was drawn at stock size (`ScaleRatio` had no
  consumer in the head).
- Fuel capacity: `PartWindowModel.CapacityOf` gives the window's resource rows and the fill clamp the capacity the module left
  (`ResourceMaxAmounts`), not the config's.
- Redraw on a field change: `EditorPartWindows.Run` calls `VariantChanged` for an `ExternalField:` action, so the scene is rebuilt at once.
- Harness `editor-part-mods -mods-tweakscale`: a before picture and a readout of the window's fill lines; the wait after the slider is 1.5 s.
- Verified (`C:/tmp/tsdlg-shots/ts6`, FL-T400 stock 1.25 set to 2.5, modtest install, TweakScale only): slider 2.5, `currentScale` 2.5,
  `rescaleFactor` 2.5, mass 2.000 t dry (was 0.25), resources LiquidFuel 1440/1440 and Oxidizer 1760/1760 (was 180/220), the saved craft
  holds `currentScale = 2.5`. The picture `editor-tweakscale-set.png` shows the tank about twice its stock width. Ratio is 2.5 / 1.25 = 2 (the
  stock tank already sits at 1.25), so the mass is 8 x 0.25 = 2 t and the fuel 8 x 180 = 1440 (exponent 3, as TweakScale does).
- The `-mods-tweakscale` launch step after the reload did not finish (the run stalled at the launch and was stopped once the reload numbers
  were written), so the launch mass and pad check are not measured.

### (e) Hub with all mods (2026-11-18)

- `-harness hub -mods all` on the modtest install (`C:/tmp/tsdlg-shots/hub1`): no TweakScale "Houston" dialog in the picture
  (`hub-overview.png`) or the log; no TypeInitialization or "Method not found" line in the log.
- The wrapped long-dialog picture was NOT taken: no harness scenario shows a canvas dialog with a long message, and building one was not in
  this round. The wrapping is covered only by `CanvasUiTests.A_long_dialog_message_wraps_inside_the_window_and_grows_it`.
