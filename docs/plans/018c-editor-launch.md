# 018c-editor-launch.md — Fly what you just built

**Status: READY.** Full plan, ready to delegate. See companion
`018c-editor-launch-task.md`. Depends on 018b (`EditorAssemblyDraftCraftWriter`)
and 018c-editor-save (`EditorSaveUI`'s shipped catalogue-loading and
write-to-`.craft` pattern, both merged to `main`). Narrower cut of the
family's original 018c slot — see `018-editor-staging.md`'s Family table and
018c-editor-save.md's "Relationship" section for how the split happened.

## Goal

A Launch control in the vessel editor scene: click it, the current draft is
written to disk via 018b's writer, and the FreePlay scene loads with that
file as the session vessel instead of the hardcoded demo craft. This is the
plan that actually closes M2 ("save and reload it").

## Why this needs its own plan

No scene-transition code exists between `VesselEditor.unity` and
`FreePlay.unity` today — confirmed by search, zero `SceneManager.LoadScene`
call sites in either scene's own scripts (`PathPickerUI`/`LoadingSceneManager`
already call it, but only for the install-path-picker → loading → FreePlay
chain, never from the editor). `DemoFreePlayHost.craftPath`
(`unity/Assets/Periapsis/Scripts/DemoFreePlayHost.cs:57`) is the existing hook
a launch flow needs to point at a saved file, but it's an Inspector-only
serialized field read once in `Start()` — nothing sets it at runtime, and
nothing carries a value across a scene load. That's real, independent scope
from writing the file itself (018b/018c-editor-save).

## Solution

### Save-then-launch path

018c-editor-save already established
`Application.persistentDataPath/Craft/<name>.craft` as the save convention,
with `autosave.craft` reserved for the timer. Launch gets its own fixed
filename, `launch.craft`, in the same folder — a third distinct name so
Launch, manual Save, and autosave never silently clobber each other. Clicking
Launch always writes fresh (no dirty-check), then hands that absolute path to
FreePlay and loads the scene.

### Handoff across the scene boundary

`DemoFreePlayHost.craftPath` (the field FreePlay actually reads) is resolved
as `Path.Combine(installRoot, craftPath)` — i.e. relative to the reference
install root, not `persistentDataPath`. A `.craft` file saved under
`persistentDataPath/Craft/` cannot be named through that field as-is.

The fix relies on a detail of `Path.Combine`: when its second argument is
already a rooted (absolute) path, `Path.Combine(a, b)` returns `b` unchanged,
discarding `a`. So `DemoFreePlayHost` needs only to resolve *which* string it
feeds into that existing `Path.Combine(installRoot, craftPath)` call —
substituting the absolute `launch.craft` path there for one launched
this way makes the existing resolution logic (including the part-catalogue
build from `GameData` immediately below it) work unmodified.

The value crosses the scene boundary via a new plain `public static` field on
a small static class — the same "shared global static, not scene-local"
convention `VesselEditorController` already documents for `WorldScale.Factor`
(`VesselEditorController.cs:16-22`), not a `DontDestroyOnLoad` GameObject or
`PlayerPrefs` entry (both heavier than a value that lives for exactly one
scene load and must not persist across app restarts or normal, non-Launch
FreePlay entry). The new type exposes a set + a consume-once read, so a
normal (non-Launch) FreePlay load — e.g. via `PathPickerUI`'s demo-only
button or the `LoadingScene` chain — never accidentally picks up a stale
value from an earlier Launch.

### New type: `EditorLaunchHandoff` (`unity/Assets/Periapsis/Scripts`)

A static class (no MonoBehaviour, no scene object) holding one nullable
string set by the editor scene before loading FreePlay and read exactly once
by `DemoFreePlayHost.Start()`. Lives alongside `DemoFreePlayHost.cs` rather
than under `VesselEditor/`, since its consumer is there and it is
conceptually a scene-transition handoff, not editor-only UI.

### New type: `EditorLaunchUI` (`unity/Assets/Periapsis/Scripts/VesselEditor`)

A `MonoBehaviour`, added to the same `GameObject` as `VesselEditorController`
in `VesselEditorController.Start()`, matching the exact attach pattern
`EditorSaveUI` already uses (`GetComponent<T>() == null` guard,
`gameObject.AddComponent<EditorLaunchUI>()`).

Responsibilities, following `EditorSaveUI`'s own shipped pattern rather than
the original (pre-018c-editor-save) sketch's guesses about how catalogue
loading or UI feedback should work:

