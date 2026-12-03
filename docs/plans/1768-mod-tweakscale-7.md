# Plan 1768: TweakScale through the native host, round 7 (the install location, the reload, the drawn size)

Status: partly done. Continues `1767-mod-tweakscale-6.md` (its step 1 diagnosis is the start of this round). Branch `mod-tweakscale-7`
(from `origin/experimental-native-modssupport` at `a4df3eee`). Target `experimental-native-modssupport`, never `main`.

## Goal

Four steps: (1) a stand-in game assembly reports the install's real path, so TweakScale's `Icons` type initialiser runs; (2) a part loaded with
`currentScale` 2.5 ends at `rescaleFactor` 2.5; (3) the size, mass, resources and node offsets TweakScale writes reach the draft; (4) a harness run
(editor, reload, launch) with pictures. This round does (1) fully, (2) by measurement, (3) the size only, and does not do (4).

## Step 1: the stand-in's location (done)

Measured (install-backed test `Icons_type_initialiser_runs_without_exception`, reproduced before any change): `TweakScale.GUI.Icons..cctor` threw
through `KSPe.IO.Path.Origin`, which returns null because the stand-in's `Assembly.Location` has no `GameData` above it.

Change:

- `modhost/Runtime/ModAssemblyRewriter.cs`: a mod DLL's `MemberRef`s to `System.Reflection.Assembly::get_Location` and `get_CodeBase` have their
  class column retargeted to the `TypeRef` row of a stand-in class the mod already names (`ConfigNode`, else `PartModule`). Only that column of
  the `MemberRef` row changes (a `MemberRefParent` coded index, tag 1); no row is added and the signature stays the same, so the call binds to the
  stand-in method of that name. The rewrite is generic: no mod name.
- `modhost/Stubs/Assembly-CSharp/AssemblyLocation.cs` (new): `StandInAssemblyLocation.Location` answers for the stand-in assembly with
  `<GameHooks.InstallRoot>/KSP_x64_Data/Managed/Assembly-CSharp.dll` (a file the install has); a mod assembly loaded from a rewritten copy answers
  with the file it came from (`GameHooks.AssemblyPaths`); anything else with its own `Location`. `CodeBase` is the same path as a file URI.
- `ConfigNode` and `PartModule` stubs: `get_Location` and `get_CodeBase` forward to it (the receiver is the real Assembly object; the stub reads it
  with `Unsafe.As`, which is safe because the call only ever arrives with an Assembly).
- Second blocker found: KSPe's icon path is relative to the working folder. The host already runs mod code with the install folder as the working
  folder (`NativeModuleProvider.InstallFolderScope`); the test now does the same around the initialiser.

Result: `Icons_type_initialiser_runs_without_exception` passes. `Toolbar_icon_pngs_decode_through_the_stand_in` (the PNGs decode through the stand-in
`LoadImage`) passes. Native host project: 98 passed, 0 failed, 102 skipped (skips are tests of other installs, as before).

Limit: a mod DLL that names neither `ConfigNode` nor `PartModule` keeps its `Location` call unchanged (empty in the Godot head). A class that a DLL
never names cannot carry the shim without adding a `TypeRef` row, which this rewrite does not do.

## Step 2: the lifecycle and the reload (measured, no reorder)

A throwaway editor part with the saved `currentScale` 2.5 (`SetEditorField` then `PartScale`) reaches `rescaleFactor` 2.5 and the `model` child at
`localScale` 2.0 inside `UpdateModules` (a probe read the stand-in part, since removed). The slider reads 2.5 when rebuilt from the saved node
(`EditorFields`). So the reload path already rescales; no lifecycle change was made.

The round's brief proposed `OnLoad` before `Awake`. Not done: `AddComponent` runs `Awake` (and `OnAwake`) at once, so `Load(node)` cannot come first
through that call without restructuring how the host creates modules. Nothing measured needs it. Flagged for the owner.

## Step 3: what TweakScale writes (members and measurements)

Members the DLL names but the stand-in lacked (`docs/analysis-tools/modsigs` on `Scale.dll`, `--only Assembly-CSharp`). Added to the stubs, each a
plain member with the signature the DLL names:

| member | signature | effect of its absence |
|---|---|---|
| `ShipConstruction.ShipManifest` | `VesselCrewManifest` | `MissingFieldException` logged on the set |
| `PartCrewManifest.partCrew` | `string[]` | `MissingFieldException` aborts the rescale |
| `PartCrewManifest.RemoveCrewFromSeat(int)` | method | not reached yet (no crew) |
| `VesselCrewManifest.SetPartManifest(uint, PartCrewManifest)` | method | not reached yet |
| `AttachNode.offset` | `Vector3` | `MissingFieldException` aborts the rescale |

Measured on a stock `fuelTank` (FL-T400, TweakScale default 1.25) set to 2.5, read back from the saved node:

- `Part.rescaleFactor` 1.25 to 2.5 (written by TweakScale).
- The `model` child's `localScale` 1 to 2 (written). The part root's `localScale` stays 1, so the old size ratio (`transform.localScale.x`) read 1.
  `ExternalPartScale.ScaleRatio` now reads the model child (or the part root when there is none): 2.0 for 2.5 / 1.25. Test:
  `Tank_set_to_2_5_reloads_at_twice_the_drawn_size`.
- `prefabMass` 0.25, unchanged. `GetModuleMass` 0: the stand-in sums `IPartMassModifier` modules and TweakScale's contributes 0 here. Cause not
  found. The mass stays 0.25 t (not the expected ~8x).
- Attach node positions: not moved on this path (the stock node at (0, -0.9, 0) stays). `originalPosition` is set (plan 1764), so the move is
  possible, but TweakScale's `MoveAttachmentNodes` is not reached from the reload.
- Resources: `PartScale` reports none for this definition (the stand-in part has no resource list), so no fuel number exists yet.

## Step 4: harness (not run)

No harness run and no pictures. The round stopped at the install-backed tests; pictures in `C:\tmp\ts7-shots` do not exist.

## Numbers

- Install-backed TweakScale tests: 11 of 11 (8 before; this round adds 3: the Icons initialiser, the PNG decode, the reload size; the probes are removed).
- Native host project: 98 passed, 0 failed, 102 skipped.
- Stock tank at 2.5: ratio 2.0 (drawn), mass 0.25 t (not scaled), resources none, node offsets unmoved.

## Not done (for round 8)

- Mass: the `GetModuleMass` contribution of TweakScale's `IPartMassModifier` (0 here; find which of its members decides it).
- Resources: the stand-in part's resource list for the tank (none reported), then `maxAmount` scaling.
- Attach node positions: TweakScale's move on the reload path.
- The draft and launch: the sim mass equals the draft's (not measured).
- The part window's readout (1.25 shown before a change, plan 1761).
- Step 4 harness and pictures.
- The lifecycle order the brief asked for (`OnLoad` before `Awake`): not changed; see step 2.

## Outcome

Step 1 done as a generic origin fix (`Location` and `CodeBase` of stand-in and rewritten mod assemblies), with the icon test passing. Step 2: the
reload rescales already; no reorder. Step 3 partial: members added, size from the model child (2.0), mass and resources and node offsets not done.
Step 4 not done.
