# 018-editor-staging-task.md — Implementation task

**Status: DONE — committed on branch `editor-staging`.** Read
`docs/plans/018-editor-staging.md` for full architectural context, including
its "What grew past the original task doc" section — the design below is what
this task started from, not what shipped. See "What this task doc didn't
anticipate" at the bottom for the delta, added after the fact rather than
rewriting the original blocks out of the historical record.

Read `docs/plans/018-editor-staging.md` for full architectural context before
starting. This task covers Blocks 1–2 of that plan (data model, then UI). Follow
existing conventions strictly. Stop before committing.

## Context to read first

- `sim/Craft/EditorAssemblyDraft.cs` — the class this task extends. Read the
  whole file; it's dense and every existing method's doc comment explains a
  constraint you must not violate (symmetry-group handling, detach/re-attach
  semantics, `DissolveSmallGroups`, etc.).
- `sim/Resources/Staging.cs` — the flight-side staging model this plan's data
  must stay vocabulary-compatible with (lower index = later activation,
  contiguous, `-1` = unassigned). Do not modify this file.
- `docs/01-config-container-format.md` §12.6.2.5 and §12.6.2.7 — `istg` and
  `sidx`/`sqor` corpus findings. This task does not write `.craft`, but the
  in-memory model should already speak `istg`'s vocabulary (nullable int,
  `null`/unassigned instead of `-1` in memory is fine — 018b's writer maps it).
- `unity/Assets/Periapsis/Scripts/VesselEditor/EditorToolStrip.cs` — the UI
  convention to follow for Block 2: procedurally-built UGUI (`Canvas` +
  `Image` + layout group + TMP text), no prefabs, `Start`/`Update` refresh
  pattern reading live state off the controller/draft each frame.
- `unity/Assets/Periapsis/Scripts/VesselEditor/VesselEditorController.cs`
  `Awake()` — where sibling components (`EditorOffsetGizmo`, `EditorToolStrip`)
  are added; follow the same `GetComponent`-or-`AddComponent` idiom.
- `tests/Periapsis.Sim.Tests/` — existing test file naming/structure for
  `EditorAssemblyDraft`-adjacent behaviour (check for an existing
  `EditorAssemblyDraftTests.cs` or similar; extend it rather than creating a
  second test file for the same class if one already exists).

## Block 1 — Stage data model (`sim/Craft/EditorAssemblyDraft.cs`)

Responsibility: add a stage field to `EditorAssemblyDraftEntry` and the
operations to assign, enumerate, add, and remove stages on `EditorAssemblyDraft`.

- Add `Stage` (nullable int) to the `EditorAssemblyDraftEntry` record struct.
  `null` = unassigned. Update every existing call site that constructs an entry
  (`PlaceRoot`, `InsertRoot`, `AttachAt`, `PlaceFree`) to default it to `null` —
  do not change their public signatures; add the field with a default.
- Add a method to assign an entry to a stage index. When the entry is part of a
  symmetry group (`SymmetryGroupId` non-null), assign every member of the group
  to the same stage — reuse `GetGroupMembers`, the same pattern
  `TryApplyLocalDelta` already uses to fan a change across a group.
- Add a method to clear an entry's stage assignment back to unassigned (and,
  again, its whole symmetry group).
- Add a read-only way to enumerate the current stage list: the set of distinct
  non-null stage indices present, in descending order, each with its member
  entries. Do not store this as separate state — derive it from `_entries` on
  each call, the same way `GetGroupMembers` derives from `SymmetryGroupId`
  rather than maintaining a parallel index.
