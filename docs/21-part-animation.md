# Part Animation — clip semantics, config bindings, and stored pose

**Status:** draft 1. Covers what `02-mu-model-container.md` §8.10 left open once the tag-2 animation container
was decoded byte for byte:
- the meaning of the fields that section skips (the 7-word clip block and the 3-word curve block);
- the property vocabulary;
- how part configs bind modules to clips and to named transforms;
- which pose a model is stored in relative to its clips;
- the three families the product needs first: deployable solar panels, deployable antennas and radiators, and
  deployable landing gear.

The container layout itself is not re-derived here.
**Derived from:**
- every `.mu` under the reference install's `GameData/` (Steam build `03190`), **702 files**. Of these, **152**
  carry tag-2 data: **161 chunks, 192 clips, 13,098 curves**;
- every `PART` node in every `.cfg` under the same tree, **565 parts**: **550** whose model resolves, plus 15 with no
  `.mu` model at all. The config syntax is `01`'s.

Clips and curves are decoded with the product's clean-room `.mu` reader. The two fields that reader skips are
re-read from the raw bytes, anchored on the decoded clip name and counts: **161 of 161** chunks anchor, with
every count re-verified during the raw pass.
**Deliberately not consulted:** the game's own loader, its module implementations, and its animation runtime.
Everything below is read from shipped `.mu` bytes and `.cfg` text. Where this document says what a field is
*for*, that is an inference from names and value patterns, labelled `[P]` or `[H]` accordingly.

---

## 1. Fields `02` §8.10 skips

### 1.1 The per-curve 3-word block: word 0 is the target kind **[C]**

`02` §8.10 records the three `uint32`s after a curve's property string as "observed (0|1|2, 8, 8)". Word 0
partitions the property strings **perfectly**:

| Word 0 | Curves | Property strings seen | Reading |
|---|---|---|---|
| `0` | 12,619 | `m_LocalRotation.{x,y,z,w}` 5,632 · `m_LocalPosition.{x,y,z}` 3,549 · `m_LocalScale.{x,y,z}` 3,438 | transform |
| `1` | 449 | `_EmissiveColor.*` 351 · `_SpecColor`, `_RimColor`, `_Color`, `_Shininess`, `_Opacity`, `_RimFalloff`, `_*_ST`, `_*_TexelSize`, `_*.offset`/`.scale` | material property |
| `2` | 30 | `m_Intensity` 13 · `m_Enabled` 10 · `m_Color.*` 7 | another component on the target (light, renderer) |

**13,098 of 13,098** curves fall into exactly one row, with no property string ever appearing under two
values of word 0. The `m_` prefix is an engine field name, and the `_Name` form is a material property; both
are byte-match literals a loader must recognise. `[C]` for the partition; the "component" reading of `2` is
`[P]`.

