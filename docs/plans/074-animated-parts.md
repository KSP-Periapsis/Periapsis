# 074-animated-parts.md — Deployables move: panels, antennas, legs and gear play their own clips

**Status:** IMPLEMENTED, live-verified (2026-10-05) except sun tracking on panels, which waits for the
owner's pivot choice. Revised the same day against `docs/21-part-animation.md`. That research ran in parallel
and replaces most of the original Block A census. Builds on plan 072c (deploy state) and plan 054 (chute canopy
posed from its own clip).

## Outcome (review and live verification, 2026-10-05)

The first implementation pass left these defects. Each was found in the Editor with the harness and fixed:

| Defect | Seen as | Fix |
|---|---|---|
| A part with no stored deploy state posed at fraction 0 | Launch-default legs and gear would show stowed while the sim says extended | Presenter falls back to 072c's launch default (wheel deployment 1, others 0) |
| Panel/antenna/radiator anchor was the clone root, not the chunk owner | Worked by luck on the parts checked; wrong for nested owners (docs/21 §3.4) | Anchor resolved from `ModelAnimation.OwnerPath`; leaf fallback searches from the part root (the `largeSolarPanel` siblings) |
| Deploy pose applied after wheel offsets, and suspension composed onto the stored pose | Overwrote suspension on the frame the fraction changed | Deploy pose first; wheel steering/spin/suspension compose onto `TryGetPosed` |
| Suspension travel along local −Y on a strut the clip slides along Z (docs/21 §3.5) | `landingLeg1-2` piston pushed 0.53 m sideways out of its cylinder on the pad | Travel runs back along the clip's own stroke, capped at the stroke length |
| Wheel rest poses cached per vessel by transform name (plan 039e) | `SmallGearBay` beside `GearMedium` took the gear's `SuspensionPivot` rest: wheel 1.5 m off its strut | Rest cache keyed by part type + transform name |
| Sun direction never filled; no radiator deploy state; no tracking; no pick-box resize | — | `SimPresentationAdapter.CameraLocalSunDirection`; `ModuleDeployableRadiator` deploy/retract actions (072c pattern); tracking in the presenter; box resized when the pose settles |
| Pick box measured from world AABBs | Re-measured in flight on a rotated vessel, boxes inflated ~3× | Box measured from each mesh's own bounds |

Live checks (harness `DescribeDeploy`, `CaptureDeploySeries`, `DeployAll`; close-ups in `unity/Temp/captures/`):

- Stowed / mid / deployed, every animated transform at the sampler's value (dPos = dRot = 0 except the
  documented suspension offset): `mediumDishAntenna` (Kerbal X), `landingLeg1-2` (Kerbal X, airborne and on the
  pad), `GearMedium`, `SmallGearBay`, `solarPanels2` (Dynawing). Real deploy/retract actions animate both ways;
  retract runs the clip backwards (`Retracting:0.84` → fraction 0.16).
- Static `solarPanels5` (OX-STAT) gets no presenter, as docs/21 §3.1 predicts.
- Pick box: `solarPanels2` 0.20×0.57×0.55 m stowed → 2.65×0.95×0.55 m deployed.
- **Not verified live:** `roverWheelM1-F` (`deployedPosition = 0`) and radiators. No stock craft carries them.
  Unit tests cover the mapping and the radiator actions.
- **Inconclusive live:** quicksave mid-extend. The reload showed the settled pose because the remaining
  transition time had already run out by the read-back. By construction the pose is a function of the saved
  phase:progress (`PERIAPSIS_DEPLOY_STATES`), with no Unity-side state.
- **Sun tracking:** the machinery converges. With a trial pivot `sunPivot`, axis local Y and facing local Z
  (`SetTrialPivot`, `SetTrackingAxes`), the angle reached its target. Which pivot, axis and facing are right
  for panels needs the owner (docs/21 §6.1), so panels ship without tracking (`pivotName` absent). Radiators
  track their `pivotName` with the same [H] axes, unverified live.

### Follow-ups landed on this branch (2026-10-06, owner-reported)

