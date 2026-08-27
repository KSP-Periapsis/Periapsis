# 017-editor-catalogue-and-attach.md — Pick a part, snap it on

**Status: PLAN.** Gate cleared — 014 (close-range terrain) and 015 (multi-part
vessel rendering) are both done (`docs/00-project-plan.md` M2 row, M3 milestone
row). Scope decisions below were made explicitly with the user before writing
this plan; do not relitigate them without a reason.

## Goal

Open a dedicated editor scene, browse the part catalogue grouped by category,
click a part, hover it over another part already in the craft, and click again
to snap it onto a legal attach node — stack or surface. What is and is not
*known* to be a legal attachment is visibly different in the UI: nodes gated
purely by confirmed data are one colour, nodes gated by a documented guess are
another. Symmetry, staging, and `.craft` save/reload are explicitly not this
plan (see Scope decisions and Out of scope).

## Scope decisions

Made with the user before this plan was written; each is a real trade-off, not
a default:

1. **New dedicated scene**, not a mode inside FreePlay. Matches the sketch's
   default framing and keeps the craft-root/design-origin camera model
   (`docs/10-presentation-layer.md` §1.1) separate from FreePlay's
   body-relative and rails camera models.
2. **Both stack and surface-attach nodes in v1**, not stack-only. Chosen
   because attach-node correctness is the part of this plan the user most
   wants solid documentation on — deferring surface-attach would leave that
   half of the node vocabulary untested.
3. **Ship the temporary attachRules/size-class rule now** rather than blocking
   on behavioural observation (`Q-01-01`, `Q-01-02`, `docs/01-config-container-
   format.md` §9 item 1–2) — but the editor must visibly distinguish a
   confirmed gate from a guessed one, node by node, not just in a docs
   footnote. See Solution §5.
4. **Symmetry is not in this plan.** Split to a follow-up (informally "017b")
   once basic attach is working — the split itself still stands. **Correction:
   the reason given was only half right.** Computing a mirrored/radial pose is
   genuinely pure geometry, no format to decode. But `.craft` *does* store
   symmetry-group membership, previously undocumented: repeated `sym =
   <partId>` lines on a `PART` name every other member of its group (a
   fully-connected reference set, not a leader/follower pointer), confirmed
   on 1,834 of 2,578 parts across all 59 stock `Ships/**/*.craft` files —
   `docs/01-config-container-format.md` §12.6.1 (draft 5). `symMethod`
   (`Mirror`/`Radial`) is persisted per-part regardless of group membership —
   744 ungrouped parts still carry one — so it's the last-used tool setting,
   not proof of an active group; don't read it as such. Splitting symmetry out
   of *this* plan still costs nothing, since 017 doesn't need group membership
   to place and snap a single part — but 017b will, if it wants a craft loaded
   from (or meant to stay compatible with) the stock format to remain editable
   as symmetry groups rather than silently decaying into independent parts on
   the first edit. See `01` §12.6.1 before writing 017b.

## Current state this plan builds on

- **Multi-part rendering (015/016).** `sim/Craft/CraftAssembly.cs` turns a
  parsed `.craft`'s `pos`/`rot` per part into `CraftAssemblyPart` records in
  assembly space (assembly +Y = stack/nose), with a fixed change-of-basis to
  vessel-body space (`AssemblyToBodyPose` et al., commented with the docs/09
  §1.1.1 reference). `sim/Presentation/SimPresentationAdapter.cs` turns those
  into `RenderVesselSnapshot`s inside a `RenderFrameSnapshot`, currently only
  reachable from a full `SimWorld` (rails/physics vessel list).
  `unity/Assets/Periapsis/Scripts/PartVesselRenderer.cs` (908 lines) builds
  and re-poses the actual GameObject hierarchy, but — see the Solution §6
  correction — it also requires a live `DemoFreePlayHost`/`DemoFreePlaySession`
  for gimbal/thrust/body-relative features, so it is **not** reusable
  unmodified in a scene with no flight session. `PartRegistry.cs`'s
  template/clone API has no such coupling and *is* what §6's new
  `EditorPreviewRenderer` reuses — exactly the "spawn a preview, then commit"
  shape placement needs.
