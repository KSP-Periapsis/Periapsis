# Task 751: editor subassemblies

Read `docs/plans/751-subassemblies.md` for the design. Do slices in order; stop before commit after each. Do not start until the owner has
approved the plan and answered its open questions (fold the answers into the plan first).

## Read first
`docs/01-config-container-format.md` section 12.6.2.5, `sim/Craft/EditorAssemblyDraft*.cs`, `EditorAssemblyDraftCraftWriter.cs` and
`...Loader.cs`, `EditorCraftFiles.cs`, `EditorSymmetryCopies.cs`, `data/Craft/CraftThumbnails.cs`,
`godot/Scripts/Editor/EditorPlacementController*.cs`, `VesselEditor.cs`, `CataloguePanel`, `godot/Scripts/Ui/CraftPicker.cs`, plan 731
(thumbnail capture), plan 375 (action groups).

## Blocks
1. `sim/Craft/EditorSubassembly.cs`: extract (re-root a subtree, write via the existing writer), instantiate (fresh entry, persistent and
   symmetry group ids), stage merge, drop dangling links.
2. `data/Craft/SubassemblyLibrary.cs`: list, load, save, delete in a given folder; picture path via `CraftThumbnails`.
3. Draft method adding an instantiated branch under a parent node with the merge, and its undo entry.
4. Catalogue category, tiles, search, delete with confirm, refresh on save.
5. Controller: hold a subassembly (a branch, no restore state), ghost, attach, symmetry copies.
6. Save dialog from the part action and the tool rail; branch-only picture.
7. Tests and `-harness editor-subassembly`.

## Acceptance
- [ ] The install's 4 subassembly files load and rewrite with the same parts, `pos` and unrenumbered stages.
- [ ] Save, list, search, delete work in VAB and SPH; harness runs touch only temp saves.
- [ ] Attach (stack and surface) and attach in symmetry behave as one held part; undo removes the whole attached set.
- [ ] Staging, action groups, variants, resources survive attach; two instances share no ids.
- [ ] `dotnet test Periapsis.sln` shows both `Passed!` lines; `sim/` builds for net8.0 and netstandard2.1; `godot/` builds; no new warnings.

## Notes
Licence header on every new file; no game or body names (docs/06-terminology.md); no float `==`; no personal paths; UI through
UiKit/UiTheme; toggles go in the right-hand rail; harness runs use temp `-saves`, `--audio-driver Dummy`, low quality. Never commit; leave
changes uncommitted.
