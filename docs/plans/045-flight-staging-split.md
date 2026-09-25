# 045-flight-staging-split.md — Staging in flight separates the right parts without scrambling the craft

## Goal

Pressing Stage in flight splits the craft cleanly. The parts that stay on the controlled vessel keep
their exact relative geometry and do not move on screen. The parts that are dropped (everything on
the far side of a decoupler that fires in this stage) become a debris vessel that appears exactly
where those parts were, with their geometry intact. The controlled vessel's mass, centre of mass,
moment of inertia and resources match the parts it still has.

## Problem

### Observed symptom

Pressing Stage in flight "tries to do something". A part vanishes and the rest of the craft is
redrawn scrambled: it is flipped, parts are rotated relative to each other, and the craft jumps
sideways. A debris object appears 5 m "up", away from where the dropped part was.

### Root cause analysis

The whole path lives in `DemoFreePlaySession.Step` (`sim/Presentation/DemoFreePlaySession.cs` ~1981–1997).
It does two things: `Staging.ActivateStage` for inventory bookkeeping, then `World.TailSplit(primary, 1)`.
Plan 015 introduced `TailSplit` as a visual placeholder ("not a decoupler graph", 015 §Staging / debris).
There are five defects, from most to least visible:

1. **The frame change is applied twice. This is the scrambled geometry.**
   `World.RebaseParts` (`sim/World/World.cs` ~804–829) converts each part pose to vessel-body frame with
   `CraftAssembly.AssemblyToBodyPose`. It then stores the result back into `CraftAssemblyPart.LocalPose`,
   which is defined as **assembly frame** (`CraftAssembly.RebaseToCentreOfMass` remarks,
   `sim/Craft/CraftAssembly.cs` ~200–216). Every frame, `SimPresentationAdapter.BuildRenderParts`
   (`sim/Presentation/SimPresentationAdapter.cs` ~207–243) applies `AssemblyToBodyPose` again, so each
   part gets a 90° rotation about +X twice, i.e. 180°. CoM, aft clearance, moment of inertia
   (`DemoFreePlaySession` ~2238, ~3208–3234, ~4132) and collision radius (`VesselActivationRanges`) are
   all computed from the corrupted poses.
2. **The rebase also takes out the first part's rotation.** `RebaseParts` pre-multiplies every part
   by the inverse of part 0's full pose, rotation included. Any craft whose first part is not identity
   rotated gets spun as a whole. The rebase is not needed in the first place, because the renderer
   already re-centres on CoM every frame.
3. **Nothing re-anchors either vessel after the split.** The primary keeps its old `RailsVessel` state,
   which sits at the *old* CoM. The renderer draws the remaining parts around the *new* CoM, so the
   craft jumps by the CoM shift. The debris goes 5 m radially outward, not to where its parts were.
   `_flight` (`FlightSession`) and the attitude state are not rebuilt from the new part set.
4. **The wrong parts are dropped.** `TailSplit` removes the last entry in `.craft` PART order. That
   order has no relation to stages or decouplers, so the dropped part can be an engine in the middle of
   the stack, a radial part, or anything else. `CraftAssembly.Build` reads `link` only to warn about
   unresolved links (`CraftAssembly.cs` ~144) and throws the parent/child tree away, so the sim has no
   tree to cut.
5. **The inventory is not updated to match.** The dropped part's dry mass and its tanks stay on the
   primary, unless they happen to match the unrelated `ResourceTank.Stage > newStage` rule in
   `Staging.ActivateStage`. The debris gets `Inventory: null`.

`tests/Periapsis.Sim.Tests/TailSplitTests.cs` only asserts that part 0 of each side ends up at the
origin. That holds whatever frame the result is in, so defects 1–2 went unnoticed.

### Why this matters

Staging is the core flight action. Right now it corrupts the vessel's geometry and its physical
properties (CoM, MoI, ground clearance) for the rest of the flight, and the save captures the
corruption too, because it snapshots `AssemblyParts`.

