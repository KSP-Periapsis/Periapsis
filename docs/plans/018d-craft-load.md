# 018d-craft-load.md — Open a saved ship and keep building

Part of the family `018-editor-staging.md` split into — see that file's Family
table. Depends on 018b (`sim/Craft/EditorAssemblyDraftCraftWriter.cs`), whose
field-mapping this plan mirrors in reverse, and 018c (`EditorSaveUI.cs`,
`EditorLaunchUI.cs`), whose sibling-component wiring pattern this plan follows.

## Goal

Let the user reopen a `.craft` file this project's own Save button wrote
(`Application.persistentDataPath/Craft/*.craft`) into the vessel editor, as a
fully editable `EditorAssemblyDraft` — attach more parts, restage,
resymmetrize, save again. This is what makes the craft round trip real rather
than write-only: today `EditorSaveUI`/`EditorLaunchUI` only ever write; there
is no code path that turns a `.craft` file back into a `Draft`.

**Scope, decided 2026-08-28** (supersedes the open questions in this file's
prior sketch revision):
- Load only files this project wrote via 018c, from the fixed
  `Application.persistentDataPath/Craft/` folder. No support for opening
  arbitrary stock `Ships/**/*.craft` files from the reference install.
- The load UI lists `*.craft` files found in that fixed folder (no native
  file-browse dialog).
- If any `PART`'s part name isn't in the current `PartCatalogue`, the load
  fails outright with a message naming the missing part(s). No
  placeholder-part rendering.

## Problem

`CraftAssembly.Build` (`sim/Craft/CraftAssembly.cs:50-88`) is the only
existing code that turns a parsed `CraftDocument` into anything: a flat list
of baked `CraftAssemblyPart` poses (instance id, part name, pose, mass) plus
`UnresolvedLinks` warnings. It does not read `attN`/`srfN`/`attm`, does not
read `sym`/`symMethod`, and does not read `istg` — there is nothing in this
codebase today that reconstructs the node-relationship tree, symmetry groups,
or stage assignments an `EditorAssemblyDraft` needs
(`sim/Craft/EditorAssemblyDraft.cs:13-23`: `ParentEntryId`, `ParentNodeKey`,
`ChildNodeKey`, `SymmetryGroupId`, `Stage`). Loading a saved craft back into
the editor is therefore new importer code, not a call to existing code.

A second, subtler gap: `EditorAssemblyDraftCraftWriter.BuildPartPairs`
(`sim/Craft/EditorAssemblyDraftCraftWriter.cs:162-175`) writes `attN`/`srfN`
as `<parentNodeKey-or-"srfAttach">,<parentPartValue>` — it never writes which
of the *child's own* nodes was used to mate (`EditorAssemblyDraftEntry.ChildNodeKey`
is written nowhere in the file). A `.craft` file this project wrote therefore
does not, on its own, name the child-side node — the importer must infer it
geometrically (see Solution) rather than parse it, and that inference is not
always exact once 017c's offset/rotate tool has nudged a part's pose away from
its as-attached geometry.

## Solution

### New importer type

Add `EditorAssemblyDraftCraftLoader` (`sim/Craft/`, mirroring
`EditorAssemblyDraftCraftWriter`'s naming and being its inverse), with a
single entry point taking a parsed `CraftDocument` and a `PartCatalogue` and
producing a populated `EditorAssemblyDraft` (or a typed failure — see Error
handling below; no exceptions for the expected "unknown part" case, since the
caller needs the full list of missing part names to show the user, not just
the first one thrown).

Reconstruction order, per part in file order:

1. **Catalogue check first, for every part, before building anything.**
   Collect every `PART`'s part name (`CraftDocument.GetPartName`, already
   available) that has no matching entry in the `PartCatalogue`. If that set
   is non-empty, stop and report all of them — do not partially populate a
   draft.
