# 017-editor-catalogue-and-attach-task.md — Implementation task

Read `docs/plans/017-editor-catalogue-and-attach.md` for full architectural
context before starting. This document is the implementation checklist; it
assumes the plan's reasoning and does not repeat it.

**Hard constraints (from repo CLAUDE.md, restated because violating them
invalidates the work):**

- `sim/` and `data/` have zero references to `UnityEngine`. `AttachCompatibility`,
  `EditorAssemblyDraft`, and the `SimPresentationAdapter` change must compile
  and be tested without Unity (`dotnet test`).
- `unity/Assets/**/*.cs` compiles as **C# 9** — no `with` on structs, no
  file-scoped namespaces, no `global using`, no raw string literals in any
  file under `unity/Assets/`.
- No trademarks (game title, abbreviation, crew species, celestial body
  names) in identifiers, UI strings, comments, or file names anywhere you
  add or touch. Use `docs/06-terminology.md` substitutes if you need to name
  a body.
- Do not name any new runtime-script directory `Editor` — Unity excludes
  that folder name from player builds. Use `VesselEditor` as specified below.
- Run `dotnet test Periapsis.sln` after touching `sim/`/`data/` before
  reporting any block done.

## Read for context (do not duplicate, cite instead)

- `docs/plans/017-editor-catalogue-and-attach.md` — the plan.
- `docs/01-config-container-format.md` §7.1 (attach node fields), §9 items
  1–2 (attachRules narrowing, size-class gap), §12.6 (`.craft` `pos`/`rot`/
  `link`/`attN` shape — forward reference only, do not implement writing).
- `docs/10-presentation-layer.md` §1.1 (camera-origin table), §1.6 (category
  literals).
- `data/Parts/PartDefinition.cs`, `data/Parts/AttachmentNode.cs` — current
  attach-node decode; note `AttachmentNode`'s own doc comment says
  compatibility rules are out of scope for it specifically.
- `sim/Craft/CraftAssembly.cs` — `CraftAssemblyPart`, `AssemblyToBodyPose`/
  `AssemblyToBodyPosition`/`AssemblyToBodyOrientation`, `ComputeCom`. Reuse
  these; do not reimplement the frame conversion.
- `sim/Presentation/SimPresentationAdapter.cs` — the existing
  `CraftAssemblyPart → RenderVesselSnapshot` mapping (built around
  `AssemblyToBodyPose`) that block 2 extracts.
- `unity/Assets/Periapsis/Scripts/PartVesselRenderer.cs` — **flight-only,
  do not modify, do not attach in the editor scene.** It requires
  `[RequireComponent(typeof(DemoFreePlayHost))]` and reads
  `_host.Session.CurrentControls`/`_host.Session.World` directly (gimbal/
  thrust animation, body-relative placement) — this was discovered during
  Block 3 and corrects the plan's original claim that it only needed a
  `RenderFrameSnapshot`. Read `RebuildChildren`/`ReposeChildren`/`PoseRoot`
  only as a *pattern* reference for Block 4 below, not to call into it.
- `unity/Assets/Periapsis/Scripts/PartRegistry.cs` — `LoadForSlot`/
  `ReleaseClone` template-and-clone API for preview/placed instances. This
  part of the pipeline has no session coupling and is the one Block 4
  reuses directly.
- `unity/Assets/Periapsis/Scripts/PathPickerUI.cs`, `SettingsUI.cs` — the
  code-built, no-prefab UI construction style to follow for the catalogue
  panel.
- `unity/Assets/Periapsis/Editor/SceneBuilder.cs` — `BuildPartsViewerScene`/
  `BuildFreePlayScene` as the pattern for the new scene-building method.
- `unity/Assets/Periapsis/Scripts/DisplayScale.cs` — `WorldScale.Factor`.
- `docs/plans/013-close-up-factor.md` — Locked decision 3 (ceiling = 1) is
  the only part of that plan relevant here; do not import its blend policy.

## Implementation blocks

### Block 1 — attach-rules parsing and compatibility evaluator (data layer)

Files: `data/Parts/PartDefinition.cs` (modify), new
`data/Parts/AttachCompatibility.cs`, new
`tests/Periapsis.Data.Tests/AttachCompatibilityTests.cs`.

- Add parsing of the part-level `attachRules` config key to
  `PartDefinition` (5 comma-separated values, 0/1 → bool), following the
  existing tolerant-parse style already used for `mass`/`category` (missing
  or malformed → treat as "no rule," never throw).
- `AttachCompatibility` is a static/pure type with no Unity reference. It
  evaluates a pairing of two `AttachmentNode`s (one from the in-hand part,
  one from a placed part) plus their parts' `attachRules`, and returns a
  verdict: legal or not, and — when legal — whether that verdict rested only
  on the node-kind gate (`attachRules` positions 0–2, confirmed per docs/01
  §9) or also needed the size-class/positions-3–4 gate (guessed). Encode the
  guessed rule exactly as the plan states it (same size-class always legal;
  adjacent size-classes legal; wider gaps not; missing size-class on either
  side treated permissively) and mark it in code as sourced from `docs/01`
  §9 items 1–2, `Q-01-01`/`Q-01-02` — a future change point, not silently
  "the" rule.