| | Before | After |
|---|---|---|
| Relative geometry of remaining parts | Rotated 180° about X, re-pivoted on part 0 | Byte-identical assembly poses |
| Screen position of remaining parts at the stage frame | Jumps by the CoM shift | Unchanged (< 1 mm) |
| Parts dropped | Last in PART order | Subtree beyond each decoupler firing this stage |
| Debris placement | +5 m radial | Its own parts' world positions, same velocity (+ small separation Δv) |
| Primary mass / tanks | Unchanged | Minus the dropped parts and their tanks |

### Test craft: `teststaging.craft`

The user saved a two-stage test rocket at
`%USERPROFILE%/AppData/LocalLow/DefaultCompany/unity/Craft/teststaging.craft`. It is a linear stack,
root first. The `link` chain matches the PART order here, so a test that passes only on this craft does
not prove the tree cut is right. Add at least one synthetic craft where PART order ≠ tree order.

| # | Part | Parent (via `link`) | `istg` |
|---|------|--------------------|--------|
| 0 | mk1pod_v2 (root) | — | -1 |
| 1 | fuelTankSmall | pod | -1 |
| 2 | liquidEngine2_v2 (upper) | tank 1 | 0 |
| 3 | Decoupler_1 | upper engine | 0 |
| 4 | fuelTankSmall | decoupler | -1 |
| 5 | liquidEngine2_v2 (lower) | tank 4 | 1 |

Expected behaviour. Stages fire from the highest `istg` down, so the initial current stage is
max `istg` + 1 = 2.

- **Press 1** fires stage 1, which holds only the lower engine and no decoupler, so nothing separates.
  Today `TailSplit` drops the **lower engine** here, which is part 5 and the last in PART order. That is
  the reproduction of the bug.
- **Press 2** fires stage 0, which holds the decoupler and the upper engine. The edge upper engine →
  decoupler is cut. The debris is {decoupler, tank 4, lower engine} and the primary is {pod, tank 1,
  upper engine}.

This craft becomes the reference case in both the session-level test (the test copies the file's
contents into a test fixture and must not read it from AppData) and the Unity acceptance check.

## Solution

The work is ordered so that each phase can be shipped on its own and is visibly better than the one
before.

### Phase A — correct geometry for any split (fixes defects 1–3)

- **Leave assembly-frame poses alone on a split.** Both sides of a split keep the *original* assembly
  poses of their parts, unchanged. `RebaseParts` goes away. It must not be "fixed" into a second
  re-centring, because re-centring on CoM is `BuildRenderParts`' job and only its job. `SplitVessel`
  (undock/decouple) and the tail/decoupler split share this rule.
- **Re-anchor both vessels to their own CoM.** The world code computes the parent CoM, the kept-side
  CoM and the dropped-side CoM, all in assembly frame, with `CraftAssembly.ComputeCom`. The two offsets
  from the parent CoM are mapped into the inertial frame with the vessel's current attitude: first
  assembly → body with `AssemblyToBodyPose`, then body → inertial with the attitude quaternion the
  session already holds. Each child's state vector is the parent state plus its offset, and each keeps
  the parent velocity. Attitude has to come in from the caller, because `World` does not know it. The
  split API therefore takes the parent attitude (and body rates, if the session has them) as an input.
  It does not reach into the session.
- **Separation.** Replace the fixed 5 m radial offset with a small separation Δv along the decoupler
  axis. The default is 0 in Phase A (the geometry is correct already) and it becomes a parameter in
  Phase B. Parts start exactly where they were, so the two hulls can overlap at t = 0. The debris is on
  rails (never physics-contacts the primary), so an overlap is harmless, and this should be confirmed
  during implementation.
- **Rebuild the primary's flight state after a split.** After the world split, the session rebuilds
  `_flight` / attitude with the same path the other part-set changes use (`FlightSession.FromPhysics`
  with the existing policy, as at ~1936 / ~2507 / ~2599). Attitude and body rates are kept, and mass
  and MoI are recomputed from the new part list. The renderer rebuilds children on a signature change
  already (`PartVesselRenderer.RebuildChildren`), so nothing changes in Unity code. The vessel root must
  stay the rotation pivot (see memory: vessel root is the rotation pivot). Moving the rails state to the
  new CoM is what keeps the screen image still. Offsetting children or markers must not be used to hide
  a jump.

