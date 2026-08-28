# 018c-editor-launch-task.md — Implementation task

Read `docs/plans/018c-editor-launch.md` for full context before starting.

Read for context (do not modify unless listed below):
- `unity/Assets/Periapsis/Scripts/VesselEditor/EditorSaveUI.cs` — the pattern
  to copy almost exactly: catalogue loading in `Start()` (lines ~26-58), the
  procedural single-`Canvas` UI panel (`BuildUI`, lines ~76-142), the
  `AddButton` helper (lines ~183-208, `private static` — duplicate a small
  local copy here rather than sharing it across files, matching how this
  codebase already tolerates that duplication), and the write call chain in
  `SaveDraft` (lines ~152-181, `EditorAssemblyDraftCraftWriter.Write` →
  `.ToConfigFile()` → `ConfigWriter.WriteFile`, wrapped in `try`/`catch`).
- `unity/Assets/Periapsis/Scripts/VesselEditor/VesselEditorController.cs` —
  where to add the new component attach call (`Start()`, immediately after
  the existing `EditorSaveUI` attach call around line 134-135), and where
  `Draft` lives (`_controller.Draft`).
- `unity/Assets/Periapsis/Scripts/DemoFreePlayHost.cs` — `Start()`'s craft
  resolution block, lines 124-161. `craftPath` (the serialized field, line
  57-59) feeds `Path.Combine(contentService.Roots.InstallRoot, craftPath)`
  at line 136. **Key fact this task relies on**: .NET's `Path.Combine(a, b)`
  returns `b` unchanged when `b` is already an absolute (rooted) path,
  discarding `a` — so substituting an absolute path in for `craftPath` at
  that one call site makes the rest of the block (the `.sfs` check, the
  `File.Exists` check, the `GameData`/`PartCatalogue` build immediately
  below) work completely unmodified. `solarCam.FocusVessel(...)` is at line
  211 — the new diagnostic log goes right after it.
- `sim/Craft/EditorAssemblyDraftCraftWriter.cs` — the writer both this and
  `EditorSaveUI` call. `Write(EditorAssemblyDraft draft, PartCatalogue
  catalogue, string shipName, string description = "", string type =
  "VAB")` returns a `CraftDocument`. Throws `ArgumentException` for an empty
  draft (this task's own `Entries.Count == 0` guard, copied from
  `EditorSaveUI`, prevents ever reaching that throw from the Launch button).
- `data/Craft/CraftDocument.cs` — `ToConfigFile()` returns a `ConfigFile`.
- `data/Config/ConfigWriter.cs` — `WriteFile(ConfigFile file, string path)`.

**C# 9 constraint**: `unity/Assets/**/*.cs` compiles with Unity's own
compiler, C# 9 only. No `with` on structs, no file-scoped namespaces (use
block `namespace X { }`), no raw string literals, no `required` members.
Match every existing file in `VesselEditor/` and `Scripts/`.

## Block 1 — `EditorLaunchHandoff.cs`