2. **Root.** First `PART` in the file becomes the draft root
   (`EditorAssemblyDraft.PlaceRoot`), per `01` §12.6.2.10 item 1 — the
   corpus-wide proxy (209/220), and the only signal available; no attempt to
   do better. Its `pos`/`rot` are read the same way
   `CraftAssembly.ReadPose` does (raw, no handedness flip, matching the
   writer's own note that assembly frame is the Unity hangar frame).
3. **Every other part**, in file order: determine its parent via `attm`
   (`01` §12.6.2.4) picking between `attN` and `srfN` when a part carries
   both (do not prefer one blindly — ~2% of parts in the wider corpus need
   the tiebreak, and this project's own writer only ever emits one of the
   two, so for own-written files `attm` is redundant but must still be
   honoured for forward compatibility with any future stock-file support).
   `srfN`'s value is always `srfAttach,<parentPartValue>` (surface mount,
   `ParentNodeKey = "node_attach"`); `attN`'s value is
   `<parentNodeKey>,<parentPartValue>`. Resolve `<parentPartValue>` to an
   already-imported entry id via a part-value → entry-id map built as parts
   are imported (file order guarantees the parent already exists, since
   `link`/`attN` always reference earlier or sibling `PART`s in this format).
4. **Child-node inference.** Since the file never states the child's own
   node key, resolve it by comparing the child's already-known absolute pose
   (from its own `pos`/`rot`) against every attach node
   (`AttachmentNode.ParseAll`) on the child's `PartDefinition`, transformed
   into assembly space by that pose, and picking whichever candidate node's
   transformed position is closest to the parent node's own transformed
   mate point (the same position `EditorAssemblyDraft.ComputeChildPose`
   would target). This is exact when the part was attached and never
   nudged; once 017c's offset/rotate tool has moved a part within its
   `OffsetLimitMetres` cap, it becomes a nearest-match heuristic — call this
   out explicitly in code comments and in the task doc's acceptance
   criteria (a round-trip test on an offset part is the one to watch).
   Attach via `EditorAssemblyDraft.AttachAt` (not `Attach` — the pose is
   already known from the file; `AttachAt` only reads `.Key` off the
   `AttachmentNode` arguments it's given, so the parent/child node values
   passed in only need correct keys, not correct geometry).
5. **Symmetry.** Build the fully-connected reference sets `sym` describes
   (`01` §12.6.1: each grouped part lists every *other* member, not a leader
   pointer) across the whole file first, then call
   `EditorAssemblyDraft.FormGroup` once per group after all parts are
   placed (`FormGroup` needs ≥2 already-existing entry ids). Use each
   group's `symMethod` (any consistent member's value — the writer always
   keeps a group internally consistent).
6. **Stage.** `istg = -1` → leave `Stage` null (already the default); a
   non-negative `istg` needs a stage slot to assign into —
   `EditorAssemblyDraft.AddStage()` as many times as the highest `istg`
   seen requires, then `AssignStage(entryId, istg)` per part. Do not read
   or reconstruct `dstg`/`sidx`/`sqor`/`sepI`/`resPri` at all (`01`
   §12.6.2.9: derive-on-write fields, already recomputed by
   `EditorAssemblyDraftCraftWriter` on next save).
7. Free-placed parts (no `link` reaching them, not the root) are out of
   scope for a first cut: this project's own writer always emits every
   drafted part connected under the root or as an explicit link target, so
   an own-written file should never produce one. If the importer
   encounters a `PART` it cannot resolve a parent for and it isn't the
   root, treat that the same as an unresolved link — fail the load with a
   clear message (same posture as the missing-part case), rather than
   silently calling `PlaceFree`.

### Error handling

Model failure as a result type the caller (UI) can render directly — a
`LoadResult`-shaped success/failure (populated draft, or an ordered list of
problems: missing part names, unresolved parent links) rather than throwing.
The UI layer decides how to present it: an error text on the load panel is
enough, no dialog framework needed elsewhere in the project.

### UI: a Load button next to Save/Launch

New `EditorLoadUI` component (`unity/Assets/Periapsis/Scripts/VesselEditor/`),
attached the same way `EditorSaveUI`/`EditorLaunchUI` are — added by
`VesselEditorController.Start()` alongside its siblings
(`unity/Assets/Periapsis/Scripts/VesselEditor/VesselEditorController.cs:132-137`).
Same catalogue-acquisition pattern (`PartRegistry.Instance` →
`GameDataPath` → `PartCatalogue.FromDirectory`) as `EditorSaveUI.Start`.

