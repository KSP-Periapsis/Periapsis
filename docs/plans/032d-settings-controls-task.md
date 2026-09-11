# 032d-settings-controls-task.md — Implementation task

**REVISED — supersedes the draft committed in `69e3e11`.** Read
`docs/plans/032d-settings-controls.md` first; it carries the audit that justifies every decision here,
including nine factual corrections to the previous draft. Read `docs/plans/032-settings-pane.md` for the
umbrella plan.

**Five blocks.** Blocks 1–2 are the catalog and its tests. Block 3 is the Unity facade. Block 4 is the
Controls section. Block 5 is the migration of ~45 call sites across 15 scripts — the bulk of the effort,
and **not** a search-and-replace. Do them in order. Stop before committing. Do not merge.

## Non-negotiable constraints

1. **The facade returns a bare `Key`. No trigger helper.** Do not add `WasPressed`, `IsHeld`,
   `WasReleased` or anything that bundles a trigger into the lookup. The same physical key is
   `isPressed` (held) in flight/free-cam/EVA and `wasPressedThisFrame` (edge) in editor rotation;
   centralising the trigger would silently convert held axes into one-shot edges. Each call site keeps
   the trigger it has today.
2. **Migrate in place.** Never move a poll between `Update`, `LateUpdate` and `FixedUpdate`. Three
   keyboard readers live in `LateUpdate` (`SolarSystemCamera`, `ForceVectorOverlay`,
   `PartVesselRenderer`) and `SolarSystemCamera`'s focus cycling depends on running after
   `DemoFreePlayHost.Update` steps the sim.
3. **Keep `DemoFreePlayHost.ApplyFlightInput`'s `canBurn` focus guard** (:673). Without it, flight keys
   fire in hub and map view.
4. **Do not touch the Escape coordination protocol.** `CraftPickerUI:73` sets `EscapeConsumedFrame`;
   `SettingsUI:41` yields on `CraftPickerUI.IsOpen || EscapeConsumedFrame == Time.frameCount`. Replace
   the key token only; the guards stay byte-identical.
5. **C# 9 in `unity/Assets`.** No file-scoped namespaces, no `global using`, no raw strings, no records.
   `data/` and `tests/` may use modern C#.
6. **You can compile-check Unity code.** `dotnet build "C:\Users\Marius\AppData\Local\Temp\periapsis-unitycheck\PeriapsisUnityCheck.csproj" --nologo -v q` compiles `unity/Assets/Periapsis/Scripts/**` and `Editor/**` at `LangVersion 9` against the real UnityEngine, TMP, InputSystem and plugin DLLs. Get it to 0 errors after every block. One pre-existing warning about `ContentRootService._lastInstallPath` is not yours.
7. **After touching `data/`, run `unity/sync-plugins.ps1`** or the facade will compile against a stale
   `Plugins/Periapsis.Data.dll` and fail with a `CS0246` that looks like a missing type rather than a
   stale DLL. Then re-run the harness.
8. **`dotnet test Periapsis.sln`** must not gain failures. Two `CoastingHoldTests` already fail on
   pristine `main` (attitude/warp, unrelated); do not "fix" them here and do not let them mask a new one.

## Read first

- `docs/plans/032d-settings-controls.md` — the audit and the architecture.
- `data/Settings/ControlsSettings.cs` — **already implemented and tested.** Overrides only: an absent
  action ID means "use the catalog default". Copy-on-write; `WithBinding`/`WithoutBinding`/
  `ResetToDefaults` return new instances.
- `data/Settings/GameSettingsFile.cs` — already carries `Controls`; `WithControls` and `WithGraphics`
  each carry the other category across, because `GameSettingsStore.Save` writes the whole file.
- `data/Settings/GameSettingsStore.cs` — `Load`/`Save`/`Clear`, `%AppData%/Periapsis/settings.json`.
- `unity/Assets/Periapsis/Scripts/GraphicsSettingsApplier.cs` — the pattern for a Unity-side facade over
  a `data/` model. Mirror its structure and its defensive style.
- `unity/Assets/Periapsis/Scripts/SettingsPaneUI.cs` — the pane. Append to `_sectionContent`, use
  `CreateSectionHeader`, `CreateText`, `CreateButton`, `_canvasTransform` for overlays,
  `RebuildContentLayout()`. The Cache section's confirm overlay is the pattern for Reset-to-defaults.
- `unity/Assets/Periapsis/Scripts/DemoFreePlayHost.cs` — `ApplyFlightInput()` (:671+),
  `HandleWarpKeys()` (:799+), the `Pressed` helper (:807, already indexer-form), and `Update()` (:539).