New file: `unity/Assets/Periapsis/Scripts/EditorLaunchHandoff.cs`, namespace
`Periapsis.UnityIntegration`, a `public static class EditorLaunchHandoff`
(no `MonoBehaviour`, no scene object — a plain static class, same "shared
global static, not scene-local" convention `WorldScale.Factor` already uses,
per `VesselEditorController`'s class doc).

- A private `static string` field holding the pending absolute craft path
  (`null` when nothing is pending).
- A public setter, e.g. `RequestLaunch(string absoluteCraftPath)`, that
  stores the value.
- A public consume-once getter, e.g. `ConsumePendingCraftPath()`, that reads
  the field, resets it to `null`, and returns what it read. Must be
  consume-once (clear on read) so a later, non-Launch `FreePlay` load never
  picks up a stale value from an earlier Launch.

(Method names are illustrative, not literal — use whatever reads clearly.)

## Block 2 — `DemoFreePlayHost.cs` change

In `Start()`, immediately before the existing
`if (!string.IsNullOrEmpty(craftPath))` block (currently line 128):

1. Call `EditorLaunchHandoff.ConsumePendingCraftPath()` once into a local
   variable.
2. Use that value in place of the `craftPath` field for the rest of the
   existing block **only** when it is non-null/non-empty; otherwise fall
   through to `craftPath` exactly as today. The simplest shape: assign a new
   local (e.g. `var effectiveCraftPath = pendingPath ?? craftPath;`) and
   replace the block's existing references to `craftPath` with that local —
   do not change any other logic in the block (the `.sfs` check, the
   `Path.Combine` call, the `File.Exists` check, the `GameData`/
   `PartCatalogue` build). Per the plan doc, `Path.Combine` with an already-
   absolute second argument returns that argument unchanged, so no other
   line needs to change.

3. Immediately after the existing `solarCam.FocusVessel(...)` call (current
   line ~211, inside the `if (solarCam != null && Session.VesselCount > 0)`
   block), add one `Debug.Log` printing the current value of
   `Periapsis.Sim.Presentation.WorldScale.Factor` (check the actual
   namespace/using already in this file — `WorldScale` is referenced
   elsewhere in this codebase via `Periapsis.Sim.Presentation`, confirm
   against this file's existing `using` list and `VesselEditorController.cs`
   before assuming the fully-qualified form is needed). Prefix the log
   message `"[Periapsis]"` matching every other log line in this file.

**Acceptance:**
- With no pending handoff, `FreePlay` behaves exactly as before this task
  (loads the serialized `craftPath` field's craft, or falls back to the
  probe/demo path if that resolution fails) — this task must not change that
  behavior.
- With a pending handoff set to a valid absolute `.craft` path,
  `DemoFreePlayHost` resolves and loads that file as the session vessel
  instead of the serialized field's craft.
- The handoff value is consumed (cleared) on read — setting it once, then
  loading `FreePlay` a second time without setting it again, must not reuse
  the old value.

## Block 3 — `EditorLaunchUI.cs`

New file: `unity/Assets/Periapsis/Scripts/VesselEditor/EditorLaunchUI.cs`,
namespace `Periapsis.UnityIntegration`, class
`EditorLaunchUI : MonoBehaviour`.

### Fields

- `private VesselEditorController _controller;`
- `private Periapsis.Data.Parts.PartCatalogue _catalogue;`

### `Start()`

1. `_controller = gameObject.GetComponent<VesselEditorController>();` — if
   null, `Debug.LogWarning` and `enabled = false; return;` (copy
   `EditorSaveUI`'s exact wording style, swap the class name).
2. Load the catalogue exactly like `EditorSaveUI.Start()` does: get
   `PartRegistry.Instance`, read `.GameDataPath`, call
   `Periapsis.Data.Parts.PartCatalogue.FromDirectory(gameDataPath)`. Missing
   registry, empty path, or a catalogue with `Parts.Count == 0`:
   `Debug.LogWarning` and `enabled = false; return;`.
3. Build the UI panel (see below).

### UI panel

Copy `EditorSaveUI.BuildUI`'s structure almost exactly (own `GameObject` +
`Canvas` in `RenderMode.ScreenSpaceOverlay`, a `CanvasScaler` with
`ScaleWithScreenSize` and `referenceResolution = new Vector2(1920, 1080)`, a
`GraphicRaycaster`), but:
- A **distinct `sortingOrder`** from both `EditorToolStrip`'s `102` and
  `EditorSaveUI`'s `101` — use `103`.
- Anchor the panel **bottom-left** (the one corner not already owned by
  `EditorToolStrip` top-right, `EditorSaveUI` top-left, or `ThrustHUD`
  bottom-right): `anchorMin/anchorMax = (0, 0)`, `pivot = (0, 0)`, a small
  positive `anchoredPosition` offset (matching the ~12px offset
  `EditorSaveUI` uses, mirrored to the bottom edge).
- No input field — just one button, built with the same local
  `AddButton`-style helper `EditorSaveUI` uses (duplicate a small local
  version here). Caption `"Launch"`. Clicking it calls the write-and-launch
  method below.

### Write-and-launch method

```
private void LaunchDraft()
```

(illustrative signature)

1. If `_controller.Draft.Entries.Count == 0`: `Debug.Log` a "nothing to
   launch" message (mirroring `EditorSaveUI.SaveDraft`'s "nothing to save"
   message and its exact guard shape) and return. No disabled/greyed button
   state — this single guard is the only empty-draft handling, matching
   `EditorSaveUI`'s shipped precedent.
