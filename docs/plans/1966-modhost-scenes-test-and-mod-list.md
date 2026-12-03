# 1966: the modhost scene test (SCANsat's field) and the standard `-mods` list

**Status:** on branch `1966-modhost-scenes-test-and-mod-list` (from `origin/experimental-native-modssupport` at `9786fe43`). Committed locally, not pushed.

## Goal

1. `EditorShipTests.The_tracking_station_and_main_menu_scenes_start` failed on `origin/experimental-native-modssupport` with `MissingFieldException`, "Field not found: Sc...". Find which mod reads which stand-in member, and make the test pass.
2. Briefs have said "plan 1891's 55-mod list" for harness runs, but no written copy of it exists. Write one standard list down where agents can find it.

## 1. The missing field

The full message, from the test run with `PERIAPSIS_MOD_CORPUS=<KSP-modtest>`:

    System.MissingFieldException: Field not found: 'ScaledSpaceFader.r'.
    at SCANsat.SCAN_Unity.SCAN_UI_Overlay.removeOverlay(Boolean immediate)
    at SCANsat.SCAN_Unity.SCAN_UI_Overlay.OnDestroy()

The reader is SCANsat, in the main-menu scene, when its overlay is destroyed. The failing access is a field load on `ScaledSpaceFader.r`. The stand-in declared `r` as a property (`public UnityEngine.Renderer r { get; set }`-style with a lazy getter), so the field lookup found nothing.

**Change.** `modhost/Stubs/Assembly-CSharp/World.cs`:

- `r` is now a public field of type `UnityEngine.Renderer`, as the original's is. Name and type are the ones the field lookup asks for. The type was not dumped from the IL signature directly; it is confirmed by the field lookup succeeding, since .NET matches a field by name and signature.
- The renderer is made when `PeriapsisMainTexture` is set (the same code as the old getter, moved into `MakeRenderer`). A field cannot be lazy, and `NativeWorld.Body` already forced the renderer right after setting the map, so the timing for stock bodies is unchanged.
- A body with no map keeps no renderer, as before.

`modhost/Runtime/NativeWorld.cs`: removed the explicit `_ = fader.r;` read, which the setter now covers.

`modhost/Tests/ScaledSpaceFaderTests.cs`: the first test is renamed to say the renderer is made when the map is given. Its assertions are unchanged (one ask of the map, the renderer is the component, the material carries the map).

## 2. The standard `-mods` list

A search of `docs/plans/` (18xx, 19xx), `godot/Scripts/Harness` and the rest of the repo found no list named after plan 1891; plan 1891's own file is a launch-altitude note with no list. So the standard list is written as the mod-test install's `GameData` folder list now, per the brief's fallback.

It is in `modhost/README.md`, under "The standard `-mods` list (plan 1966)", with the `PERIAPSIS_MODHOST_NATIVE_MODS` line. The list is 60 entries: 58 mod folders and 2 DLL files (`999_Scale_Redist.dll`, `ModuleManager.4.2.3.dll`). Excluded: the stock folders `Squad` and `SquadExpansion`, and the ModuleManager cache files and the FAR data file that sit beside the mods. The earlier "51 folders" count (plans 1786, 1962) and the brief's "55" no longer match the install; the README says so.

## Tests

- `PERIAPSIS_MOD_CORPUS=<KSP-modtest> dotnet test modhost/Tests/Periapsis.ModHost.Native.Tests.csproj --filter "EditorShipTests|ScaledSpaceFaderTests|ScansatFlightTests"`: 13 passed, 0 failed, 0 skipped. The scene test passes, with 0 exceptions in both the Dynamic Battery Storage and SCANsat scenes.
- Quick tier (`Tier!=Install&Tier!=Slow`) and `--no-incremental` build of `Periapsis.sln`: see the hand-back.

No harness run was needed for this plan.