- Add "add a stage above the current top" and "remove stage N" operations.
  Removing stage N: every entry at a stage above N drops by one; every entry at
  exactly stage N becomes unassigned if N was the lowest occupied stage,
  otherwise also drops to N (merging into what's now the stage below). Write
  this as a single renumbering pass over `_entries`, not a loop of individual
  reassignments, to keep it O(n) and easy to unit-test as one transformation.
- `Clear()` must reset stage bookkeeping too (there's no separate state to
  reset if you followed the "derive, don't store" rule above — verify by
  inspection, don't add a no-op reset).
- `DetachTaking`/`DetachTakingIds`/`RestoreEntries` already carry the whole
  `EditorAssemblyDraftEntry` record, so `Stage` survives those for free as long
  as it's a field on the record — confirm with a test, don't add new plumbing.

## Block 2 — Staging UI (`unity/Assets/Periapsis/Scripts/VesselEditor/EditorStagingUI.cs`)

Responsibility: a procedurally-built panel showing the stage list from Block 1
and letting the user assign/reassign/add/remove stages.

- New `MonoBehaviour`, same file layout as `EditorToolStrip.cs`: `Start` finds
  `VesselEditorController` via `FindFirstObjectByType`, builds UI once, `Update`
  calls a `Refresh()` that re-reads the draft's current stage list and rebuilds
  or updates the displayed rows.
- Layout: a vertical panel (opposite screen corner from the existing hangar
  tool strip, to avoid overlap — check `EditorToolStrip.BuildUi`'s anchoring to
  pick a corner it doesn't already use) listing stage rows highest-index-first,
  each row showing its member parts (by name) and an assign/select affordance.
  Below the numbered rows, a separate "unstaged" section listing parts with no
  stage.
- `+` control: add a new stage above the current top via Block 1's method.
  `-` control on a row: remove that stage via Block 1's method.
- Clicking a part (in the 3D hangar view, reusing whatever entry-id-under-cursor
  mechanism `PlacementController`/`EditorOffsetGizmo` already use for
  selection — do not build a second picking path) selects it; a per-row "assign
  selected part here" button or equivalent moves it to that stage. Exact input
  affordance is your call — the plan doesn't prescribe drag vs click-to-assign.
- Register in `VesselEditorController.Awake()` alongside `EditorOffsetGizmo`/
  `EditorToolStrip`, using the same `GetComponent<T>() == null` guard.

## Acceptance criteria

- [x] `EditorAssemblyDraftEntry` has a `Stage` field; all existing construction
      call sites compile unchanged (default `null`).
- [x] Assigning one member of a symmetry group to a stage assigns every member.
- [x] Newly attached/placed parts start unassigned (`Stage == null`) — true at
      the data-layer; the UI layer then immediately auto-assigns primary parts
      (see below), which is a policy decision on top of this, not a change to
      the rule itself.
- [x] Adding a stage, removing a stage (both middle and lowest-occupied cases),
      and the renumbering they produce are covered by unit tests in
      `tests/Periapsis.Sim.Tests/`.
- [x] A subtree's stage assignments survive `DetachTaking`/`RestoreEntries`
      round-trips (covered by a test).
- [x] `EditorStagingUI` builds without errors in the `VesselEditor` scene,
      shows the current stage list, and updates live as parts are assigned —
      confirmed manually in-Editor, not just by compiling.
- [x] No existing test in `tests/Periapsis.Sim.Tests/` or
      `tests/Periapsis.Data.Tests/` regresses (573 passing at completion).
- [x] No behavioural change to `sim/Resources/Staging.cs` (not touched by this
      task).

## Implementation notes

- Follow the codebase's existing XML-doc density on public members — every
  public method/property in `EditorAssemblyDraft.cs` currently has a doc
  comment explaining a non-obvious constraint; match that standard for new
  members, but keep new comments tight (state the constraint, not a
  restatement of the method name).
- `sim/`/`data/` may use modern C#; `unity/Assets/**` must compile as C# 9 (no
  raw strings, no `file`-scoped namespaces beyond what's already there — check
  the existing files in `VesselEditor/` for the pattern actually in use before
  writing new syntax).
- Do not touch `.craft` parsing/writing, `sim/Resources/Staging.cs`, or
  anything under `unity-merged/`/`decompiled/` — out of scope for this task
  and, for the latter two paths, out of scope for this whole project's active
  work per the workshop's `CLAUDE.md`.

## What this task doc didn't anticipate

Blocks 1–2 above describe the interaction as click-to-select-in-3D plus a
per-row "Assign" button, with no eligibility filtering and no auto-staging.
Hands-on testing in the Editor — which is the only way to actually tell whether
a staging UI feels right, not something reviewable from a written spec alone —
found that design didn't hold up, and it changed piece by piece over several
rounds of "try it, here's what's wrong, fix it":

- Click-to-select-in-3D was dropped entirely for drag-and-drop confined to the
  panel. No hangar-viewport interaction of any kind survived.
- A new component, `sim/Presentation/PartCatalogue/PartStagingEligibility.cs`,
  was needed to decide which parts even belong in the list — this took three
  passes to get right (too narrow, then too broad, then checked directly
  against the reference install's actual `GameData` instead of guessing).
- Primary parts (engines, decouplers, parachutes, clamps, fairings) auto-stage
  on attach instead of waiting in Unstaged; a directly node-connected
  decoupler+engine pair share one auto-created stage; parachutes get one
  dedicated always-last stage.
- The player-facing stage *number* had to be inverted from the raw model's
  direction to match the stock "0 is active" convention — pure display logic,
  `BuildStageRow` only, no data-model change.
- Hover highlighting (`VesselEditorController.SetHighlight`,
  `EditorAssemblyDraft.GetStageHighlightSet`/`GetPassiveAncestorChain`) was
  added after testing showed two stages holding the same kind of part were
  impossible to tell apart from list text alone.

None of this needed a new task doc or a return to Stage 2 planning — it's
still the same feature this task described, refined by the kind of fast
iteration UI work always needs once it's actually on screen. See
`docs/plans/018-editor-staging.md`'s own "What grew past the original task
doc" section for the full narrative and the reasoning behind each change.