- **Launch deploy state from the craft.** Craft files save `ModuleWheelDeployment` `stateString`/`position`
  (39 of 129 stock blocks retracted). Launch now reads it (`sim/Craft/CraftDeployStates.cs`). With nothing
  saved, the owner's defaults apply: landing legs retracted, wheeled gear extended. This replaces 072c's
  "legs and gear start extended", here, in `DeployStateOf`, in ground contact, and in the presenter's fallback.
  The VAB/SPH writer now saves that block for every leg and gear part. There is no in-editor toggle yet.
- **G (toggle gear):** lowers all legs and gear while any is up, and raises all only when all are down. The
  old "any extended → retract all" tried to raise loaded gear and silently did nothing. A refusal is now shown
  on screen.
- **Editor W/A/S/D on a surface-attached part** tilt it in the surface frame (plan 057 had ignored them).
  uGUI keyboard navigation is off everywhere (`UiInput`), so WASD no longer walks menu selection.
- Exposed, not fixed: a craft resting on its hull and one wheel explodes on the pad (known-bugs).

## Goal

When the player deploys a solar panel, antenna, landing leg or retractable gear, the part visibly unfolds
over the deploy time, and folds back on retract, exactly as its own model's animation describes. A part
loaded mid-deploy from a save shows the matching pose. Nothing changes in the simulation: deploy timing,
generation and ground contact stay plan 072c's. This makes 072c's states readable at a glance, which the
owner found hard with only the pick colliders and labels to go on.

## Problem

072c gave every deployable a sim state (`sim/Craft/DeployState.cs`: retracted / extending / extended /
retracting, with progress), but the renderer ignores it. Every part is drawn in its model's rest pose:

- the model's stored pose is whatever the artist saved, with no single convention (docs/21 §4: first clip key
  on 59 clips, last key on 11). Panels, antennas, radiators and the three landing legs are stored **stowed**, so
  a deployed one still looks stowed. The wheeled gear (`GearLarge`/`GearMedium`/`GearSmall`), the cargo bays and
  the inflatable heat shield are stored **extended**, so retracted gear still looks extended. *(Correction:
  the first draft of this plan said "a retracted leg still looks extended". Legs are stored stowed; the gear is
  what is stored extended.)*
- the only feedback is the window's "Deploy: Extending 40%" label.

The model data needed is already decoded. `data/Model/MuMeshExtractor.cs` reads every tag-2 animation
chunk (docs/02 §8.10, [C]) into `ModelAnimation` → `AnimationClip` → `AnimationCurve` (target path,
property literal, five-field keyframes). Plan 054 already poses a chute canopy from its clip on our own
Hermite evaluator (`sim/Presentation/ChuteCanopyPose.cs`, `unity/.../ChuteCanopyPresenter.cs`), but only for
one property family (`m_LocalScale.*`) and one named transform.

Four gaps stand between that and general deploy animation:

1. **The clip's anchor is lost.** docs/02 §8.10 states curve target paths are relative to *the object that
   carries the animation chunk* (98.6% consistency at immediate-child strictness, §8.9). `MuMeshExtractor`
   collects animations into one flat list, so which object owns a clip is dropped. The chute presenter got
   away with a "path ends in `/name`" match on one known transform; a general player cannot.
