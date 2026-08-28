# 018-editor-staging.md — Put parts in an order they'll blow apart in

**Status: IMPLEMENTED.** Gate cleared — 014, 017, 017b, 017c, 017d are all done.
First step of the plan family this sketch split into (see Family below), scoped
to the staging data model and UI only — no `.craft` I/O, that is 018b/018c/018d.
Committed on branch `editor-staging`, not yet merged to `main`. Grew substantially
past its original written scope during hands-on testing — see "What grew past the
original task doc" below; this is normal for UI work and expected, not scope
creep to be defended against.

## Goal

Assign every part in the hangar to a stage, see the stage list the way the
original editor showed it (a vertical stack of numbered groups, active stage at
the bottom closest to the launch control, later stages stacked above), reorder
whole stages or move individual parts between them by dragging, and add/remove
stage groups — all backed by the same one-integer-per-part model
`sim/Resources/Staging.cs` already runs at flight time. Symmetry siblings always
share a stage; there is no way to split a mirror/radial group across two stages.

## Why this is its own plan

The original 018 sketch (`docs/plans/018-editor-staging-and-craft-io.md`, now the
Family section below) bundled staging UI, a `.craft` writer, editor→FreePlay
launch, and loading a saved craft back into the editor into one plan — the same
kind of oversized bundle that made the team split 017 into 017/017b/017c/017d.
Investigation for this plan found each of those four pieces has its own real
scope:

- **Staging had no data model.** `EditorAssemblyDraftEntry`
  (`sim/Craft/EditorAssemblyDraft.cs`) carried pose, parent/node links, mass, and
  symmetry group — no stage field. This plan added it.
- **No `.craft` writer exists at all** (`data/Craft` only parses). That's 018b.
- **No editor→FreePlay handoff exists** (`DemoFreePlayHost.craftPath` is an
  Inspector-only field, never set at runtime). That's 018c.
- **No importer from `.craft` back into an editable draft exists**
  (`CraftAssembly.Build` produces baked poses only, discarding parent/node
  structure). That's 018d.

Building all four in one plan would repeat 017's problem: too much surface for one
review pass, and a staging UI has full value on its own (an editor session can
demonstrate correct stage assignment/reorder without any file ever touching
disk) — the same way 017's catalogue+attach shipped before 017b's symmetry.

## Family

This is the first of four plans that replace the original single 018 sketch:

| Plan | Scope | Depends on |
|---|---|---|
| **018 (this plan)** | Stage data model on the draft + staging UI | 017 family |
| `018b-craft-writer.md` | `.craft` writer (`01` §12 W1–W11), draft → file bytes | 018 (needs `istg` to emit) |
| `018c-editor-launch.md` | Editor Launch control: save via 018b, hand the path to FreePlay, verify the Factor pin/rewrite still holds across the transition | 018b |
| `018d-craft-load.md` | Importer: `.craft` → `EditorAssemblyDraft` (parent/node links, symmetry groups, stage), so a saved craft reopens editable | 018b (shares field-mapping knowledge with the writer) |

018b–018d are still sketches (not ready to implement) and will each go through
their own Stage 2 plan-writing pass, same as 017b/017c/017d did.

## Solution

### Data model (`sim/Craft/EditorAssemblyDraft.cs`)

