# 018c-editor-save.md — Save what you just built

**Status: READY.** Full plan, ready to delegate. See companion
`018c-editor-save-task.md`. Depends on 018b (`EditorAssemblyDraftCraftWriter`,
merged into branch `craft-writer-format`). Narrower cut of the family's
`018c-editor-launch.md` slot — see "Relationship to 018c-editor-launch" below.

## Goal

A Save button and a periodic autosave in the vessel editor scene, both
writing the current `EditorAssemblyDraft` to a `.craft` file on disk via
018b's `EditorAssemblyDraftCraftWriter`, so a player (or, immediately, a
developer testing 018b) can see and inspect real writer output without
opening the game and without waiting on the FreePlay scene-transition work.

## Relationship to `018c-editor-launch.md`

The family plan (`docs/plans/018-editor-staging.md` Family table) originally
scoped 018c as "save via 018b, hand the path to FreePlay, verify the Factor
pin/rewrite still holds" — save-plus-launch as one plan. Product decision
today (confirmed in conversation, not yet in `00-project-plan.md` until this
merges): **split it**. This plan is the save half only. `018c-editor-launch.md`
remains the sketch for the FreePlay hand-off and launch-to-flight half, to be
picked up later, unstarted by this plan. Nothing here blocks it — this plan's
save path (`Application.persistentDataPath/Craft/`) is exactly the convention
`018c-editor-launch.md` already anticipated, so the later plan consumes a
file this one already knows how to produce.

## Why this needs its own plan

No UI or save-to-disk code exists anywhere in the vessel editor scene today
— confirmed by search (`unity/Assets/Periapsis/Scripts/VesselEditor/`
contains no `SceneManager`, `File.Write`, or writer reference). 018b only
built the in-memory draft→document mapping; nothing calls it yet. This is
real, if modest, new scope: a UI component, a save-path convention, and an
autosave timer, all new files.

## Solution

### Save path convention

