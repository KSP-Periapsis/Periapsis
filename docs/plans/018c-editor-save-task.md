# 018c-editor-save-task.md — Implementation task

Read `docs/plans/018c-editor-save.md` for full context before starting.

Read for context (do not modify unless listed below):
- `unity/Assets/Periapsis/Scripts/VesselEditor/ThrustHUD.cs` — the pattern
  for loading a `PartCatalogue` from `PartRegistry.Instance.GameDataPath`
  (see `BuildCatalogue`, lines ~129-153), and the graceful-degradation
  pattern (`enabled = false` + `Debug.LogWarning` when a dependency is
  missing).
- `unity/Assets/Periapsis/Scripts/VesselEditor/EditorToolStrip.cs` — the
  procedural UGUI pattern (`Canvas`/`CanvasScaler`/`GraphicRaycaster`,
  `AddButton` helper) to copy for the new Save button, and its `Start`/
  `Update` structure.
- `unity/Assets/Periapsis/Scripts/VesselEditor/VesselEditorController.cs` —
  where to add the new component attach call (`Start()`, alongside the
  existing `ThrustHUD`/`SymmetryToolbar`/`EditorStagingUI` attach calls
  around lines 128-133), and where `Draft` lives (`_controller.Draft`).
- `sim/Craft/EditorAssemblyDraftCraftWriter.cs` — the writer this UI calls.
  Its `Write` signature: `Write(EditorAssemblyDraft draft, PartCatalogue
  catalogue, string shipName, string description = "", string type =
  "VAB")`, returns a `CraftDocument`. Throws `ArgumentException` for an
  empty draft.
- `data/Craft/CraftDocument.cs` — `ToConfigFile()` returns a `ConfigFile`.
- `data/Config/ConfigWriter.cs` — `WriteFile(ConfigFile file, string path)`
  writes it to disk (creates/overwrites the file; does not create parent
  directories itself — call `Directory.CreateDirectory` first).

**C# 9 constraint**: `unity/Assets/**/*.cs` compiles with Unity's own
compiler, C# 9 only. No `with` on structs, no file-scoped namespaces (use
block `namespace X { }`), no raw string literals, no `required` members.
Every existing file in `VesselEditor/` already follows this — match them.

## Block 1 — `EditorSaveUI.cs`

New file: `unity/Assets/Periapsis/Scripts/VesselEditor/EditorSaveUI.cs`,
namespace `Periapsis.UnityIntegration` (matching every other file in this
folder), class `EditorSaveUI : MonoBehaviour`.

### Fields

- `private VesselEditorController _controller;`
- `private Periapsis.Data.Parts.PartCatalogue _catalogue;`
- `private float _autosaveTimer;`
- `private const float AutosaveIntervalSeconds = 30f;`
- UI references needed by `Update`/click handlers (an input field component,
  e.g. `TMPro.TMP_InputField _shipNameField;`).

### `Start()`