## Block 1 — `data/Settings/InputActionCatalog.cs`

Namespace `Periapsis.Data.Settings`. Pure data, no UnityEngine. One `#region` per context.

Each entry needs: stable namespaced **ID**, player-facing **display name**, **context**, **default key
name as a string**, and a **remappable** flag. Expose the entries as an ordered read-only list plus a
lookup by ID.

Contexts: `flight`, `camera`, `freecam`, `eva`, `editor`, `debug`, `ui`.

**Use these default key names exactly.** They were dumped from `Unity.InputSystem.dll` metadata for
Unity 6000.3.21f1 and are parsed with `Enum.TryParse<Key>`, so a wrong name fails silently into the
default. Do not derive them by flipping `xKey` → `Key.X`.

### flight (DemoFreePlayHost)

| ID | Default | Trigger today | Remappable |
|---|---|---|---|
| `flight.pitch_nose_down` | `W` | held | yes |
| `flight.pitch_nose_up` | `S` | held | yes |
| `flight.yaw_positive` | `D` | held | yes |
| `flight.yaw_negative` | `A` | held | yes |
| `flight.roll_positive` | `E` | held | yes |
| `flight.roll_negative` | `Q` | held | yes |
| `flight.translate_right_positive` | `L` | held | yes |
| `flight.translate_right_negative` | `J` | held | yes |
| `flight.translate_up_positive` | `I` | held | yes |
| `flight.translate_up_negative` | `K` | held | yes |
| `flight.translate_forward_positive` | `H` | held | yes |
| `flight.translate_forward_negative` | `N` | held | yes |
| `flight.throttle_up` | `LeftShift` | held | yes — a **primary action**, not a modifier |
| `flight.throttle_down` | `LeftCtrl` | held | yes |
| `flight.throttle_max` | `Z` | edge | yes |
| `flight.throttle_cut` | `X` | edge | yes |
| `flight.stage` | `Space` | edge | yes |
| `flight.toggle_rcs` | `R` | edge | yes |
| `flight.toggle_stability_assist` | `T` | edge | yes |
| `flight.cycle_target` | `Y` | edge | yes |
| `flight.dock_with_target` | `Enter` | edge | yes |
| `flight.warp_faster` | `Period` | edge | yes |
| `flight.warp_faster_alt` | `NumpadPeriod` | edge | yes — label "(alternate)" |
| `flight.warp_slower` | `Comma` | edge | yes |
| `flight.warp_reset` | `Slash` | edge | yes |
| `flight.warp_reset_alt` | `NumpadDivide` | edge | yes — label "(alternate)" |
| `flight.dev_spawn_docking_pair` | `F5` | edge | yes — **not** "quickload"; it spawns a dev fixture |
| `flight.dev_toggle_csv_log` | `F6` | edge | yes |
| `flight.dev_dump_torque` | `F7` | edge | yes |
| `flight.dev_infinite_propellant` | `F8` | edge | yes — a cheat; group it under a "Dev" heading |

`Shift` as the modifier on `Y` (:761, turns cycle-target into clear-target) is **not** a catalog entry —
see the modifiers note below.

**Display names:** copy the terminology from the source comments at those lines rather than inventing
player-facing wording. The pitch/yaw/roll *signs* above come from the code's own `+`/`-` comments;
confirm each against the line you are migrating and correct the display name if the code disagrees.

### camera (SolarSystemCamera — all read in `LateUpdate`)

| ID | Default | Trigger | Remappable |
|---|---|---|---|
| `camera.cycle_focus` | `Tab` | edge | yes |
| `camera.cycle_craft_next` | `RightBracket` | edge | yes |
| `camera.cycle_craft_previous` | `LeftBracket` | edge | yes |
| `camera.clear_focus` | `Backspace` | edge | yes |
| `camera.focus_primary_craft` | `Digit0` | edge | yes |
| `camera.cycle_view_mode` | `V` | edge | yes |
| `camera.toggle_map` | `M` | edge | yes |
| `camera.zoom_in` | `PageUp` | held | yes |
| `camera.zoom_out` | `PageDown` | held | yes |

`Shift` as the direction modifier on Tab (:314) and V (:326) is not a catalog entry.

### freecam (FreeCameraController)

`freecam.move_forward` `W`, `freecam.move_back` `S`, `freecam.move_right` `D`, `freecam.move_left` `A`,
`freecam.move_up` `E`, `freecam.move_down` `Q` — all held, all remappable.
`freecam.fast_move` `LeftShift` — held, **not remappable** (modifier).

### eva (Surface/SurfaceCharacter, Surface/SurfaceModeController)