1. **Catalogue loading**, identical to `EditorSaveUI.Start()`: read
   `PartRegistry.Instance.GameDataPath`, call
   `PartCatalogue.FromDirectory(gameDataPath)`, cache the result. Missing
   registry, empty path, or zero-part catalogue: `Debug.LogWarning` and
   `enabled = false` — same graceful degradation, not a new pattern.
2. **A single Launch button**, procedural UGUI, own `Canvas`
   (`ScreenSpaceOverlay`). `EditorToolStrip` owns top-right (`sortingOrder
   102`), `EditorSaveUI` owns top-left (`sortingOrder 101`), `ThrustHUD` owns
   bottom-right — bottom-left is the one free corner today. Use a
   `sortingOrder` distinct from both existing values (e.g. `103`).
3. **Click handling, matching `EditorSaveUI`'s actual shipped behavior, not
   the sketch's "disabled/greyed" guess**: no interactable-toggling code.
   `Draft.Entries.Count == 0` on click just logs "nothing to launch" and
   returns, exactly like `EditorSaveUI.SaveDraft`'s existing empty-draft
   guard — one behavior, one place a reader already knows to look, instead
   of a second disabled-state mechanism this codebase doesn't otherwise use.
4. **On a non-empty draft**: build the `.craft` file at
   `persistentDataPath/Craft/launch.craft` (`Directory.CreateDirectory` the
   `Craft/` folder first, same as `EditorSaveUI`) via
   `EditorAssemblyDraftCraftWriter.Write` → `.ToConfigFile()` →
   `ConfigWriter.WriteFile`, identical call chain to `EditorSaveUI.SaveDraft`.
   Wrap the whole thing in `try`/`catch`; on success, call
   `EditorLaunchHandoff`'s setter with the absolute path and
   `SceneManager.LoadScene("FreePlay")`; on failure, `Debug.LogWarning` and
   stay in the editor scene (do not load FreePlay with no craft to hand off).
5. No validation beyond "non-empty draft" — same cut 018c-editor-save already
   made; the writer itself doesn't check connectivity
   (`EditorAssemblyDraft.IsConnectedToRoot` exists but nothing calls it from
   the writer path), and inventing a stronger gate here would be new scope
   this plan doesn't need.

### `DemoFreePlayHost` change

In `Start()`, before the existing `if (!string.IsNullOrEmpty(craftPath))`
block (`DemoFreePlayHost.cs:128-161`), resolve the handoff's consume-once
value and use it in place of the serialized `craftPath` field for the rest of
that block when present — no other line in that block changes, per the
`Path.Combine` behavior above. A normal FreePlay entry with no pending
handoff falls through to the field exactly as today.

### Scene transition: direct load, no `LoadingScene` hop

`LoadingScene` exists to preheat body textures before `FreePlay`
(`LoadingSceneManager.cs`). `PathPickerUI.OnDemoOnly()` already loads
`"FreePlay"` directly, bypassing that preheat, for a case where a slightly
rougher first-frame texture pop is an acceptable trade for one fewer hop.
Launch follows that same precedent: `SceneManager.LoadScene("FreePlay")`
directly from `EditorLaunchUI`, not through `LoadingScene`. The install path
is already validated (the editor scene could not have loaded a part
catalogue otherwise), so `LoadingScene`'s own install-check fallback
(`LoadingSceneManager.cs:36-42`) would be redundant here anyway. Routing
Launch through `LoadingScene` for smoother textures is a Future Enhancement,
not required for this plan.

### `WorldScale.Factor` check

013's Locked decision 9 (cited in the original sketch and in
`VesselEditorController`'s own class doc) means `SolarSystemCamera` rewrites
`WorldScale.Factor` from its own `orbitMetres` every frame it's active in
FreePlay, regardless of what scene came before — this should already
self-resolve without new code. The sketch flagged this as the one thing
worth an explicit check rather than trusting that reasoning blind. Add one
`Debug.Log` of `WorldScale.Factor` in `DemoFreePlayHost.Start()`, right after
the existing `solarCam.FocusVessel(...)` call, so a manual Play-mode pass
through Launch can confirm the value in the Console rather than needing to
add a breakpoint or trust code-reading alone.

### What this plan does not attempt

- No "launch on the pad" vs "launch to orbit" choice — always uses whatever
  `DemoFreePlayHost.spawnOnPad`'s existing Inspector default is (`true`
  today), same as any other FreePlay entry. Both `CraftSpawn.ToSurface`/
  `ToCircularOrbit` already exist and remain reachable only through that
  existing field; this plan adds no new UI for the choice.
- No save-slot list / load-from-disk UI in the editor (018d is the
  `.craft`→draft reader; no UI consumes it yet either).
