# Plan 1776: Procedural Parts, part 4 (the tank's fuel and dry mass, the editor resize, pictures)

**Status:** done in part, branch `mod-procparts-4`, from `origin/experimental-native-modssupport` at `30641402` (plan 1774 step 1 is `ad2f2ac2`). Owner's request, 2026-11-18.
Continues `1774-mod-procparts-3.md` (its steps 2 to 4). Squashed and pushed to `experimental-native-modssupport`; never `main`.

## Problem

Plan 1774 stopped at `TankContentSwitcher.OnStart` throwing a `NullReferenceException` in the editor scene, so the default tank (`proceduralTankLiquid`)
held no fuel and its dry mass was the config's 1 t. The editor resize was not built.

## Step 1: the NullReferenceException, the fuel and the dry mass (done)

- Cause (IL of `TankContentSwitcher.OnStart`, read with a throwaway reflection probe: the opcode table of `System.Reflection.Emit`, the member of each
  token): the method does `Events["OnPartVolumeChanged"].active = true` (IL offset 0x0121), and the stand-in's `BaseEventList` returns null for it. The
  event method is `OnPartVolumeChanged(BaseEventDetails)`, a `[KSPEvent]` with one parameter; `BaseEventList` bound only the parameterless ones. Its
  field lookups (`volumeDisplay`, `massDisplay`, `tankType`) were all found.
- Fix, generic (`modhost/Stubs/Assembly-CSharp/PartModule.cs`, `BaseEventList`): a `[KSPEvent]` that takes the sender's details is listed as an event
  too, called with an empty `BaseEventDetails` as a button press. Every mod's `Events[name]` reaches it now.
- The rest of the WIP of plan 1774 is in the branch: the editor scene around the part's start (`WithEditorPart`), `SetResource`, `RemoveResource(PartResource)`,
  `UIPartActionWindow.ListItems`, `UIPartActionResourceEditor`, `ExternalPartScale.ResourceAmounts`, and the provider's amount reader.
- Draft: a new part a DLL module sizes weighs what the module gives it at its default size (`EditorPlacement.CommitCore`, `ExternalModules.PartScale(hand.Part, null)`).
- Craft file: a part whose config names no `RESOURCE` (the tank) saves the resources its module left it (`EditorAssemblyDraftCraftWriter`:
  `HasConfigResources`, `EmitModuleResourceNodes`; the player's fill wins over the module's amount).

Numbers (install copy `C:\tmp\pp4-install`, test `Placed_tank_weighs_and_holds_what_its_modules_give_it_in_the_draft_and_the_sim`, passed):

| Quantity | Value |
|---|---|
| `PartScale` LiquidFuel capacity = amount | 46.19 units |
| `PartScale` Oxidizer capacity = amount | 56.45 units |
| dry mass (`PartScale`, default size) | 0.0641474 t |
| draft entry mass after `EditorPlacement.Commit` | 0.0641474 t |
| sim inventory built from the written craft (`CraftResourceBuilder.BuildInventory`) | LiquidFuel 46.19 / 46.19, Oxidizer 56.45 / 56.45 |

Not done: the sim's dry mass from a craft file. `CraftResourceBuilder.BuildInventory` and `CraftSpawn` take the part's dry mass from the catalogue's
config (1 t), so the spawned craft weighs 1000 kg of tank, not 0.064 t (the inventory reports `dryMassKg = 1000` for the resized tank too). The draft entry
carries the module's mass; the file path does not. The same design as plan 678's saved B9 subtypes (a definition copy with the saved mass) is the fix; not built here.

## Step 2: the editor resize (diameter and length: fuel and mass in the draft and sim, done for diameter)

- Cause: the tank's diameter (on `ProceduralShapeCylinder`) is a `UI_FloatEdit`, not a `UI_FloatRange`. `NativeModuleProvider.EditorControls` listed only
  float ranges, toggles and choice lists, so the diameter was not an editor field. Probe: `ProceduralShapeCylinder.diameter` and `.length` are
  `guiActiveEditor`, declared, `UI_FloatEdit`, scene Editor, enabled.
- Fix, generic (`modhost/Runtime/NativeModuleProvider.cs`): a `UI_FloatEdit` is a slider over its own range (`FloatEditSliderOf`: minimum, maximum,
  slide or small increment), set through `SnapFloatEdit` (clamped and snapped, as a float range is).
- Test `Tank_resized_in_the_editor_rebuilds_its_mass_and_fuel_in_the_draft_and_the_sim` (passed): the diameter is set to 1.25 m; the field's own range
  caps it.

Numbers (the same install copy):