UI shape: a "Load" button opens a small panel listing `*.craft` files found
in `Application.persistentDataPath/Craft/` (`Directory.GetFiles(craftDir,
"*.craft")`, same folder `EditorSaveUI`/`EditorLaunchUI` already write to —
this will include `launch.craft` and any `autosave.craft`, which is fine,
they're just craft files); clicking a filename in the list triggers the
load. Build this list UI manually in the same style as `EditorSaveUI.BuildUI`
(`Canvas`/`Image`/`HorizontalLayoutGroup`/`AddButton` helpers) — one button
per file, not a reuse of `PathPickerUI` (that component is a native
folder-browse dialog for the reference-install path, a different job; see
this plan's investigation notes for why it doesn't fit).

On a successful load, replace the current draft: follow
`VesselEditorController.ClearDraft()`'s existing precedent (discard any
in-hand placement ghost, clear gizmo selection) but populate the now-empty
draft from the loader's result instead of leaving it empty, then call
`RebuildPreview()`. On failure, leave the current draft untouched and show
the reported problem list.

## File Changes Summary

| File | Change | Rationale |
|------|--------|-----------|
| `sim/Craft/EditorAssemblyDraftCraftLoader.cs` | New | `CraftDocument` + `PartCatalogue` → `EditorAssemblyDraft` importer; the inverse of `EditorAssemblyDraftCraftWriter` |
| `unity/Assets/Periapsis/Scripts/VesselEditor/EditorLoadUI.cs` | New | Load button + file-list panel, wired the same way `EditorSaveUI`/`EditorLaunchUI` are |
| `unity/Assets/Periapsis/Scripts/VesselEditor/VesselEditorController.cs` | Modify | Auto-attach `EditorLoadUI` in `Start()`, alongside the other sibling UI components |
| `tests/Periapsis.Sim.Tests/EditorAssemblyDraftCraftLoaderTests.cs` | New | Round-trip tests: write via `EditorAssemblyDraftCraftWriter`, load via the new loader, assert the reconstructed draft matches (entries, parent/child links, symmetry groups, stages) |

## Implementation Order

1. `EditorAssemblyDraftCraftLoader`: catalogue-check + root + parent/node
   resolution (steps 1–4 above) — the geometric child-node inference is the
   trickiest single piece, get it right against `EditorAssemblyDraftCraftWriter`'s
   own known-good output before anything else.
2. Symmetry group reconstruction (step 5).
3. Stage reconstruction (step 6).
4. Round-trip unit tests (`EditorAssemblyDraftCraftLoaderTests`): build a
   draft in memory, write it, load it back, assert equivalence — covering a
   plain stack, a surface-mounted part, a symmetry group, a staged part, and
   an offset-nudged part (the child-node-inference heuristic case).
5. `EditorLoadUI` + `VesselEditorController` wiring.
6. Manual verification in the Unity editor: Save → Load → confirm the
   staging UI, symmetry toolbar, and attach tool all still work correctly on
   the reloaded draft.

## Verification

- **Functional tests** — Load a file saved by 018c's Save button; confirm
  every part reappears with correct parent, correct symmetry grouping, and
  correct stage. Attach a new part onto the reloaded assembly; confirm the
  attach-node-occupancy check correctly refuses re-use of an already-mated
  node (the `ChildNodeKey`-inference case).
- **Regression tests** — Save → Launch still works unchanged; Save → Save
  again (no load in between) still works unchanged.
- **Unit tests** — `EditorAssemblyDraftCraftLoaderTests` round-tripping
  `EditorAssemblyDraftCraftWriter` output per the cases in Implementation
  Order step 4.

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---------|--------|-----------|
| Child-node inference is a nearest-match heuristic once a part's pose has been offset/rotated (017c) | Medium | Document the limitation in code and tests; add a round-trip test on an offset part specifically to measure how often it actually mis-picks in practice |
| Loading fails hard on any unrecognised part | Low | Deliberate scope decision (2026-08-28); revisit only if a later plan adds modded-part or stock-file support |
| `EditorLoadUI` file list will include `launch.craft`/autosave files, not just user-named saves | Low | Acceptable — they're still valid craft files; no filtering needed for a first cut |

## Out of scope here

Opening stock `Ships/**/*.craft` files from the reference install. A
file-browse dialog beyond listing the fixed known folder. Concurrent-access
concerns (single-player, single-process — none exist). Merging or diffing
two drafts. Preserving undo history across a load (loading replaces the
draft, same as `ClearDraft()` already does for a manual clear).