1. `_controller = gameObject.GetComponent<VesselEditorController>();` — this
   component is attached to the same GameObject as the controller (matching
   `ThrustHUD`'s exact pattern). If null, `Debug.LogWarning` and
   `enabled = false; return;`.
2. Load the catalogue the same way `ThrustHUD.BuildCatalogue` does: get
   `PartRegistry.Instance`, read `.GameDataPath`, call
   `Periapsis.Data.Parts.PartCatalogue.FromDirectory(gameDataPath)`. If the
   registry is null, the path is empty, or the resulting catalogue has zero
   parts, `Debug.LogWarning` and `enabled = false; return;` (do not throw).
3. Build the UI panel (see below).

### `Update()`

- Accumulate `_autosaveTimer += Time.deltaTime;`. When it reaches
  `AutosaveIntervalSeconds`, reset it to 0 and, if
  `_controller.Draft.Entries.Count > 0`, call the shared write method
  (below) with ship name `"autosave"`.

### UI panel

Build procedurally in `Start()`, following `EditorToolStrip.BuildUi`'s
exact structure (own `GameObject` + `Canvas` in `RenderMode.ScreenSpaceOverlay`,
a `CanvasScaler` with `ScaleWithScreenSize` and `referenceResolution =
new Vector2(1920, 1080)`, a `GraphicRaycaster`). Use a **distinct
`sortingOrder`** from `EditorToolStrip`'s `102` (e.g. `101`) and anchor the
panel to a corner `EditorToolStrip` (top-right) and `ThrustHUD`
(bottom-right) don't already occupy — top-left is free, use
`anchorMin/anchorMax = (0, 1)`, `pivot = (0, 1)`, a small positive
`anchoredPosition` offset.

Contents, left to right inside a `HorizontalLayoutGroup` panel (same
approach as `EditorToolStrip`'s panel):
- A `TMP_InputField` (create via `gameObject.AddComponent<TMP_InputField>()`
  plus the usual child `Text Area`/`Placeholder`/`Text` hierarchy — if this
  is fiddly to build fully procedurally, a minimal single-line input field
  with just a `TextMeshProUGUI` text component target is acceptable; do not
  spend excessive effort on placeholder/caret polish, this is a utility
  field, not user-facing product chrome). Default text: `"Untitled Ship"`.
- A Save button, built with `EditorToolStrip`'s own `AddButton` pattern
  (copy the helper, it's `private static` there — duplicate a small local
  version here rather than trying to share it across files, matching how
  this codebase already tolerates small per-file UI helper duplication
  rather than introducing a shared UI-kit dependency for one button).
  Clicking it calls the shared write method with the ship-name field's
  current text (fall back to `"Untitled Ship"` if empty/whitespace).

### Shared write method

```
private void SaveDraft(string shipName)
```

(signature is illustrative, not literal — use whatever matches your actual
field/parameter names)

1. If `_controller.Draft.Entries.Count == 0`: `Debug.Log` a "nothing to
   save" message and return (covers the manual Save button on an empty
   draft; autosave's caller already guards this before calling in, but the
   method should be safe to call directly regardless).
2. Compute the target path: `Path.Combine(Application.persistentDataPath,
   "Craft", shipName + ".craft")`. `Directory.CreateDirectory` the `Craft`
   subfolder (the parent of the target path) if it doesn't exist.
3. `try`: call `EditorAssemblyDraftCraftWriter.Write(_controller.Draft,
   _catalogue, shipName)`, then `.ToConfigFile()`, then
   `Periapsis.Data.Config.ConfigWriter.WriteFile(configFile, path)`.
   `Debug.Log($"[Periapsis] Saved craft to {path}")` on success.
4. `catch (Exception ex)`: `Debug.LogWarning($"[Periapsis] Save failed:
   {ex.Message}")` — do not let a save failure throw past this method (it's
   called from a `Button.onClick` handler and from `Update`; an uncaught
   exception there is disruptive to a running Editor session in a way a
   logged warning is not).

**Acceptance:**
- With a non-empty draft, clicking Save writes a `.craft` file at
  `Application.persistentDataPath/Craft/<name>.craft` where `<name>` is the
  input field's text (or `Untitled Ship` if left default/empty).
- With an empty draft, clicking Save logs a message and does not throw or
  create a file.
- Leaving the scene open for 30+ seconds with at least one part placed
  writes/overwrites `Application.persistentDataPath/Craft/autosave.craft`
  without any click; with zero parts placed, no autosave file is written.
- Missing `PartRegistry`/empty `GameDataPath`/empty catalogue disables the
  component (logged warning, no exception, no crash) — same as `ThrustHUD`'s
  own behavior in the same situation.

## Block 2 — `VesselEditorController.cs`

Add one line in `Start()`, in the same style as the existing block:

```
if (GetComponent<EditorStagingUI>() == null)
    gameObject.AddComponent<EditorStagingUI>();
```

Add immediately after it:

```
if (GetComponent<EditorSaveUI>() == null)
    gameObject.AddComponent<EditorSaveUI>();
```

**Acceptance:** the vessel editor scene, on entering Play mode (or an
in-Editor scene run), has an `EditorSaveUI` component alongside the other
four (`EditorOffsetGizmo`, `EditorToolStrip`, `ThrustHUD`, `SymmetryToolbar`,
`EditorStagingUI`) on the same `GameObject` as `VesselEditorController`.

## Notes on conventions

- No code comments beyond doc comments unless a non-obvious constraint
  needs explaining (repo convention) — match the density already present in
  `VesselEditor/*.cs` (lighter than `sim/Craft/*.cs`; these Unity scripts
  use `///` sparingly, mostly a short class-level summary).
- Do not touch `EditorToolStrip.cs`'s canvas/panel — build an entirely
  separate `Canvas`/`GameObject` tree for this plan's panel, as instructed
  above, so the two UI components don't fight over one `RectTransform`.
- Do not modify anything under `sim/` or `data/` for this task — 018b
  already built everything this plan calls into.
- Stop before committing. Do not run `git add`/`git commit`. Report which
  acceptance criteria you were able to verify by code review (there is no
  compiler available to you for `unity/Assets/**/*.cs` — say so plainly
  rather than claiming a build passed) and leave the working tree for
  review; the user will do the actual in-Editor verification themselves.