### Phase B — split on decouplers, not on PART order (fixes defect 4)

- **Keep the part tree.** `CraftAssembly.Build` records a parent instance id for each part. `.craft`
  `link` lines give parent → child edges. `format-docs/01` §(link/srfN graph) establishes the graph as
  connected in 220/220 + 59/59 files, so this is spec-backed. The parent id is stored as a new optional
  field on `CraftAssemblyPart`, so existing constructors keep compiling. The root is the part with no
  parent. The save/snapshot path (`FlightVesselSnapshot`) must round-trip the new field. Older saves
  without it fall back to "no tree", and staging then does inventory bookkeeping only.
- **Choose what separates.** On Stage, the stage that fires is the vessel's current stage index. It is
  the same counter `ResourceInventory.CurrentStage` drives, with a single source of truth. The parts
  whose `Stage` equals that index are activated. For each activated part whose module classification
  (`PartStagingEligibility`, which already knows the decoupler module names) is a decoupler, cut the
  tree edge between the decoupler and its **parent**. The decoupler travels with the child subtree, the
  side away from the root. Radial (anchored) decouplers follow the same rule. When several decouplers
  fire at once, each cut makes a separate debris vessel, and the primary is the component that contains
  the tree root. That component is also the one the controlled command part is on, in any case covered
  by tests. If it is not, this is a design question to raise and must not be guessed.
- **Do nothing silently wrong.** If no decoupler fires in the stage, no split happens. `TailSplit`'s
  "drop the last part" fallback is removed from the flight path. `TailSplit` can stay as a test helper
  or be deleted, whichever the implementer finds cleaner. The deletion must be recorded.
- Engine ignition on stage is **out of scope**, because staging does not activate engines today and
  that is a separate feature. It is noted under Future work.

### Phase C — resources follow parts (fixes defect 5)

- Tanks must be traceable to the part that owns them. If `ResourceTank` has no owning part instance id
  today, add one, filled where the inventory is built from the craft (`CraftResourceBuilder`). On a
  decoupler split, each tank goes to the vessel that owns its part, and dry mass goes with the parts. The
  debris gets a real (unpowered) inventory, which makes its mass correct for any later physics.
- `Staging.ActivateStage`'s "`Tank.Stage > newStage` jettison" rule is then redundant on the decoupler
  path. It stays only as the fallback for inventories without part ownership (old saves, synthetic test
  vessels). The two paths must never both apply to the same tank.

## File Changes Summary

| File | Change | Rationale |
|------|--------|-----------|
| `sim/World/World.cs` | Modify | Remove `RebaseParts`, keep assembly poses, re-anchor children to their CoM given the parent attitude; add the decoupler split; route `SplitVessel` through the same placement |
| `sim/Craft/CraftAssembly.cs` | Modify | Add optional parent instance id to `CraftAssemblyPart`; record it from `link` edges in `Build` |
| `sim/Presentation/PartCatalogue/PartStagingEligibility.cs` | Modify (maybe) | Expose "is decoupler" for a part name, if it is not already reachable |
| `sim/Presentation/DemoFreePlaySession.cs` | Modify | Stage handler: pass attitude, call the decoupler split, rebuild `_flight`/attitude afterwards; drop the tail-split fallback |
| `sim/Resources/ResourceTank.cs`, `sim/Craft/CraftResourceBuilder.cs`, `sim/Resources/Staging.cs` | Modify | Tank → owning part id; split inventory by part ownership; keep the old rule as fallback only |
| `sim/Save/FlightVesselSnapshot.cs` (+ save reader/writer) | Modify | Round-trip parent id and tank owner; old saves still load |
| `tests/Periapsis.Sim.Tests/TailSplitTests.cs` | Modify/Replace | Geometry-preservation tests (see Verification) |
| `tests/Periapsis.Sim.Tests/DecouplerSplitTests.cs` | New | Tree cut, multi-decoupler, root-side selection, inventory ownership |
| `unity/` | None expected | The renderer already rebuilds on a signature change. Run `unity/sync-plugins.ps1` after sim changes |
| `docs/plans/015-multipart-vessel.md` | Modify | Note at the "Staging / debris" section that 045 supersedes the tail-split |

