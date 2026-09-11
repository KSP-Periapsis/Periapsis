# 032d-settings-controls.md — Controls settings (keybinding display and remapping)

**Status: REVISED PLAN — supersedes the draft committed in `69e3e11`.** Companion task doc:
`docs/plans/032d-settings-controls-task.md`. Fourth and final part of the series under umbrella plan
`032-settings-pane.md`. **Depends on 032a** (pane scaffolding) and **032c** (`GameSettingsStore`).

> **Why this was rewritten.** The original draft asserted that the migration "is mechanical and can be
> done incrementally" via `Key.X` → `InputBindings.Y`, and carried a binding table that a source audit
> proved wrong in nine places. Implementing it as written would have shipped a global binding table
> with four live key collisions, dropped two working numpad bindings, and mislabelled a dev fixture as
> "quickload". Every binding below was read out of the source and spot-verified; the audit's
> corrections are listed under **Problem → What the previous draft got wrong**.

## Goal

Let the player see every key the game binds and remap the ones that are safe to remap, without
changing how any control behaves by default. Success is: the Controls section lists the real bindings
grouped by context; remapping a flight key works immediately and survives a restart; and nothing that
worked before stops working — including the bindings this phase deliberately leaves alone.

## Problem

### Current state (verified against source)

- **19 scripts poll input devices directly.** 14 read `Keyboard.current`, 5 are mouse-only.
- **No `.inputactions` asset exists anywhere**, and no `InputAction`/`InputActionMap`/`PlayerInput` API
  is used. `ProjectSettings.asset` sets `activeInputHandler: 1` (new Input System) but the project uses
  it purely for direct device polling.
- **Zero `Gamepad.current` references.** Confirmed repo-wide; the only textual hit is the sentence in
  the previous draft of this plan.
- **No legacy input path.** Zero `Input.GetKey`/`GetKeyDown`/`GetMouseButton`/`GetAxis` calls. Every
  site goes through `Keyboard.current` or `Mouse.current`.
- **Two call-site idioms, and the dominant one is not the one the previous draft assumed.** ~40 of ~45
  keyboard sites use the strongly-typed property form `keyboard.wKey`, `keyboard.f5Key`,
  `keyboard.escapeKey`. Only 5 use a literal `Key.*` token (`Key.Period`, `Key.NumpadPeriod`,
  `Key.Comma`, `Key.Slash`, `Key.NumpadDivide` in `DemoFreePlayHost.HandleWarpKeys`, plus `Key.Escape`
  in `SettingsUI`/`CraftPickerUI`). A find-and-replace on `Key.X` therefore touches almost nothing.

### What the previous draft got wrong