`EditorAssemblyDraftEntry` carries a stage field (`int? Stage`, `null` =
unassigned, matching `.craft`'s `istg = -1` convention from `01` §12.6.2.5 — this
plan does not write that file, but the in-memory model speaks the same
vocabulary so 018b's writer can be a straight projection, not a translation).
The raw integer keeps the *file-format* direction throughout: a higher `Stage`
value fires earlier, matching both `.craft`'s `istg` convention and
`Staging.ActivateStage`'s own countdown. `EditorAssemblyDraft` exposes:

- `AssignStage`/`ClearStage` — assign or clear an entry's stage, fanned
  transparently across its whole symmetry group (`01` §12.6.2.7: a mirror/radial
  set gets one stage entry, not one per part).
- `GetStages`/`GetUnstagedEntries` — read-only, derived from `_entries` on every
  call rather than a maintained parallel index (same pattern `GetGroupMembers`
  already used for symmetry).
- `AddStage` — add a new stage above the current top (a new highest raw index).
- `InsertStageAtBottom` — the opposite: insert at raw index 0, shifting every
  other stage up by one. Added for the parachute rule below — a stage that must
  stay last no matter how many more stages get added later.
- `RemoveStage` — a single O(n) renumbering pass; a non-empty stage's members
  either merge into the stage below (closing the gap) or, if it was the lowest
  occupied stage, become unassigned.
- `MoveStage` — reorder a whole stage to a new raw position, shifting everything
  strictly between the old and new position by one to close the gap/open the
  slot. Added for whole-stage drag reordering (see below).
- `GetPassiveAncestorChain`/`GetStageHighlightSet` — added for hover
  highlighting (see below): a part plus its unstaged ancestors up the tree,
  stopping at the next staged part or the root.
- Detach/re-parent operations (already present before this plan) carry a part's
  stage assignment along with its pose for free, since `Stage` is just another
  field on the record they already move as a unit.

Newly attached parts start unassigned, matching `istg = -1`'s corpus meaning —
except primary parts (engines, decouplers, etc.), which the UI layer
auto-stages immediately (see below); the *data* layer itself never auto-stages
anything, that policy lives entirely in `EditorStagingUI`.

### UI (`unity/Assets/Periapsis/Scripts/VesselEditor/EditorStagingUI.cs` and helpers)

A hangar panel (procedurally built UGUI, matching `EditorToolStrip`/
`PartCatalogueUI`'s convention of code-built `Canvas`/`Image`/layout-group trees,
no prefabs), bottom-right corner stacked above `ThrustHUD`. One row per stage —
raw-lowest at the panel's top, the active stage (raw-highest, labelled "Stage 0
(current)") at the bottom, matching the stock UI's own "0 is active, higher
numbers fire later" convention even though the underlying raw integer runs the
opposite direction — plus an "Unstaged" bucket. See "What grew past the original
task doc" for how each interaction actually ended up working; in short:

- **Drag-and-drop only.** No 3D-viewport click-to-select, no "Assign" button. A
  part chip's whole line is a drag source; every row's body is a drop target.
  A stage row's header is *also* a drag source — dragging it onto another row
  reorders the whole stage via `MoveStage`.
- **Two eligibility tiers**, both drawn from `PartStagingEligibility`
  (`sim/Presentation/PartCatalogue/`), verified against the reference install's
  actual `GameData`, not just corpus inference: **primary** parts (engines,
  decouplers/clamps, parachutes, fairings/service modules) auto-assign to a
  stage the moment they're attached; **secondary** parts (solar panels, landing
  legs, antennas — real deploy actions more commonly bound to an action group,
  a mechanism this project hasn't implemented yet) show dimmed and default to
  Unstaged, draggable but never auto-assigned. Parts with neither kind of
  module are dead mass for staging and never appear in the panel at all.
- **Auto-staging rules**, all in `EditorStagingUI.AutoStagePrimaryParts`: a
  primary part normally gets a fresh stage of its own; a decoupler directly
  node-connected to an engine (either direction) shares one stage with it
  instead of two, since they separate/ignite simultaneously; a parachute always
  joins one dedicated stage found-or-created at the very bottom of the raw
  sequence, since it deploys at the end of the flight, not alongside whatever
  else is currently staging.
- **Hover highlighting.** Hovering a stage row's header highlights every part
  that stage's `GetStageHighlightSet` returns — its staged members plus every
  passive part up the stack to the next stage — in the hangar view via
  `VesselEditorController.SetHighlight`. Hovering a single part chip highlights
  only that one part, no chain — added specifically because two stages can
  easily contain the same *kind* of engine/decoupler and list text alone
  doesn't disambiguate which physical part is which.

No new camera or placement behaviour beyond the highlight tint; the panel only
adds UI and wires it to the data model above.

### What grew past the original task doc

The task doc this plan started from specified a much smaller Block 2: a
click-to-select-in-3D-then-click-"Assign" interaction, no eligibility
filtering, no auto-staging, no hover. Testing it live in the Editor — the only
way to actually judge whether a staging UI feels right — surfaced real problems
with that design one at a time, each fixed in the same session:

1. **3D click-to-select was rejected outright** in favour of drag-and-drop
   entirely inside the panel — no hangar-viewport interaction of any kind.
2. **Not every part should be offered as stageable.** Only parts with a genuine
   stage-action module belong in the numbered list; everything else is dead
   mass. This needed its own classifier (`PartStagingEligibility`), and it took
   three corrections to get right: an initial too-narrow module set (only
   corpus-confirmed-always-staged modules), then a too-broad one (added back
   everything the corpus showed *sometimes* staged, including modules with no
   real deploy action), before landing on the actual answer — checked directly
   against stock `GameData` rather than corpus inference — that a part is
   "secondary" only if it has a real animated deploy action (`animationName`
   present on `ModuleDeployableSolarPanel`/`ModuleDeployableAntenna`; the
   composite `ModuleWheelDeployment` for legs, not the guessed and nonexistent
   `ModuleLandingLeg`).
3. **Primary parts should auto-stage**, not sit in Unstaged waiting to be
   dragged — building top-down, the last-placed engine should end up firing
   first, matching real staging conventions.
4. **A decoupler directly wired to its engine should share that engine's
   stage**, since they act simultaneously.
5. **The displayed stage number was backwards.** The raw model's "higher fires
   first" is correct and stays, but the *player-facing label* needed to invert
   it so "Stage 0" always means "the active one," matching stock KSP — a pure
   display fix, not a data-model change.
6. **Parachutes need their own rule**: they were being auto-staged exactly like
   engines (new stage above the top = fires first), which is backwards for
   something that deploys at the very end of the flight. Fixed with a dedicated
   bottom-of-sequence stage, found-or-created fresh each time so it self-heals
   if the player drags it elsewhere.
7. **Multiple stages can hold the same kind of part**, making them
   indistinguishable by list text alone — added hover highlighting in the
   hangar view to resolve that, including the "a stage is also the passive
   parts up the stack" rule so a hovered engine's fuel tank lights up with it.

None of this contradicts the plan's original Goal or Family scoping — it's the
same feature, arrived at by testing instead of guessing every interaction right
on paper. The plan document is being corrected in place rather than left to
describe a design that was never actually shipped.

## File Changes Summary

| File | Change | Rationale |
|---|---|---|
| `sim/Craft/EditorAssemblyDraft.cs` | Modify | `Stage` field; `AssignStage`/`ClearStage`/`GetStages`/`GetUnstagedEntries`/`AddStage`/`InsertStageAtBottom`/`RemoveStage`/`MoveStage`/`GetPassiveAncestorChain`/`GetStageHighlightSet` |
| `tests/Periapsis.Sim.Tests/EditorAssemblyDraftTests.cs` | Modify | Unit tests for every method above |
| `sim/Presentation/PartCatalogue/PartStagingEligibility.cs` | New | Primary/secondary module classification, verified against reference install `GameData`; engine/decoupler/parachute predicates for auto-staging rules |
| `tests/Periapsis.Sim.Tests/PartStagingEligibilityTests.cs` | New | Unit tests for every classifier |
| `unity/Assets/Periapsis/Scripts/VesselEditor/EditorStagingUI.cs` | New | The panel: rows, auto-staging, eligibility filtering, hover wiring |
| `unity/Assets/Periapsis/Scripts/VesselEditor/EditorStagingDragVisual.cs` | New | Shared drag-ghost + hover base for chips and stage-row headers |
| `unity/Assets/Periapsis/Scripts/VesselEditor/EditorStagingDragItem.cs` | New | Part-chip drag source |
| `unity/Assets/Periapsis/Scripts/VesselEditor/EditorStagingStageDragItem.cs` | New | Stage-row-header drag source |
| `unity/Assets/Periapsis/Scripts/VesselEditor/EditorStagingDropZone.cs` | New | Drop target resolving either drag type |
| `unity/Assets/Periapsis/Scripts/VesselEditor/VesselEditorController.cs` | Modify | Register `EditorStagingUI`; `SetHighlight` for hover tinting |
| `unity/Assets/Periapsis/Scripts/VesselEditor/PartCatalogueUI.cs` | Modify | Expose `Catalogue` and `ResolveDisplayName` so the staging panel can classify parts and show real names, not raw ids/keys |
| `docs/00-project-plan.md` | Modify | M2 row updated for the four-plan 018 family |

## Verification

**Functional tests (all manually confirmed in the Editor)**

- Place an engine; it auto-assigns to a fresh stage without any drag needed.
- Place a solar panel/leg/antenna; it shows dimmed in Unstaged, not auto-staged.
- Place a decoupler directly under/over an engine; both land in one stage.
- Place a parachute; it joins one dedicated stage at the top of the panel
  (bottom of the raw sequence), separate from engine stages; a second
  parachute placed later joins the same stage.
- Drag a part chip onto a different stage row; it reassigns (and drags its
  whole symmetry group with it).
- Drag a stage row's header onto another row; the whole stage reorders.
- Hover a stage header; that stage's members plus passive parts up the stack
  highlight in the hangar. Hover a single chip; only that part highlights.
- Remove a stage (middle and lowest-occupied cases); members merge/unassign
  correctly, no part silently dropped.

**Regression tests**

- 017/017b/017c/017d flows (catalogue pick, attach, symmetry, offset/rotate)
  still work unmodified with the staging panel present.
- Existing `EditorAssemblyDraft`/`CraftAssembly` tests still pass.

**Unit tests**

573 tests passing in `Periapsis.Sim.Tests` at the end of this plan (up from the
pre-018 baseline), covering every `EditorAssemblyDraft` addition and every
`PartStagingEligibility` classifier.

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---|---|---|
| Secondary-part module list (`ModuleDeployableAntenna`, `ModuleWheelDeployment`, etc.) isn't corpus-census-backed the way `HasStageAction`'s primary set is | Low | Verified directly against the reference install's stock `GameData` instead — a stronger check than corpus inference for a small, hand-checkable set |
| Auto-staging heuristics (decoupler↔engine pairing, parachute-always-last) are product decisions, not derived from `01`'s file-format spec | Low | Confirmed live with the user across several iterations; purely a UI/UX policy layer over the data model, easy to revise without touching `EditorAssemblyDraft`'s primitives |
| Stage panel adds UI surface without a Save button to show for it yet (no file I/O until 018b) | Low | Expected mid-family state, same as 017 shipping attach before 017b's symmetry; the panel is independently testable via the draft's in-memory stage list |
| Symmetry-group-shares-stage rule could surprise a user who expects per-part control | Low | Matches `01` §12.6.2.7's corpus finding directly (one `sidx` entry per group, not per part) |

## Future Enhancements (optional)

1. A "preview activation order" scrub, stepping stage-by-stage without leaving
   the editor — deferred until there's a writer/loader to make it meaningful
   against a real craft.
2. Extending the secondary-part module list if more real gameplay-relevant
   deploy modules turn up (e.g. cargo bays, docking ports) — flagged as
   unverified/best-guess in `PartStagingEligibility`'s own doc comments for
   exactly this kind of follow-up correction.