## Implementation Order

1. **Regression tests first (red).** Write geometry-preservation tests against the current
   `TailSplit`/`SplitVessel`:
   - For each side, every part's assembly `LocalPose` equals the parent's pose for the same instance id.
   - The kept side's CoM in world space equals where those parts were before the split.
   Confirm that they fail on `main` for the right reason: 180° rotation / CoM jump.
2. **Phase A in `World`.** Remove the rebase, add CoM re-anchoring with an attitude input, and take the
   5 m offset out of both split paths. Tests go green.
3. **Phase A in the session.** Pass attitude into the split and rebuild `_flight`/attitude afterwards.
   Add a session-level test: stage a multi-part craft, then check that the rendered part positions of
   the kept parts are the same in world space the frame before and the frame after
   (`SimPresentationAdapter` snapshot + vessel world position).
4. **Phase B.** Add the parent id to `CraftAssemblyPart` with `.craft` link parsing and save round-trip,
   the decoupler cut, and root-side selection. Replace the tail-split call in the Stage handler.
5. **Phase C.** Add tank ownership, the inventory split by owner, and the fallback rule.
6. Run `unity/sync-plugins.ps1`, then a manual Unity check (see Verification). Update plan 015's note.

Stop after each of steps 3, 4 and 5 if anything in the measured behaviour disagrees with this plan, and
report it. Do not force the plan through.

## Verification

- **Unit (sim)**
  - Split preservation: assembly poses of every surviving part are unchanged (exact equality) on both
    sides, for `SplitVessel` and the decoupler split.
  - Placement: after a split, the world position of each part is unchanged within 1 mm, and velocity is
    unchanged when separation Δv = 0. This is tested with a non-identity attitude (e.g. 37° pitch + 20°
    roll), so an attitude/frame mix-up cannot pass by accident.
  - A craft whose first part has a non-identity rotation keeps its geometry (catches defect 2).
  - Decoupler cut:
    - A 3-stage linear stack drops exactly the subtree below the stage's decoupler, with the decoupler
      in the debris.
    - Two radial decouplers in one stage produce two debris vessels.
    - A stage with no decoupler does not split.
  - Inventory: the tanks of dropped parts leave the primary, and total mass across both vessels equals
    the parent mass (1e-9 relative).
  - Save round-trip keeps the parent ids and tank owners. A save without them still loads.
- **Regression**
  - The full `tests/` suite is green, including `DecoupleTests`, `WorldAssemblyPartsTests`,
    `HandoffAndStagingTests` and `FlightStagingOverviewTests`. Tests are updated only where they asserted
    the old wrong behaviour, and each update is recorded.
  - Undock (plan-era `SplitVessel`) still produces two vessels with correct masses.
- **Acceptance (Unity, manual/MCP — measure it, per the "run the acceptance test" memory)**
  - Launch `teststaging`, climb, press Stage twice (press 1: no split; press 2: split at the decoupler). Capture a scene before and after
    staging: the upper stage does not move or rotate on screen, and the lower stage stays in place as
    debris and drifts off.
  - The craft's CoM marker sits on the new, smaller stack, and attitude control still behaves, with no
    spin-up caused by a stale MoI.
  - Staging on the pad with a single-stage craft (no decoupler) changes nothing visually.

## Future work

- Engine ignition and other part activation on stage (engines, parachutes). Staging today only moves
  the stage counter.
- Separation impulse tuned per decoupler (`ejectionForce`-style field from the part config), and
  physics-range debris instead of on-rails debris.
- Symmetry-aware staging (fire every symmetry sibling together) once the editor emits `sym` into the
  assembly.