- Tests: exercise the confirmed node-kind gate against the docs/01 §9
  correlation numbers' shape (has-stack-node → position-0-gated cases
  legal, no-stack-node → illegal, etc.), and separately exercise the
  size-class guess (same-class, adjacent-class, wide-gap, missing-class)
  tagging each result's confidence correctly.

### Block 2 — editor draft assembly and a Unity-free preview path

Files: new `sim/Craft/EditorAssemblyDraft.cs`,
`sim/Presentation/SimPresentationAdapter.cs` (modify), new
`tests/Periapsis.Sim.Tests/EditorAssemblyDraftTests.cs`.

- `EditorAssemblyDraft` is a mutable tree: each entry is a part name, its
  computed pose in assembly space, and which parent entry/node it is
  attached to (root entry has no parent). Provide operations to attach a
  new part at a parent's node (computing the child's pose from the parent
  node's position/direction and the child node's position/direction — the
  child node's own direction points away from the child, so it must be
  anti-aligned with the parent node's outward direction; use `CraftAssembly`'s
  existing rotation/vector types, do not add a second math library), detach
  a subtree, and produce a snapshot: an `IReadOnlyList<CraftAssemblyPart>`
  plus a centre of mass computed the same way `CraftAssembly.ComputeCom`
  does (cite it, consider extracting/reusing rather than copying the
  formula if it's easy to share without changing `CraftAssembly`'s public
  surface unnecessarily).
- In `SimPresentationAdapter`, extract the existing per-part
  `CraftAssemblyPart → RenderVesselSnapshot` mapping into a method usable
  with a bare `CraftAssembly`-shaped list (no `SimWorld` parameter needed).
  Keep the existing `SimWorld`-based `Capture` path calling into the same
  extracted method so there is exactly one place this math lives.
- Tests: attach at a node produces the expected relative pose (spot-check
  with simple axis-aligned nodes where the answer is obvious by hand);
  detach removes the whole subtree, not just the one entry; centre of mass
  matches `CraftAssembly`'s rule on an equivalent part set; the snapshot
  method produces a `RenderFrameSnapshot`/`RenderVesselSnapshot` that looks
  like what the `SimWorld` path would produce for an equivalent craft.

### Block 3 — scene scaffold (Unity) — DONE

Files: `unity/Assets/Periapsis/Editor/SceneBuilder.cs` (modified), new
`unity/Assets/Periapsis/Scripts/VesselEditor/VesselEditorController.cs`, new
`unity/Assets/Periapsis/Scripts/VesselEditor/EditorOrbitCamera.cs`.

Complete. `VesselEditorController` pins `WorldScale.Factor = 1` on `Start`,
owns one `EditorAssemblyDraft`, and exposes `RebuildPreview()` /
`CurrentFrame` (a `RenderFrameSnapshot` built via
`SimPresentationAdapter.BuildVesselSnapshot`) for the next block to consume
— it correctly does **not** instantiate `PartVesselRenderer` (that would
have required a fake session; see the "flight-only" note above and the
plan's Solution §6 correction). `EditorOrbitCamera` orbits world origin
using the project's Input System package (`Mouse.current`), matching
`SolarSystemCamera`/`FreeCameraController`'s existing convention; right-drag
orbits, left-click is left free for Blocks 5/6's catalogue/placement clicks.

### Block 4 — editor preview renderer (Unity)

Files: new
`unity/Assets/Periapsis/Scripts/VesselEditor/EditorPreviewRenderer.cs`.

Depends on Block 3 (`VesselEditorController.CurrentFrame`/`RebuildPreview()`
already exist — read that file first to match its exact public surface).

- A `MonoBehaviour` that takes a `RenderVesselSnapshot` (from
  `VesselEditorController.CurrentFrame.Vessels[0]`, or however
  `RenderFrameSnapshot` actually shapes a single-vessel frame — check its
  real fields) and, for each part in `Parts`, clones a GameObject via
  `PartRegistry.LoadForSlot` (or its actual equivalent — verify the exact
  method name/signature in `PartRegistry.cs`, do not assume) and poses it at
  that part's snapshot pose. When the snapshot changes (new part attached,
  part removed), diff against what's currently instantiated and
  add/remove/repose GameObjects accordingly — do not destroy and rebuild
  everything every frame.
- Deliberately does **not** replicate `PartVesselRenderer`'s gimbal/shroud/
  thrust-animation logic — none of that applies to a stationary, unpowered
  craft on the hangar floor. If you find yourself reaching for
  `_host.Session` equivalents, stop — that is exactly the coupling this
  block exists to avoid.
- Wire it into `VesselEditorController`: call this renderer's update method
  whenever `RebuildPreview()` runs.
- The GameObjects this produces must carry colliders (reuse whatever
  collider setup `PartRegistry`'s cloned instances already have, or confirm
  they already do) — Block 6's raycasting depends on being able to hit-test
  against placed parts.

### Block 5 — catalogue UI (Unity)

Files: new
`unity/Assets/Periapsis/Scripts/VesselEditor/PartCatalogueUI.cs`.

