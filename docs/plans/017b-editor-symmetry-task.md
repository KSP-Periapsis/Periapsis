# 017b-editor-symmetry-task.md — Implementation task

Read `docs/plans/017b-editor-symmetry.md` for full architectural context
before starting. This document is the implementation checklist; it assumes
the plan's reasoning and does not repeat it.

**Hard constraints (from repo CLAUDE.md, restated because violating them
invalidates the work):**

- `sim/` and `data/` have zero references to `UnityEngine`. Symmetry
  operators and draft group membership must compile and be tested without
  Unity (`dotnet test`).
- `unity/Assets/**/*.cs` compiles as **C# 9** — no `with` on structs, no
  file-scoped namespaces, no `global using`, no raw string literals.
- No trademarks in identifiers, UI strings, comments, or file names.
  Substitutes: `docs/06-terminology.md`. Data literals `Mirror` / `Radial`
  are quoted config values (`01` §12.6.1), not prose.
- Do not put new runtime scripts under a directory named `Editor`. Use
  `unity/Assets/Periapsis/Scripts/VesselEditor/`.
- Run `dotnet test Periapsis.sln` after touching `sim/`/`data/` before
  reporting any block done.
- Do not implement `.craft` read/write. Do not interpret `mir`.

## Read for context (do not duplicate, cite instead)

- `docs/plans/017b-editor-symmetry.md` — the plan.
- `docs/01-config-container-format.md` §12.6.1 — `sym` fully-connected
  set, `symMethod` last-used tool, legal group sizes 2/3/4/6/8.
- `docs/09-simulation-core.md` §1.1.1 — assembly +Y = stack/nose.
- `sim/Craft/EditorAssemblyDraft.cs` — mutable tree; subtree pick-up;
  `Attach` / `AttachAt` / `PlaceFree` / `DetachTaking` / `GetSubtree`.
- `sim/Craft/CraftAssembly.cs` — `AssemblyToBodyPose` /
  `BodyToAssemblyPose`. Symmetry math stays in assembly space.
- `unity/Assets/Periapsis/Scripts/VesselEditor/PlacementController.cs` —
  in-hand clone, `_inHandExtraClones` (subtree ghosts), commit/cancel,
  right-click drop vs right-drag orbit, WASD/QE rotate.
- `unity/Assets/Periapsis/Scripts/VesselEditor/PartCatalogueUI.cs` —
  code-built UI construction style for the toolbar.
- `unity/Assets/Periapsis/Scripts/PartRegistry.cs` — `LoadForSlot` /
  `ReleaseClone` only; no new instantiation path.
- `unity/Assets/Periapsis/Editor/SceneBuilder.cs` —
  `BuildVesselEditorScene`.

## Implementation blocks

### Block 1 — assembly-space operators (sim)

Files: new `sim/Craft/EditorSymmetry.cs`, new
`tests/Periapsis.Sim.Tests/EditorSymmetryTests.cs`.

- Mirror: N-fold even split around the snap parent's **cylinder axis**
  (detect from that part, not a hardcoded assembly axis). N in
  {2,3,4,6,8}. Other N errors.
- Radial: **2 only**. 180°, both copies toward the same side — not
  opposite points on the cylinder. Other Radial N errors.
- `ImagesAbout` takes the parent pose as pivot. No Unity.

### Block 2 — groups on the draft (sim)

Files: `sim/Craft/EditorAssemblyDraft.cs` (modify),
`tests/Periapsis.Sim.Tests/EditorAssemblyDraftTests.cs` (modify).

- Each entry may hold an optional group id. Last-used method (Off /
  Mirror / Radial) and last-used radial count live on the draft.
- API to form a group from ≥2 existing entry ids, list members, dissolve
  when membership drops below 2. Pick-up **deletes other group members
  and their subtrees**, then takes the clicked subtree (not the parent
  chain).
- Existing detach/restore must keep group ids on restored entries and
  dissolve cleanly when members disappear.
- Tests: four-member group; dissolve at one; pick-up of one grouped
  wing with a child deletes the sibling wing and keeps the clicked
  wing plus its child.

### Block 3 — placement copies (Unity)

Files: `unity/Assets/Periapsis/Scripts/VesselEditor/PlacementController.cs`
(modify).

Depends on 1 and 2.

- While placing, if the draft's tool is Mirror or Radial-N>1, extra
  clones via `PartRegistry.LoadForSlot` sit at the operator images of
  the current in-hand pose (assembly → body through the existing
  conversion, same as the primary ghost). A picked-up or duplicated
  branch is copied as a whole tree (root plus descendants), not only
  the root. Count 1 never adds copies.
- On commit: place primary as today; for each other image, map parent
  through the same operator, skip if no parent / occupied stack node /
  illegal pairing; `AttachAt` or `PlaceFree` the rest; if ≥2 landed,
  form a group.
- Count 1 never adds copies, including when the snap parent is already
  grouped. Mirror 2+ even-splits around that parent's cylinder
  (hull-mount). Radial 2 moves both toward the same side.
- Cancel/drop still releases extra clones. Right-drag vs still
  right-click behaviour from 017 is unchanged.
- C# 9 only.

### Block 4 — toolbar and X key (Unity)

Files: new
`unity/Assets/Periapsis/Scripts/VesselEditor/SymmetryToolbar.cs`,
`unity/Assets/Periapsis/Editor/SceneBuilder.cs` (modify).

- Code-built strip: Mirror (counts 1/2/3/4/6/8) / Radial (1/2 only).
  Writes the draft's last-used tool.
- X: on Mirror, 1 → 2 → 3 → 4 → 6 → 8 → 1; on Radial, 1 ↔ 2. R
  toggles Mirror ↔ Radial (clamp count to 2 if entering Radial above
  2). Do not bind WASD/QE/right-mouse.
- SceneBuilder adds the component to the vessel-editor scene next to
  the existing controller/catalogue objects.

## Acceptance criteria

- [ ] `dotnet test Periapsis.sln` passes, including new
      `EditorSymmetryTests` and extended `EditorAssemblyDraftTests`.
- [ ] Mirror N-fold about the parent cylinder (N in 2/3/4/6/8);
      Radial 2× only, same-side 180°, in assembly space.
- [ ] Groups are fully-connected in the draft (every member can see
      every other); size 1 dissolves.
- [ ] Pick-up of one grouped part deletes the other copies (and their
      subtrees) and lifts only the clicked subtree.
- [ ] Mirror-3 around a standing tank and Mirror-2 vs Radial-2
      (opposite sides vs both toward the same side) in the editor
      (manual).
- [ ] Attaching at 1× onto a grouped part places one child and does
      not join that group (manual).
- [ ] X cycles the tool; the next placement uses it (manual).
- [ ] 017 behaviour is unchanged at count 1 (manual).
- [ ] No `.craft` writer or `mir` decode.
- [ ] No C# 10+ in `unity/Assets/**/*.cs`.
- [ ] No trademarked terms in new identifiers, UI strings, or comments.
- [ ] No new runtime folder named `Editor`.

## Implementation notes

- Follow existing naming/spacing in `EditorAssemblyDraft.cs` and
  `PlacementController.cs`.
- `PartVesselRenderer` remains flight-only and untouched.
- `sym` / `symMethod` string literals belong in 018's writer; 017b may
  store an enum whose names match those two values when quoted as data.
- Stop before committing. Do not merge, do not push.
