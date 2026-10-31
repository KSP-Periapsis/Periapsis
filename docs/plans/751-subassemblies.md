# Plan 751: editor subassemblies

**Status:** implemented (owner approved 2026-10-31, all three slices). Branch `751-subassemblies`. See "Outcome" at the end.

## Goal

In either building the player can select a part, save it and everything attached below it as a named subassembly (name, description,
picture), find it again in a "Subassemblies" category of the parts list (search, delete), and drag it onto the craft like one part: it
attaches by its root part's nodes, keeps its internal staging, symmetry, action groups, variants and resources, and merges into the
craft's staging.

## What the install and the repo already say

- The install keeps subassemblies per game: `saves/<game>/Subassemblies/<name>.craft` (4 files in 3 games). They are ordinary `.craft`
  files (docs/01 section 12.6.2.5): same `PART` nodes, header `ship`, `description`, `type`, `size`, `vesselType = Debris`. The first
  `PART` is the subassembly's root. Parts keep the stage numbers they had in the source craft (not renumbered from 0; one file uses 3, 4, 5)
  and `pos` keeps the source craft's frame (not re-centred), so the loader must not assume stages start at 0 or that the root sits at the
  origin. The writer here must keep both (round-trip with the install's files).
- A "pick up a branch" path exists: `EditorAssemblyDraft.GetSubtree`, `DetachBranchBreakingSymmetry`, `RestoreEntries`; the editor's
  `EditorPlacementController.BeginHand(part, copy, restore, ...)`; the ghost drawing (`AppendBranch`, `SetGhost`/`SetGhostRigid`); and
  `EditorSymmetryCopies.Collect`. A held subassembly is a held picked-up branch whose entries come from a file instead of the draft. That
  is the core reuse.
- Writer/reader: `sim/Craft/EditorAssemblyDraftCraftWriter.Write` and `EditorAssemblyDraftCraftLoader.Load` (already round-trip staging,
  symmetry, action groups, variants, kept modules, resources). Paths helper: `sim/Craft/EditorCraftFiles`. Pictures: `data/Craft/CraftThumbnails`
  (`@thumbs` beside the craft) and `ThumbnailCapture` (plan 731: transparent PNG, `onlyLayer`).
- Parts list: `CataloguePanel` (built in `VesselEditor.cs`) with category buttons, `SearchField`, tile previews.

## Design

### Data and location (sim, data)
- New `data/Craft/SubassemblyLibrary`: list, load, save, delete `.craft` files in the active game's `Subassemblies` folder (the head passes
  the folder, as for craft). Name to file via `EditorCraftFiles.SanitiseFileName`; an existing name asks before overwrite. A listing entry
  has name, description, part count, file path, picture path, source building (header `type`).
- New `sim/Craft/EditorSubassembly` (pure):
  - **Extract**: from a draft and an entry id, take `GetSubtree` re-rooted so the selected part is entry 0 (only the selected
    side of a symmetry set, its symmetry links to the other sides dropped; owner decision 2) and write with the existing writer. `pos` and stage numbers are
    kept as they are (original behaviour).
  - **Instantiate**: load a file through the existing loader into a temporary draft and hand its entries out as a branch with fresh entry
    ids, persistent ids and symmetry group ids (two instances never share a group), poses in the root's frame.
- A subassembly with a missing part (plan 623 report) is listed greyed with the reason and cannot be attached. In a career, a part not yet
  unlocked refuses attach with the same message as a locked part (owner decision 6).

### Save UI (godot)
- A **Save as subassembly** action on the selected part (the part action row), also in the tool rail menu (AGENTS.md rail rule: no new
  standalone button). A modal window (UiKit title bar, `CloseOnEscape`): name, multi-line description, picture preview, Save/Cancel; the
  `IsUntitled` rule applies. The picture comes from `ThumbnailCapture` with `onlyLayer`, framing only the extracted branch (other parts hidden
  for the capture), saved in `@thumbs`.