`Application.persistentDataPath/Craft/<shipName>.craft` for manual saves,
`Application.persistentDataPath/Craft/autosave.craft` for autosave — a
fixed, separate filename so autosave never silently overwrites a
deliberately-named manual save. This matches `018c-editor-launch.md`'s
already-anticipated convention (`Application.persistentDataPath`, a `Craft/`
subfolder, never the reference install's own `saves/`/`Ships/` trees).
`Directory.CreateDirectory` the `Craft/` folder before first write if it
doesn't exist.

### New type: `EditorSaveUI` (`unity/Assets/Periapsis/Scripts/VesselEditor`)

A `MonoBehaviour`, added to the same `GameObject` as `VesselEditorController`
in `VesselEditorController.Start()` — the same attach pattern already used
for `ThrustHUD`/`SymmetryToolbar`/`EditorStagingUI`
(`gameObject.AddComponent<EditorSaveUI>()`, guarded by a
`GetComponent<T>() == null` check to survive `Start` running more than once
across a domain reload, matching the existing three call sites exactly).

Responsibilities:

1. **Catalogue loading**, same pattern as `ThrustHUD.BuildCatalogue`: read
   `PartRegistry.Instance.GameDataPath`, call
   `Periapsis.Data.Parts.PartCatalogue.FromDirectory(gameDataPath)`, cache
   the result. If the registry or path is unavailable, log a warning and
   disable the component (`enabled = false`) — same graceful-degradation
   precedent `ThrustHUD` already sets, not a new pattern.
2. **A small UI panel**: a ship-name text field (TMP `InputField`,
   defaulting to `"Untitled Ship"`) and a Save button, built procedurally
   the same way `EditorToolStrip.BuildUi`/`AddButton` does (own `Canvas`,
   `ScreenSpaceOverlay`, a distinct `sortingOrder` so it doesn't fight
   `EditorToolStrip`'s own canvas — place bottom-left or top-left, since
   `EditorToolStrip` already owns top-right and `ThrustHUD` owns
   bottom-right). Clicking Save calls the shared write method with the
   current ship-name field value.
3. **Autosave timer**: in `Update()`, accumulate elapsed time; every 30
   seconds (a constant, not exposed as a setting — this plan doesn't add a
   settings UI), if `_controller.Draft.Entries.Count > 0`, call the shared
   write method with the fixed `"autosave"` name. No dirty-tracking —
   autosave unconditionally rewrites every interval when the draft is
   non-empty, which is cheap enough at this file/part scale and avoids
   inventing a change-detection mechanism this plan doesn't otherwise need.
4. **Shared write method**: builds the `CraftDocument` via
   `EditorAssemblyDraftCraftWriter.Write(_controller.Draft, _catalogue,
   shipName)`, then `document.ToConfigFile()` and
   `Periapsis.Data.Config.ConfigWriter.WriteFile(configFile, path)` (both
   already exist — no new file-write code beyond path construction). Wrap in
   a `try`/`catch` around the whole call (the writer throws
   `ArgumentException` on an empty draft, which autosave's own `Count > 0`
   guard already prevents, but the manual Save button has no such guard and
   should log a message instead of throwing past Unity's own message
   handling) and log success/failure via `Debug.Log`/`Debug.LogWarning` —
   there is no toast/notification UI in this project yet, so a log line is
   the whole feedback mechanism for this plan.

### What this plan does not attempt

- No FreePlay scene transition, no "Launch" semantics (`018c-editor-launch.md`,
  untouched by this plan).
- No settings UI for the autosave interval or save folder.
- No save-slot list / load-from-disk UI (018d is the `.craft`→draft reader;
  no UI consumes it yet either).
- No validation beyond "non-empty draft" before saving — a disconnected
  free-floating part still saves (018b's writer itself doesn't validate
  connectivity, per its own stated scope cut).

## File Changes Summary

| File | Change | Rationale |
|------|--------|-----------|
| `unity/Assets/Periapsis/Scripts/VesselEditor/EditorSaveUI.cs` | New | Save button, ship-name field, autosave timer, shared write path |
| `unity/Assets/Periapsis/Scripts/VesselEditor/VesselEditorController.cs` | Modify (minor) | Attach `EditorSaveUI` in `Start()`, matching the existing `ThrustHUD`/`SymmetryToolbar`/`EditorStagingUI` attach calls |

## Implementation Order

1. `EditorSaveUI.cs`: catalogue loading (copy `ThrustHUD`'s pattern), the
   shared write method, and the autosave timer — no UI yet, so this can be
   sanity-checked by temporarily calling the write method once from `Start()`
   before the UI exists.
2. Procedural UI panel (ship-name field + Save button), wired to the write
   method built in step 1.
3. Wire `VesselEditorController.Start()` to attach the component.

## Verification

This is Unity Editor-side code with no headless compile path in this repo
(`unity/README.md`: Unity scripts compile only inside the Editor against
synced plugin DLLs, no `dotnet build`-able project exists for
`unity/Assets/**/*.cs`). Verification here means:

- **Manual, in-Editor**: open the vessel editor scene, place a few parts,
  click Save, confirm a `.craft` file appears under
  `%userprofile%\AppData\LocalLow\<company>\<product>\Craft\` (Windows
  `Application.persistentDataPath`) with the ship-name field's text as the
  filename, and that opening it in a text editor shows the header/part
  structure 018b's own unit tests already verify the writer produces
  correctly.
- **Manual, autosave**: leave the scene open with at least one part placed
  for 30+ seconds, confirm `autosave.craft` appears/updates without any
  click.
- **Regression**: existing vessel editor UI (`EditorToolStrip`, `ThrustHUD`,
  `SymmetryToolbar`, `EditorStagingUI`) still functions — this plan adds a
  sibling component, touching no shared state those components read.
- No automated test suite exists for Unity-side UI in this repo (`tests/`
  only covers `sim/`/`data/`); this plan does not add one, consistent with
  how the other `VesselEditor/` UI components already ship untested at that
  layer.

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---------|--------|-----------|
| I (the planning agent) cannot compile-check or run Unity Editor code from this session — implementation correctness rests on code review, not a build/test gate like 018b had | Medium | Careful manual review of the diff against `ThrustHUD`/`EditorToolStrip`'s existing, working patterns before accepting; ask the user to open the Editor and click through Verification's manual steps before merging |
| Fixed 30s autosave writes to disk unconditionally when non-empty, even with zero changes | Low | Acceptable at this scale (a few KB, infrequent); flagged as a known simplification, not a bug |
| No load-from-disk UI yet means a saved file can only be inspected as text, not reopened in the editor | Low | Expected — 018d (import) has no UI either; out of scope here by design |

## Future Enhancements (optional)

1. Dirty-tracking so autosave only writes on actual change.
2. A settings-driven autosave interval.
3. Toast/notification UI instead of `Debug.Log` for save feedback.
4. `018c-editor-launch.md`'s original scope: FreePlay hand-off, reusing this
   plan's save path and `EditorSaveUI`'s write method.
