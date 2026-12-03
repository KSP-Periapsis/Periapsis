# 1763: a native module's hidden model objects reach the head (generic channel)

**Status:** flight part done; editor part known open (see Outcome). Builds on plan 1759 (`1759-mod-kpbs-power.md`, its "Not done": the corridor's front mesh).

## Goal

A native module that turns a model object on or off (`GameObject.SetActive`) changes what the head draws. Three layers, none of them mod-specific (ADR-019):

1. The sim's stack links, for every part (stock neighbours included), fed to the stand-in parts' attach nodes, so a module reads `attachedPart` on its own node.
2. The objects a module changed from the model file, reported per part, only when they change.
3. The head hides or shows those objects by name (flight and editor), writing only on change.

## Outcome

1. **Flight: works and is tested.** `ModelObjectVisibilityTests` (install-backed, KPBS): a corridor with nothing on its front reports `Front` off; with a stock tank on its front, `Front` is not reported. The corridor's model has no object named `Base_Front`; its ends are `Back`, `Bottom`, `Front`, `Left`, `Right`, `Top`, `Middle`, all active in the file. The module's own rule decides which object hides; this channel only carries it. In the tank case the module also reports `Back,Bottom,Left,Right` off (the unattached ends).
2. **Channel design.** `SetActive` changes are reported by the stub (`GameObject.ActiveStateChanged`); `ModelObjectVisibility` marks only the owning part dirty and walks its model only then. A name alone means off (on at build); `+name` means on again (off at build). `TakeHiddenObjectChanges` returns the shared empty array when nothing changed. The sim keeps the link list by reference, and the host re-applies links only when that reference changes. The head applies the set last, memoised; a restored object goes back to its built state.
3. **Editor: known open.** The editor harness `-mods-kpbs-mesh` (`EditorCheck.ModMesh.cs`) records the editor's hidden set; it does not fail the run. Observed: the scripted draft change (`Draft.Clear`, `PlaceRoot`, `Attach`, `Rebuild`) does not reach the building (the status reads "0 parts"); with the tank attached the picture shows the corridor and the report names `Back,Bottom,Left,Right,Top` (the module's rule), but the alone state reports nothing hidden. Not diagnosed. Next step: find which draft source the provider's `ExternalSceneHost` reads and make the scripted edit reach it.
4. **Screenshots (not valid yet):** `kpbs-mesh-corridor-alone.png` shows no corridor; `kpbs-mesh-corridor-tank.png` shows the corridor with status "0 parts". Both in the run folder; not copied to `C:\tmp\kpbs6-shots`.
5. **Test counts:** Sim quick tier 6182 passed, 0 failed, 1 skipped; Data quick tier 1313 passed; ModHost.Native quick tier 73 passed; KPBS install-backed tests pass (`ModelObjectVisibilityTests` 2, `KpbsConverterTests` 3, `KpbsFromDllTests` 1). Godot head: 0 warnings.
6. **Test-run note:** the Sim tests find `docs/` and `content/` by walking up from the test binary. An output folder outside the repo (`dotnet test -o C:/tmp/...`) breaks that (14 failures). Use an in-repo output folder (`-o <worktree>/simout-quick`, then remove it). Set `PERIAPSIS_MOD_CORPUS` only to the copy the test expects: `ModCompatibilityDocTests` and `B9PartSwitch673Tests` read it and fail against the KPBS install copy.
7. **Cost:** not profiled. The no-change path is constant per step by construction (reference-equal link list, shared empty change array, one version compare per editor frame). Not measured with `PERIAPSIS_FRAME_PROF`.

## Changes

- `sim/World/ExternalModules.cs`: `ExternalPartLink`, `ExternalHiddenObjects`, `ExternalVesselState.PartLinks`, provider members `TakeHiddenObjectChanges`, `EditorHiddenObjects`, `EditorHiddenVersion` (defaults).
- `sim/Presentation/DemoFreePlaySession.ExternalModules.cs`: link cache by part list, hidden-object pull after `Step`, `HiddenModelObjects` (primary vessel only, like `ModuleStates`).
- `sim/Presentation/SimPresentationAdapter.cs`, `RenderFrameSnapshot.cs`, `DemoFreePlaySession.cs`: `RenderPartSnapshot.HiddenModelObjects`, memo-compared.
- `modhost/Stubs/UnityEngine.CoreModule/Objects.cs`: `ActiveStateChanged` hook in `SetActive`.
- `modhost/Runtime/ModelObjectVisibility.cs` (new): tracker.
- `modhost/Runtime/NativeModuleProvider.cs`, `NativeWorld.cs`: `ApplyPartLinks`, `CreateBarePart`/`RemoveBareParts` factored out of `MirrorBareParts`, editor accessors.
- `godot/Scripts/PartVisibility.cs`, `VesselNodes.cs`, `Editor/EditorPartModels.cs`, `Editor/EditorScene.cs`: head application.
- `godot/Scripts/Harness/Editor/EditorCheck.ModMesh.cs` (new), dispatch in `EditorCheck.PartMods.cs` (`-mods-kpbs-mesh`, records only).
- `modhost/Tests/ModelObjectVisibilityTests.cs` (new).
- `docs/plans/known-bugs.md`: the corridor front-mesh entry is solved and removed (fixed by this plan); a short open entry remains for `KKAOSS_drill`, `KKAOSS_CrossSection_g` and `KKAOSS_corridor_4`, which share the module and are not checked.

## Not done

- Editor draft path (Outcome 3) and a valid editor picture of both states.
- Harness picture copied to `C:\tmp\kpbs6-shots`.
- Cost measurement with the frame profiler.
- Turn-on of an object the file has off (`+name`) is implemented but not exercised by any test or by the corridor.