### Parts list category
- A "Subassemblies" category in `CataloguePanel` (glyph through `CategoryGlyphs`, a kit-styled fallback icon if the install has none). Tiles
  show the picture, name, part count and a cost/mass line summed from the part catalogue. Search filters name and description. A delete
  button per tile with a confirm (deletes the file and picture only). The list refreshes after a save, in either building.

### Attach
- Dragging a tile calls the controller's hold route with the instantiated branch (`BeginHand` with the branch as its entries). The held
  attach nodes are the root part's (stack and surface): `EditorPlacement`, `EditorSurfaceAttach` and `StackGhostPose` already take the held
  part's nodes, and the ghost draws the whole branch. Cancel discards it (nothing was taken from the draft, so no restore state). With an
  empty draft the subassembly becomes the craft, like a root part. Undo removes the whole attached set in one step.

### Staging and action groups on attach
- Follow the original: parts keep their stage numbers and merge into the craft's same-numbered stages (stages beyond the craft's last are
  added), no renumbering (owner decision 1).
- Action groups: entries carry their `ActionAssignments` (plan 375 already copies them with a part); the same group number merges into the
  craft's group. Fuel-line and strut targets pointing outside the subassembly are dropped (`RemoveDanglingLinks`).
- Resources, variants, kept modules, launch settings and mirror axes ride in the entries unchanged.

### Symmetry
- The held subassembly is one unit; `EditorSymmetryCopies.Collect` builds N copies of the whole branch from the held pose, each a fresh
  instantiation (new ids). Symmetry sets inside the subassembly stay their own sets in each copy.

### Slices
1. **Format and library (sim, data):** `EditorSubassembly`, `SubassemblyLibrary`, round-trip with the install's 4 files, unit tests. No UI.
2. **Category and attach:** category, tiles, search, hold/attach/ghost, staging and action-group merge, symmetry, harness check.
3. **Save UI:** context action, dialog, branch-only picture, delete confirm, harness check.

## File Changes Summary

| File | Change | Rationale |
|------|--------|-----------|
| `data/Craft/SubassemblyLibrary.cs` | New | list/load/save/delete per game |
| `sim/Craft/EditorSubassembly.cs` | New | extract, instantiate (id remap), stage merge |
| `sim/Craft/EditorAssemblyDraft*.cs` | Modify | add an instantiated branch under a node with the stage merge |
| `godot/Scripts/Ui/CataloguePanel*` | Modify | category, tiles, search, delete |
| `godot/Scripts/Editor/EditorPlacementController*.cs` | Modify | hold a subassembly |
| `godot/Scripts/Editor/VesselEditor*.cs`, `Ui/SubassemblyDialog.cs` | Modify/New | save action, dialog, picture |
| `godot/Scripts/Editor/EditorCheck.Subassembly.cs` | New | harness scenario |
| `tests/Periapsis.Sim.Tests/Subassembly751Tests.cs` (+ Data tests) | New | tests |
| `docs/01-config-container-format.md`, `docs/00-project-plan.md` | Modify | writer rule, tick plan |

## Verification

- Unit: each of the 4 install files loads and rewrites with the same parts, `pos`, unrenumbered stages; a branch extracted from a staged,
  symmetric, action-grouped, variant craft and re-instantiated equals the original (stages, groups, variants, resources); two instances share
  no id; attach merges stages as specified; dangling links dropped; symmetry of 3 gives 3 distinct branches.
- Harness (`-harness editor-subassembly`, VAB and SPH, temp saves): save an upper stage, clear, find it in the category, search, delete,
  drag onto a stack node and onto the surface in symmetry; check node occupancy, staging rows, part count, picture file.
- Regression: `-harness editor`, load-craft list, existing pick-up and symmetry checks; `dotnet test` prints both `Passed!` lines; godot builds.

## Risks

| Concern | Impact | Mitigation |
|---------|--------|-----------|
| Stage merge surprises the player | Medium | follow the original (owner decision 1) |
| An id or group remap misses a reference (links, symmetry, action targets) | High | a test per reference kind |
| Branch-only picture framing | Low | hide other parts for the capture; harness check |
| Large ghost cost | Low | same path as a picked-up branch (plan 476) |