`eva.move_forward` `W`, `eva.move_back` `S`, `eva.strafe_right` `D`, `eva.strafe_left` `A` — held.
`eva.jump` `Space` — edge. `eva.toggle_surface_mode` `G` — edge. All remappable.

### editor (PlacementController, SymmetryToolbar, EditorOffsetGizmo)

| ID | Default | Trigger | Remappable |
|---|---|---|---|
| `editor.rotate_x_positive` | `W` | **edge** | yes |
| `editor.rotate_x_negative` | `S` | **edge** | yes |
| `editor.rotate_z_positive` | `D` | **edge** | yes |
| `editor.rotate_z_negative` | `A` | **edge** | yes |
| `editor.rotate_y_positive` | `E` | **edge** | yes |
| `editor.rotate_y_negative` | `Q` | **edge** | yes |
| `editor.symmetry_cycle_count` | `X` | edge | yes |
| `editor.symmetry_toggle_method` | `R` | edge | yes |
| `editor.toggle_surface_snap` | `C` | edge | yes |
| `editor.clear_gizmo_selection` | `Escape` | edge | **no** — protocol/state-dependent |
| `editor.cancel_placement` | `Escape` | edge | **no** — same |
| `editor.cancel_gizmo_drag` | `Escape` | edge | **no** — same |

`Shift` (180° modifier :824, duplicate-part modifier :1155) and `Alt` (disable snap :716) are not
catalog entries.

### debug

`debug.toggle_fairings` `F`, `debug.toggle_shrouds` `G` (EnginePartsViewer);
`debug.toggle_com_markers` `F9` (PartVesselRenderer, `LateUpdate`);
`debug.toggle_force_overlay` `F10` (ForceVectorOverlay, `LateUpdate`);
`debug.load_random_part` `N` (PartDemoBootstrap). All edge, all remappable.

### ui

`ui.toggle_pause` `Escape` (SettingsUI), `ui.close_craft_picker` `Escape` (CraftPickerUI).
Both **not remappable** in phase 1 — the frame-count protocol. Migrate them through the facade anyway so
every keyboard read has one source of truth, but the flag keeps the UI from offering a Remap button.

### Modifiers are deliberately absent

`shiftKey` (either shift) has **no single `Key` member**, and Shift plays five roles in three forms
across the codebase. Modifiers are displayed in the Controls section greyed with the reason
"modifier — not remappable". Representing them needs a binding whose value is a *set* of keys; that is
Future Enhancement #2.

## Block 2 — `tests/Periapsis.Data.Tests/InputActionCatalogTests.cs`

Assert catalog invariants. These are structural facts about the data, not recomputations of it:

- IDs are unique, non-empty, and every ID's prefix matches its declared context.
- No action ID appears under two contexts.
- Every default key name is non-empty; every **remappable** action's default is not `None`.
- The four known collisions each appear under two different contexts: `G` → `debug.toggle_shrouds` and
  `eva.toggle_surface_mode`; `N` → `flight.translate_forward_negative` and `debug.load_random_part`;
  `R` → `flight.toggle_rcs` and `editor.symmetry_toggle_method`; `X` →
  `flight.throttle_cut` and `editor.symmetry_cycle_count`. **Assert this deliberately** — if someone
  later collapses contexts into one namespace this test must fail loudly rather than let the collisions
  return silently.
- Multi-key pairs exist: `flight.warp_faster`/`_alt` and `flight.warp_reset`/`_alt`.
- Every non-remappable entry is one of the frozen ones (the three editor Escapes, the two UI Escapes,
  `freecam.fast_move`) — so a new entry cannot be silently frozen.

The `Enum.TryParse<Key>` check on every default name **cannot live here** — `data/` has no UnityEngine
reference. Put it in the facade as a one-time validation that logs an error naming every action whose
default fails to parse, so a typo surfaces on first run instead of degrading to a silent default.

## Block 3 — `unity/Assets/Periapsis/Scripts/InputBindings.cs` (+ `.meta`)

Namespace `Periapsis.UnityIntegration`. Static facade over the catalog and `ControlsSettings`.

- Typed properties grouped by context (nested static classes or prefixed names) returning
  `UnityEngine.InputSystem.Key`, so call sites read
  `keyboard[InputBindings.Flight.PitchNoseDown].isPressed`.
- Resolve order: player override → catalog default. Cache resolved values; invalidate the cache on
  `Load`, on any rebind, and on reset.
- **Parse failures fall back to the catalog default and log a warning naming the action.** Never return
  `Key.None` to a call site.
