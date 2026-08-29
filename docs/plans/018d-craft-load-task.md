# 018d-craft-load-task.md — Implementation task

Read `docs/plans/018d-craft-load.md` for full architectural context before
starting. This doc is the hand-off checklist; it assumes the plan's reasoning
as background.

## Context reading (do this first)

- `sim/Craft/EditorAssemblyDraftCraftWriter.cs` — the writer this loader
  inverts. Read `Write` and `BuildPartPairs` in full; the field mapping there
  (`attN`/`srfN`/`attm`, `symMethod`/`sym`, `istg`) is exactly what the loader
  must parse back.
- `sim/Craft/EditorAssemblyDraft.cs` — the mutation API to build against:
  `PlaceRoot`, `AttachAt`, `FormGroup`, `AddStage`, `AssignStage`,
  `IsNodeOccupied`. Read the doc comments on `AttachAt` and `ComputeChildPose`
  — they explain the assembly-space frame convention and why `AttachAt` (not
  `Attach`) is the right call here.
- `sim/Craft/CraftAssembly.cs` — read `Build` and `ReadPose` for the existing
  pos/rot-reading convention (raw, no handedness flip) and `ComputeCom`.
- `data/Craft/CraftDocument.cs` and `data/Craft/CraftPart.cs` — the parser
  types. `CraftPart.GetValues`/`GetFirst`/`AttachmentNodes`/`Links`,
  `CraftDocument.GetPartName`. `srfN` has no typed accessor yet — read it via
  `GetValues("srfN")`.
- `data/Parts/AttachmentNode.cs` — `TryParse`, `IsSurfaceKey`, `IsStackKey`,
  `ParseAll(PartDefinition)`.
- `docs/01-config-container-format.md` §12.6.1 (symmetry), §12.6.2.4 (`attm`
  tiebreak), §12.6.2.5 (`istg`), §12.6.2.9 (derived-on-write field table),
  §12.6.2.10 item 1 (root-selection proxy).
- `unity/Assets/Periapsis/Scripts/VesselEditor/EditorSaveUI.cs` and
  `EditorLaunchUI.cs` — the sibling-UI pattern to follow for `EditorLoadUI`
  (manual `Canvas`/`Image`/`HorizontalLayoutGroup`/button construction,
  catalogue acquisition in `Start()`).
- `unity/Assets/Periapsis/Scripts/VesselEditor/VesselEditorController.cs` —
  `Start()` (where sibling components are auto-attached) and `ClearDraft()`
  (the existing "replace the draft" precedent to follow for a successful
  load).
- `tests/Periapsis.Sim.Tests/EditorAssemblyDraftCraftWriterTests.cs` — the
  test-fixture pattern (`PartCatalogue.FromText`, a local `Node(...)` helper
  wrapping `AttachmentNode.TryParse`) to follow for the new loader tests.

## Implementation blocks

### Block 1 — `EditorAssemblyDraftCraftLoader` (new file, `sim/Craft/`)

Responsibility: `CraftDocument` + `PartCatalogue` → `EditorAssemblyDraft`, or a
typed failure.

- Define a result type (e.g. a record) distinguishing success (the populated
  `EditorAssemblyDraft`) from failure (an ordered list of human-readable
  problem strings — missing part names, unresolved parent links). No
  exceptions for these two expected failure modes.
- First pass over every `PART`: resolve each part name via
  `CraftDocument.GetPartName` and look it up in the `PartCatalogue`. If any
  part name isn't found, short-circuit to the failure result naming every
  missing part (not just the first).
- Second pass: place the root (first `PART` in file order) via `PlaceRoot`,
  reading `pos`/`rot` the same way `CraftAssembly.ReadPose` does (fall back to
  origin/identity if absent, matching that method's own behaviour — reuse or
  mirror it, don't diverge).
- Third pass, remaining parts in file order: for each, read `attN`/`srfN`/`attm`
  to determine the parent entry id and `ParentNodeKey` (`srfN` present and
  `attm == 1` → surface, `ParentNodeKey = "node_attach"`; `attN` present and
  `attm == 0` → node, `ParentNodeKey` = attN's first token; if only one of the
  two fields is present, use it regardless of `attm`). Resolve the parent
  part-value token to an already-imported entry id via a part-value→entry-id
  map you build incrementally as parts are placed (file order guarantees the
  parent was already visited — if it wasn't, that's an unresolved-link failure,
  reported the same way as a missing part).
- Child-node inference: for the child part's `PartDefinition`, get all its
  attach nodes via `AttachmentNode.ParseAll`. Compute the parent node's mate
  point in assembly space (parent's `AssemblyPose.TransformPoint` on the
  parent node's local position — same computation `ComputeChildPose` does for
  the parent side). For each candidate child node, compute its transformed
  position under the child's own already-known `AssemblyPose` and pick the
  candidate with the smallest distance to the parent's mate point. Call
  `AttachAt(parentEntryId, parentNode, childPartName, childNode,
  childAssemblyPose, childMass)` with the child's pose read directly from the
  file (not recomputed) and the inferred `childNode`.
- After all parts are placed, reconstruct symmetry: for each `PART`, read
  `sym` (all values) into the file's fully-connected reference sets — union
  each part with everything its own `sym` lines name (a union-find or
  equivalent grouping is fine) — then call `FormGroup` once per resulting
  group of ≥2 entries, passing that group's `symMethod` (parse via
  `Enum.TryParse<EditorSymmetryMethod>` on any one member's `symMethod`
  value).
- Reconstruct stages: track the highest `istg` seen across all parts; call
  `AddStage()` that many times (0 if none non-negative), then
  `AssignStage(entryId, istg)` for every part with `istg >= 0`. Skip
  `dstg`/`sidx`/`sqor`/`sepI`/`resPri`/`mir` entirely — do not read them.
