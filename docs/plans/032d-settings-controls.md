# 032d-settings-controls.md — Controls settings (keybinding display and remapping)

**Status: PLAN.** Companion task doc: `docs/plans/032d-settings-controls-task.md`. Fourth and final
part of the series under umbrella plan `032-settings-pane.md`. Adds the Controls section to the
settings pane. **Depends on 032a** (pane scaffolding). **Largest scope** — requires migrating ~15
scripts from hardcoded keys to a centralized binding lookup.

## Goal

Expose the player's current keybindings and allow remapping. Currently every script polls
`Keyboard.current[Key.X]` directly with hardcoded keys. There is no `.inputactions` file, no
remapping UI, and no way for the player to see or change what keys do what.

## Problem

- ~15 scripts independently poll `Keyboard.current` / `Mouse.current` with hardcoded `Key.X` checks.
- No `.inputactions` asset exists. The project uses Unity's new Input System package (`activeInputHandler: 1` in ProjectSettings) but only for direct device polling, not action-based input.
- No gamepad support (zero `Gamepad.current` references).
- No input abstraction layer — each script defines its own bindings independently.
- The player cannot see what keys are bound to what actions, let alone change them.

### Current bindings (verified)

| Script | Actions | Keys |
|--------|---------|------|
| `DemoFreePlayHost` | Pitch/yaw/roll, RCS, stability, stage, throttle, quickload | WASD, QE, R, T, Space, Period/Comma/Slash, F5, Enter/Shift/Ctrl+Z/X |
| `SolarSystemCamera` | Orbit, zoom, cycle focus, cycle craft, clear focus, map | Right-drag, Scroll, Tab/Shift+Tab, [/], Backspace, 0, V, M, PageUp/Down |
| `CameraFollow` | Orbit, zoom | Right-drag, Scroll |
| `FreeCameraController` | Move, up/down, look, fast, speed adjust | WASD, QE, Right-drag, Shift, Scroll |
| `HubCameraOrbit` | Orbit, zoom | Right-drag, Scroll |
| `SurfaceCharacter` | Movement, jump | WASD, Space |
| `SurfaceCameraFollow` | Orbit, zoom | Right-drag, Scroll |
| `SettingsUI` | Toggle pause | Escape |
| `PlacementController` | Editor placement | Mouse clicks, modifiers |
| `EditorOrbitCamera` | Orbit, zoom | Right-drag, Scroll |
| `EditorOffsetGizmo` | Offset manipulation | Mouse + keyboard |
| `SymmetryToolbar` | Symmetry mode | Keyboard |
| `EnginePartsViewer` | Toggle views | F, G |
| `PartVesselRenderer` | Debug toggle | F9 |
| `ForceVectorOverlay` | Debug toggle | F10 |
| `PartDemoBootstrap` | Demo toggle | N |

## Solution

### Approach: Centralized binding lookup (not full Input Action migration)

Migrating all 15 scripts to use `.inputactions` and `InputAction` references is a large, risky
change. Instead, this plan introduces a **centralized binding lookup** that each script queries for
its keys. The actual input polling pattern (`Keyboard.current[Key.X]`) stays the same — only the
source of the `Key.X` value changes.

**Why not `.inputactions`?**
- Would require rewriting every input call site (hundreds of lines across 15 scripts)
- Changes the input paradigm from direct polling to action-based (different update semantics)
- Higher risk of introducing bugs (e.g., consuming input, action conflicts)
- The centralized lookup approach achieves the user-visible goal (remapping) with minimal code change

### New file: `InputBindings.cs`

A static class that defines all game actions and their default keys, and provides a lookup method.

**Design:**
```
static class InputBindings
{
    // Flight controls
    static Key PitchUp => GetKey("flight.pitch_up", Key.W);
    static Key PitchDown => GetKey("flight.pitch_down", Key.S);
    // ... all bindings ...

    // Camera controls
    static Key OrbitDrag => ... // mouse, not remappable in phase 1
    static Key ZoomIn => ... // scroll, not remappable in phase 1
    // ... etc ...

    // Persistence
    static Key GetKey(string actionId, Key defaultKey);
    static void SetKey(string actionId, Key key);
    static void Save();
    static void Load();
}
```

**Persistence:** Uses `GameSettingsStore` (created in 032c) to save/load bindings from
`%AppData%/Periapsis/settings.json` under a `"controls"` key.

### Controls section in `SettingsPaneUI.cs`

Add a new section below Graphics with:

- **Read-only binding list** — grouped by context (Flight, Camera, Editor, Debug). Each row shows:
  action name | current key
- **Remap button** — on click, enters "listening" mode: waits for the player to press a key, then
  updates the binding and saves. Shows "Press a key..." while listening.
- **Reset to defaults button** — restores all bindings to their hardcoded defaults.

**Phase 1 scope:** Keyboard-only remapping. Mouse buttons and scroll wheels are not remappable (too
many scripts depend on them, and mouse input is more complex — drag vs click vs scroll). Gamepad
support is out of scope entirely.

### Script migration

Each of the ~15 scripts is migrated to use `InputBindings` instead of hardcoded keys. Example:

**Before:**
```csharp
if (Keyboard.current[Key.W].isPressed) pitch = -1;
```

**After:**
```csharp
if (Keyboard.current[InputBindings.PitchUp].isPressed) pitch = -1;
```

The migration is mechanical and can be done incrementally. Scripts that haven't been migrated yet
continue to work with hardcoded keys — they just don't respond to remapping.