- **Normalise `Key` value 54 to `RightAlt`.** `RightAlt` and `AltGr` are both 54, so `Key`→name via
  `ToString()` is ambiguous; without normalising, a player who binds Right Alt can get a file saying
  `AltGr` that reads back with a different label than the one they chose.
- `Load()` / `Save()` against `GameSettingsStore`, always via `Load().WithControls(...)` so the graphics
  category survives. `SetKey(actionId, Key)`, `ResetToDefaults()`, and a `KeyName(Key)` for display.
- Listening-mode support for Block 4: a way to ask "which key was pressed this frame", returning
  `Key.None` for none, with Escape excluded so it can cancel.

Create the `.meta` in this repo's minimal two-line form (`fileFormatVersion: 2` + a fresh random
32-hex `guid:`), and grep `unity/Assets` to confirm the GUID is unique.

## Block 4 — Controls section in `SettingsPaneUI.cs`

Below Graphics, via `CreateSectionHeader(_sectionContent, "Controls")`.

- Groups per context, each with a smaller bold header. Rows: action name left, current key right.
- **Remap** button on remappable rows only. Clicking enters listening mode: the key cell reads
  "Press a key…". The next key press rebinds and saves. **Escape cancels without changing anything** —
  listening mode must swallow Escape so it cannot reach `SettingsUI`/`CraftPickerUI` and open the pause
  menu mid-remap.
- Non-remappable rows show the key greyed plus a short reason, so the player is told why rather than
  finding a dead button. Separate the `flight.dev_*` entries under a "Dev" heading — they are fixtures
  and cheats, not player controls.
- **Reset to defaults** at the section's foot, using the Cache section's confirm-overlay pattern
  (parented to `_canvasTransform`, hidden by default, hidden again by `Hide()`).
- One line noting mouse and gamepad are not configurable yet.
- Rebuild the layout after populating (`RebuildContentLayout()`), the same way the Cache section does.

## Block 5 — Migration

Per script, replace the key token and keep everything else byte-identical: trigger, guard, enclosing
method, and `Update`/`LateUpdate` placement.

Property form becomes indexer form — `keyboard.wKey.isPressed` →
`keyboard[InputBindings.Flight.PitchNoseDown].isPressed`. The indexer form is already proven in this
repo (`DemoFreePlayHost.Pressed` :807, `SettingsUI` :41), but each of the ~40 property-form sites is a
hand edit, and each enum name must be checked against the table in Block 1.

Order: `DemoFreePlayHost` → `SolarSystemCamera`, `FreeCameraController`, `SurfaceCharacter`,
`SurfaceModeController` → `PlacementController`, `SymmetryToolbar`, `EditorOffsetGizmo` →
`EnginePartsViewer`, `PartVesselRenderer`, `ForceVectorOverlay`, `PartDemoBootstrap` →
`SettingsUI`, `CraftPickerUI`.

Compile-check with the harness after **each script**. Do not batch them: a bad enum name in script 3 is
easy to find alone and miserable to find among fifteen diffs.

Also correct `SurfaceModeController`'s stale comments at :162 (they claim `SolarSystemCamera` binds
WASD and that nothing else reads the keyboard — both false).

**Do not migrate** `CameraFollow`, `HubCameraOrbit`, `SurfaceCameraFollow`, `EditorOrbitCamera` or
`InteractiveMarker` — mouse-only, out of scope. `EditorOrbitCamera` is in the previous draft's file list
but has no keyboard bindings at all; editing it would be a no-op.

## Acceptance criteria

- [ ] `InputActionCatalog.cs` exists; IDs unique and context-prefixed
- [ ] Catalog tests pass, including the four-collision invariant
- [ ] `InputBindings.cs` exists, compiles, and validates every default key name parses
- [ ] Value 54 normalises to `RightAlt`
- [ ] A stored name that fails to parse falls back to the catalog default with a warning, never `Key.None`
- [ ] Controls section visible below Graphics, grouped by context
- [ ] Non-remappable rows are greyed with a reason; no Remap button offered
- [ ] Remap enters listening mode; a key press rebinds and persists; Escape cancels without changing anything
- [ ] Escape during listening mode does **not** also open the pause menu
- [ ] Reset to defaults restores every binding, behind a confirm overlay
- [ ] Bindings persist across sessions; graphics settings survive a controls save and vice versa
- [ ] Harness build: 0 errors, no new warnings
- [ ] `dotnet test Periapsis.sln`: no new failures beyond the two pre-existing `CoastingHoldTests`
- [ ] `sync-plugins.ps1` run after the `data/` changes
- [ ] Every in-Editor check in the plan's Verification section performed by a human — **these cannot be
      delegated, and "it compiles" is not evidence for any of them**
