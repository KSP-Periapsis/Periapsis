# 022c — Task: Interactive Markers

Read `docs/plans/022c-interactive-markers.md` and its umbrella
`docs/plans/022-scene-flow-and-interaction.md` before starting. Process:
`docs/plans/how-to-implement-a-plan.md`. **Stop before committing.**

**Unity scripts are C# 9.** Match surrounding conventions.

**`022a` and `022b` must be landed and verified before this part starts.**

## Context files to read first

| File | Why |
|------|-----|
| `unity/Assets/Periapsis/Scripts/SpaceCenter/SpaceCenterController.cs` | From `022b` — where structures are created and placed |
| `unity/Assets/Periapsis/Scripts/LaunchPad.cs` | The per-frame placement and screen-size floor the markers must not fight |
| `unity/Assets/Periapsis/Scripts/DemoFreePlayHost.cs` | The spawn-on-pad entry point `022a` added |
| `unity/Assets/Periapsis/Scripts/SettingsUI.cs`, `Scripts/DebugOverlay.cs` | The project's existing runtime-UI construction style — follow it, don't introduce a new one |
| `unity/Assets/Periapsis/Scripts/VesselEditor/PartCatalogueUI.cs` | Existing pointer-interaction and hover handling conventions |

## Block 1 — InteractiveMarker

**File:** `Scripts/SpaceCenter/InteractiveMarker.cs` (new)

- Serialized: colour, label text, size, hover scale (default 1.1), glow strength, sound volume.
- Collider sized to the mesh for pointer hit detection.
- Billboarded TextMeshPro label above the structure, facing the active camera each frame.
- Hover: scale up and raise material emission; restore exactly on exit.
- **Apply the hover scale to a child transform**, not the structure's own transform — `022b`'s
  placement code rewrites that transform every `LateUpdate` and the two would fight.
- Click invokes a `UnityEvent`; log the label at this block.
- Check the pointer is not over UI before dispatching.

**Acceptance:** dropped on a GameObject in any scene, hover highlights, click fires, and the visual
state restores cleanly when the pointer leaves.

## Block 2 — Synthesized audio

**File:** `Scripts/SpaceCenter/InteractiveMarker.cs` (modify)

- Hover and click sounds generated at runtime into an `AudioClip` — a short sine or filtered-noise
  envelope. **No audio files.** None exist in the project and none may be taken from the reference
  install (`CLAUDE.md`).
- Hover fires **once on entry**, not per frame.
- Volume serialized; silence must be a valid setting.

**Acceptance:** hovering and clicking play distinct, quiet sounds; resting the pointer on a structure
produces exactly one hover sound.

## Block 3 — SpaceCenterUI

**File:** `Scripts/SpaceCenter/SpaceCenterUI.cs` (new)

- Hint text naming the controls (orbit, zoom, what is clickable).
- A "no craft selected — build one in the assembly building" message, shown on demand.
- Visible only in SpaceCenter mode; hidden in Flight.

**Acceptance:** text appears on hub entry, disappears on exit, and does not overlap the debug
overlay.

## Block 4 — Wire the actions

**File:** `Scripts/SpaceCenter/SpaceCenterController.cs` (modify)

- Attach an `InteractiveMarker` to each structure from `022b`'s list.
- **Assembly building** → `SceneManager.LoadScene("VesselEditor")`. One-way for now; the return path
  is `022d`.
- **Launch pad** → if `WorldState.SelectedCraftPath` is set, call the `022a` spawn-on-pad entry point
  and switch to Flight; otherwise show the `SpaceCenterUI` message. Never throw, never silently do
  nothing.
- Disable marker colliders when leaving SpaceCenter mode.

**Acceptance:** both actions work; the no-craft path shows the message with a clean console; markers
are inert in Flight mode.

## Quality gate

- Compile clean — no new warnings.
- **Re-run `022b`'s rotation check with markers attached** and report it: a billboarded label must not
  drag its structure out of body-fixed placement.
- Regression: editor → Launch still reaches the pad; Surface mode (G) still works.
- Touches only `unity/`; if any change reaches `sim/` or `data/`, run `unity/sync-plugins.ps1`.
- **Stop before committing.** Report which acceptance criteria pass and which do not.