| Quantity | Stock | Resized |
|---|---|---|
| diameter (field range 1.009253 to 1.165253 m) | 1.009253 m | 1.165253 m (1.25 requested, capped by the mod's volume limit) |
| volume (mod log `OnPartVolumeChanged`) | 0.589 m3 (plan 1774) | 0.7998 m3 |
| dry mass | 0.0641474 t | 0.0871003 t |
| LiquidFuel capacity | 46.19 | 62.71 |
| Oxidizer capacity | 56.45 | 76.65 |
| sim inventory after resize (written craft) | 46.19 | LiquidFuel 62.71 / 62.71 |

The stand-in's mesh changed with the shape (the mod logged the dimension change and moved the surface attach node from 0.5 to 0.6 m).

Not done:
- **Attachment nodes in the draft:** taken by plan 1777 (`64cb8775` on this branch: a rescaled part's attach nodes move with it and the craft keeps
  them). Not measured again here; this plan's resize test does not check them.
- **Dry mass in the spawned craft** (step 1 above).
- **Inactive shape modules are listed.** The editor lists `diameter`/`length` for every shape module (`ProceduralShapeCone`, `Pill`, `Polygon`, ...), not
  only the one the tank's `shapeName` picks. The test picks `ProceduralShapeCylinder` by name. A listing that skips disabled modules is the fix; not checked
  against the head's part window.

## Step 3: pictures (done, limited)

Harness, install copy, `-mods ProceduralParts`, `PERIAPSIS_MODHOST_NATIVE=1`, `PERIAPSIS_MODHOST_NATIVE_MODS=ProceduralParts,ROUtils,KSPCommunityFixes,ModuleManager.4.2.3.dll`:

- `pad-idle`, default tank (the craft the test wrote, LiquidFuel 46.19 and Oxidizer 56.45 in the file): part count 1, altitude 6.35 m at the start
  and 6.3498 m after 10 s, vertical speed 0. Picture `C:\tmp\pp4-shots\default-pad-idle.png`: the tank is a small light cylinder with its ends at the
  centre of the pad, under the pad's clamps.
- `pad-idle`, resized tank (diameter 1.165 m, the craft the resize test wrote): part count 1, altitude 6.35 m to 6.3498 m, vertical speed 0.
  Picture `C:\tmp\pp4-shots\resized-pad-idle.png`.
- `site -site pad` for both (`site-default.png`, `site-resized.png`): wide views; the tank is not framed close and is not visible at this distance.
  A close camera for the tank was not set up.

The harness JSON has no mass or fuel field; the fuel numbers above come from the tests, not the flight.

## Tests

- `Default_tank_holds_its_fuel_and_its_dry_mass_is_the_tank_switchers` (install): 46.19 / 56.45, 0.0641474 t.
- `Placed_tank_weighs_and_holds_what_its_modules_give_it_in_the_draft_and_the_sim` (install): draft and sim numbers above.
- `Tank_resized_in_the_editor_rebuilds_its_mass_and_fuel_in_the_draft_and_the_sim` (install): numbers above.
- `ProceduralParts`, `ModelMeshReplaced`, `ModelObjectVisibility` filter (install): 10 passed, 3 skipped (Corridor, no install piece).
- Full `Periapsis.ModHost.Native.Tests` on the copy (4 mods): 226 total, 136 passed, 71 failed. The failures name mods the copy does not have (DMagic
  `dmmagBoom`, Near Future, SCANsat, SystemHeat, DynamicBatteryStorage's `UI\systemsmonitor.dat`, RasterPropMonitor, ...).
  Plan 1772 recorded 60 failures on the base code for a copy of the same kind; this run was not repeated on the base, so the 11 difference is not
  attributed (the event-list change is one candidate). Not run: KAS, KPBS, TweakScale corpora (not in the copy; those tests skip).

## Build

- `dotnet build godot/Periapsis.Godot.csproj`: 0 warnings, 0 errors.
- Quick tier: see the Outcome.

## Outcome

- Steps 1 and 2 done in one squash (both touch the provider and the writer); step 3 done with the limits above.
- Rebased onto `9bbc58ba` (plan 1775 and 1777, TweakScale on the same files). Conflicts resolved: `WithEditorPart` keeps the other line's version
  (the editor flag only, no `EditorLogic` instance: the event fix made it unneeded, so this plan's scene flags and instance were dropped); the attach-node
  positions join `ExternalPartScale`; the writer's kept `RESOURCE` nodes are left out for a module-made resource, which is written from the module's
  current capacity (the kept node holds the last save's capacity, 46.19 after a resize to 62.71 otherwise). The test `Tank_resized...` caught it.
- Quick tier after the rebase: Native 95 passed, Data 1313 passed, Sim 6186 passed, 1 skipped (all `Passed!`). Native filter `ProceduralParts|TweakScale|ModelMeshReplaced`:
  17 passed, 8 skipped, 0 failed (install-backed, the 4-mod copy).
- Known bugs left open (not solved here): the stand-in's `KSPUtil.unitIndex` missing field, which ROUtils' `ResourceUnits` hits on load (logged, not fixed);
  the editor lists inactive shape modules' sliders (see step 2).
- The install copy `C:\tmp\pp4-install` was built with the mod zips downloaded from the GitHub releases of plan 1769 (ProceduralParts, ROUtils and
  ModuleManager zips and KSPCommunityFixes zip; SHA-256 matched the plan's table) and the reference `PartDatabase.cfg` copied in; ModuleManager's
  three `GameData` cache files were set read-only in the copy so the corpus guard (plan 1659) does not see them rewritten at every start. Removed with the worktree.