| # | Claim in the draft | Verified reality |
|---|---|---|
| 1 | `F5` = "quickload" | `DemoFreePlayHost.cs:548` binds F5 to `SpawnOrbitalDockingPair()`, a dev fixture. **There is no quickload or quicksave key anywhere in the codebase.** |
| 2 | Flight keys are "WASD, QE, R, T, Space, Period/Comma/Slash, F5, Enter/Shift/Ctrl+Z/X" | Omits **F6** (CSV log, :741), **F7** (torque dump, :756), **F8** (infinite-propellant cheat, :733), **Y** (cycle/clear target, :759), the six translation keys **I/J/K/L/H/N** (:768–775), the **NumpadPeriod**/**NumpadDivide** warp alternatives (:799/:801), and the **Shift modifier on Y** (:761). |
| 3 | Craft-cycle keys are `[/]` | Two distinct properties: `leftBracketKey` (`[`, :317) and `rightBracketKey` (`]`, :315). The draft flagged this itself; it is confirmed. |
| 4 | 16 scripts in the binding table | **19** input sites; three scripts missing entirely: `SpaceCenter/CraftPickerUI.cs` (Escape, :73 — and it owns the Escape-consumption protocol), `Surface/SurfaceModeController.cs` (G, :166), `SpaceCenter/InteractiveMarker.cs` (mouse, :133). |
| 5 | `unity/Assets/Periapsis/Scripts/SurfaceCharacter.cs` | Actual path is `Scripts/Surface/SurfaceCharacter.cs`. |
| 6 | `SymmetryToolbar` = "Keyboard" | X (:48) cycle count, R (:53) toggle method, C (:58) toggle surface snap. |
| 7 | `EditorOffsetGizmo` = "Mouse + keyboard" | Its only keyboard binding is Escape (:134), cancel-drag while dragging. |
| 8 | `PlacementController` = "Mouse clicks, modifiers" | Understated: Escape twice (:234 Idle / :254 Placing, state-dependent), WASDQE rotate (:828–838, **edge**-triggered), Alt disables snap (:716), Shift as both a 180° modifier (:824) and a duplicate-part modifier (:1155). |
| 9 | Migration example uses `Keyboard.current[Key.W].isPressed` | That form barely exists. Most sites need a structural rewrite from property form to indexer form. |

### The four cross-context collisions

These are the reason a single global binding table cannot work. Each key is bound by two scripts,
today separated only by living in different scenes:

| Key | Site A | Site B |
|---|---|---|
| **G** | `EnginePartsViewer.cs:43` — toggle shrouds | `Surface/SurfaceModeController.cs:166` — toggle surface/EVA mode |
| **N** | `DemoFreePlayHost.cs:775` — translate forward, **held** (`isPressed`) | `PartDemoBootstrap.cs:93` — load random part, **edge** (`wasPressedThisFrame`) |
| **R** | `DemoFreePlayHost.cs:710` — toggle RCS | `VesselEditor/SymmetryToolbar.cs:54` — symmetry method |
| **X** | `DemoFreePlayHost.cs:690` — throttle cut | `VesselEditor/SymmetryToolbar.cs:48` — symmetry count |

Note that N is not merely a collision but a *semantic* one: the same physical key is a continuous axis
in flight and a one-shot action in the part demo. The previous draft deferred context-awareness to
"Future Enhancement #4"; the collision data makes it a phase-1 requirement.

### Also load-bearing

- **Shift plays five different roles in three different forms.** `leftShiftKey` only (throttle-up :684,
  Y-modifier :761, free-cam fast :63); generic `shiftKey` = either shift (`SolarSystemCamera` Tab/V
  direction :314/:326); `leftShiftKey || rightShiftKey` = either (`PlacementController` :824 and
  :1155). "Either shift" has no single `Key` value, so it is not representable in a one-key-per-action
  model at all.
- **Two actions are multi-key.** Warp faster is `Key.Period || Key.NumpadPeriod`; warp reset is
  `Key.Slash || Key.NumpadDivide`. A single-`Key` lookup would silently drop the numpad alternatives.
- **Escape is polled by four scripts under a frame-count coordination protocol.** `CraftPickerUI:73`
  sets `EscapeConsumedFrame = Time.frameCount`; `SettingsUI:41` yields when
  `CraftPickerUI.IsOpen || EscapeConsumedFrame == Time.frameCount`. `PlacementController` (:234/:254)
  and `EditorOffsetGizmo` (:134) also poll Escape. The protocol is frame-based, not key-based.
- **Trigger semantics differ per site and must not be centralised.** WASD is `isPressed` (held) in
  flight, free-cam and EVA, but `wasPressedThisFrame` (edge) in editor rotation.
- **Three keyboard readers run in `LateUpdate`, not `Update`**: `SolarSystemCamera.HandleInput` (via
  `LateUpdate:211`), `ForceVectorOverlay.UpdateOverlayToggle` (via `:74`),
  `PartVesselRenderer.UpdateDebugMarkerToggle` (via `:166`). `SolarSystemCamera`'s focus cycling depends
  on running after `DemoFreePlayHost.Update` has stepped the sim. No script reads keyboard in
  `FixedUpdate` (`SurfaceCharacter.FixedUpdate:140` consumes values cached in `Update`).
- **Flight keys are gated by a focus guard.** `ApplyFlightInput` only acts while the primary craft is
  focused (`canBurn`, :673). Hoisting these into an always-on lookup would let them fire in hub/map view.
- **`SurfaceModeController`'s own comments are stale** (:162 claims `SolarSystemCamera` binds WASD and
  that "nothing else in unity/Assets reads the keyboard at all"). Both are false. Do not trust them.

## Solution

### Architecture: namespaced action IDs, per-context, with a Unity-side `Key` facade

Three layers, respecting ADR-002 (`data/` has no UnityEngine reference):

1. **`data/Settings/InputActionCatalog.cs`** — the catalog. Pure data: for each action, a stable
   namespaced ID, a display name, a context, a default key name **as a string**, and a
   `Remappable` flag. Grouped by `#region` per context.
2. **`data/Settings/ControlsSettings.cs`** — the player's overrides (action ID → key name). **Already
   implemented and tested** as part of the 032c persistence work; stores only overrides, so an absent
   action means "use the catalog default". That keeps saved files small and correct across versions.
3. **`unity/Assets/Periapsis/Scripts/InputBindings.cs`** — the Unity-side facade. Owns
   `Enum.TryParse<Key>` parsing, caching, and the typed properties call sites use. This is what makes
   the plan's original call-site syntax work: `keyboard[InputBindings.Flight.PitchUp].isPressed`.

**Action IDs are namespaced by context** (`flight.`, `camera.`, `freecam.`, `eva.`, `editor.`,
`debug.`, `ui.`). This dissolves the four collisions by construction: `flight.toggle_rcs` and
`editor.symmetry_method` are different actions that happen to default to the same physical key, and the
player can remap either independently. No conflict detection is needed in phase 1, because there is no
shared namespace to conflict in.

### Decisions, and what they cost

- **The lookup returns a `Key` and nothing else. The trigger stays at the call site.** Any helper that
  bundled `isPressed` or `wasPressedThisFrame` into the lookup would convert held axes (pitch, throttle,
  translate) into one-shot edges or vice versa — a silent behaviour change in exactly the controls that
  feel worst when broken. This is the single most important constraint in the plan.
- **Multi-key actions become two actions.** `flight.warp_faster` (Period) and
  `flight.warp_faster_alt` (NumpadPeriod); likewise `flight.warp_reset` / `_alt`. The call site polls
  both with `||`, exactly as it does today. This preserves the numpad bindings and makes each
  independently remappable, at the cost of two extra rows in the UI, which are labelled "(alternate)".
- **Modifiers are not remappable in phase 1.** "Either shift" has no `Key` value, and Shift's five
  roles across three forms cannot be collapsed into one binding without changing behaviour. They are
  displayed in the Controls section, greyed, labelled "modifier — not remappable". **Exception:**
  throttle-up is a *primary continuous action* that happens to default to `LeftShift`, so it **is**
  remappable as `flight.throttle_up`. Remapping it away from LeftShift leaves the Y-modifier use of
  LeftShift untouched, because they are separate call sites.
- **UI-context Escape bindings are displayed but not remappable in phase 1.** The
  `CraftPickerUI`/`SettingsUI` protocol coordinates on frame count, not on the key. If the player
  remapped `ui.toggle_pause` to P while `ui.close_craft_picker` stayed on Escape, the picker would
  consume Escape and set `EscapeConsumedFrame` for a listener that is no longer watching Escape. Freezing
  these two preserves the protocol absolutely; unfreezing them needs the protocol reworked to be
  key-aware, which is its own change.
- **Migration is a structural rewrite, not a token swap.** `keyboard.wKey.isPressed` becomes
  `keyboard[InputBindings.Flight.PitchUp].isPressed`. The indexer form is already proven in this repo
  (`DemoFreePlayHost.Pressed` at :807 does `keyboard[key].wasPressedThisFrame`; `SettingsUI:41` does
  `Keyboard.current[Key.Escape]`), so this is not new ground — but each of the ~40 property-form sites
  must be edited by hand and its enum name verified.

### Verified key-name mapping

Default key names are stored as strings and parsed with `Enum.TryParse<Key>`, so a wrong name fails
silently into the default. These were dumped from `Unity.InputSystem.dll` metadata for Unity 6000.3.21f1
and are authoritative — **do not derive them by flipping `xKey` to `Key.X`**:

| Property form | `Key` enum member | Property form | `Key` enum member |
|---|---|---|---|
| `wKey` / `aKey` / `sKey` / `dKey` | `W` `A` `S` `D` | `escapeKey` | `Escape` |
| `qKey` / `eKey` / `rKey` / `tKey` | `Q` `E` `R` `T` | `backspaceKey` | `Backspace` |
| `yKey` / `gKey` / `nKey` / `xKey` | `Y` `G` `N` `X` | `tabKey` | `Tab` |
| `cKey` / `vKey` / `mKey` / `iKey` | `C` `V` `M` `I` | `enterKey` | `Enter` |
| `jKey` / `kKey` / `lKey` / `hKey` | `J` `K` `L` `H` | `digit0Key` | `Digit0` (**not** `D0`/`Zero`) |
| `f5Key`–`f10Key` | `F5`–`F10` | `leftBracketKey` / `rightBracketKey` | `LeftBracket` / `RightBracket` |
| `spaceKey` | `Space` | `pageUpKey` / `pageDownKey` | `PageUp` / `PageDown` |
| `leftShiftKey` / `rightShiftKey` | `LeftShift` / `RightShift` | `shiftKey` | **no single member** — either shift |

Two enum traps found while dumping it, both of which need explicit handling:

- **`RightAlt` and `AltGr` are the same value (54).** `Key`→name is therefore ambiguous for 54. The
  listen-for-remap flow must normalise 54 to `RightAlt` rather than trust `ToString()`, or a player who
  binds Right Alt can end up with a file saying `AltGr` that reads back as a different label than the
  one they picked.
- **`None = 0` exists.** Indexing `keyboard[Key.None]` is not a no-op to rely on. The facade must fall
  back to the catalog default when a stored name fails to parse, and must never hand a call site
  `Key.None`.

### Controls section in `SettingsPaneUI.cs`

Appended below Graphics, using the existing `CreateSectionHeader`/`_sectionContent` scaffolding:

- Bindings grouped by context, each group with a smaller bold header. Rows show action name (left) and
  current key (right).
- Remappable rows get a **Remap** button. Clicking enters listening mode: the key cell reads
  "Press a key…", and the next key press rebinds and saves. **Escape cancels** the remap without
  changing anything — which is why listening mode must swallow Escape rather than let it reach
  `SettingsUI`/`CraftPickerUI`.
- Non-remappable rows (modifiers, UI Escape) show the key greyed with a short reason, so the player is
  told *why* rather than finding a dead button.
- **Reset to defaults** at the bottom of the section, with the same confirm-overlay pattern the Cache
  section uses.
- A one-line note that mouse and gamepad are not configurable yet.

## File Changes Summary

| File | Change | Rationale |
|------|--------|-----------|
| `data/Settings/InputActionCatalog.cs` | New | Namespaced action catalog: ID, display name, context, default key name, remappable flag |
| `data/Settings/GameSettingsFile.cs` | Done | `Controls` category already added with 032c persistence work |
| `data/Settings/ControlsSettings.cs` | Done | Overrides store, already implemented and tested |
| `unity/Assets/Periapsis/Scripts/InputBindings.cs` (+`.meta`) | New | Unity facade: string→`Key` parsing, caching, typed per-context properties |
| `unity/Assets/Periapsis/Scripts/SettingsPaneUI.cs` | Modify | Controls section + listening mode |
| `unity/Assets/Periapsis/Scripts/DemoFreePlayHost.cs` | Modify | 27 flight bindings — the largest single file |
| `unity/Assets/Periapsis/Scripts/SolarSystemCamera.cs` | Modify | 9 camera bindings |
| `unity/Assets/Periapsis/Scripts/FreeCameraController.cs` | Modify | 7 free-cam bindings |
| `unity/Assets/Periapsis/Scripts/Surface/SurfaceCharacter.cs` | Modify | 5 EVA bindings (**note the `Surface/` path**) |
| `unity/Assets/Periapsis/Scripts/Surface/SurfaceModeController.cs` | Modify | 1 binding — **missing from the previous draft** |
| `unity/Assets/Periapsis/Scripts/VesselEditor/PlacementController.cs` | Modify | 11 bindings incl. two state-dependent Escapes |
| `unity/Assets/Periapsis/Scripts/VesselEditor/SymmetryToolbar.cs` | Modify | 3 bindings |
| `unity/Assets/Periapsis/Scripts/VesselEditor/EditorOffsetGizmo.cs` | Modify | 1 binding (Escape, cancel drag) |
| `unity/Assets/Periapsis/Scripts/SettingsUI.cs` | Modify | 1 binding, **not remappable** — protocol preserved |
| `unity/Assets/Periapsis/Scripts/SpaceCenter/CraftPickerUI.cs` | Modify | 1 binding, **not remappable** — **missing from the previous draft** |
| `unity/Assets/Periapsis/Scripts/EnginePartsViewer.cs` | Modify | 2 bindings (F, G) |
| `unity/Assets/Periapsis/Scripts/PartVesselRenderer.cs` | Modify | 1 binding (F9) — read in `LateUpdate`, keep it there |
| `unity/Assets/Periapsis/Scripts/ForceVectorOverlay.cs` | Modify | 1 binding (F10) — read in `LateUpdate`, keep it there |
| `unity/Assets/Periapsis/Scripts/PartDemoBootstrap.cs` | Modify | 1 binding (N) |
| `tests/Periapsis.Data.Tests/InputActionCatalogTests.cs` | New | Catalog invariants (below) |

**Explicitly not migrated:** the 5 mouse-only scripts (`CameraFollow`, `HubCameraOrbit`,
`SurfaceCameraFollow`, `EditorOrbitCamera`, `InteractiveMarker`) — mouse is out of scope for phase 1.
`EditorOrbitCamera` appears in the previous draft's file list but has **no keyboard bindings at all**;
migrating it would be a no-op edit.

## Implementation Order

1. `InputActionCatalog.cs` — the catalog, with the verified default key names.
2. Catalog invariant tests (see Verification) — **before** any migration, so the catalog is pinned.
3. `InputBindings.cs` facade — parsing, caching, `None`/`AltGr` handling, typed properties.
4. Controls section in `SettingsPaneUI.cs` — read-only display first, then listening mode, then reset.
5. Migrate `DemoFreePlayHost` (flight). Verify every control still works with defaults before continuing.
6. Migrate `SolarSystemCamera`, `FreeCameraController`, `SurfaceCharacter`, `SurfaceModeController`.
7. Migrate editor scripts (`PlacementController`, `SymmetryToolbar`, `EditorOffsetGizmo`).
8. Migrate debug scripts (`EnginePartsViewer`, `PartVesselRenderer`, `ForceVectorOverlay`, `PartDemoBootstrap`).
9. Migrate the two non-remappable UI Escape sites (`SettingsUI`, `CraftPickerUI`) — they route through
   the facade for consistency but their bindings are frozen.

Steps 6–9 are independent of each other and can be parallelised **only if each agent owns disjoint
files**. Steps 5–9 must all come after 1–4.

## Verification

### Unit tests (must pass, and must not recompute what they assert)

- Every catalog entry has a non-empty ID, display name and context; IDs are unique.
- **Every default key name parses**: `Enum.TryParse<Key>` succeeds for all of them. This is the test
  that catches a typo'd enum name, and it is only possible from the Unity side — so it lives in the
  facade's smoke path or as an Editor-time assertion, not in `data/` tests.
- Every remappable action's default is not `None`.
- No action ID appears in two contexts.
- The four collision keys (G, N, R, X) each appear under **two different contexts** — asserted
  deliberately, so that if someone later collapses contexts into one namespace the test fails loudly
  instead of the collisions silently returning.
- Multi-key pairs exist for warp-faster and warp-reset.
- `ControlsSettings` override round-trips (already covered by the 032c persistence tests).

### In-Editor checks (cannot be delegated — a human must look)

Per AGENTS.md, every Unity-side defect this project has had was found by a human at the screen. At
minimum:

1. Flight with default keys: pitch/yaw/roll, RCS, SAS, stage, throttle up/down/max/cut, all six
   translation axes, both warp pairs **including the numpad alternatives**, target cycle, and
   Shift+Y clearing the target instead of cycling it.
2. Remap pitch-up W→I in the pane; confirm I pitches and W no longer does; restart and confirm it stuck.
3. Remap throttle-up off LeftShift; confirm Shift still works as the Y modifier and as free-cam fast.
4. Reset to defaults; confirm W pitches again.
5. Camera: Tab and Shift+Tab cycle focus in opposite directions; `[`/`]` cycle craft; `0`, `V`,
   Shift+V, `M`, Backspace, PageUp/PageDown all work.
6. EVA and editor rotation still respond, and editor rotation is still **edge**-triggered (holding W
   must rotate once, not continuously).
7. Escape still opens the pause menu, still closes the craft picker, and still does not do both at once.
8. Debug toggles F/G/F9/F10/N still work in their own scenes.

**Pick at least one check whose correct answer is known independently of the code** — item 6's
edge-vs-held distinction is the best candidate, because it is a behaviour derivable from the original
source rather than from the migrated code.

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---------|--------|-----------|
| Property-form → indexer-form rewrite across ~40 sites is hand work, not a search-replace | High | Migrate one script at a time; compile-check after each; verify in Editor at step 5 before continuing. Budget for this being the bulk of the effort. |
| Centralising the trigger would silently convert held axes to edges | High | Facade returns a bare `Key`. No `WasPressed`/`IsHeld` helper is permitted in phase 1. Enforced by review, and by item 6 above. |
| Freezing modifiers and UI Escape leaves visible non-remappable rows | Medium | Show them with a reason rather than hiding them. Unfreezing needs "either shift" representable and a key-aware Escape protocol — both are future work, both named below. |
| `RightAlt`/`AltGr` alias (both 54) makes `Key`→name ambiguous | Medium | Normalise 54 to `RightAlt` explicitly in the facade; never round-trip through `ToString()`. |
| A stored key name that fails to parse | Medium | Fall back to the catalog default and log a warning. Never yield `Key.None` to a call site. |
| Relocating a poll between `Update` and `LateUpdate` changes camera focus ordering | Medium | Migrate in place. The three `LateUpdate` readers stay in `LateUpdate`. |
| Dropping the `canBurn` focus guard lets flight keys fire in hub/map view | Medium | The guard is untouched by this plan; call it out in review. |
| Two contexts active at once could still collide after remapping | Low | Contexts are scene-scoped today. Per-context IDs mean a collision requires the player to create one deliberately, which is their choice to make. |
| Stale comments in `SurfaceModeController` (:162) will mislead the next reader | Low | Correct them as part of the migration of that file. |

## Future Enhancements

1. **Mouse button and scroll remapping** — 5 scripts are mouse-only and currently unreachable by this system.
2. **"Either shift" as a first-class binding** — needs a binding value that is a set of keys, not one key; unlocks remapping the camera direction modifier and the editor 180°/duplicate modifiers.
3. **Key-aware Escape protocol** — replaces the `EscapeConsumedFrame` frame-count handshake so UI Escape bindings can be unfrozen.
4. **Gamepad support** — zero references today; a substantial change in its own right.
5. **Binding conflict detection** — warn when two actions in the *same* context share a key.
6. **Import/export binding profiles.**
7. **Full `.inputactions` migration** — the action-based paradigm, if the project outgrows direct polling.
8. **A real quicksave/quickload binding** — the previous draft assumed F5 was one; it is a dev fixture. If quicksave is wanted it is a new feature, not a migration.
