# 032d-settings-controls-task.md — Implementation task

Read `docs/plans/032d-settings-controls.md` for full architectural context. Read
`docs/plans/032-settings-pane.md` for the umbrella plan.

**Four blocks.** Block 1 creates the centralized binding lookup. Block 2 adds the Controls section
to the pane. Block 3 migrates flight controls. Block 4 migrates remaining scripts. Do all four,
stop, let the user verify in the Editor. Do not commit. Do not merge.

## Source files to read first

- `unity/Assets/Periapsis/Scripts/SettingsPaneUI.cs` — the pane from 032a/032b/032c.
- `data/Settings/GameSettingsStore.cs` — persistence layer from 032c. You'll add a `"controls"` key.
- `unity/Assets/Periapsis/Scripts/DemoFreePlayHost.cs` — flight controls. Read all `Keyboard.current`
  usages to catalog the bindings.
- `unity/Assets/Periapsis/Scripts/SolarSystemCamera.cs` — camera controls.
- All other scripts listed in the plan's "Current bindings" table.

## Block 1 — `InputBindings.cs`

**File:** `data/Settings/InputBindings.cs` (new)

Responsibility: centralized keybinding definitions and lookup. Static class in namespace
`Periapsis.Data.Settings`.

**Design:**
- Define all game actions as static properties returning `Key` values.
- Each property calls `GetKey("action.id", Key.DefaultKey)` which looks up the player's override
  or returns the default.
- Group bindings by context using `#region` blocks: Flight, Camera, EVA, Editor, Debug, UI.
- Persistence: `Save()` and `Load()` methods that read/write a `Dictionary<string, Key>` via
  `GameSettingsStore`.

**Binding catalog (defaults from current hardcoded values):**

Flight:
- `PitchUp` → W, `PitchDown` → S, `YawLeft` → A, `YawRight` → D
- `RollLeft` → Q, `RollRight` → E
- `RCS` → R, `StabilityAssist` → T
- `Stage` → Space
- `ThrottleUp` → Period, `ThrottleDown` → Comma, `ThrottleCut` → Slash
- `QuickLoad` → F5

Camera (shared across SolarSystemCamera, CameraFollow, FreeCameraController, HubCameraOrbit, etc.):
- Note: mouse drag and scroll are not remappable in phase 1. Only keyboard keys.
- `CycleFocusNext` → Tab, `CycleFocusPrev` → Shift+Tab
- `CycleCraftNext` → RightBracket (`]`), `CycleCraftPrev` → LeftBracket (`[`)  (note: plan says `[/]` but code uses `[` and `]`)
- `ClearFocus` → Backspace
- `FocusCraft` → Alpha0
- `CycleView` → V, `ToggleMap` → M
- `ZoomIn` → PageUp, `ZoomOut` → PageDown

EVA:
- `MoveUp` → W, `MoveDown` → S, `MoveLeft` → A, `MoveRight` → D
- `Jump` → Space

UI:
- `TogglePause` → Escape

Editor:
- (deferred — editor scripts use mouse-heavy input, not worth remapping in phase 1)

Debug:
- `ToggleEngineViewer` → F, `TogglePartViewer` → G (EnginePartsViewer)
- `ToggleForceOverlay` → F10
- `TogglePartDemo` → N

**Implementation notes:**
- `Key` is from `UnityEngine.InputSystem` (the new Input System). Since this file is in `data/`
  (netstandard2.1), it cannot reference Unity types. Instead, store bindings as `string` values
  (e.g., "W", "Space", "Escape") and parse them to `Key` on the Unity side.
- Alternatively, define an enum `GameKey` in `data/` and map it to `Key` in a Unity-side helper.
  This is cleaner but more code. Choose the approach that fits best.
- For simplicity, the `string` approach is recommended: store key names as strings, parse with
  `System.Enum.TryParse<Key>(name, out var key)` on the Unity side.

## Block 2 — Controls section in `SettingsPaneUI.cs`

**File:** `unity/Assets/Periapsis/Scripts/SettingsPaneUI.cs` (modify)

Add a "Controls" section below Graphics.

Contents:
- **Binding list** — grouped by context (Flight, Camera, EVA, Debug). Each group has a header
  (smaller bold text) and a list of rows. Each row shows: action name (left) | current key (right).
- **Remap button** — each row has a small "Remap" button. On click, the row enters "listening" mode:
  the key display changes to "Press a key...", and the next key press updates the binding.
- **Reset to defaults button** — at the bottom of the section. Calls `InputBindings.ResetToDefaults()`
  and saves.

**Listening mode:**
- When a row is in listening mode, the pane's `Update()` checks `Keyboard.current.anyKey.wasPressedThisFrame`.
- On key press, get the pressed key, update the binding via `InputBindings.SetKey()`, save, and
  exit listening mode.
- Escape while listening cancels the remap (does not change the binding).

**UI construction:**
- Build the binding list dynamically from `InputBindings` metadata. Each binding needs an action ID
  (string), display name (string), and current key.
- Use a `VerticalLayoutGroup` for each group, with the group header and rows as children.

## Block 3 — Migrate flight controls

**File:** `unity/Assets/Periapsis/Scripts/DemoFreePlayHost.cs` (modify)

Replace all hardcoded `Keyboard.current[Key.X]` checks with `Keyboard.current[InputBindings.X]`.

Example:
```csharp
// Before:
if (Keyboard.current[Key.W].isPressed) pitch = -1;
// After:
if (Keyboard.current[InputBindings.PitchUp].isPressed) pitch = -1;
```

Note: `InputBindings.PitchUp` returns a `Key` value (parsed from the stored string). You'll need a
Unity-side helper or extension to convert the string to `Key`. This can be a static method in
`InputBindings` or a separate helper class in `unity/`.

Verify in Editor: enter Play mode, start a flight, confirm all flight controls work with default
keys. Then open the settings pane, remap a flight key (e.g., Pitch Up from W to I), confirm the
new key works.

## Block 4 — Migrate remaining scripts

Migrate all other scripts listed in the plan's file changes table. The migration is mechanical:
replace `Key.X` with `InputBindings.ActionName`.

**Order:**
1. Camera scripts: `SolarSystemCamera`, `CameraFollow`, `FreeCameraController`, `HubCameraOrbit`,
   `SurfaceCameraFollow`, `EditorOrbitCamera`
2. EVA: `SurfaceCharacter`
3. UI: `SettingsUI`
4. Editor: `PlacementController`, `EditorOffsetGizmo`, `SymmetryToolbar`
5. Debug: `EnginePartsViewer`, `PartVesselRenderer`, `ForceVectorOverlay`, `PartDemoBootstrap`

After each migration, verify in Editor that the script's controls still work with default keys.

## Acceptance criteria

- [ ] `InputBindings.cs` exists and compiles
- [ ] Controls section is visible below Graphics
- [ ] Binding list shows all actions grouped by context
- [ ] Each binding shows the current key
- [ ] Remap button enters listening mode ("Press a key...")
- [ ] Pressing a key updates the binding and saves
- [ ] Remapped keys work immediately in-game
- [ ] "Reset to defaults" restores all bindings
- [ ] Settings persist across sessions
- [ ] All migrated scripts respond to remapped keys
- [ ] Flight controls work with default keys
- [ ] Camera controls work with default keys
- [ ] Debug toggles work with default keys