Depends on Block 1 (needs `Category`, already on `PartDefinition`) and
Block 3 (needs a scene to live in). Independent of Block 4 — these two can
be implemented in either order or in parallel.

- Code-built panel, no prefabs, following `PathPickerUI`/`SettingsUI`'s
  construction style. Load the catalogue via `PartCatalogue.FromDirectory`
  against the resolved install path (reuse `ContentRootService`, do not
  reimplement path resolution).
- Group entries by `Category` using the docs/10 §1.6 literal list as the
  fixed section order; anything not in that list (including `none`/null)
  goes in one catch-all section — do not drop it.
- Row text: `Title` when present and not an unexpanded `#autoLOC_…` key,
  else `Name`.
- No install path resolved: empty catalogue (no synthetic part list).
- Include a short legend (two colour swatches + one line of text each)
  explaining the confirmed/guessed node colouring from Block 6, citing
  "docs/01 §9" in the UI text (data-contract citation, not a trademark
  concern).

### Block 6 — placement and attach (Unity)

Files: new
`unity/Assets/Periapsis/Scripts/VesselEditor/PlacementController.cs`.

Depends on Blocks 1, 2, 3, 4, 5.

- Clicking a catalogue row spawns a preview clone via
  `PartRegistry.LoadForSlot` (or equivalent existing per-slot clone path —
  do not add a new instantiation mechanism). The preview follows the cursor
  via a raycast against a ground/placement plane while not near a placed
  part.
- When near a placed part, raycast against its collider(s) each frame to
  find candidate attach nodes: `node_stack_*` nodes (nearest along the
  node's decoded axis) and `node_attach` nodes (nearest surface hit point +
  normal) are both candidates — this plan's scope explicitly includes both.
- For each candidate, call `AttachCompatibility`. Draw a small gizmo per
  candidate node (sphere/disc oriented along its decoded direction) in one
  of two colours depending on the returned confidence — never draw a gizmo
  for an illegal pairing (illegal nodes are simply not offered as click
  targets, so colour only ever distinguishes confirmed-legal from
  guessed-legal, per the plan).
- Clicking a legal candidate commits: call `EditorAssemblyDraft`'s attach
  operation, release the preview clone back to `PartRegistry`, and call
  `VesselEditorController.RebuildPreview()` so Block 4's
  `EditorPreviewRenderer` picks up the new part.

## Acceptance criteria

- [ ] `dotnet test Periapsis.sln` passes, including new
      `AttachCompatibilityTests` and `EditorAssemblyDraftTests`, with no
      regressions to the existing suite.
- [ ] `AttachCompatibility` correctly separates "legal by confirmed
      node-kind gate" from "legal only via the guessed size-class/
      positions-3–4 gate," and the guess is documented in code as sourced
      from docs/01 §9 (`Q-01-01`/`Q-01-02`).
- [ ] `EditorAssemblyDraft` produces poses consistent with
      `CraftAssembly`'s assembly-space/frame conventions, and its snapshot
      feeds `SimPresentationAdapter.BuildVesselSnapshot` correctly.
- [x] The new scene opens standalone (via `SceneBuilder`), shows an empty
      orbitable hangar, and `WorldScale.Factor` reads 1 there regardless of
      what the previous scene left it at. (Confirmed in Editor.)
- [ ] `EditorPreviewRenderer` builds/poses GameObjects from the draft
      snapshot without touching or requiring `PartVesselRenderer`/
      `DemoFreePlayHost`, and its instances carry colliders placement can
      raycast against.
- [x] Catalogue lists real parts (when an install path is set) grouped by
      the docs/10 §1.6 categories, with an unrecognised/`none` category
      still visible somewhere. (Confirmed in Editor.)
- [ ] Confirmed-vs-guessed node colours — **dropped**; stack discs are a
      single cyan-blue. AttachCompatibility still tags confidence in data.
- [x] Snapping a part onto a node commits it at the expected pose;
      chaining a second part onto the first also works. (Confirmed in Editor.)
- [x] Surface attach on a tank hull commits at the hit point/normal.
      (Confirmed in Editor.)
- [ ] No `unity/Assets/**/*.cs` file added or touched uses C# 10+ syntax.
- [ ] No trademarked terms introduced in any new identifier, UI string, or
      comment.
- [ ] No file under `unity/Assets/Periapsis/Scripts/VesselEditor/` ends up
      inside a directory literally named `Editor`.

## Implementation notes

- Follow existing naming/region/spacing conventions in the files you're
  extending (`PartDefinition.cs`, `SimPresentationAdapter.cs`,
  `SceneBuilder.cs`) rather than introducing a new style.
- `PartVesselRenderer` and `AttachmentNode` are read-only inputs to this
  work and must not be modified — `PartVesselRenderer` is confirmed
  flight-only (Block 3 finding) and is not even instantiated in the editor
  scene; `EditorPreviewRenderer` (Block 4) is its replacement here. If
  something else genuinely seems to need a change to make this plan work,
  stop and flag it rather than modifying it.
- Stop before committing. Do not merge, do not push. The user reviews the
  diff before anything lands on `main`.
