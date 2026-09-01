# 022a — Task: World Entry Intent and Deferred Vessel Spawn

Read `docs/plans/022a-world-entry-and-deferred-spawn.md` and its umbrella
`docs/plans/022-scene-flow-and-interaction.md` before starting. Process:
`docs/plans/how-to-implement-a-plan.md`. **Stop before committing.**

**Unity scripts are C# 9.** No `with` on structs, no file-scoped namespaces, no `global using`, no
raw strings. Match surrounding conventions: `#pragma warning disable CS8632` where nullable
annotations are used, `#region` grouping, XML docs that explain *why*.

## Context files to read first

| File | Why |
|------|-----|
| `unity/Assets/Periapsis/Scripts/EditorLaunchHandoff.cs` | The class being widened — small, read it whole |
| `unity/Assets/Periapsis/Scripts/DemoFreePlayHost.cs` | `Start()` in full, especially `ConsumePendingCraftPath()` and everything downstream of the craft-path resolution |
| `unity/Assets/Periapsis/Scripts/VesselEditor/EditorLaunchUI.cs` | The one existing producer of the handoff — must keep working |

## Block 1 — WorldState

**File:** `Scripts/WorldState.cs` (new)

- Static class, process-lifetime. **Not** a `MonoBehaviour`, no `DontDestroyOnLoad` — mirror how
  `EditorLaunchHandoff` already holds cross-scene state.
- `CurrentMode`: `SpaceCenter` / `Flight`.
- `SelectedCraftPath`: absolute path or null.
- `LaunchSite`: `Pad`, with `Runway` declared but unused (a later plan).
- Nothing references this yet.

**Acceptance:** compiles; no other file changed.

## Block 2 — Widen the handoff to an intent

**File:** `Scripts/EditorLaunchHandoff.cs` (modify)

- Keep the class name, the static shape, and consume-once-then-clear.
- Widen the payload from a bare craft path to a target mode plus an optional craft path.
- `RequestLaunch(path)` must stay **behaviourally identical** — it is the Flight case.
- Add a request for SpaceCenter entry.
- The consume method returns the whole intent (or a null/none result when nothing is pending).
- Update the XML doc: it is no longer "editor → flight" only.

**Acceptance:** build in the editor → Launch → the craft still reaches the pad with the right parts.
Verify this before starting Block 3 — it isolates handoff regressions from host regressions.

## Block 3 — Deferred spawn in the host

**File:** `Scripts/DemoFreePlayHost.cs` (modify)

- Consume the intent at the point `ConsumePendingCraftPath()` is called today.
- **Flight intent, or no intent:** existing path, byte-for-byte the current behaviour. No intent is
  still the default in this part — the boot flow is not switched until `022e`.
- **SpaceCenter intent:** build the session, stock body catalogue, height maps, part catalogue,
  resource densities, physics config and renderers exactly as normal, then **skip the vessel spawn
  entirely**. Do not spawn and hide: a hidden vessel still integrates, still drags, and still appears
  in focus cycling.
- Watch for anything downstream in `Start()` and `Update()` that assumes a vessel exists —
  `SolarSystemCamera.focusVesselIndex` is set to 0 by `SceneBuilder`, and the camera, `LaunchPad` and
  the debug overlay all read session/vessel state each frame. Guard rather than restructure.

**Acceptance:** entering with a SpaceCenter intent gives a live session with zero vessels, a stable
camera, and a clean console across at least a minute of running and a time-warp change.

## Block 4 — Entry points for later parts

**File:** `Scripts/DemoFreePlayHost.cs` (modify)

- A method that spawns a craft from an absolute path onto the pad and switches `WorldState` to
  Flight. Reuse the existing spawn path — do not duplicate the craft-loading logic.
- A method that tears the vessel down and switches `WorldState` back to SpaceCenter.
- Both are written and left **uncalled** in this part; `022c` and `022d` wire them.

**Acceptance:** compiles with no unused-member warnings that would fail the gate; both methods are
documented with which part calls them.

## Block 5 — Test entry point

**File:** `Scripts/DemoFreePlayHost.cs` (modify)

- An inspector toggle or debug key that requests a SpaceCenter intent, so `022b` has a way in before
  the boot flow changes. Document that `022e` replaces it.

**Acceptance:** toggling it and entering the scene reaches the zero-vessel state from Block 3.

## Quality gate

- Compile clean — no new warnings.
- Regression pass from the part plan's Verification table, including the editor→Launch path, Surface
  mode (G), time warp, staging and the debug overlay.
- This part touches only `unity/`; if any change reaches `sim/` or `data/`, run
  `unity/sync-plugins.ps1` before declaring it done.
- **Stop before committing.** Report which acceptance criteria pass and which do not.