## Owner decisions (2026-10-31)

1. Stage merge: merge into the craft's same-numbered stages (original). Owner: a subassembly is not only
   put on the bottom of a craft; it can go anywhere in the stack, so merging into the same-numbered stages is the only
   correct way. No renumbering.
2. Symmetry: saving one side of a symmetry set saves **only that side's branch** (owner choice, differs from the default).
   The player can attach it in symmetry later with the editor's normal symmetry setting.
3. Location: own `Subassemblies` folder beside `Ships`, per game, as the original. Confirmed.
4. One list for both buildings, to start with.
5. Same-name save asks before overwriting, as for craft. Yes.
6. Career: a subassembly with locked parts is blocked from attaching (same message as a locked part), for now.

Approved for implementation by the owner, 2026-10-31 ("Go").

## Outcome

Done as planned, with these differences from the text above:

- `SubassemblyLibrary` is in `sim/Craft` (not `data/Craft`): it writes and reads through `EditorCraftFiles` and the draft loader, which are `sim/`. The game's folder is `GameFolder.SubassembliesPath(slug)`, passed to the editor as `VesselEditor.SubassembliesDirectory`.
- There is no "tool rail" in the editor (the rail of AGENTS.md is the map's). The second entry point is the tool strip's **Subassembly** button, which saves the part the Move or Rotate tool selected; the first is a **Save as subassembly** row in every placed part's window (`PartWindowModel.EditorActionSaveSubassembly`). A save with no part chosen says what to do.
- The save window is a modal like `ConfirmDialog` and `CraftPicker` (dim, centred panel), not a draggable `DraggablePanel` window: the title bar and `CloseOnEscape` are those windows' parts; Escape cancels here too.
- A branch keeps the **draft-frame** poses it was saved in in either building (`EditorSubassembly.FromDraft`). The first version carried them through the world frame between buildings; a stage saved in the assembly building then stood upright in the hangar, across its stack axis, and no node of the craft mated with it (harness: `candidate=none`). Both buildings build a stack along the draft's +Y, so the same rigid assembly attaches in either by its root part's nodes.
- Stage merge closes the empty slots that a subassembly's own numbers open above the craft's top (a craft with 2 stages and a subassembly of stage 3 gives stage 2, not an empty 2); the craft's own empty rows are never removed (`EditorAssemblyDraft.RemoveEmptyStagesFrom`).
- The picture of a subassembly is taken by the same `ThumbnailCapture` path as a craft picture (`VesselEditor.RequestPicture`), at `Subassemblies/@thumbs/<name>.png`; `EditorScene.MarkCraftLayer(only)` puts the picture layer on the branch's parts alone (and takes it off every other part).
- Added: `EditorCommitResult.EntryMaps` (the branch's id to the new id, per landed copy) so a commit can carry what a plain re-attach drops (`EditorSubassembly.ApplyCarried`: stages, the flip of a Radial twin, kept modules, a symmetry set's method). Pick-and-place of an ordinary branch does not call it (it still loses its stages as before; not changed here).
- A description's line breaks are written as the original's `¨` (a header value is one line).
- A subassembly with a part the catalogue lacks is listed greyed with the notice and refused on a click. A career game with a locked part greys the tile with the locked part's own message (`PartAvailability.LockOf`); this path is covered by a unit test of the rule, not by the harness (the scenario runs in a sandbox game).

Evidence: `EditorSubassemblyTests` (13), `EditorSubassemblyInstallTests` (the install's 4 files: 3 load and rewrite with the same parts, places and highest stage; `Hard-/Subassemblies/Rover.craft` names a mod part this install lacks and is refused with the notice), `-harness editor-subassembly` (save one side of a set: 2 parts; the whole upper stack: 10 parts; overwrite asked; placeholder refused; category list, search by name and description, pictures; attach by the stack node with stages merged and sets kept; one undo; cancel; Mirror x3 on the hull: 3 distinct branches; the other building lists the same files; delete asks first), `docs/01` row W12.