**Mod clips (plan 1542).** The counts above are the stock install. A modded copy adds a fourth transform spelling:
`localEulerAnglesRaw.{x,y,z}`, a rotation as Euler angles in degrees (8 of the modded copy's `.mu` files, none in the stock
install; the ReStock HG-20 relay turns its arm on them, and a sampler that ignores them leaves the antenna folded when deployed
[C], measured: the arm's `lower pivot` is 0 degrees at both ends before the change, 0 and -90 about Y after). The reading is
Unity's `Quaternion.Euler`, rotating about Z, then X, then Y [P]; an axis the clip does not drive keeps the rest pose's own angle.
`ClipPose.FromEulerDegrees` and `ToEulerDegrees` are the one implementation.

Words 1 and 2 are **`8, 8` on 13,098 of 13,098**. A constant cannot be decoded from the corpus. `[H]`: these are
the curve's pre- and post-extrapolation modes, and `8` means "hold the end value". That fits every clip sampled
so far, but nothing here distinguishes it from any other constant.

### 1.2 The 7-word clip block: six floats, then a mode word **[P]**

`02` §8.10 calls these "zero throughout the corpus", then corrects that for one file. The full picture:

| Words 0–5 | Clips |
|---|---|
| all zero | 144 of 192 |
| non-zero, and every one reads as an ordinary `float32` | 48 of 192 |

The 48 non-zero blocks read as plausible metre-scale values whose last three are always non-negative, for
example `OX-10C.mu :: Solar_02` → `(−1.498, −0.410, −0.005, 3.046, 1.390, 2.296)`. **`[P]`: a bounds box, centre
then extents, in the animated object's frame.** Nothing a loader needs depends on it.

Word 6:

| Value | Clips | Which |
|---|---|---|
| `0` | 140 | most clips |
| `1` | 49 | throttle- or heat-driven glow clips (e.g. `TerrierGlow`, `HeatAnimationEmissive`), plus `WSDeploy` |
| `2` | 3 | `GOEIdle`, `WSIdle`, `pulseEmitMediumDishAntenna` — the only clips named as idle or pulse loops |

**`[P]`: word 6 is the clip's wrap mode, with `2` meaning loop.** 3 of 3 values of `2` are clips whose names say
they repeat. `1` is held at `[H]`: the glow clips are scrubbed to a throttle or heat fraction rather than played,
so their wrap mode would not be observable.

### 1.3 Keyframe `tangentMode` **[H]**

| Value | Keys |
|---|---|
| `0` | 12,673 |
| `10` / `136` / `34` / `21` / `5` / `103` / `17` | 149 / 99 / 40 / 29 / 16 / 8 / 7 |

Every key also stores explicit in- and out-slopes, so a Hermite evaluator can ignore `tangentMode` and use the
slopes as stored (`09`'s curve evaluator already does this for config curves). Not decoded further. Record a
discrepancy if a sampled pose ever disagrees with a slope-only evaluation.

### 1.4 Clip duration and default clip

Durations are the last key time. The common values are `1` s (49) and `2` s (38); the longest is about 8 s. **134
of 192** clips are their chunk's default clip, and **40** chunks name no default clip at all (empty string).

---

## 2. How a part names a clip

### 2.1 The binding keys **[C for the inventory]**

Per non-deprecated part, the module keys whose value names a clip:

| Module | Key(s) | Parts |
|---|---|---|
| `FXModuleAnimateThrottle` | `animationName` | 43 |
| `ModuleAnimateGeneric` | `animationName` | 26 |
| `ModuleAnimateHeat` | `ThermalAnim` | 19 |
| `ModuleLight` | `animationName` | 14 |
| `ModuleAnimationGroup` | `deployAnimationName`, `activeAnimationName` | 12 / 7 |
| `ModuleDeployableSolarPanel` | `animationName` | 9 |
| `ModuleWheelDeployment` | `animationStateName` (clip) **and** `animationTrfName` (transform holding it) | 8 |
| `ModuleEvaChute` | `semiDeployedAnimation`, `fullyDeployedAnimation` | 8 |
| `ModuleDeployableAntenna` | `animationName` | 6 |
| `ModuleParachute` | `semiDeployedAnimation`, `fullyDeployedAnimation` | 5 |
| `FXModuleAnimateRCS` | `animationName` | 5 |
| `ModuleDeployableRadiator` | `animationName` | 3 |
| `ModuleRobotArmScanner` | `animationName`, `unpackAnimationName`, `editorReachAnimationName` | 3 |
| `RetractableLadder` | `ladderRetractAnimationName` (+ `ladderAnimationRootName`, a transform) | 2 |
| `ModuleDeployablePart` | `animationName` | 1 |
| `LaunchClamp` | `anim_decouple_name` (+ `trf_animationRoot_name`, a transform) | 1 |

Clip names are case-sensitive byte matches (`ModuleLight.lightName` occurs as both `spotlight` and `Spotlight`,
each matching its own model's spelling).

### 2.2 Resolution: 159 of 191 strict, and every miss accounted for **[C]**

A clip reference is resolved against the clips of every `.mu` the part loads (§2.3). **159 of 191** match
exactly. The 32 that do not match fall into four groups, each confirmed by reading the target file rather than
inferred:

| Group | References | Evidence |
|---|---|---|
| Crew parts (`kerbalEVA*`, 8 parts × 2 chute keys) | 16 | These parts have no `.mu` model in `GameData` at all, so they are out of this corpus. |
| Deprecated configs whose `MODEL` path points at a directory that no longer ships | 5 (3 nose cones, 2 service bays) | The named clip *is* present in the same-named `.mu` beside the deprecated config (`Cone_Heat` × 3, `doors_125`, `doors_250`). |
| **The clip does not exist in the shipped model** | 9 | `Cone_Heat` absent from the current `ConeA`/`ConeB`/`TinyCone` (byte search: 0 hits); `heatAnimation` absent from `SRB10.mu`; `mainsailEmissive` (model has no tag 2 at all); the four landing gears' `ModuleLight.animationName` spotlight clips (each model holds only its deploy clip) |
| **Name mismatch** | 2 | `S2-17Emissive_ESA` against the model's `S2-17Emissive`; deprecated `HeatAnimatioEmissiveLiquidEngine3` (sic) against `HeatAnimationEmissive` |

**So a loader must treat a missing clip as non-fatal:** 11 shipped parts name a clip their model lacks. What the
original does then (the module inert, or only its animation inert) is not in the data. `[H]`: the module still
works and only the visual is absent. That is consistent with all 11 being heat glows or lamp dimming, which are
cosmetic.

### 2.3 Model resolution has a fallback `02` §1 and `18` §10.2 do not state **[P]**

`18` §10.2 already notes that `mesh =` may omit `.mu`. Across all parts:

| Route | Parts |
|---|---|
| `MODEL { model = … }` | 346 |
| `mesh =` naming a file that exists (after appending `.mu` if absent) | 190 |
| **`mesh =` naming a file that does not exist** | **14** |
| no `MODEL`, no `mesh` | 15 (the crew parts and similar) |

In **14 of 14** of the third group the part's directory holds **exactly one** `.mu`, and only that file supplies
the clips and transforms the config names. Examples: `GooExperiment` (`mesh = model.mu`, file
`GooExperiment.mu`), `mediumDishAntenna`, `science_module`, `fuelLine` (`mesh = fuelLine.DAE`). **`[P]`: when
`mesh` does not resolve, the part loads the `.mu` in its own directory.** Because there is always exactly one
candidate, the corpus cannot say what happens with several.

### 2.4 Transform-name keys all resolve **[C]**

For the solar-panel, antenna, radiator, light and five wheel modules, every key naming a transform or renderer
was checked against the resolved model's object names: `pivotName`, `secondaryTransformName`,
`raycastTransformName`, `breakName`, `destroyOnBreakObject`, `lightName`, `lightMeshRendererName`,
`movement*TransformName`, `wheelColliderTransformName`, `wheelTransformName`, `clipObject`, `suspensionTransformName`,
`suspensionColliderName`, `caliperTransformName`, `animationTrfName`, `deployTargetTransformName`,
`retractTransformName`, `damagedTransformName`, `undamagedTransformName` and `impactDamageColliderName`.
**172 of 172** resolve, with no exceptions.

---

## 3. The three families

### 3.1 Solar panels **[C for the partition]**

All 11 panel parts use one module, `ModuleDeployableSolarPanel`; the module name does not distinguish them.

| | Parts | Config |
|---|---|---|
| Deployable | 9 | `animationName` present; it resolves in 9 of 9 |
| Static | 2 (`radialFlatSolarPanel`, `LgRadialSolar`) | no `animationName`; `isTracking = false`, `isBreakable = false`, `pivotName = suncatcher` |

- **Deployable ⇔ `animationName` present: 11 of 11.**
- Both static panels still carry the `extend…`/`retract…` action-name keys, so those keys do not imply
  deployability.
- `retractable = false` marks 4 of the 9 deployables (`OX-10C`, `OX-10L`, `1x6`, `3x2`); absent means retractable
  `[P]`.
- Sun tracking (`isTracking`) is never set on the 9 deployables. `[P]`: tracking is the default.
- **Open:** the 9 deployables name no `pivotName`, so which transform tracking rotates is not in their config (§6).

### 3.2 Antennas and radiators — the deploy clip animates the tracking pivot **[C]**

`ModuleDeployableAntenna` (6 parts) and `ModuleDeployableRadiator` (3) share the panel module's key family
(`pivotName`, `raycastTransformName`, `secondaryTransformName`, `windResistance`, the action names). All 6
antennas set `isTracking = false`. The radiators set `trackingSpeed = 0.1`, so they rotate.

On **9 of 9** of these parts the deploy clip has curves on the `pivotName` transform: 6–10 curves each, covering
position and rotation (scale too on `commDish`). An engine that both plays the clip and procedurally rotates the
pivot must order them: clip first, tracking on top. That ordering is a design decision, not something the data
states.

### 3.3 Landing gear and legs — one clip, and the pose it is stored in is not "rest" **[C for the data; [P] for the meaning]**

Deployment is `ModuleWheelDeployment`:
- `animationTrfName` names the transform that owns the clip; it resolves in 8 of 8;
- `animationStateName` names the clip; it resolves in 8 of 8;
- `deployedPosition` is the clip time that means "deployed".

Everything else about a wheel is procedural, driven by named transforms rather than clips:
`ModuleWheelSuspension.suspensionTransformName`, `ModuleWheelSteering.caliperTransformName` (with a
`steeringCurve` of `key` rows), `ModuleWheelBase.wheelTransformName`, and the damaged/undamaged transform swap in
`ModuleWheelDamage`. These modules cross-reference each other by position in the part's `MODULE` list
(`baseModuleIndex = 0` on 53 of 53 instances; `slaveModules = 8` on 5 deployments).

`deployedPosition` against the clip's direction:

| Part | Clip | `deployedPosition` | Model stored at (§4) |
|---|---|---|---|
| `landingLeg1`, `landingLeg1-2`, `miniLandingLeg` | `Deploy`, `newlandingleg`, `probeleg` | 1 | first key |
| `GearLarge`, `GearMedium`, `GearSmall`, `SmallGearBay` | `LandingGear*Deploy*` | 1 | **last key** (3 of 4; the 4th is mixed) |
| `roverWheelM1-F` | `RoverWheel_Stow` | **0** | first key |

**`[P]`: `deployedPosition` is the normalised clip time of the deployed state.** It is 1 on the seven parts
whose clip is named as deploying, and 0 on the one clip named as stowing (8 of 8 consistent). The stored pose
does **not** decide anything: legs are stored stowed and gear is stored deployed, under the same
`deployedPosition = 1`. **An engine must pose these parts by sampling the clip at the saved state, never by
trusting the model's stored transforms.**

---

### 3.3b Wheel steering speed limit: `steeringMaxAngleCurve` **[P]**

`ModuleWheelSteering` carries two curves. `steeringCurve` is a flat `20` at every speed on the TR-2L (`wheelMed`), and on
`roverWheelM1` too, so on its own it is no limit at all. `steeringMaxAngleCurve` is the speed limit: a fraction of
`steeringRange` (25 on the TR-2L) against ground speed, read from the install's TR-2L config as `1.0` at rest, `0.33` at
7.5 m/s and `0.12` at 20 m/s. The effective steer limit is `min(steeringCurve, steeringRange × steeringMaxAngleCurve(speed))`,
with the fraction clamped to 0 to 1. At 10 m/s that is about 5.7 degrees, not 20.

Until plan 1744 the sim never read `steeringMaxAngleCurve` (no use in `sim/` or `data/`). A full-lock 20 degree turn at 10 m/s
needs about 1.3 g of sideways grip, above the 0.8 g the tyres give, so the rover slid. With the cap the Crater Crawler
(`Ships/SPH`, ten TR-2L wheels) on the runway at 10 m/s holds a steer of 7.1 degrees (window 6.4 to 7.8, speed falling to
8.3 m/s) and yaws at -22.1 deg/s against a two-axle Ackermann of 23.6 deg/s (outer axles 5.35 m apart), with 0.33 g
sustained lateral. Before the cap the same run steered 20.0 degrees and yawed -28.7 deg/s at a 53 deg/s Ackermann, with the
speed falling to 6.8 m/s. **[P]:** the curve values are read from one wheel's config and the speed reached in one run; the
roverWheelM1 curve (if any) is not checked, and the Ackermann check is a two-axle reading of a five-axle layout.

### 3.6 Launch clamps — module keys and named transforms **[C for presence; [H] for roles]**

Census 2026-10-08 (plan 078, `PeriapsisHarness.LaunchClampCensus`, the part catalogue plus each part's loaded
template model): **1 of 1** part carrying a `LaunchClamp` module names all five keys, and **5 of 5** named
transforms resolve in its model:

| Key | Value (loader must byte-match) | In the model |
|---|---|---|
| `anim_decouple_name` | `launchclamp` | clip name |
| `trf_animationRoot_name` | `launchclamp` | depth 1, the model root's child |
| `trf_anchor_name` | `obj_ground` | depth 2, child of `launchclamp` |
| `trf_towerPivot_name` | `obj_girdercap` | depth 2, child of `launchclamp` |
| `trf_towerStretch_name` | `obj_girder` | depth 3, child of `obj_girdercap` |

> **Correction (2026-10-08, plan 079).** These rows first read "depth 3, under `base`", "depth 4, child of
> `obj_ground`" and "depth 5". That tree came from a loader that read tag-8 `N == 0` renderers as 16 bytes
> (`02` §8.8.1 says 12). The extra word was each object's tag-1 close marker, so `base` was never closed and
> everything after it nested beneath it. The clip itself contradicts the old tree: its curves target `clamp`
> and `hosebonemid` as **direct** children of its owner `launchclamp` (2 of 2). The census counted transforms by
> name, so presence is unaffected; only the depth column changes.

The corrected tree under `launchclamp`, in file order:

- `base`, a leaf;
- `clamp` (with child `hosebone`);
- `hose`;
- `hosebonebase`;
- `hosebonemid`;
- `obj_ground` (with child `obj_ground_mesh`);
- `obj_girdercap` (with children `obj_girder` → `obj_girder_mesh`, and `obj_girdercap_mesh`).

The keys are read by `data/Parts/LaunchClampData.cs`. A denominator of 1 means that "every clamp has these" is
not evidence of a rule. A modded clamp may name different transforms, which is why the names are data and not
constants.

**Roles [P]** (plan 079): measured on the rendered model with the corrected tree, against the owner's visual
reference. The geometry, in the part frame:

- **Head** `base` at (0, 1.348, −1.116).
- **Arm** `clamp` runs horizontally along +Z from z ≈ −0.69 to a pad at z ≈ 0.88, at the `node_attach` point
  (0, 1.354, 0.807). The pad meets the hull there.
- **Tower column** at x 0, z −0.95, all vertical:
  - `obj_girdercap_mesh` is the 0.6 m cap from y 0.66 to 1.25, under the head;
  - `obj_girder` is the truss, whose mesh hangs 2.54 m along its local −Y from its origin at y 0.66;
  - `obj_ground` is the anchor box, from y −3.75 to −1.59.

The presenter keeps the truss origin where the model puts it. It turns the truss onto radial up and scales it
to reach the ground; that was measured live at 4.44 m (×1.747) and 5.47 m (×2.154) above the pad.

**Node direction.** `node_attach` points away from the hull for this part. In stock craft it points outward
from the parent in 23 of 23 unambiguous placements, of 33. Radial decouplers and struts point inward (27/29,
13/13, 8/8, 70/103).

## 4. Which clip key the stored model matches **[C for the counts]**

For each clip, every transform curve whose target name is unique in its file was compared with the stored local
transform (tolerance 1e-3, quaternion sign folded):

| Stored transforms equal | Clips |
|---|---|
| the **first** key | 59 |
| the **last** key | 11 |
| neither | 19 |
| mixed | 4 |
| no discriminating transform curve (material/component-only clips, or every curve constant) | 99 |

- **First key, i.e. stored stowed:** all 9 deployable solar panels (8 cleanly; `bigsolarpanel` mixed: 1 first,
  1 neither, 28 both, 10 ambiguous), all antennas, all three radiators, the three landing legs, both v2 service
  bays, the science instruments.
- **Last key:** the three larger gears, the inflatable heat shield, the Mk2 and Mk3 cargo bays, and
  `TurboJetNozzleWet`.
- **Neither:** idle and running loops (`*Idle`, `*_running`, `Drill`) and the parachute canopy clips. These start
  from a pose the deploy clip leaves them in, not from the stored pose.

**Consequence `[P]`:** the stored pose is whatever the artist saved, with no single convention. A loader that
shows an un-animated model will display some parts deployed (the gear, the cargo bays) and most stowed. Posing
from clip and saved state (§3.3) is the only rule that is right for all of them.

### 3.4 Deploy clip target paths resolve under their chunk owner **[C]**

Docs/02 §8.9 states curve target paths are relative to the object that carries the animation chunk. With the
owner path now tracked (Block A, `ModelAnimation.OwnerPath`), every curve target path of every deploy clip was
checked against the file's object tree:

| Outcome | Curves |
|---|---|
| Resolves strictly under the owner | 4,243 |
| Empty path (self-reference to the owner) | 110 (92 transform, 18 material) |
| Does not resolve strictly; resolves by leaf name | 10 (`largeSolarPanel` `bigsolarpanel` clip, target `mount`) |

**4,353 of 4,363** transform curves in deploy clips resolve under their animation chunk owner (99.8%). The 10
exceptions are on one part (`largeSolarPanel`) where the clip's owner is `largeSolarPanel/sunPivot/panel` but
the target `mount` is a sibling under `sunPivot`, not a child of `panel`. The leaf name is unique in the file
and the curve resolves by name match. This is consistent with docs/02 §8.9's 62 paths in 6 files that disagree
with the tree.

### 3.5 Deploy/wheel transform overlap on landing legs **[C]**

For the three landing legs, the deploy clip and the wheel modules' named transforms
(`suspensionTransformName`, `caliperTransformName`, `wheelTransformName`) were compared:

| Part | Deploy clip | Shared transform | Wheel module key |
|---|---|---|---|
| `landingLeg1` | `Deploy` | `Piston` | `suspensionTransformName` |
| `landingLeg1-2` | `newlandingleg` | `piston` | `suspensionTransformName` |
| `miniLandingLeg` | `probeleg` | `leg` | `wheelTransformName` |

Three of three legs share at least one transform between the deploy clip and a wheel module. The deploy pose
must be applied first, and the wheel's procedural offsets (suspension compression, steering) on top. The five
wheeled gear parts (`GearLarge`, `GearMedium`, `GearSmall`, `SmallGearBay`, `roverWheelM1-F`) have no overlap:
their deploy clips animate different transforms than the wheel modules reference.

---

## 5. Measurements

| Quantity | Value |
|---|---|
| `.mu` files / with tag 2 / tag-2 chunks / clips / curves | 702 / 152 / 161 / 192 / 13,098 |
| Chunks whose raw blocks were re-read and re-verified | 161 of 161 |
| Curve word 0 partitions the property strings | 13,098 of 13,098 |
| Curve words 1, 2 = `8, 8` | 13,098 of 13,098 |
| Clip word 6 = 0 / 1 / 2 | 140 / 49 / 3 |
| Clip references resolving strictly | 159 of 191 (all 32 misses classified, §2.2) |
| Transform-name references resolving | 172 of 172 |
| Parts whose `mesh` does not resolve / with exactly one `.mu` in the directory | 14 / 14 of 14 |
| Solar panels: deployable ⇔ `animationName` | 11 of 11 |
| Antenna and radiator parts whose deploy clip animates `pivotName` | 9 of 9 |
| `deployedPosition` consistent with clip direction | 8 of 8 |
| Deploy-clip transform curves resolving under their chunk owner | 4,353 of 4,363 (§3.4) |
| Landing legs with deploy/wheel transform overlap | 3 of 3 (§3.5) |

---

## 6. Open questions

1. **Which transform a deployable solar panel's sun tracking rotates.** No `pivotName` is set on 9 of 9, so the
   default name is not in the data. Candidates from `breakName` (`sunPivot`, `sunParent`) are suggestive only.
   **Answered 2026-10-07 (plan 076), `[P]`:** every one of the 9 deployable panels has a transform named
   `sunPivot` (9 of 9; its depth in the hierarchy differs per part). Rotating it about its **local Y** turns the
   panel about its arm/boom with the base fixed, on 9 of 9; local X tilts the panel across the arm and local Z
   spins it in its own plane (both checked on `solarPanelOX10C`). Other candidates move the base or a single
   leaf (`sunParent`, `rootHinge` about X, `Panel_*`). Evidence: `PeriapsisHarness.DumpPanelPivotCandidates` and
   `SweepPanelPivot` contact sheets, judged by the owner. `[P]`, not `[C]`: the evidence is visual, not a
   byte-level rule; `breakName` names `sunPivot` on only 1 of 9, so it is not the source of the name.
   **Facing axis, 2026-10-07 (plan 076 review), `[P]`:** a panel faces its **part +Z**. On 6 of 6 fixed
   (non-deployable) panels across two stock craft, part +Z pointed straight out from the surface the panel is
   mounted on, while part +Y ran along it; generation computed with +Z follows the sun through a pad day/night
   sweep (`PeriapsisHarness.EcSunSweep`, `DescribeEc`). The sim tracks about part +Y with the panel facing part +Z
   at angle 0 (`ElectricalSystem.TrackingPanelAxisLocal` / `TrackingPanelFacingLocal`), assuming the `sunPivot`
   frame is aligned with the part frame — `[H]` until the presenter renders the sim's angle and the two agree.
2. **Curve words 1–2 (`8, 8`) and keyframe `tangentMode`.** They are constant or ignorable in the corpus, so not
   decodable from it.
3. **Clip word 6 = `1`** — `[H]`; see §1.2.
4. **What happens when a module's clip is missing** (§2.2, 11 parts). `[H]`: only the visual is lost.
5. **The several-`.mu` case of §2.3's fallback** — it never occurs in the corpus.

---

## 7. Tooling

```
dotnet run --project docs/analysis-tools/animcensus -- <GameData-path> <clips.jsonl> <objects.jsonl>
python docs/analysis-tools/animcfgbind.py  <GameData-path> <clips.jsonl> <objects.jsonl>   # §2.1–2.3
python docs/analysis-tools/animtrfcheck.py <GameData-path> <clips.jsonl> <objects.jsonl>   # §2.4, §3.2
python docs/analysis-tools/animrestpose.py <clips.jsonl> <objects.jsonl>                   # §4
python docs/analysis-tools/animanchor.py   <GameData-path> <clips.jsonl> <objects.jsonl>   # §3.4, §3.5
```

`animcensus` writes one JSON object per clip, carrying the decoded curves plus the raw clip block and per-curve
block, and one per `.mu` with its object names and local transforms. The Python scripts read those files and
print distributions with denominators.