2. Compute the target path: `Path.Combine(Application.persistentDataPath,
   "Craft", "launch.craft")` — a fixed filename, distinct from manual saves
   and `autosave.craft`. `Directory.CreateDirectory` the `Craft/` folder
   first (same as `EditorSaveUI`).
3. `try`: call `EditorAssemblyDraftCraftWriter.Write(_controller.Draft,
   _catalogue, "Launch Vehicle")` (a fixed ship-name string is fine — there
   is no name field in this UI), `.ToConfigFile()`,
   `Periapsis.Data.Config.ConfigWriter.WriteFile(configFile, path)`. On
   success: `Debug.Log($"[Periapsis] Launching {path}")`, then call
   `EditorLaunchHandoff`'s setter with the absolute `path`, then
   `UnityEngine.SceneManagement.SceneManager.LoadScene("FreePlay")`.
4. `catch (Exception ex)`: `Debug.LogWarning($"[Periapsis] Launch failed:
   {ex.Message}")` — do not set the handoff and do not load the scene on
   failure; stay in the editor.

**Acceptance:**
- With a non-empty, connected draft, clicking Launch writes
  `Application.persistentDataPath/Craft/launch.craft`, then loads the
  `FreePlay` scene, which comes up with that craft as the session vessel
  (verified via `DemoFreePlayHost`'s own existing "Craft diag" log line).
- With an empty draft, clicking Launch logs a message, writes no file, and
  does not change scenes.
- Missing `PartRegistry`/empty `GameDataPath`/empty catalogue disables the
  component (logged warning, no exception) — same as `EditorSaveUI`'s own
  behavior in the same situation.
- A write failure (e.g. an I/O error) logs a warning and does not load
  `FreePlay`.

## Block 4 — `VesselEditorController.cs`

Add one line in `Start()`, immediately after the existing `EditorSaveUI`
attach call (around lines 134-135):

```
if (GetComponent<EditorLaunchUI>() == null)
    gameObject.AddComponent<EditorLaunchUI>();
```

**Acceptance:** the vessel editor scene, on entering Play mode (or an
in-Editor scene run), has an `EditorLaunchUI` component alongside the other
five (`EditorOffsetGizmo`, `EditorToolStrip`, `ThrustHUD`, `SymmetryToolbar`,
`EditorStagingUI`, `EditorSaveUI`) on the same `GameObject` as
`VesselEditorController`.

## Notes on conventions

- No code comments beyond doc comments unless a non-obvious constraint needs
  explaining (repo convention) — match `EditorSaveUI.cs`'s comment density
  (light; mostly none beyond a short class-level summary).
- Do not touch `EditorToolStrip.cs` or `EditorSaveUI.cs` — build an entirely
  separate `Canvas`/`GameObject` tree for this plan's panel, so no two UI
  components fight over one `RectTransform`.
- Do not modify anything under `sim/` or `data/` for this task — 018b/018c
  already built everything this plan calls into.
- Stop before committing. Do not run `git add`/`git commit`. Report which
  acceptance criteria you were able to verify by code review (there is no
  compiler available to you for `unity/Assets/**/*.cs` — say so plainly
  rather than claiming a build passed) and leave the working tree for
  review; the user will do the actual in-Editor verification themselves.
