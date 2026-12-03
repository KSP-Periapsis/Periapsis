# 1839: KerbalEngineer's overlay NullReferenceException, and the editor run that never finishes

**Status:** on branch `1839-ker-editor-overlay` (based on `1834-tweakscale-prefab-match`). Committed, not pushed, not merged.

Continues plan 1834 (`docs/plans/1834-tweakscale-prefab-match.md`, Open: "re-measure it when that mod's per-frame error is fixed or muted").

## Problem

With every GameData entry of the modtest install loaded (native host), the editor throws `KerbalEngineer.Editor.BuildOverlayPartInfo.Update` NullReferenceException
every frame, and `editor-part-mods -mods-tweakscale` (`PERIAPSIS_TWEAKSCALE_PART=B9_Adapter_SM1`, value 2.5) never writes its JSON.

## Cause (1): two null stand-in members read by `BuildOverlayPartInfo.Update`

The mod's DLL has no line numbers in the stand-in's stack trace (only `at ...Update()`), so the null was pinned from the member accesses
of the public KerbalEngineer source (call sites only, read with WebFetch; the list in `Update` is `EditorLogic.RootPart`, `EditorPanels.Instance.IsMouseOver()`,
`Camera.main`, `Physics.Raycast`, `EditorLogic.fetch.ship.parts`, `EditorLogic.SelectedPart`, and `StageManager.Instance.scrollRect` in its pointer test).
Two of them were `Instance => null` in `modhost/Stubs/Assembly-CSharp/FlightComputers.cs`:

- `EditorPanels.Instance` (its `IsMouseOver()` is called in `Update`'s guard, every frame in the editor).
- `StageManager.Instance` (`scrollRect` read in `IsPointerOverStaging`, every frame in the editor).

Run 2 (only the `StageManager` fix) still threw the same NRE on each frame, which is how the `EditorPanels` member was found.

## Fix

`modhost/Stubs/Assembly-CSharp/FlightComputers.cs`: `EditorPanels.Instance` and `StageManager.Instance` are made once on first use (a `GameObject` with the
component; the stage manager's `scrollRect` is a `ScrollRect` on it). `IsMouseOver()` stays false (the pointer is never over the panels here).

## Tests

`modhost/Tests/EditorOverlayStandInTests.cs` (new, 2 cases):
- `Stage_manager_instance_exists_with_a_scroll_rect_that_mods_can_attach_to`
- `Editor_panels_instance_exists_and_the_pointer_is_never_over_it_in_the_stand_in`

## Cause (2): the run that does not finish

Not found. Facts from the runs:

- Run 1 (the base, `93403c70`): the harness wrote its checkpoint (`harness-tweakscale-checkpoint.json`) after the reload and then stalled at the launch step. Ten minutes (the cap), no final JSON.
  13,424 NullReferenceException lines (26,842 log lines naming `BuildOverlayPartInfo.Update`, two per exception).
- Run 3 (this branch, both fixes): zero overlay exceptions (3 NullReference lines in total, none from the overlay), the checkpoint written, and the run again
  stopped after the reload's screenshot (the log's last line is the editor autosave). Ten-minute cap, no final JSON.

So the per-frame exception flood is not what blocks the harness: the same stall happens with zero overlay exceptions. The stall is at or after the launch step
(the harness waits for `Flight` to become active with one vessel; the log shows no launch line). The load itself was slow in these runs (`ready in 82794 ms`,
longest frame 60343 ms, 42 of 156 frames over 100 ms). Open: the next step is to read the launch step's wait and the flight load in a run with a
`-harness` stack dump (not done in this plan).

## Measurements (run 3, checkpoint; B9_Adapter_SM1 root, value 2.5, the reloaded craft)

| | value |
|---|---|
| slider before (stock) | `Scale: 1.25` (min 0.1, max 20.05) |
| slider after set to 2.5 | `Scale: 2.5` |
| stand-in `rescaleFactor` before / after | 1.25 / 2.5 (the part's mass 0.031 t unchanged) |
| TweakScale `currentScale` / `defaultScale` after | 2.5 / 1.25 |
| draft mass after set | 0.248 t |
| draft mass before set | not read (NaN in the JSON: the harness read it before the entry existed; not a measurement) |
| saved craft | `currentScale = 2.5` and `defaultScale = 1.25` in the `TweakScale` module |
| reload: slider / mass / `currentScale` | `Scale: 2.5` / 0.248 t / 2.5 |

SetupFromConfig NullReferenceException count: **0** in runs 1 and 3. One `TweakScale.TweakScale.Setup` NullReference in run 3 (not `SetupFromConfig`).

## Harness change

`godot/Scripts/Harness/Editor/EditorCheck.TweakScale.cs`: `PERIAPSIS_TWEAKSCALE_PART` names the part placed as the root (default `fuelTank`), recorded as `part`
in the report. Before this change the scenario could not place `B9_Adapter_SM1`.

## Verification

- Quick tier (`dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`, `PERIAPSIS_KSP_INSTALL` = `<install>`):
  Data `Passed! 1335`, ModHost.Native `Passed! 147` (145 + 2 new), Sim `Passed! 6188` (1 skipped). None failing.
- `dotnet build godot/Periapsis.Godot.csproj`: 0 warnings, 0 errors.
- Harness runs: `editor-part-mods -mods-tweakscale`, all 59 GameData entries except Squad (loose DLLs included), native host, `-mod-log info`,
  `--max-fps 30 --audio-driver Dummy`, a fresh `-saves`, temporary content and game settings under `C:\tmp\p1839-*`, the modtest install used in place.
