# 1934: KIS flight drop and pick-back, the setup warnings, the CameraRaster order dependence

**Status:** partly done. Items 2 and 3 are fixed and tested. Item 1 (drop and store back in flight) is **not** working yet: the drop reaches KIS's own `CreatePart` and stops at a stand-in gap that is not fixed. Committed on `1934-kis-flight-drop` (from `origin/experimental-native-modssupport`), not pushed.

## Item 2: the three "setup improperly ... Drop it!" warnings (done)

KIS's `PartNodeUtilsImpl.PartSnapshot` runs `CleanupModuleFieldsInPart` on an item's prefab. It calls `CleanupFieldsInModule` per module inside a `catch` that logs "setup improperly ... Drop it!" and removes the module. So each warning means `CleanupFieldsInModule` threw. Calling it directly (new test `Kis_item_prefab_modules_pass_the_setup_check_without_an_exception`) named two stand-in gaps, in order:

1. `MissingMethodException: BaseField`1.SetValue(Object, Object)` returns bool in stock KSP (KIS does `callvirt SetValue; pop`). The stand-in returned void. Fixed: `BaseField<TAttr>.SetValue` returns true once set (`modhost/Stubs/Assembly-CSharp/PartModule.cs`). [H]: a stock failure return value is not known.
2. `MissingFieldException: ModuleScienceLab.ExperimentData`: KIS's workaround stores a `List<string>` there (IL decoded with the modil `SpecName` mode below). Added the field (`GameMisc.cs`).

Measured: harness run 2 (before the fix) logs 12 warnings (4 per item); run 3 (after) logs 0.

## Item 1: drop and store back (not done)

The drop path (`KIS_Item.Drop(Part)`, the context menu's call, which calls `KIS_Shared.CreatePart`) was driven from the harness (`-mods-kis-drop <slot>`, `NativeModuleProvider.KisFlight.cs`). Each run stopped at the next stand-in gap, in order:

| run | refusal inside KIS | fix |
|---|---|---|
| 2 | `MissingMethodException ProtoPartSnapshot..ctor(ConfigNode, ProtoVessel, Game)` | constructor added (`MissionControl.cs`) |
| 3 | `NullReferenceException` in `KIS_Item.Drop` at IL 51 | (see run 4) |
| 4 | the same, with the fault site: `evaTransform.get_rotation` | a container item has no EVA transform; the container's part transform is given to it on the drop path [H] |
| 5 | `MissingMethodException FlightState.ContainsFlightID(UInt32)` in `KIS_Shared.CreatePart` | added (`MissionControl.cs`) |
| 6 | `MissingFieldException ProtoPartSnapshot.parentIdx` in `KIS_Shared.CreatePart` | **open** |

Open after run 6, in KIS's `CreatePart` order: `parentIdx` (and whatever `CreatePart` touches next: `ProtoPartSnapshot.Load`, `Vessel.Parts`, `Part.UpdateOrgPosAndRot`, the `WaitAndCouple` and `WaitAndMakeLonePart` coroutines).

Two problems this leaves:
- **The item is lost when the drop fails.** `KIS_Item.Drop` calls `StackRemove(1)` before `CreatePart`, so every refused run left the container one item short (3 items before, 2 after in runs 2, 5 and 6). A refused drop should not remove the item; fixing `CreatePart` fixes this for the normal path, but a refusal should be rolled back too.
- **The sim does not see a dropped part.** Even with `CreatePart` working, the part it makes lives only in the stand-in world. Nothing bridges a stand-in part created or consumed by a mod into a sim vessel. The sim's `SpawnStrandedPart(vesselName, partName, body, altitude, lat, lon)` and `RemoveVessel(index, VesselRemoval)` exist and would be the two ends of that bridge. This is the main missing piece of item 1, not a stand-in gap.
- **Pick-back not exercised.** `KisFlightPickBack` (sets `KISAddonPickup.draggedPart`, runs `ModuleKISInventory.PutDraggedItemIntoEmptySlot()`) is written and runs, but refuses with "no dropped part" because no drop succeeded. Its result is unmeasured.
- **Not measured:** the screenshot of the dropped item (none exists yet), and "0 new exception sites": the drop's exceptions are caught by reflection and counted in the refusal text, not in `Digest`.

## Item 3: CameraRasterTests order dependence (done)

`CameraRaster` draws every mesh renderer of the static `EngineRuntime.Current`. `CameraRasterTests` had no collection, so xunit ran it in parallel with the `NativeWorld` collection, which calls `EngineRuntime.Reset()` and adds objects. Also, objects a previous test left on a culling layer stayed in that static list. Fix: `[Collection("NativeWorld")]` on the class, and `EngineRuntime.Reset()` at the start of each scene helper (`modhost/Tests/CameraRasterTests.cs`). The failure was seen once in a quick-tier run and not reproduced alone; the fix removes both sources, but a second quick-tier run to confirm was not done.

## Tools

- `docs/analysis-tools/modil/Program.cs`: a TypeSpec now decodes to its type name (`SpecName`, through the existing `ReadType`), not as a hex blob. Needed to read the `ModuleScienceLab.ExperimentData` type.

## Harness and run settings

Scenario: `editor-part-mods -mods-part-sweep 1 -mods-part-list KIS_Container2 -mods-kis-items KIS_wrench,KIS_electricScrewdriver,KIS_guide -mods-kis-drop 0`, install `KSP-modtest` (read only), `PERIAPSIS_MODHOST_NATIVE=1`, `PERIAPSIS_HARNESS_STALL_S=600`, `--max-fps 30 --audio-driver Dummy`, fresh `-saves` and `-content-settings` per run, runs under `C:\tmp\p1934-runs`.

Mod list: the 1891 list **plus `KIS`**. The 1891 list has no `KIS` folder, and `-mods` limits the catalogue, so `KIS_Container2` was missing from the craft (run 1, `missingParts`). Recorded here as a deviation.

## Checks

- Build `godot/Periapsis.Godot.csproj`: 0 warnings (last build, after run 5).
- Modhost KIS tests (`Kis_`, with `PERIAPSIS_MOD_CORPUS`): 2 passed.
- Quick tier `dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"` with `PERIAPSIS_KSP_INSTALL`: Data 1335 passed, ModHost 345 passed (7 skipped), Sim 6210 passed (1 skipped), 0 failed.

## Open

- Item 1 as listed above: `parentIdx` and the rest of `CreatePart`, the refused-drop item loss, and the sim bridge (stand-in part to sim vessel and back).
- The drop's screenshot (`p1934-drop.png`) and the pick-back measurement.
- The GUI context-menu drop path needs the same `evaTransform` fix at item creation; the harness path sets it on the drop path only [H].
