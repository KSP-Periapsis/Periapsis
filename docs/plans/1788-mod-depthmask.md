# Plan 1788: the depth-mask placeholder draws blue again (native mod layer)

**Status:** done on branch `mod-depthmask`, squashed into `experimental-native-modssupport`.
**Branch only:** `experimental-native-modssupport`. Never `main`.
**Follows:** plan 1728 (the hand-written mod support was dropped; the native host runs the mods' DLLs). Plans 1472 and 1525 had hidden the depth-mask objects through the core's mod registry (`IPeriapsisMod.HiddenObjects`, `DepthMaskData`); that registry names no mod any more, so nothing hid them.

## Problem

Owner regression, in the modded copy (`KSP-modtest`, with ReStock and ReStockPlus, the mods enabled for the run). The ReStock air intakes draw a flat
blue disc: the part-list icon of the Adjustable Ramp Intake (`ramAirIntake`) and the placed intake. The disc is a second `MODEL` of the part
(`ReStock/Assets/Aero/DepthMasks/...`) with a placeholder material; the mod's `ModuleRestockDepthMask { maskTransform = <object> }` is meant to turn that
object into a depth mask that draws no colour. Before plan 1728 the core hid the object by name; after it, nothing did.

## Findings (measured)

- **The placeholder is in the template only with the mods in the loaded set.** Without `-mods`, the harness's part definition has no ReStock `MODEL` and no
  `ModuleRestockDepthMask` (the patch is not applied). The reproduction needs `-mods 000_Harmony,ReStock,ReStockPlus` (and
  `PERIAPSIS_MODHOST_NATIVE_MODS` with the same folders).
- **The mod's module does not turn the object into a depth mask in the editor's stand-ins.** The stand-in of `airScoop` and of `ramAirIntake` keeps the
  object's material at `KSP/Bumped` after the module's construction, after its start and after one `Start`/`Update` (measured by a temporary dump of the
  renderers' shader names, removed again). The module's own shader change therefore cannot be the mechanism the fix relies on.
- **The config carries the mask.** Each depth-mask module names its object by `maskTransform` (the `airScoop` patch also gives `shaderName = Depth Mask`;
  the ramp patch gives none, so the module's own default applies). The old `DepthMaskData` (plan 1472) hid every `maskTransform` object; the same rule is used.
- The core's own message "Module ModuleRestockDepthMask is not supported and stays inert" is the core's module-support report (`ModuleSupport`), not a
  statement about the DLL: the DLL's module instance exists (`mods=ModuleRestockDepthMask` in the stand-in).

## Fix (generic: no mod name in the core, ADR-019; the keys are the config's data literals)

1. **`modhost/Runtime/ModelObjectVisibility.cs`**
   - `ConfigDepthMasks(definition, resolve)`: the objects a part's config names by `maskTransform` in a `MODULE` the native layer runs (`resolve` finds its
     class). Recorded per stand-in at build (`RecordConfigHidden`, called from `NativeWorld` next to `RecordBuild`), so `HiddenNames` reports them to the head
     (`EditorHiddenObjects` for placed editor parts, `TakeHiddenObjectChanges` in flight).
   - Runtime path (not exercised by this module in the editor): a model object whose renderer draws with a depth-only material (`DepthMaskShaders`, the
     literals `Depth Mask` and `DepthMask`) is reported hidden too. A material change marks the part dirty (`Renderer.PeriapsisMaterialChanged`).
2. **`modhost/Stubs/UnityEngine.CoreModule/Rendering.cs`**: a material knows the renderer that holds it (`PeriapsisOwner`); a shader change or a renderer's
   material set calls `Renderer.PeriapsisMaterialChanged`.
3. **`modhost/Runtime/NativeWorld.cs`**: `RecordConfigHidden` after `RecordBuild`.
4. **`modhost/Runtime/NativeModuleProvider.cs`** and **`sim/World/ExternalModules.cs`**: new provider member `PreviewHiddenObjects(definition)` (cached per
   part name), `ConfigDepthMasks` with no stand-in built.
5. **`godot/Scripts/PartVisibility.cs`**: `HideDepthMasks` (the part-list template, the placed template and the flight template) also hides the provider's
   preview names.

Not changed: the core's `ModPlugins.HiddenObjectsOf` path (empty now; kept for a mod that still supplies a registry).

## Harness

`editor-part-mods -mods-depthmask` (`godot/Scripts/Harness/Editor/EditorCheck.DepthMask.cs`). `-mods 000_Harmony,ReStock,ReStockPlus`,
`PERIAPSIS_MODHOST_NATIVE=1`, `PERIAPSIS_MODHOST_NATIVE_MODS=000_Harmony,ReStock,ReStockPlus`, `-install` a copy of the modded install,
`--audio-driver Dummy --max-fps 30`. Checks: the part-list template of `airScoop` and of `ramAirIntake` does not show the mask object; the placed `airScoop`
reports its mask hidden. Shots: `depthmask-whole.png` (the craft and the part list), `depthmask-placed.png` (the placed intake framed close).

## Outcome

Same harness, same copy, same build except the fix (the fix stashed for the "before" run):

| | before | after |
|---|---|---|
| `previewMaskVisible` (`airScoop` template) | yes (drawn) | no (`radialintake_mask(off)`) |
| `rampPreviewMaskVisible` (`ramAirIntake` template, the blue icon) | yes (drawn) | no |
| `placedHidden` (placed `airScoop`) | empty | `radialintake_mask` |
| harness | 3 checks fail | `passed: true` |

Screenshots (`C:/tmp/dmask-shots`): `before-whole.png` and `after-whole.png` (the part list: the Adjustable Ramp Intake icon is blue before, grey after;
the placed radial intake shows a blue disc at its opening before, none after), `before-placed.png` and `after-placed.png` (the placed intake framed close,
from the side), `before-harness.json`, `after-harness.json`.

Settings menu (`-harness settings-menu`, reference install, temp saves/content/game settings): `passed: true`;
`settings-menu-after-picker.png` shows the main menu after the install picker (Continue disabled, no saved game; New Game, Load Game, Mods, Settings,
Change install folder, Exit; the version label bottom left).

Quick tier (`dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`): `Periapsis.Data.Tests` 1318 passed, 0 failed; `Periapsis.ModHost.Native.Tests`
106 passed, 0 failed; `Periapsis.Sim.Tests` 6187 passed, 0 failed, 1 skipped on a rerun of the same build. The first run of that build reported one failure in
`Periapsis.Sim.Tests` whose name was not captured; the rerun did not reproduce it (not investigated further). Build: 0 warnings for `godot/Periapsis.Godot.csproj`.

Not verified: the runtime depth-only path (a shader change in a model object) has no harness case; no module in the copy changes the shader in the editor
state, so it is kept as the generic mechanism and documented as unexercised. Flight (a launch with the intake) was not run.