**Migration order:**
1. `DemoFreePlayHost` (flight controls — most important, most visible)
2. `SolarSystemCamera`, `CameraFollow`, `FreeCameraController`, `HubCameraOrbit`, `SurfaceCameraFollow`, `EditorOrbitCamera` (camera controls)
3. `SurfaceCharacter` (EVA movement)
4. `SettingsUI` (pause toggle)
5. Editor scripts (`PlacementController`, `EditorOffsetGizmo`, `SymmetryToolbar`)
6. Debug/toggle scripts (`EnginePartsViewer`, `PartVesselRenderer`, `ForceVectorOverlay`, `PartDemoBootstrap`)

## File Changes Summary

| File | Change | Rationale |
|------|--------|-----------|
| `data/Settings/InputBindings.cs` | New | Centralized keybinding definitions and lookup |
| `unity/Assets/Periapsis/Scripts/SettingsPaneUI.cs` | Modify | Add Controls section (binding list + remap UI) |
| `unity/Assets/Periapsis/Scripts/DemoFreePlayHost.cs` | Modify | Migrate to `InputBindings` |
| `unity/Assets/Periapsis/Scripts/SolarSystemCamera.cs` | Modify | Migrate to `InputBindings` |
| `unity/Assets/Periapsis/Scripts/CameraFollow.cs` | Modify | Migrate to `InputBindings` |
| `unity/Assets/Periapsis/Scripts/FreeCameraController.cs` | Modify | Migrate to `InputBindings` |
| `unity/Assets/Periapsis/Scripts/HubCameraOrbit.cs` | Modify | Migrate to `InputBindings` |
| `unity/Assets/Periapsis/Scripts/SurfaceCharacter.cs` | Modify | Migrate to `InputBindings` |
| `unity/Assets/Periapsis/Scripts/Surface/SurfaceCameraFollow.cs` | Modify | Migrate to `InputBindings` |
| `unity/Assets/Periapsis/Scripts/SettingsUI.cs` | Modify | Migrate to `InputBindings` |
| `unity/Assets/Periapsis/Scripts/VesselEditor/PlacementController.cs` | Modify | Migrate to `InputBindings` |
| `unity/Assets/Periapsis/Scripts/VesselEditor/EditorOrbitCamera.cs` | Modify | Migrate to `InputBindings` |
| `unity/Assets/Periapsis/Scripts/VesselEditor/EditorOffsetGizmo.cs` | Modify | Migrate to `InputBindings` |
| `unity/Assets/Periapsis/Scripts/VesselEditor/SymmetryToolbar.cs` | Modify | Migrate to `InputBindings` |
| `unity/Assets/Periapsis/Scripts/EnginePartsViewer.cs` | Modify | Migrate to `InputBindings` |
| `unity/Assets/Periapsis/Scripts/PartVesselRenderer.cs` | Modify | Migrate to `InputBindings` |
| `unity/Assets/Periapsis/Scripts/ForceVectorOverlay.cs` | Modify | Migrate to `InputBindings` |
| `unity/Assets/Periapsis/Scripts/PartDemoBootstrap.cs` | Modify | Migrate to `InputBindings` |

## Implementation Order

1. Create `InputBindings.cs` with all default bindings and persistence via `GameSettingsStore`
2. Add Controls section to `SettingsPaneUI.cs` (read-only binding list, grouped by context)
3. Add remap UI (click remap button → listen for key → update binding)
4. Add "Reset to defaults" button
5. Migrate `DemoFreePlayHost` (flight controls) — verify remapping works
6. Migrate camera scripts (`SolarSystemCamera`, `CameraFollow`, etc.)
7. Migrate remaining scripts (editor, debug, EVA)
8. Verify in Editor

## Verification

- Controls section is visible below Graphics in the settings pane
- Binding list shows all actions grouped by context (Flight, Camera, Editor, Debug)
- Each binding shows the current key (or default if not remapped)
- Clicking "Remap" on a binding enters listening mode ("Press a key...")
- Pressing a key updates the binding and saves to disk
- Remapped keys work immediately in-game (e.g., remap pitch up from W to I, then I pitches up)
- "Reset to defaults" restores all bindings
- Settings persist across sessions
- All migrated scripts respond to remapped keys
- Non-migrated scripts still work with hardcoded keys (graceful degradation during migration)

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---------|--------|-----------|
| Migrating 15 scripts is a large, error-prone change | High | Do it incrementally. Each script can be migrated independently. Test after each migration. |
| Remapping mouse/scroll is complex | Medium | Out of scope for phase 1. Only keyboard keys are remappable. Mouse buttons and scroll wheels stay hardcoded. |
| Binding conflicts (two actions mapped to the same key) | Low | Allow it. The player may want the same key for different contexts (e.g., Space for stage in flight, Space for jump in EVA). Context-aware conflict detection is a future enhancement. |
| `InputBindings` becomes a god class with hundreds of bindings | Low | Group by context (flight, camera, editor, debug). Each group is a region in the file. If it grows beyond ~200 bindings, split into per-context files. |
| Scripts that haven't been migrated don't respond to remapping | Low | Document which scripts have been migrated. The Controls section can show a note: "Some controls may not respond to remapping until the game is fully updated." |

## Future Enhancements

1. **Mouse button remapping** — remap click, right-click, middle-click
2. **Scroll wheel remapping** — remap scroll direction, sensitivity
3. **Gamepad support** — full gamepad binding and remapping
4. **Context-aware bindings** — different binding sets for flight vs editor vs menu
5. **Binding conflict detection** — warn when two actions in the same context share a key
6. **Import/export binding profiles** — share configs between players
7. **Full `.inputactions` migration** — if the project grows, the action-based paradigm may become necessary