- **Attach node data.** `data/Parts/AttachmentNode.cs` already decodes
  `node_stack_*` / `node_attach` position, direction, and optional size-class
  (docs/01 §7.1) — and says so explicitly in its own doc comment:
  *"Compatibility rules are out of scope."* That is precisely the gap this
  plan closes with a new type (Solution §5), not a change to
  `AttachmentNode` itself. `PartDefinition.cs` does not yet parse the
  part-level `attachRules` key at all.
- **attachRules narrowing (docs/01 §9 item 2, draft 5).** Corpus-wide
  correlation over 544 five-value parts: position 0 tracks "has a
  `node_stack_*`" (99.5% true-positive, 0.7% false-positive), position 1
  tracks "has a `node_attach`" (96.2%/2.5%), position 2 also tracks
  stack-node presence but disagrees with position 0 on 35/544 parts.
  Positions 3 and 4 have no correlation with anything checked. The size-class
  *compatibility* rule (can a size-1 node legally mate a size-2 node?) has no
  data-side lead at all — queued as `Q-01-01`; attachRules' own positions 3–4
  are queued as `Q-01-02`. Neither has been run. `docs/11-behavioural-
  observation.md` is the method if a future plan runs them instead of
  shipping the guess below.
- **Catalogue categories.** `docs/10-presentation-layer.md` §1.6 inventories
  the stock `category` literals (`Aero, FuelTank, Engine, Utility, Structural,
  Pods, Coupling, Electrical, Propulsion, Science, Ground, Cargo, Thermal,
  Payload, Communication, Control, none, …`). `data/Parts/PartDefinition.cs`
  already decodes `Category`; nothing yet groups or filters by it.
- **No existing part-picker UI.** The closest precedent is
  `unity/Assets/Periapsis/Scripts/PathPickerUI.cs` and `SettingsUI.cs` — both
  plain `UnityEngine.UI` + TextMeshPro panels built entirely in code, no
  prefabs. `EnginePartsViewer.cs` (the `PartsViewer` scene) is a passive
  side-by-side gallery, not a clickable catalogue, but is the precedent for a
  standalone, code-built (`SceneBuilder.cs`), Factor-agnostic scene that
  never touches `WorldScale.Factor` at all.

## Solution

### 1. New scene, Factor pinned to the close-up ceiling

Add the new scene through the existing code-first pattern
(`unity/Assets/Periapsis/Editor/SceneBuilder.cs`'s `BuildPartsViewerScene`/
`BuildFreePlayScene`), not a hand-authored scene asset. `WorldScale.Factor`
is a shared `public static` (`unity/Assets/Periapsis/Scripts/DisplayScale.cs`)
that plan 013 defined as blending between `1/6000` (distant) and `1` (craft
close-up, metres). The editor scene has no nearby body to blend towards, so
it does not need 013's blend policy function — it needs 013's *ceiling*:
pin `Factor = 1` once on scene entry and never touch it again. This is the
"reuse 013's Factor policy, don't invent a hangar scale" dependency the
sketch named. Because the field is a shared static, not scene-local, pinning
it explicitly on entry matters even though the default happens to be close —
the value on entry depends on whatever scene was open before (FreePlay's
camera may have left it anywhere in `[1/6000, 1]`), so this cannot be left
implicit the way `PartsViewer` gets away with never mentioning Factor at all.

This scene is a craft builder, not a solar-system view — there is no planet,
no orbit, no need for any blend at all. Pinning Factor to `1` makes it a
plain 1:1-scale scene, full stop; returning to FreePlay afterward needs no
restore step either, because `SolarSystemCamera` is the blend's sole writer
and rewrites `Factor` from its own `orbitMetres` unconditionally on every
frame it is active (013 Locked decision 9) — whatever the editor scene left
behind is simply overwritten on FreePlay's next frame.

Runtime editor scripts are new files but must **not** live under a directory
literally named `Editor/` — Unity treats that name as reserved (editor-only
assembly, excluded from player builds), and `SceneBuilder.cs` already
legitimately owns that name for its Editor-time scene-generation role. Put
the new runtime scripts in their own subfolder, e.g.
`unity/Assets/Periapsis/Scripts/VesselEditor/`.

