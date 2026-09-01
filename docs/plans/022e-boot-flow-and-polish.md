# 022e-boot-flow-and-polish.md — Boot Flow, Scene Rename and Polish

**Status: implemented.** Cold boot requests SpaceCenter and loads `WorldScene`. Hub camera default
100 m, min 30 m. Glow, sound and structure offsets left as shipped. Labels are world-space TMP
(size 30) under SimHost — readable at the default distance, smaller when zoomed out. Two-loop
playthrough verified. `grep FreePlay unity/Assets` still hits `DemoFreePlayHost` /
`DemoFreePlaySession` by design.
**Created:** 2026-08-30
**Part of:** `docs/plans/022-scene-flow-and-interaction.md` (read it first — architecture and shared decisions live there)
**Depends on:** `022a`–`022d`

## Goal

The game starts at the space center, the scene is named for what it now is, and the hub looks and
sounds finished. This is the part that turns a working loop into the game's front door.

## Problem

After `022d` the loop works but nothing uses it by default: booting still drops the player onto the
pad with a demo craft, because `LoadingSceneManager` and `PathPickerUI` load `FreePlay` with no
intent. The scene is also still called `FreePlay`, which stopped being true the moment it acquired a
hub. And the hub is functional but unpolished — placeholder materials, untuned sounds, camera limits
verified only roughly.

## Solution

**Boot into the hub.** `LoadingSceneManager` and `PathPickerUI` request a SpaceCenter intent before
loading the world scene. `DemoFreePlayHost`'s test toggle from `022a` is removed — the real entry
point replaces it.

**Rename `FreePlay` → `WorldScene`.** The `.unity` files are generated artifacts of
`Editor/SceneBuilder.cs` (`Periapsis → Build Scenes`), so the rename happens in the builder and in
the hardcoded `"FreePlay"` string literals — `SceneBuilder.cs:113`, `:248`, `:288`,
`LoadingSceneManager.cs:119`, `PathPickerUI.cs:226`, `EditorLaunchUI.cs:121` — not by renaming an
asset. The old `FreePlay.unity` and its `.meta` are deleted only after `Build Scenes` has produced
the replacement.

This is scheduled last on purpose: it is cosmetic, it touches every boot path, and doing it earlier
would have made every other part rebase across it. It is also the one item in plan 022 that can be
dropped wholesale without affecting anything else.

**Polish.** Materials tuned so the hover glow reads both in daylight and on the night side; sound
levels balanced; camera limits verified against real terrain from every angle rather than a flat
assumption; label legibility checked against both terrain and sky; structure offsets tuned so nothing
intersects the pad deck.

## File Changes Summary

| File | Change | Rationale |
|------|--------|-----------|
| `unity/Assets/Periapsis/Editor/SceneBuilder.cs` | Modify | `BuildFreePlayScene` → `BuildWorldScene`, output `WorldScene.unity`, build settings, default-editor-scene guard |
| `unity/Assets/Periapsis/Scripts/LoadingSceneManager.cs` | Modify | SpaceCenter intent; renamed scene target |
| `unity/Assets/Periapsis/Scripts/PathPickerUI.cs` | Modify | Same |
| `unity/Assets/Periapsis/Scripts/VesselEditor/EditorLaunchUI.cs` | Modify | Renamed scene target |
| `unity/Assets/Periapsis/Scripts/DemoFreePlayHost.cs` | Modify | Remove the `022a` test toggle |
| `unity/Assets/Periapsis/Scenes/FreePlay.unity` (+ `.meta`) | Delete | Superseded by the generated `WorldScene.unity` |
| `unity/Assets/Periapsis/Scripts/SpaceCenter/*` | Modify | Material, sound and camera-limit tuning |

## Implementation Order

1. Boot paths request a SpaceCenter intent; remove the test toggle. Verify booting reaches the hub
   **before** renaming anything.
2. Rename in `SceneBuilder`, then the remaining string literals; rebuild scenes; delete the old
   asset.
3. Polish pass.
4. Full-loop test, twice.

## Verification

**Functional**

| Step | Expected |
|------|----------|
| Launch the game cold | PathPicker (first run) → Loading → **space center**, no craft anywhere |
| `Periapsis → Build Scenes` | Five scenes produced, build settings updated, Editor left on `LoadingScene` |
| `grep -r "FreePlay" unity/Assets` | No matches |
| Hover a structure at night | Glow still reads |
| Orbit from every angle | Camera never goes below terrain |
| Full loop, twice | Completes with no errors, no accumulation, no reload |

**Regression:** the whole umbrella "unchanged-flight check" — launch from the editor still reaches
the pad with correct mass, staging and attitude dynamics; Surface mode, time warp, staging and the
debug overlay unaffected.

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---------|--------|-----------|
| The rename breaks a boot path found only at runtime | Medium | Rename after the boot change is verified, so a failure is attributable to one edit; finish with a grep for the literal |
| Deleting `FreePlay.unity` before `WorldScene.unity` exists | Medium | Delete only after `Build Scenes` has produced the replacement and it has been entered once |
| Polish drifts into rework | Low | Tuning is serialized-field changes only; anything needing a code change is a follow-up plan |
| Booting into the hub hides flight regressions from casual testing | Low | The regression pass explicitly launches a craft |