- Do not implement `PlaceFree` handling — if a non-root part can't be
  resolved to a parent, that's a load failure (see plan, Implementation Order
  step 7).

### Block 2 — `EditorAssemblyDraftCraftLoaderTests` (new file,
`tests/Periapsis.Sim.Tests/`)

Round-trip tests, following `EditorAssemblyDraftCraftWriterTests.cs`'s
fixture style (`PartCatalogue.FromText`, local `Node(...)` helper):

- Build a small draft in memory (`EditorAssemblyDraft` + `PlaceRoot`/`AttachAt`
  calls), write it via `EditorAssemblyDraftCraftWriter.Write`, then load the
  resulting `CraftDocument` back via the new loader. Assert the reconstructed
  draft's entries match the original: same part names, same parent/child
  relationships (`ParentEntryId`/`ParentNodeKey`), same `SymmetryGroupId`
  grouping, same `Stage` values.
- Cover: a plain two-part stack; a surface-mounted part; a symmetry group of
  ≥3; a staged part; and a part whose pose was nudged away from its exact
  attach geometry (simulate an offset — assert the loader still picks a
  reasonable child node, and note in the test's own comment that this is the
  heuristic case called out in the plan's Risk section, not a guaranteed
  exact match).
- Add at least one failure-path test: a `CraftDocument` referencing a part
  name absent from the test catalogue → assert the loader returns a failure
  result naming that part, not an exception.

### Block 3 — `EditorLoadUI` (new file,
`unity/Assets/Periapsis/Scripts/VesselEditor/`)

Follow `EditorSaveUI.cs`'s structure exactly (same catalogue acquisition in
`Start()`, same manual UI-construction helpers):

- A "Load" button that toggles open a small panel listing every `*.craft`
  file in `Application.persistentDataPath/Craft/`
  (`Directory.GetFiles(craftDir, "*.craft")` — create the directory first if
  absent, matching `EditorSaveUI.SaveDraft`'s `Directory.CreateDirectory`
  call). One row/button per file (by filename).
- Clicking a file: parse it (`CraftDocument.Parse` from the file's config
  text — reuse whatever `ConfigFile`/`ConfigReader` entry point
  `CraftDocument.Parse(ConfigFile)` expects; check how existing code reads a
  `.craft` file from disk for the exact call, e.g. in `data/Craft/` tests or
  loaders elsewhere in the repo), run it through
  `EditorAssemblyDraftCraftLoader`, and on success replace
  `_controller.Draft`'s contents.
- On success: since `EditorAssemblyDraft` has no bulk "replace all entries"
  method, follow `VesselEditorController.ClearDraft()`'s existing pattern for
  discarding current state (clear gizmo selection, discard any in-hand
  placement ghost) and then populate the existing `Draft` instance from the
  loader's result — check whether `EditorAssemblyDraft` needs a new
  `Clear()`-and-repopulate path or whether the controller should construct a
  fresh `EditorAssemblyDraft` and swap `_controller`'s reference (check
  `VesselEditorController.Draft`'s access modifier — if it's a get-only
  property backed by a private field, you may need to widen it or add an
  internal setter for this swap). Call `_controller.RebuildPreview()`
  afterward either way.
- On failure: show the returned problem list as UI text on the load panel
  (plain `TextMeshProUGUI`, no dialog framework) rather than throwing or
  logging only to console.

### Block 4 — `VesselEditorController.cs` wiring

In `Start()`, alongside the existing sibling auto-attach calls
(`EditorStagingUI`/`EditorSaveUI`/`EditorLaunchUI`), add:
```
if (GetComponent<EditorLoadUI>() == null)
    gameObject.AddComponent<EditorLoadUI>();
```
(Written here as the one-line pattern to match, per the plan's own
anti-code-blocks rule this is describing an existing repeated idiom, not new
logic.) If Block 3 required widening `Draft`'s accessibility for the
replace-draft path, make that change here too, alongside this wiring.

## Acceptance criteria

- [ ] `EditorAssemblyDraftCraftLoader` compiles under the project's target
      framework for `sim/` and has no dependency on Unity types.
- [ ] Loading a file with an unrecognised part name returns a failure
      naming every missing part; does not mutate any draft.
- [ ] Loading a file with an unresolved parent link (a non-root `PART` whose
      `attN`/`srfN` target can't be resolved) fails the same way, not with an
      unhandled exception.
- [ ] Round-trip tests (Block 2) pass for: plain stack, surface mount,
      symmetry group, staged part, offset-nudged part.
- [ ] `EditorLoadUI` lists every `*.craft` file in
      `Application.persistentDataPath/Craft/` and successfully reloads one
      written by `EditorSaveUI`/`EditorLaunchUI` into an editable draft.
- [ ] After a successful load, attaching a new part onto a node that the
      loaded file's own child-parent link already occupies is correctly
      refused by `IsNodeOccupied`.
- [ ] Save → Launch and Save → Save-again still work unchanged (no
      regression from the `VesselEditorController` wiring change).
- [ ] `dotnet test` passes for `Periapsis.Sim.Tests` and
      `Periapsis.Data.Tests`.
- [ ] After this change, run `unity/sync-plugins.ps1` before considering the
      task done — `sim/` changed.

## Implementation notes

- No code in `format-docs/` is relevant here and none should be touched —
  this task only reads the already-synced spec copy under
  `Periapsis/docs/01-config-container-format.md`.
- Unity-side code (`EditorLoadUI.cs`, the `VesselEditorController.cs` edit)
  must compile as C# 9 (file-scoped namespaces already used in this repo are
  fine; no `with` on structs beyond what's already used, no raw strings, no
  `global using`).
- Stop before committing. Do not merge or push.
