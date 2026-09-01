# 022d — Task: Round Trips

Read `docs/plans/022d-hub-round-trips.md` and its umbrella
`docs/plans/022-scene-flow-and-interaction.md` before starting. Process:
`docs/plans/how-to-implement-a-plan.md`. **Stop before committing.**

**Unity scripts are C# 9.** Match surrounding conventions.

**`022a`–`022c` must be landed and verified before this part starts.**

## Context files to read first

| File | Why |
|------|-----|
| `unity/Assets/Periapsis/Scripts/VesselEditor/EditorLaunchUI.cs` | The button being extended; read `BuildUI`, `AddButton`, `OnLaunchClicked` and `LaunchDraft` |
| `unity/Assets/Periapsis/Scripts/VesselEditor/EditorSaveLoadUI.cs` | The existing save path — Return must reuse it, not reimplement it |
| `unity/Assets/Periapsis/Scripts/DemoFreePlayHost.cs` | The teardown entry point `022a` added |
| `unity/Assets/Periapsis/Scripts/SettingsUI.cs` | Candidate home for the in-flight button — **confirm this is where the flight UI is built before editing** |

## Block 1 — Editor return button

**File:** `Scripts/VesselEditor/EditorLaunchUI.cs` (modify)

- Add *Return to Space Center* beside Launch, built through the same `AddButton` helper and panel
  layout the file already uses.
- On click: save the draft through **the same save path Launch uses**, set
  `WorldState.SelectedCraftPath` to the saved path, request a SpaceCenter intent, load the world
  scene.
- An empty draft returns cleanly and writes no `.craft`.

**Acceptance:** build → Return → hub appears with the craft selected; empty draft → Return → no junk
file on disk.

## Block 2 — Launch records the selection

**File:** `Scripts/VesselEditor/EditorLaunchUI.cs` (modify)

- `OnLaunchClicked`/`LaunchDraft` additionally set `WorldState.SelectedCraftPath`.
- Everything else about the launch path stays byte-for-byte as it is.

**Acceptance:** editor → Launch behaves exactly as today; after returning to the hub later, the pad
marker launches that same craft.

## Block 3 — Flight return button

**File:** the script that builds the in-flight UI (check `SettingsUI.cs` first)

- *Return to Space Center*, visible only in Flight mode.
- On click: call the `022a` teardown entry point, then re-enter Space Center mode **in the same
  scene**. **No `SceneManager.LoadScene`** — reloading discards a live session and re-runs the whole
  catalogue and height-map load.
- Do not add a new UI script if an existing one already owns that screen surface.

**Acceptance:** flying → Return → hub, in the same scene, with no reload hitch and no vessel left
behind.

## Block 4 — Two-loop test

Run, in one session, without restarting:

```
hub → assembly building → build → Return → pad → launch → fly → Return
    → pad → launch → fly → Return
```

Watch for: vessel accumulation, focus-cycle phantoms, camera state differing between the first and
second hub entry, growing frame time, console errors.

**Acceptance:** the second lap is indistinguishable from the first.

## Quality gate

- Compile clean — no new warnings.
- Two-loop test passed and reported explicitly — this is the part where accumulation surfaces.
- Regression: correct mass, staging and attitude dynamics on every launch (021a–e); Surface mode (G),
  time warp, staging and the debug overlay unaffected.
- Touches only `unity/`; if any change reaches `sim/` or `data/`, run `unity/sync-plugins.ps1`.
- **Stop before committing.** Report which acceptance criteria pass and which do not.