- No settings UI for the launch filename or folder.
- FreePlay growing its own craft picker (explicitly decided against,
  2026-08-27 — editor-side Launch only, confirmed in the original sketch).
- Action groups, career hangar, funds, unlocking parts — unrelated scope.

## File Changes Summary

| File | Change | Rationale |
|------|--------|-----------|
| `unity/Assets/Periapsis/Scripts/EditorLaunchHandoff.cs` | New | Cross-scene consume-once handoff for the absolute craft path |
| `unity/Assets/Periapsis/Scripts/VesselEditor/EditorLaunchUI.cs` | New | Launch button, catalogue loading, write-then-load-scene |
| `unity/Assets/Periapsis/Scripts/VesselEditor/VesselEditorController.cs` | Modify (one line) | Attach `EditorLaunchUI` in `Start()`, matching the existing attach calls |
| `unity/Assets/Periapsis/Scripts/DemoFreePlayHost.cs` | Modify (small) | Consume the handoff's path ahead of the existing `craftPath` resolution; add one diagnostic `Debug.Log` of `WorldScale.Factor` |

## Implementation Order

1. `EditorLaunchHandoff.cs` — the static handoff type, no dependents yet.
2. `DemoFreePlayHost.cs` change — consume the handoff ahead of the existing
   resolution block; add the `WorldScale.Factor` log. Testable independently
   of the editor UI by setting the handoff from anywhere temporarily.
3. `EditorLaunchUI.cs` — catalogue loading, button, write-then-handoff-then-
   load-scene, using the type from step 1.
4. Wire `VesselEditorController.Start()` to attach the component.

## Verification

Same constraint as 018c-editor-save: no headless compile path for
`unity/Assets/**/*.cs` in this repo (`unity/README.md`). Verification is
manual, in-Editor:

- **Functional**: in `VesselEditor.unity`, place a few connected parts, click
  Launch. Confirm `persistentDataPath/Craft/launch.craft` is written, the
  `FreePlay` scene loads, and the craft appears as the session vessel (not
  the hardcoded demo craft) — check `Session.PrimaryInventory`/vessel count
  in the Console log `DemoFreePlayHost` already emits.
- **`WorldScale.Factor`**: confirm the new diagnostic log shows a value
  consistent with `SolarSystemCamera`'s orbit-distance blend (not a stale `1`
  left over from the editor scene) within the first few frames of `FreePlay`.
- **Empty draft**: with zero parts placed, click Launch — confirm the
  "nothing to launch" log, no file write, no scene load.
- **Regression**: manual Save and autosave (`EditorSaveUI`) still work
  unaffected — Launch touches no shared state those read, and writes to a
  distinct filename.
- **Non-Launch entry unaffected**: entering `FreePlay` normally (e.g. via
  `PathPickerUI`'s demo-only button, or directly in the Editor) still uses
  the hardcoded demo `craftPath` — confirms the handoff's consume-once read
  doesn't leak into paths that never set it.
- No automated test suite exists for Unity-side UI in this repo (`tests/`
  only covers `sim/`/`data/`); this plan does not add one, consistent with
  every other `VesselEditor/` UI component.

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---------|--------|-----------|
| Cannot compile-check or run Unity Editor code from this session | Medium | Careful review against `EditorSaveUI`'s already-shipped, working pattern; the user runs the manual Verification steps before merging |
| Skipping `LoadingScene` means FreePlay's first frames may show un-preheated body textures after a Launch | Low | Accepted trade-off, same one `PathPickerUI.OnDemoOnly()` already makes; flagged as a Future Enhancement, not a defect |
| `Path.Combine`'s absolute-second-argument behavior is the linchpin of the `DemoFreePlayHost` change and is easy to get subtly wrong (e.g. if a relative-but-rooted path sneaks in) | Low | `EditorLaunchUI` always writes to `Application.persistentDataPath`-derived absolute paths, never a relative string, before setting the handoff |
| Always launching via `spawnOnPad`'s existing default (no explicit orbit option) | Low | Explicitly out of scope per "What this plan does not attempt"; both spawn modes remain available via the Inspector field for manual testing |

## Future Enhancements (optional)

1. Route Launch through `LoadingScene` for texture preheat instead of a
   direct scene load.
2. A pad-vs-orbit choice in the Launch UI (both spawn modes already exist in
   `sim/`).
3. Reuse `EditorSaveUI`'s ship-name field for the launch filename instead of
   a fixed `launch.craft`.
4. Load-from-disk UI in the editor, consuming 018d's reader.
