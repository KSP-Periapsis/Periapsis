# 022e — Task: Boot Flow, Scene Rename and Polish

Read `docs/plans/022e-boot-flow-and-polish.md` and its umbrella
`docs/plans/022-scene-flow-and-interaction.md` before starting. Process:
`docs/plans/how-to-implement-a-plan.md`. **Stop before committing.**

**Unity scripts are C# 9.** Match surrounding conventions.

**`022a`–`022d` must be landed and verified before this part starts.**

## Context files to read first

| File | Why |
|------|-----|
| `unity/Assets/Periapsis/Editor/SceneBuilder.cs` | `BuildFreePlayScene`, `UpdateBuildSettings`, `OpenDefaultEditorScene`, `EditorStartScene`. Scenes are generated here — **never hand-edit a `.unity` file** |
| `unity/Assets/Periapsis/Scripts/LoadingSceneManager.cs` | Boot path, `LoadScene("FreePlay")` at line 119 |
| `unity/Assets/Periapsis/Scripts/PathPickerUI.cs` | First-run boot path, line 226 |

## Block 1 — Boot into the hub

**Files:** `Scripts/LoadingSceneManager.cs`, `Scripts/PathPickerUI.cs`, `Scripts/DemoFreePlayHost.cs`

- Both boot paths request a **SpaceCenter** intent before loading the world scene.
- Remove the `022a` test toggle / debug key from `DemoFreePlayHost` — the real entry point replaces
  it.

**Acceptance:** cold launch reaches the space center with no craft anywhere. **Verify this before
starting Block 2** so a boot failure is attributable to one edit rather than to the rename.

## Block 2 — Scene rename

**Files:** `Editor/SceneBuilder.cs`, `Scripts/LoadingSceneManager.cs`, `Scripts/PathPickerUI.cs`,
`Scripts/VesselEditor/EditorLaunchUI.cs`, `Scenes/FreePlay.unity` (+ `.meta`)

- `SceneBuilder`: `BuildFreePlayScene` → `BuildWorldScene`, output `WorldScene.unity`, update
  `UpdateBuildSettings` and the `OpenDefaultEditorScene` guard (`activeSceneName != "FreePlay"`).
  Update the class doc comment, which names the scenes it generates.
- Replace the remaining literals: `LoadingSceneManager.cs:119`, `PathPickerUI.cs:226`,
  `EditorLaunchUI.cs:121`.
- Run `Periapsis → Build Scenes`.
- **Only then** delete `Scenes/FreePlay.unity` and `FreePlay.unity.meta`.
- Finish with `grep -r "FreePlay" unity/Assets` and expect no matches.

**Acceptance:** `Build Scenes` produces five scenes, updates build settings, and leaves the Editor on
`LoadingScene`; cold launch still reaches the hub; grep is clean.

## Block 3 — Polish

**Files:** `Scripts/SpaceCenter/*`

Serialized-field tuning only. Anything that needs a code change is a follow-up plan, not this block.

- Materials: hover glow readable in daylight **and** on the night side; slight transparency if it
  helps the placeholders read as structures rather than crates.
- Sound: hover and click levels balanced against each other; not startling; silence must remain a
  valid setting.
- Camera limits: verified against the real terrain mesh from every angle, not a flat assumption.
- Labels: legible against both terrain and sky; do not overlap each other at any zoom.
- Structure offsets: nothing intersects the pad deck.

**Acceptance:** each item checked visually and reported; no code changes beyond serialized defaults.

## Block 4 — Full-loop test

```
cold launch → hub → assembly building → build → Return → pad → launch → fly → Return
            → pad → launch → fly → Return
```

**Acceptance:** completes twice with no errors, no state accumulation, no reload, and no difference
between the first and second lap.

## Quality gate

- Compile clean — no new warnings.
- `grep -r "FreePlay" unity/Assets` returns nothing.
- Full umbrella regression pass: launch from the editor reaches the pad with correct mass, staging
  and attitude dynamics (021a–e); Surface mode (G), time warp, staging and the debug overlay
  unaffected.
- Touches only `unity/`; if any change reaches `sim/` or `data/`, run `unity/sync-plugins.ps1`.
- **Stop before committing.** Report which acceptance criteria pass and which do not.