2. **The reader skips the curve's target kind.** Curve word 0 says what a curve targets: 0 = transform,
   1 = material, 2 = another component (docs/21 §1.1, 13,098 of 13,098 curves, [C]). Transform curves only ever
   animate `m_LocalRotation.*`, `m_LocalPosition.*` and `m_LocalScale.*`. The reader discards word 0, so a
   sampler would have to guess the kind from the property string.
   *(Superseded: the first draft listed "which properties deploy clips drive, and which cfg key names the
   clip" as unmeasured. docs/21 §1.1 and §2.1 now measure both.)*
3. **Model resolution has no fallback.** If a part's `mesh =` names a file that does not exist,
   `PartLoader.ExtractModelPath` gives up. In the shipped data, the single `.mu` in the part's directory is
   what loads (docs/21 §2.3, 14 of 14 parts, including `mediumDishAntenna` and `GooExperiment`). [P]
4. **The render snapshot carries no deploy state.** `RenderPartSnapshot` (`sim/Presentation/RenderFrameSnapshot.cs`)
   has a chute state but nothing for deployables; `SimPresentationAdapter` builds it.

## Solution

Same architecture as plan 054, generalised: **the pose is a pure function of sim state, sampled from the
model's own clip on our evaluator; Unity's animation system and clock are never used.** That keeps poses
deterministic, save-consistent and testable headless.

- **Measurements (Block A, mostly done).** `docs/21-part-animation.md` with tools `docs/analysis-tools/animcensus`
  and `anim*.py` already covers the key inventory, resolution, target kinds, stored pose and keyframe rules.
  Two items from the original census are not in docs/21 and are still measured before Block B. They are added
  to docs/21 rather than to a separate observation record:
  (a) whether every target path of the in-scope clips resolves under the object that carries the chunk;
  (b) for the gear and legs, which transforms the deploy clip shares with the wheel modules' named transforms
  (`suspensionTransformName`, `caliperTransformName`, `wheelTransformName`, docs/21 §3.3).
  The owner has already seen docs/21, so the gate is only these two numbers.
- **Clip binding per module (docs/21 §2.1, §3):**
  - `ModuleDeployableSolarPanel`, `ModuleDeployableAntenna`, `ModuleDeployableRadiator` → `animationName`.
    A solar panel is deployable exactly when `animationName` is present (11 of 11, which matches 072c's
    existing `PartStagingEligibility` rule). The 2 static panels get no presenter.
  - `ModuleWheelDeployment` → `animationStateName` is the clip. It is carried by the transform named by
    `animationTrfName`, which becomes the anchor. `deployedPosition` is the clip time of the deployed state:
    1 on 7 parts, 0 on `roverWheelM1-F` (clip `RoverWheel_Stow`) [P]. Clip time for a deploy fraction `f` is
    `f` when `deployedPosition` = 1, and `1 − f` when it is 0.
  - **A named clip may be missing.** 11 shipped parts name a clip their model lacks, including the 4 gear
    spotlight clips (docs/21 §2.2). The spec parser records the clip name. When the presenter cannot find
    the clip, it attaches nothing and logs once. This is never an error.
- **Keep the anchor and the target kind (Block B, data).** Each decoded animation records the hierarchy path of
  the object that carries it. Each curve records its target kind (word 0) instead of skipping it, with no
  change to byte consumption. A small deploy-animation spec parser (`data/Parts/`) reads the bindings above.
  `PartLoader` gains the single-`.mu`-in-directory fallback for a `mesh =` that does not resolve.
- **Sample any transform clip (Block C, sim).** A Unity-free clip sampler generalises `ChuteCanopyPose`:
  given a clip and a clip time, it returns, for every target path the clip animates, the local position,
  rotation and scale components it drives (components it does not drive stay at rest). It considers only
  kind-0 (transform) curves. Kind-1/2 curves (material, light, renderer) are skipped and counted. Keyframes are
  Hermite with the stored in/out slopes, and `tangentMode` is ignored (docs/21 §1.3). Non-finite slopes keep
  plan 054's stepped rule. Rotation channels are assembled into a quaternion and normalised. Chute posing is rebuilt on
  top of it so there is one evaluator. `DeployState` gains the fraction toward extended (extending: progress;
  retracting: 1 − progress; settled: 1 or 0), and `RenderPartSnapshot` gains that fraction for deployable
  parts, filled by `SimPresentationAdapter` from the vessel's deploy states with 072c's defaults (legs and gear
  extended, panels and antennas retracted).
- **Apply it (Block D, Unity).** A deploy-animation presenter is attached when a part clone is built,
  alongside the chute presenter in `PartVesselRenderer`: it resolves the clip's targets under the anchor
  object once, records their rest poses, and each frame applies the sampled pose — skipping work while the
  fraction is unchanged. Clip time maps linearly to the fraction (plan 054's choice); 072c's transition times
  stay the sim's.
- **Pose from clip and state, never from the stored pose** (docs/21 §3.3, §4). The presenter applies the clip
  in both settled states as well. Retracted gear therefore shows the clip's stowed key even though its model
  is stored extended. Components the clip does not drive keep the stored value.
- **Antennas and radiators: the deploy clip animates `pivotName`** (9 of 9, docs/21 §3.2), so sun tracking
  must be applied after the clip pose (see Block D).
- **Sun tracking (Block D, presentation only).** Tracking parts are deployable panels (`isTracking` absent or
  true; `SolarPanelData` already defaults this) and radiators (`trackingSpeed` > 0). The 6 antennas set
  `isTracking = false` and do not track. While a tracking part is fully *extended*, its pivot turns toward the sun.
  The turn is one rotation about the pivot's local axis, applied on top of the clip pose and rate-limited by
  `trackingSpeed`. Panels have no `trackingSpeed`, so their rate is our choice [H]. Which local axis the pivot
  turns about is not in the data. It is [H] until the screenshots confirm it. During a transition or when
  retracted, tracking eases back to zero so the clip's stowed pose is exact.
  - **Sun direction:** the sim already computes the vessel-body-frame sun direction
    (`ElectricalSystem.ComputeSunDirectionBodyFrame`). `RenderFrameSnapshot` carries it per vessel, so the
    presenter does not compute any orbital geometry.
  - **Panel pivot is open** (docs/21 §6.1: none of the 9 deployable panels names a `pivotName`). Candidates
    include the `breakName` targets (`sunPivot`, `sunParent`) and transforms whose names contain "pivot".
    Following the asset-identification feedback, Block D dumps each panel's candidates and **stops for the
    owner to choose**. Antennas don't track, and radiators use their `pivotName`.
  - Generation is unchanged. It still uses the body +Y approximation, and per-panel normals stay in Future 2.
    The visible panel therefore may face the sun while output does not follow it exactly. This is recorded in
    known-bugs.
- **Radiators.** `ModuleDeployableRadiator` (3 parts) uses the same binding. They animate only if 072c's
  deploy state already covers them. Block C checks this. If they are not covered, adding them there is a
  small sim change in this plan's scope, recorded in the plan outcome.

Rejected: Unity `Animation` components with legacy clips built at load. Faster to wire, but tied to Unity's
clock (warp, pause and save-load mid-transition drift from the sim), and untestable outside the Editor.

## File Changes Summary

| File | Change | Rationale |
|------|--------|-----------|
| `docs/21-part-animation.md`, `docs/analysis-tools/animcensus` | Modify | Block A residuals: anchor resolution, deploy/wheel transform overlap |
| `data/Model/ModelAnimation.cs`, `data/Model/MuMeshExtractor.cs` | Modify | Owning object path per animation; curve target kind (word 0) |
| `unity/Assets/Periapsis/Scripts/PartLoader.cs` | Modify | Single-`.mu` fallback for an unresolved `mesh =` (docs/21 §2.3) |
| `data/Parts/DeployAnimationData.cs` | New | Per-part clip name for each deploy module |
| `sim/Presentation/ClipPose.cs` | New | Generic transform-clip sampler |
| `sim/Presentation/ChuteCanopyPose.cs` | Modify | Delegate sampling to the generic sampler |
| `sim/Craft/DeployState.cs` | Modify | Fraction toward extended |
| `sim/Presentation/RenderFrameSnapshot.cs`, `SimPresentationAdapter.cs` | Modify | Per-part deploy fraction |
| `unity/Assets/Periapsis/Scripts/DeployAnimationPresenter.cs` | New | Applies sampled poses, then sun tracking on the pivot |
| `unity/Assets/Periapsis/Scripts/PartVesselRenderer.cs` | Modify | Attach and drive the presenter |
| `unity/Assets/Periapsis/Scripts/PeriapsisHarness.cs` | Modify | Pose readout per animated transform |
| tests (`Periapsis.Data.Tests`, `Periapsis.Sim.Tests`) | New/Modify | See Verification |

## Implementation Order

1. Block A residuals (anchor resolution, deploy/wheel overlap) added to docs/21. **Gate: report those two
   numbers** before Block B. Everything else is already in docs/21.
2. Block B: anchor path on decoded animations; deploy-animation spec parser.
3. Block C: generic sampler (chute moved onto it, chute tests unchanged), `DeployState` fraction, snapshot
   field and adapter wiring.
4. Block D: presenter, renderer wiring, harness readout; then sun tracking (radiators first, panels after the
   owner picks the pivot from the dump).
5. Live verification and known-bugs update.

## Verification

- **Census:** the two residual numbers reported with denominators. A rerun of `animcensus` reproduces docs/21 §5.
- **Unit (data):** anchor path recorded for animations on nested objects; curve target kind read (0/1/2) with
  byte consumption unchanged (701/702 walk unchanged); binding parsing per module on inline fixtures: present,
  absent, static panel, `ModuleWheelDeployment` with `deployedPosition` 0 and 1, named clip missing from the
  model; `mesh =` fallback with one `.mu` in the directory.
- **Unit (sim):** sampler on synthetic clips — position, rotation (normalised, shortest), scale, untouched
  components keep rest, clip time 0 and 1 hit first and last keys, stepped keys hold, `tangentMode` ignored,
  kind-1/2 curves skipped; `deployedPosition` 0 reverses the mapping; fraction from every
  `DeployState` phase; existing chute pose tests unchanged.
- **Live (harness + MCP screenshots):** a stock deployable panel, a deployable antenna, landing legs and a
  plane's retractable gear (stored extended: it must show stowed when retracted), `roverWheelM1-F`, and a radiator
  each shown stowed, mid-transition and deployed; retract plays backwards; a quicksave
  taken mid-extend loads at the same pose. Harness reports each animated transform's local pose against the
  sampler's value. Following the asset-identification feedback: when a pose looks wrong, dump the candidates
  and ask the owner rather than inferring.
- **Sun tracking (live):** a deployed radiator and a deployed panel face the sun as the vessel rotates, and the
  harness reports the angle between the pivot's facing axis and the sun direction, which settles near 0. A
  retracted panel or antenna does not turn. The stowed pose is exact after retract.
- **Unit (sim):** the snapshot carries the sun direction (body frame) for every vessel.
- **Regression:** chute canopies, wheel steering/spin/compression visuals, gimbals, pick boxes, frame time on
  the stock lander (no measurable per-frame cost while nothing moves).

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---------|--------|-----------|
| Deploy clips drive material/component curves (kinds 1/2) | Low | Skipped by kind and counted. Their visual effect (e.g. emissive) is lost until a later plan |
| A part names a clip its model lacks (11 parts, docs/21 §2.2) | Low | No presenter, logged once; part stays at its stored pose |
| Legs/gear: deploy clip and wheel suspension visuals move the same transforms | Medium | Census names the overlap; apply deploy pose first, wheel offsets on top; harness checks both |
| The 62 paths in 6 files that disagree with the tree (§8.9) | Low | Unresolved targets are skipped and logged once per part |
| Pick boxes are sized from rest-pose render bounds | Low | Recompute a part's box when its fraction settles |
| Tracking axis or panel pivot guessed wrong | Medium | Pivot chosen by the owner from a dump; axis [H] until screenshots confirm it; harness angle readout |
| Visible tracking disagrees with generation (body +Y) | Low | known-bugs entry; Future 2 |
| Linear clip-time mapping and 072c's fixed transition times look too fast or slow | Low | Our choice, labelled [H]; Future 1 |

## Future Enhancements

1. Take each part's transition time from its clip duration instead of 072c's fixed 5 s / 2 s.
2. Generation from each panel's tracked normal instead of body +Y (known-bugs). Visual tracking itself lands
   in Block D.
3. `ModuleAnimateGeneric` parts (cargo bays, docking-port shields, lights) on the same presenter.
4. Heat glow (`ModuleAnimateHeat`, key `ThermalAnim`) from part temperature, driving the kind-1 material curves.
5. Ground contact following the animated leg geometry instead of a single extended/retracted switch.