### 2. Orbit camera around the design origin

A new, small orbit camera independent of `SolarSystemCamera` — no bodies, no
rails, no vessel focus state to inherit. Origin is the craft root (docs/10
§1.1's "camera origin = craft root … editor is not on rails"), i.e. world
origin in this scene. Mouse-drag orbits; scroll zooms. Because Factor is
pinned to 1, display units and metres are the same number here — no
metres-vs-display-unit bookkeeping, no lerp, no map mode. This is
deliberately much simpler than `SolarSystemCamera`; do not import 013's blend
math, only its ceiling constant.

### 3. Catalogue UI grouped by category

A code-built panel (`PathPickerUI`/`SettingsUI`'s construction style: no
prefabs). Source is `PartCatalogue.FromDirectory` against whatever
`ContentRootService` already resolved for this session. Group entries by
`PartDefinition.Category` using the docs/10 §1.6 literal list as the fixed
tab/section order (an unrecognised or `none` category gets its own
catch-all section rather than being dropped). Each row shows the part's
`Title` (falling back to `Name` when the title is an unexpanded
`#autoLOC_…` key) — no thumbnails in v1: original part icons cannot be
redistributed (`CLAUDE.md` absolute prohibition 6), and rendering our own
thumbnails is a real but separate piece of work (Future Enhancements).
Requires a resolved install path. Without one the catalogue is empty.

### 4. Placement and attach-node detection

Clicking a catalogue row puts a part "in hand": `PartRegistry` clones a
preview instance (the same per-slot clone-from-template path 015 already
uses, not a new instantiation mechanism), which follows the cursor via a
raycast against a ground/placement plane until it is near another placed
part. Once near a placed part, raycast against that part's collider(s) to
find the nearest candidate attach node(s) — both `node_stack_*` (nearest
along the node's own axis) and `node_attach` (nearest surface point, using
the hit normal) are candidates, per Scope decision 2. Each candidate node
gets a small gizmo (sphere/disc, oriented along the node's decoded
direction) so nodes are visible before you commit, not just on hover.

### 5. Attach legality: confirmed vs guessed, and how the editor shows it

A new pure, Unity-independent type evaluates whether a specific
in-hand-part-node ↔ placed-part-node pairing is legal, and — separately —
*how confident that verdict is*. Two independent gates, both drawing on
docs/01 §9's narrowing:

- **Node-kind gate** (does this part accept a stack/surface attachment at
  all here): decided from `attachRules` positions 0–2, which correlate at
  ≥96% with node presence. This gate is the **confirmed** one.
- **Size-class gate** (may a size-1 node legally mate a size-2 node): no
  data-side lead exists (`Q-01-01`). Ship the documented temporary rule —
  same size-class always legal; adjacent size-classes legal; anything wider
  is not — clearly marked as a guess at the point it is coded, not just in
  this plan. `attachRules` positions 3–4 have no correlation with anything
  checked (`Q-01-02`); default them permissive, also marked as a guess.

The editor renders this distinction, not just the plan: a node gizmo is
drawn in one colour when the current candidate attachment is legal purely by
the confirmed node-kind gate, and in a visually distinct second colour when
the verdict also depended on the guessed size-class/positions-3–4 gate.
Illegal attachments are not offered (no click target), so the colour coding
only ever distinguishes "solid" from "guessed-legal," never "legal" from
"illegal" — that keeps the signal about *evidence quality*, which is what
the user asked for, rather than duplicating the accept/reject decision
already expressed by whether a node is clickable at all. A short legend in
the catalogue panel states what the two colours mean and cites docs/01 §9.

This evaluator is the single, isolated place a future plan replaces once
`Q-01-01`/`Q-01-02` are actually observed (`docs/11-behavioural-
observation.md`) — nothing else in this plan encodes the guess.

### 6. Live preview render path (reuse what's genuinely reusable; a small new renderer for the rest)

`SimPresentationAdapter`'s existing per-part
`CraftAssemblyPart → RenderVesselSnapshot` mapping (built around
`AssemblyToBodyPose`) is extracted into a small reusable method that accepts
a bare list of `CraftAssemblyPart` — no `SimWorld` required — so the editor
can build a single-vessel `RenderFrameSnapshot` every frame the draft
changes. That part of the reuse plan held (Block 2, done).

**Correction, found during Block 3 implementation.** This section originally
said `PartVesselRenderer` "has no other dependency" beyond a
`RenderFrameSnapshot` and could be reused unmodified. That was wrong:
`PartVesselRenderer` carries `[RequireComponent(typeof(DemoFreePlayHost))]`
and reads `_host.LastFrame`, `_host.Session.CurrentControls` (for
gimbal/thrust animation from live flight input), and `_host.Session.World`
(for body-relative placement) directly — it is a **flight**-vessel
renderer, coupled to a live `DemoFreePlaySession` for the features beyond
bare geometry, not a generic "vessel from snapshot" component. The earlier
investigation that produced this claim only read as far as confirming
`UpdateVessels(RenderFrameSnapshot)` existed; it didn't trace where that
frame came from or what else the class touches.

Fabricating a fake session (body, controls, world) just to satisfy that
dependency in a scene that deliberately has none of those things would be a
worse "second universe" than the one this plan and 013 already refused to
build. The corrected approach: leave `PartVesselRenderer` untouched and
flight-only — do not modify it, do not attach it in the editor scene. Add a
small new `EditorPreviewRenderer` (`Scripts/VesselEditor/`) that reuses the
one part of the pipeline that *is* genuinely session-free —
`PartRegistry`'s template/clone API — to instantiate and pose GameObjects
directly from a `RenderVesselSnapshot` built by §2's extracted
`SimPresentationAdapter` method. No gimbal/shroud/thrust animation in the
editor: parts sit neutral and unpowered on the hangar floor, which is
correct for a craft builder, not a missing feature. This is less reuse than
originally planned, but it avoids both modifying a flight-critical file and
inventing fake flight state to appease it.

### 7. In-memory draft assembly (forward reference to 018 only)

`CraftAssembly`/`CraftDocument`/`CraftPart` are read-only wrappers over a
parsed `.craft` — not designed for interactive mutation. The editor needs a
small, new, mutable structure: a tree of part placements (part name, pose,
which parent node it is attached to) that a user builds up click by click.
On any change it snapshots itself into the same shape `CraftAssembly`
already produces (`CraftAssemblyPart` list + centre of mass), reusing
`CraftAssembly`'s existing frame-conversion helpers rather than
re-implementing them, and feeds §6's adapter. Its shape is deliberately the
one plan 018 will need to write out as `.craft` `pos`/`rot`/`link`/`attN`
(docs/01 §12.6) — but this plan does not serialize anything. No save, no
load, no staging list.

## File Changes Summary

| File | Change | Rationale |
|------|--------|-----------|
| `data/Parts/PartDefinition.cs` | Modify | Parse the part-level `attachRules` key into a 5-element bool array alongside the existing `GetAttachmentNodes()`. |
| `data/Parts/AttachCompatibility.cs` | New | Pure evaluator: node-kind gate (confirmed, attachRules 0–2) and size-class/positions-3–4 gate (guessed), returning a legality verdict plus a confidence tag. |
| `sim/Craft/EditorAssemblyDraft.cs` | New | Mutable placement tree (write-side counterpart to read-only `CraftAssembly`); snapshots to `CraftAssemblyPart` list + centre of mass via `CraftAssembly`'s existing frame helpers. |
| `sim/Presentation/SimPresentationAdapter.cs` | Modify | Extract the `CraftAssemblyPart → RenderVesselSnapshot` mapping into a method usable without a `SimWorld`, for a single draft vessel. |
| `unity/Assets/Periapsis/Editor/SceneBuilder.cs` | Modify | Add a `BuildVesselEditorScene`-style method, following the existing `BuildPartsViewerScene`/`BuildFreePlayScene` pattern. |
| `unity/Assets/Periapsis/Scripts/VesselEditor/VesselEditorController.cs` | New | Scene lifecycle host: pins `WorldScale.Factor = 1` on entry, owns the `EditorAssemblyDraft`, wires camera/catalogue/placement together, drives `EditorPreviewRenderer`. |
| `unity/Assets/Periapsis/Scripts/VesselEditor/EditorOrbitCamera.cs` | New | Orbit camera around the design origin; mouse-drag orbit, scroll zoom in metres (Factor pinned to 1). |
| `unity/Assets/Periapsis/Scripts/VesselEditor/EditorPreviewRenderer.cs` | New | Reuses `PartRegistry`'s clone API (not `PartVesselRenderer` — see Solution §6 correction) to build/pose GameObjects from a `RenderVesselSnapshot`; no gimbal/shroud/thrust, not applicable to a static hangar. |
| `unity/Assets/Periapsis/Scripts/VesselEditor/PartCatalogueUI.cs` | New | Code-built panel (no prefabs, following `PathPickerUI`/`SettingsUI`); groups `PartCatalogue` entries by `Category` per docs/10 §1.6; confirmed/guessed colour legend. |
| `unity/Assets/Periapsis/Scripts/VesselEditor/PlacementController.cs` | New | Owns the part-in-hand: preview clone via `PartRegistry`, raycasts for candidate stack/surface nodes, queries `AttachCompatibility`, draws colour-coded node gizmos, commits to `EditorAssemblyDraft` on click. |
| `tests/Periapsis.Data.Tests/AttachCompatibilityTests.cs` | New | Confirmed-vs-guessed classification cases per docs/01 §9's correlation numbers; size-class rule behaviour. |
| `tests/Periapsis.Sim.Tests/EditorAssemblyDraftTests.cs` | New | Attach/detach, pose from parent-node + child-node, centre-of-mass, snapshot round-trip against `CraftAssembly`'s conventions. |
| `docs/00-project-plan.md` M2 row | Modify | Record 017 status once merged. |

## Implementation Order

1. `PartDefinition.attachRules` parsing + `AttachCompatibility` + its tests.
   Pure data-layer, no Unity, and unblocks every later step.
2. `EditorAssemblyDraft` + the `SimPresentationAdapter` extraction + their
   tests. Still no Unity; this is the data pipeline the scene will render.
3. Scene scaffold: `SceneBuilder` addition, `VesselEditorController` (Factor
   pin, wiring), `EditorOrbitCamera`. Verify an empty hangar renders and
   orbits correctly before adding any UI. **Done** — also surfaced the
   Solution §6 correction (`PartVesselRenderer` is flight-only; a new
   `EditorPreviewRenderer` is needed instead).
4. `EditorPreviewRenderer` — reuses `PartRegistry`'s clone API to build/pose
   GameObjects from a `RenderVesselSnapshot`; wired into
   `VesselEditorController.RebuildPreview()`. Needed before Block 6, since
   placement raycasts against these GameObjects' colliders. **Done.**
5. `PartCatalogueUI` — category grouping, confirmed/guessed legend text.
   Independent of step 4; can run in parallel with it. **Done.**
6. `PlacementController` — raycasting, node gizmos, `AttachCompatibility`
   queries, commit to the draft, live preview via `EditorPreviewRenderer`.
   **Done**, plus small necessary additions surfaced along the way: a
   `PartDefinition` lookup on `PartCatalogueUI` (`TryGetPartByName`,
   placement needs to resolve an already-placed part's name back to its
   attach-node data) and wiring `PartCatalogueUI`/`PlacementController` into
   `SceneBuilder`'s scene-generation method itself, which Block 5 had left
   out (the scene would otherwise contain a hangar with no catalogue and no
   placement logic at all).
7. Manual Editor verification pass (Verification, below) — **done** except
   returning to FreePlay, which is 018 (the editor has no launch/return path
   in this plan).

## Verification

### Unit / `dotnet test`

- `AttachCompatibilityTests`: node-kind gate matches the docs/01 §9
  correlation table's confirmed cases; size-class and positions-3–4 gate
  hit the documented guess and are tagged accordingly.
- `EditorAssemblyDraftTests`: attaching a child at a parent node produces
  the pose `CraftAssembly`'s existing frame conventions would expect;
  detaching removes the subtree; centre-of-mass matches
  `CraftAssembly.ComputeCom`'s rule; snapshot round-trips into a valid
  `RenderFrameSnapshot`.
- `dotnet test Periapsis.sln` green, no regressions to 320+ existing tests.

### Manual (Editor — no automated check exists for `unity/`, per project convention)

1. Open the new scene: empty hangar, orbit camera works, no planet/body
   visible, overlay (if any) reads Factor = 1. **Confirmed in Editor.**
2. Catalogue lists parts grouped by the docs/10 §1.6 categories; an
   unrecognised/`none` category still shows up somewhere, nothing is
   silently dropped. **Confirmed in Editor.**
3. Click a part, move the cursor near a placed part: candidate node gizmos
   appear, oriented along the decoded direction. **Confirmed in Editor**
   (all stack discs are a single cyan-blue; confirmed-vs-guessed colouring
   was dropped).
4. Stack attach: click commits the part at the expected pose; a second part
   chains onto the first correctly. **Confirmed in Editor.**
5. Surface attach: click on a tank's hull (not a stack node) commits at the
   hit point/normal, oriented sensibly. **Confirmed in Editor.**
6. Returning to FreePlay / `WorldScale.Factor` after the editor — **moved
   to 018.** This plan has no launch or scene-return path; 018 is where
   FreePlay loads a saved craft. Confirm then that `SolarSystemCamera`
   rewrites Factor from `orbitMetres` and nothing leaks Factor = 1.

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---------|--------|-----------|
| Guessed size-class/attachRules gate lets you build a craft the real game would reject (or vice versa) | Medium | Confirmed-vs-guessed node colour makes the guess visible in the UI itself, not just in docs; the swap-out point is isolated to `AttachCompatibility` |
| No catalogue thumbnails | Low | Text rows (title/name) for v1; original icons cannot be redistributed regardless (`CLAUDE.md` prohibition 6); own-rendered thumbnails are a future enhancement |
| `PartVesselRenderer` turned out to require a live flight session (Solution §6 correction) | Resolved | Not reused; a small dedicated `EditorPreviewRenderer` built on `PartRegistry` instead. Caught during Block 3, before any dependency was forced to fit |
| `WorldScale.Factor` is a shared global static, not scene-local | Low | Editor scene pins it explicitly on entry rather than relying on the default; no restore is needed on return since `SolarSystemCamera` unconditionally rewrites it every frame it runs (013 Locked decision 9) — confirm on 018 when FreePlay is entered from the editor |
| Surface-attach raycast hit-testing is more work than stack-only would have been | Medium | Accepted deliberately (Scope decision 2); budgeted as its own implementation step, not folded into stack-node code |
| `attachRules` parsing is new on `PartDefinition` — a malformed or missing key on some parts | Low | `AttachCompatibility` treats a missing/malformed `attachRules` the same as "no rule found" → falls through to the guessed gate, never crashes the placement flow |

## Future Enhancements

1. Symmetry (mirror / radial) — `docs/plans/017b-editor-symmetry.md`.
2. Replace the guessed size-class rule and `attachRules` positions 3–4 once
   `Q-01-01`/`Q-01-02` (docs/01 §9) are behaviourally observed —
   `AttachCompatibility` is the single point of change.
3. Catalogue thumbnails rendered from the loaded install at runtime (not
   redistributed assets).
4. `.craft` save/reload — plan 018, consuming `EditorAssemblyDraft`'s
   snapshot shape directly.
5. Staging list, fuel-line/strut tools, tweakables — later plans.
6. Offset/rotate gizmos on an attached part —
   `docs/plans/017c-editor-offset-and-rotate.md`.

## Out of scope

- Symmetry (mirror/radial) — see Future Enhancements 1.
- Staging list, `.craft` write/reload, tweakables, fuel-line/strut tools.
- Launch from the editor / return to FreePlay (018), including the Factor
  rewrite check.
- Catalogue thumbnails/icons.
- Replacing the guessed attachRules/size-class rule with an observed one —
  tracked (Future Enhancements 2), not blocking.
