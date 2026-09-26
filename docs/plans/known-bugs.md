# Known bugs and deferred issues

Collected during implementation. Each entry names the plan/feature, the symptom, and any
diagnosis so far. Fix or triage when the relevant area is next touched.

Entries are marked with how much confidence to place in them:

- **[verified]** — read in the code, or observed in a log/profile during the session that recorded it.
- **[reported]** — carried from a plan doc or a sweep; plausible and cited, but not independently
  re-confirmed here. Verify before acting.
- **[blocked]** — diagnosed, but the fix needs information nobody has measured yet.

---

## Open

### Ascent drag several times too high — [verified], fixed in 048; small altitude residual

**Found in 047** (flight-log.csv of `launch.craft`, straight up, full throttle, stock atmosphere).
Burn time (58.4 s) and thrust vs pressure (168.5 → 208.9 kN) now match the reference; the craft still
ends at 831 m/s / 20.9 km at flameout vs ~1950 m/s / ~45 km. Drag is ~half the thrust for most of the
burn: 32 kN at 171 m/s/1.1 km, 117 kN at 334 m/s/5.8 km, ~96 kN at 828 m/s/20.8 km — implied CdA
≈ 2–4 m² for a 1.25 m stack.

**Cause (048, measured with `Headless --drag-breakdown`):**
1. Attached faces were not occluded: every part's cube was scored in isolation, so the interior end
   faces made full drag. Dominant.
2. **Frame error in `VesselAeroSampler` (found from the first 048 Editor flight, dominant).**
   Body-frame part poses are conjugated into the body basis (`AssemblyToBodyOrientation`,
   q' = B q B⁻¹), so an identity stack part stays identity, but the cube's faces are in the part's
   own axes (+Y = stack axis). Flight along the nose (body +Z) was sampled as part +Z: every stack
   part met the air with a side face. Drag was then about 3.3 m² whichever way the air came from
   and whether or not end faces were occluded. The first 048 flight (with occlusion) was identical
   to 047: 122 kN at 328 m/s / 6 km, 760 m/s at flameout. Fixed by applying B⁻¹ to the part-frame
   velocity and B to the cube's force and torque.
3. Parts with no `Default` cube made no drag at all. 153 of 491 resolved part entries have no
   `Default` cube (the plan's 163 of 505 counted `PartDatabase.cfg` URLs, including 8 with no cube).
   This hid the `launch.craft` engine, which offset part of cause 1.

`launch.craft` whole-vessel CdA, flow nose-first along +Y, ρ = 0.5:

| Mach | 047 flight (no occlusion, engine missing) | Occluded, all parts (048) |
|---|---|---|
| 0.5 | 3.81 m² | 1.39 m² |
| 1.05 | 3.26 m² | 0.30 m² |
| 2 | 3.55 m² | 0.17 m² |

**Fix (plan 048):** `DragOcclusion.Compute` reduces facing faces per stack contact, and the
attaching face per surface contact. `DragCubeLabelChoice` picks a cube for parts with no `Default`.
Both are wired into `DemoFreePlaySession` (rebuilt when the vessel's part list changes) and Headless
`--attitude`. Attach links are kept in flight saves.

**Headless reproduction of the Editor session** (same `DemoFreePlaySession.Create` inputs, stock
bodies and atmosphere from the install, full throttle straight up), after all three fixes:

| t | alt | surface speed | drag | CdA |
|---|---|---|---|---|
| 20 s | 3.3 km | 342 m/s (M 1.05) | 12.8 kN | 0.25 m² |
| 40 s | 15.4 km | 926 m/s | 8.0 kN | 0.07 m² |
| 60 s (≈ flameout) | 43.2 km | 1845 m/s | 2.3 kN | 0.08 m² |

Before the frame fix the same reproduction matched the Editor log exactly (122 kN at 327 m/s).
Flameout ≈ 1845 m/s surface (≈ 2020 m/s orbital) and 43 km, against ~1950 m/s / ~45 km: within
10 % either way.

**Editor F6 flight after the fix** (`launch.craft`, straight up, full throttle): burn 58.4 s, drag
12.2 kN at 344 m/s / 3.4 km (047: 117 kN at 334 m/s), flameout 1863 m/s surface (1868 m/s orbital)
at 40.4 km. Speed is 4.4 % under the ~1950 m/s reference; altitude is 10.2 % under ~45 km, just
outside the plan's 10 %.

**Residual (open):** a flameout altitude about 4.6 km low at nearly the right speed. The reference
figures are approximate (~), so this may be within their own uncertainty. Candidates, none measured:
drag area in the first 20 s (0.4–0.6 m² below Mach 0.8, where the stack is slow and drag matters
most for altitude), the reference's exact launch conditions, or gravity/thrust detail. Get an exact
reference altitude/speed-vs-time trace before tuning anything.

### Lifting-surface sampling had the same frame error — [verified, fixed in 049; flight check pending]

`VesselAeroSampler`'s lifting-surface path used `partToVessel.Rotate(UnitY)` as the surface normal
and `ComputeAngleOfAttack` used part +X as chord / +Z as normal — neither composed through
`AssemblyToBodyBasis`, and the normal axis (Y) disagreed with the corpus evidence (Z for 58 of 66
lifting parts). Fixed in plan 049: normal = `partToVessel.Rotate(B.Rotate(UnitZ))`, sin α = v̂ · n̂,
chord axis dropped. Lift opposes the flow's normal component (stabilising for fins).

The "8 of 66 with their broad face on Y" (pods/heat shields) turned out not to be a limitation: those
modules declare their own axis (`transformDir = Y`, `transformSign = -1`), curve set
(`CapsuleBottom`) and a node that must be free (`bottom`). 049 reads all three. Without that, the
pod on the finned `launch.craft` produced destabilising lift once the lift scale was corrected
(below), even though its bottom node carries the tank.

### Lifting-surface lift magnitude looked one to two orders too small — [measured; changed in 049 as [H]]

Finned `launch.craft` (4 × `basicFin`), headless, q = 18.0 kPa, AoA ≈ 31°: vessel lift **105 N**
against 34.4 kN drag. A flat plate of 0.12 m² at that angle would make roughly 2 kN per fin. Fin
stability in flight comes entirely from the fins' drag cubes (lift on vs off: AoA 1.0° vs 0.9° at
16 s).

The code follows `Physics.cfg`'s own description (Cl × liftMach × q × wing area × `liftMultiplier`
= 0.036), and the result does not depend on kPa/kN units. Two readings of the data are unsettled:
- **Area.** `deflectionLiftCoeff` is used as area, but the part files' comments pair it with an
  area 3.3–3.5× larger (0.12 ↔ 0.42 m², 7.8 ↔ 27.41 m², 5.0 ↔ 16.5 m²; docs/09 records both
  without reconciling them).
- **Scale.** Even ×3.5 leaves a fin at a few hundred newtons. `bodyLiftMultiplier = 18` against
  `liftMultiplier = 0.036` (×500) suggests the two are applied to differently scaled inputs.

**Changed in 049 (user-supplied public description of the game's lift, plus the part-file area
comments):** area = 3.51 × `deflectionLiftCoeff` (`[P]`) and no `liftMultiplier` on lift (`[H]`).
The fins now make flat-plate-scale lift and damp a pitch disturbance clearly faster than their drag
alone (task doc, Block 3). **Still open:** confirm the scale against a stock-UI lift readout for
one surface at a stated speed and AoA; `liftDragMultiplier` on induced drag is the same question.

### Body lift from drag cubes not implemented — [design gap, 049]

`Physics.cfg` ships a `BodyLift` curve set and `bodyLiftMultiplier = 18` ("lift from
non-lifting/control-surface parts"), and the user reports that bodies do lift in the reference game.
`DragCubeSampler` produces pure drag. Tanks, fuselages and nose cones therefore make no lift.
Needed for spaceplanes and for realistic high-AoA rocket behaviour. Own plan.

### Lift stall angle — [observation, 049]

The user reports lift peaking and falling off between 15° and 20° in the reference game. The shipped
`Default` lift curve peaks at sin α = 0.5 (30°, Cl 0.90), and the sampler evaluates it directly. If
the stall is earlier in the game, some step between AoA and the curve differs from this reading.
Needs a measurement, not a curve edit.

### Rotor/propeller blades make no lift — [design gap, 049]

6 stock blades name `liftingSurfaceCurve = Custom` with inline curves. The reader keeps the name and
the sampler skips surfaces whose curve set `Physics.cfg` does not define, so these make no lift.

**Follow-up (not in 049):** no mid-air spawn for a glider lift-vs-weight test. File for when an
air-spawn point exists.

### Drag-cube label ignores deployment state — [design gap, 048]

Parts whose cubes are deployment states (`RETRACTED;EXTENDED_A;…`, `A;B`, `0;1`, …) always use one
fixed label: the retracted/packed one if there is one, otherwise the first stored label. That applies
to 89 of 491 resolved part entries. Deployed solar panels, antennas, gear and similar keep their
stowed drag. `Fairing;Clean` is handled: `Fairing` when a part hangs off the fairing node, else
`Clean`. Fix when parts have animation/deploy state in the sim.

**Narrowed by plan 050:** the five `ModuleParachute` parts now fly the cube of their deployment state
(`PACKED` / `SEMIDEPLOYED` / `DEPLOYED`, blended across transitions) through
`VesselDragOcclusion.CubeOverrides`. Everything else in the 89 is still open.

### Chute landing speed may be too high — [open question, 050]

With the shipped cubes read as they are for every other part, a Mk1 pod + Mk16-XL (1.1 t) lands at
14.0 m/s (Headless reproduction; `DEPLOYED` drag area 93.7 m², see `docs/09` §1.4.4b). Plan 050
expected ~8 m/s, but only from an arithmetic slip, not from a reference. If a stock descent-rate
reading for the same craft is lower, the gap is a drag scale in the cube path at low Mach (the 048
ascent, at Mach ~1, matched its reference within 5 %), not a chute bug.

### Chute canopy not drawn — [deferred, 050]

The sim deploys chutes; Unity draws the part's packed model throughout. No canopy mesh or animation.

### Flight HUD shows engine stages only — [design gap, 046; seen in 050 Editor flight]

The flight HUD's stage panel (`FlightHud.UpdateStageEngines`, fed by `ActiveEngines.StageStatuses`)
lists one row per stage **that has an engine**. `StageStatuses` skips every non-engine part, so a
stage holding only a chute or only a decoupler has no row, and the player cannot see what the next
Space press will fire. Staging itself is unaffected: the stage counter still steps through those
stages (050 Editor flight: the chute staged and deployed correctly with no row shown). Fix: a
stage-stack snapshot of every stageable part per stage (engines, decouplers, chutes; the editor's
`PartStagingEligibility` already classifies them), with the engine fuel bar kept as a detail of
engine rows.

### Chute heating and destruction not modelled — [deferred, 050]

`chuteMaxTemp`, `machHeatMultBase` and the other heat keys are not read. A chute opened at any speed
survives.

### Chute state not saved — [deferred, 050]

`ParachuteState` lives only in the session. A flight save/load returns every chute to `Stowed`, and
so does switching away from a vessel and back: the session tracks the active vessel's chutes only, so
chutes on a separated vessel do not open either.

### Periapsis editor writes non-stock `attN` — [verified, 048]

`EditorAssemblyDraftCraftWriter` writes `attN = <parent's node key>,<parent>` on the child only. Stock
craft files write `<own short node id>,<other part>` on both parts of a contact (`bottom,…` /
`top,…`). Drag occlusion is written to handle both conventions (it picks the face from geometry, not
from the key). Parent detection now comes from `link` lines, which both writers emit. Anything else
that reads a node key from `attN` must allow for both conventions, or the writer should switch to the
stock one.

### Surface render jitter at `Factor == 1` — float32 quantum at body-radius distance — [verified]

**Own feature, deliberately deferred out of 039.** 039's subject is rover driving, which works; this
is a rendering-architecture problem that predates it and outlives it. Pick it up as its own plan
(next free number) rather than reopening 039.

**Symptom.** With a single part parked on the runway in flight view, the craft and the ground
visibly shake. Not a physics bug — the sim is stable. Confirmed by measurement, not inspection:
a 90-frame recorder over the live scene, `Factor` pinned at 1 throughout.

**Two independent mechanisms, both float32 precision at ~600,000 display units.**

At `Factor == 1` the home body's mesh centre sits one body radius — measured **600,118** display
units — from the scene origin, because the camera origin is a craft standing on that surface.
float32 ULP at 600,118 is **0.0625 m**. Every measured jitter amplitude is exactly 1–2 of those
quanta, which is what identifies this as quantization rather than drift:

| Quantity | Measured range | In ULPs |
|---|---|---|
| vessel absolute position | 0.0699 | 1 |
| vessel ↔ space-centre site | 0.125 | 2 |
| vessel ↔ runway | 0.0625 | 1 |

1. **Placing surface objects through the body transform.** `BodyRenderer.TryPlaceOnBody` runs
   `BodyFixedToMeshLocal` → `TransformPoint` → `InverseTransformPoint`. The first of those casts a
   ~600,000 **metre** body-fixed vector to float32 as its opening operation; the other two run at
   the same magnitude. The space-centre site was worse: parented under the body mesh, its small
   world position (~1,394) is produced by *cancelling* two ~600,000-magnitude float32 vectors, so
   it inherited the full 6.25 cm quantum despite its own tiny magnitude.

2. **A lossy Kepler round-trip feeding the display origin.** `DemoFreePlayHost.SnapshotVesselInertial`
   called `SimPresentationAdapter.VesselInertialPosition` → `RailsVessel.InertialState` →
   `TwoBody.StateFromElements`. For a landed craft those elements are re-derived from the pinned
   physics state *every frame* (`PinToRadius` → `CommitFlightToWorld` → `ToRails` →
   `ElementsFromState`), and the pinned direction itself wobbles, so `state → elements → state`
   returns a different answer each frame. That value becomes `InterpolatedOrigin` /
   `CameraOriginInertial`. The craft hides it — in craft focus it is drawn at `vesselPos − origin`
   with both operands from one snapshot, so the noise cancels exactly — but every body mesh is drawn
   at `(stableBodyPos − noisyOrigin) × Factor` and inherits it wholesale.

**Fixed on branch `039-ksc-site-flatten`, verified by re-measurement.**

| Fix | Effect |
|---|---|
| Landed craft use the double-precision `(sim − origin) × Factor` path instead of `TryPlaceOnBody`; dead `TryAttachLanded*` removed (`PartVesselRenderer.PoseRoot`) | vessel range **0.0699 → 2.8e-08** |
| Snapshot reads `PrimaryPhysics.Position + bodyCentre` for the primary instead of the rails round-trip (`DemoFreePlayHost.VesselInertialForSnapshot`) | removes the noise from the origin |
| Space-centre anchor reparented from the body mesh to `SimHost`, positioned per-frame in double via `RefreshKscAnchorPlacement`; rotation still taken from the body spin transform | site/runway stable |

Confirmed in the Editor by the user: craft and runway no longer jitter, space centre looks correct.
The scale chain is unaffected — `FitWorldScale` / `MetresToSiteLocal` / the pad-marker anchoring are
all written relative to `lossyScale`, so they self-adapt; the before/after algebra gives identical
world scale and marker offset.

**Regression caught while doing this:** `SpaceCenterController.TryAttachSiteRoot` gated its build on
`anchorPos.sqrMagnitude < 1e-6f`. The anchor is camera-relative now and legitimately sits at ≈0, so
that guard would have hung the site build forever. Replaced with an explicit
`DemoFreePlayHost.KscAnchorPlaced` flag.

**Still open: the body mesh itself jitters, visible at the runway edge.** Stable pavement now sits
against wobbling terrain. This one is *not* fixable by better arithmetic. The body's display
position is `(bodyCentre − origin) × Factor`, which for a craft pinned at body-fixed point `P`
equals `−ToInertial(P, theta)` — magnitude 600,118, rotating with the body at ~175 m/s, i.e.
**~2.9 m per frame**. The mesh's own spin cancels the smooth part of that motion, which is why the
ground looks static, but it cannot cancel the quantization residual, so the surface re-snaps across
the 6.25 cm grid dozens of times per frame.

The deeper constraint: at `Factor == 1` the ground under the camera is rendered as
`(−600,000) + (+600,000)` inside the GPU's float32 vertex transform. A 1:1 body-radius sphere can
never have a surface finer than 6.25 cm there, however precisely the inputs were computed.

**Proposed solution — body-fixed display frame in surface mode.** Project through
`BodyFixedFrame.FromInertial(offset, theta)` before the `× Factor` cast. The body centre then
projects to exactly `−P × Factor`, a **constant**, so its float32 value never changes: the
quantization becomes static instead of time-varying, and static quantization is invisible. Craft,
runway and site are all fixed in body-fixed coordinates too, so everything near the camera becomes
genuinely stationary. Distant bodies appear to rotate once per sidereal day — which is what the sky
actually does from the surface. Stays inside the existing architecture: still full-double, still one
float cast, just a rotating reference frame for the final projection.

Two cautions for whoever picks this up:

- **The frame must be applied consistently** — bodies, vessels, the site, orbit lines, markers,
  labels, node arrows, camera up-vectors. Miss one call site and that object visibly rotates out of
  sync with the ground. Inventory the `SimToDisplay` / `GetBodyDisplayPosition` /
  `GetVesselDisplayPosition` call sites before starting.
- **The surface↔orbital transition** needs care to avoid a visible snap, and `BodyRenderer`
  currently hard-sets `localRotation = Quaternion.identity` with sidereal spin on a `Spin` child,
  which must not double-apply once the display frame carries the rotation.

**Rejected alternative.** Camera-relative rendering (split the centre into a hi/lo float pair and do
the subtraction in the vertex shader — what Cesium and HDRP do) solves it more thoroughly and would
give true sub-centimetre terrain, but needs a custom body shader and bypasses Unity's transform for
the body. Bigger deviation from how this codebase works; reconsider only if sub-centimetre absolute
accuracy is ever required rather than mere stability.

**Also note, unrelated to jitter but found while tracing it:** the interpolation in
`DisplayScale.InitializeInterpolation` is degenerate. `DemoFreePlayHost` passes
`stepDt = Session.UniversalTime - prevUt` and `currUt = Session.UniversalTime`, so
`fraction = (currUt − prevUt) / stepDt` is **always exactly 1.0** and `MixSnapshots` always returns
`curr`. The whole prev/curr mixing machinery is dead weight as currently wired. Harmless, but do not
assume interpolation is smoothing anything.

#### Implementation inventory (surveyed, so the next pass does not have to re-derive it)

`docs/19-camera-and-origin-contracts.md` §4 already anticipates this and calls it *"the structural
fix, not a tuning problem"*. Read that first.

**Good news — the projection surface is narrow.** Exactly **three** sites perform the
`(float)(x * Factor)` cast: `DisplayScale.SimToDisplay(Vec3)` (L69–75),
`GetBodyDisplayPosition` (L140–144), `GetVesselDisplayPosition` (L241–245). Everything else routes
through `SimToDisplay`. A body-fixed variant added at those three points covers nearly all of it.

**The frame pair already matches.** `BodyFixedFrame.ToInertial` uses `R_z(−θ)` *specifically* so a
body-fixed surface point stays under the same texel as `BodyRenderer`'s Unity yaw
`Euler(0, θ, 0)` after the Y↔Z swap — documented at `sim/Frames/BodyFixedFrame.cs:114-118`. So the
sim-side rotation and the existing mesh spin are a matched pair by construction; no new sign
convention is needed.

**The gate already exists.** `DemoFreePlaySession.EffectiveViewMode` (L652–661) resolves
`Auto → Rover` (if `_isGroundedAndWheeled`) `→ Surface` (if `PrimaryUsesRadialCameraUp()`) `→ Orbit`
per frame. `FlightViewMode.Surface`/`.Rover` is the ready-made signal; do not invent a new mode
concept.

**Orbit lines are mostly already suppressed.** A landed or crashed primary draws no orbit line, no
SOI patch and no Pe/Ap markers (`OrbitLineRenderer.UpdateVesselOrbits` L1211–1223), and body orbit
lines are all off at `BodyLodTier.Close`, which is what surface range resolves to. The **one**
orbit-family path not gated is the manoeuvre ghost / chained preview (`UpdatePrimaryGhostLine`,
gated only on `ManoeuvrePlan.Count == 0`) — that still draws in surface mode if a plan exists.

**Precedent already in-tree.** `FlightGroundCollider` (plan 039d) is a body-fixed local frame,
recentred as the vessel drifts, at true metre scale and deliberately exempt from `WorldScale.Factor`.
`SurfaceModeController` (EVA, `G` key) solves the same problem by swapping the whole scene and
suspending the solar-system renderers — different mechanism, not the flight case, but worth reading
for what it chose and why.

**Risks, in descending order of how badly they bite:**

1. **θ precision — the subtle one.** `RenderBodySnapshot.RotationAngle` is a **`float`**
   (`sim/Presentation/RenderFrameSnapshot.cs:11,37`, populated at `SimPresentationAdapter.cs:47`),
   and `BodyRenderer.cs:1023` consumes that float for the mesh spin. θ grows unbounded
   (`θ₀ + 2π·t/T`); at UT ≈ 1e6 s with T ≈ 21600 s, θ ≈ 291 rad, where float32 ULP is ~2e-5 rad ≈
   **12 m of arc at 600 km**. If the display frame's rotation comes from that float while its
   projection comes from `RotationAngleAt(ut)` in double, the two disagree by metres — a worse
   jitter than the one being fixed. **One θ source, in double, for both.**
2. **`PlaceholderRenderer.TryAttachLanded` still uses the lossy path.** L98–115 places a landed
   placeholder vessel via `BodyRenderer.TryPlaceOnBody` → `TransformPoint` on the `Spin` transform
   (~1.2e6 scale at a ~600,000 offset) — the exact mechanism just removed from
   `PartVesselRenderer.PoseRoot`. The two renderers are mutually exclusive, so this only shows when
   part meshes fail to load, but it is the same bug left in place. **This one is actionable now,
   independently of the body-fixed frame.**
3. **The anchor's rotation and position come from different sources.**
   `DemoFreePlayHost.cs:1988–1989` sets position from the double projection but rotation from
   `_kscAnchorBodySpin.rotation` (a float32 transform read-back), with `_kscAnchorSurfaceAlign`
   baked at `PlaceKscAnchor` time from `BodyFixedToMeshLocal` output. If `Spin` stops carrying the
   body's rotation in surface mode, this must be re-derived or the whole space-centre site rotates
   off the ground — and `HubCameraOrbit` reads `_target.up`/`_target.rotation` from that same
   anchor.
4. **`skyPull` mutates the projected body centre** (`BodyRenderer.cs:983–991`, rescaling when past
   0.85 × farClip). The whole premise is that the body centre becomes *constant*; this is a live
   branch that would silently relocate it.
5. **Two different origin-selection rules in one file.** `GetBodyDisplayPosition` re-resolves the
   effective origin as `posSource == InterpolatedPositions && InterpolatedOrigin.HasValue`
   (L133–136); `GetVesselDisplayPosition` uses plain `InterpolatedOrigin ?? origin` (L241). Also,
   θ must be sampled at a time consistent with whichever snapshot the positions came from — the
   interpolated body positions are a prev/curr *mix* while `RotationAngleAt(ut)` is a single UT.
   Moot today only because the interpolation is degenerate (above); it bites the moment that is
   fixed.
6. **`Rover` vs `Surface` asymmetry.** `TryRadialCameraUp` accepts both (`SolarSystemCamera.cs:696–697`)
   but `FlightGroundCollider` accepts only `Rover` (`:104`); the correction note at
   `SolarSystemCamera.cs:675–682` records that excluding Rover from the camera was itself a bug.
   Whichever predicate gates the display frame, this is a live trap.
7. **Size exaggeration assumes an inertial body centre.** `BodyRenderer.cs:1000–1023` derives
   `sizeTier` from `cameraDistance < trueDisplayRadius * 2f` and scales `Spin` by
   `exaggeratedRadius * 2f`. Not verified at exactly 1:1 — if the mesh is exaggerated at all in
   surface mode, terrain relief will not match `FlightGroundCollider`'s true-metre patch.
8. **Eight independent copies of the Y↔Z swap**, none shared: `DisplayScale` ×3,
   `SurfaceModeController.SimToUnity`, `FlightGroundCollider.SimToUnity`,
   `BodyRenderer.BodyFixedToMeshLocal`, `SolarSystemCamera.SimToUnityDir`,
   `BodyRenderer.TryInertialSunDirection`. Note `SimToDisplay(Vector3)` (L58) does **not** swap —
   callers pre-swap. A new body-fixed projection becomes the ninth unless this is consolidated first.
9. **Burn-arrow direction is derived by differencing two projections**
   (`OrbitLineRenderer.cs:779–789`, a 1000 m probe against a ~600,000-magnitude float32). Rotation
   is linear so it survives `FromInertial`, but it is the same cancellation class as risk 2.
10. **`SolarSystemCameraLateRig.cs` was not read.** Late-order camera rig in the same folder;
    check for a fourth camera-up derivation before finalising.

Also worth consolidating while in there: `PlaceholderRenderer` and `PartVesselRenderer` each carry
their own private `CameraLocalToDisplay` and `SimToUnityDir` — two copies of one convention that
must change together.

### Debug instrumentation left in shipped hot paths — [verified]

Investigation aids from three consecutive `debug:` commits (`3bcced2`, `00d92f6`, `992328b`) are
still in the tree. None is behind a flag. Cheapest real win on this list: no design questions, and
the loader cost is measurable.

| Location | Cost |
|---|---|
| `unity/…/PartRegistry.cs:132-166` | **Three** `GetComponentsInChildren<MeshFilter>()` calls plus an unconditional `Debug.Log` *per mesh filter*, on every part instantiation — the path that builds all 516 catalogue templates. One call is cache-miss-only; two run on every clone. |
| `unity/…/PartLoader.cs:232-239` | Per-mesh `Debug.Log` loop after every `BuildObjectHierarchy`. |
| `sim/Physics/FlightSession.cs:19` | `private static double _lastRcsDiagLogWall` — a **mutable static in the sim layer**, which is otherwise side-effect-free. |
| `sim/Physics/FlightSession.cs:741,783` | `System.Console.WriteLine` diagnostics in the physics step. |
| `sim/Presentation/DemoFreePlaySession.cs:1252-1270` | Four `Console.WriteLine` sites in RCS resolution. |
| `data/Scene/OrbitReader.cs:52-60`, `data/Scene/CelestialBodyReader.cs:76-80` | `Debug.WriteLine` per body, per scene load. |
| `unity/…/SpaceCenter/SpaceCenterController.cs:107-109` | Logs every 60 frames while waiting for anchor placement. |

**Latent bug inside the leftover diagnostic:** `_lastRcsDiagLogWall` is a single `static` field
shared as a throttle by two *independent* sites (`FlightSession.cs:738` and `:780`). Whichever fires
first suppresses the other for 0.5 s, so neither diagnostic can be relied on to have logged.

**Corroborated by direct observation, not just by reading:** every `dotnet test` run spams
`[RCS resolve] skipped: installRoot=<null>, entries=0` dozens of times (that is
`DemoFreePlaySession.cs:1270`), and the Editor console carries
`[PartRegistry] Template mesh 6: 'RCSthruster', 130 vertices` from `PartRegistry.cs:154`.

### Space-centre buildings and ground have no collision — [verified], expected for 036d

`docs/plans/036d-space-center-site-build.md` §"Not built": the 425 `MeshCollider`, 173 `BoxCollider`,
and 73 `CapsuleCollider` components on the 33 tier prefabs (`docs/17` §8.3) are not instantiated.
A vessel can fly through the assembly building. The plan is explicit that this is a known limitation
of the first iteration: *"Adding them is new reverse-engineering, not implementation."* Recorded here
so it is not diagnosed as a regression.

**Additional symptom (plan 041):** a wheeled rover parked on the KSC runway/surrounding terrain
does not sit — wheels slip and vehicle drifts freely as if in a bathtub, because the runway surface
beneath it has no collider. This affects rover behaviour identically to the buildings: the entire
site geometry (paved connectors, launchpad, runway, terrain splat meshes) is rendered but carries
zero colliders. Ground-level physics contacts land only on the terrain clipmap generated by
`BodyRenderer` (which *does* have collision via `FlightGroundCollider`), but that clipmap only covers
the immediate vicinity of the primary vessel's CoM and stops outside the space-centre footprint.
Until the 33 site prefabs get colliders, any craft within ~50 m of the hub will exhibit floaty/slidy
behaviour rather than firm grip. Not fixable without either decoding collider data from the
reference install or hand-authoring approximations. Deferred per the original plan scope.

### Untextured space-centre buildings — [reported], resolved by 036e/036f

Buildings render with a neutral grey tint pending texture decode and wiring. **Resolved:** 036e
decodes `m_SavedProperties` and binds building materials onto Standard; 036f maps the ground
planes' splat terrain materials (blend mask + near/far grass + tarmac, no `_MainTex`) onto the
project's own `Periapsis/GroundSplat` shader. Neither substitutes for an in-Editor visual sweep —
that remains a per-flight verification, per AGENTS.md.

### Launchpad ground size/user tweak reads asphalt as grass — [reported], cosmetic, diagnose with the
per-vertex mask probe

`036f` maps the launchpad ground's splat blend onto `Periapsis/GroundSplat`. Site size is now correct
("Size is perfect now. Grass looks fine") but the concrete/asphalt (runway + launchpad) also renders
as grass — the split mask says "grass" where it should say "tarmac". Flipping `_MaskChannel` on the
material default (R→G) produced **zero visual change**, which rules out a simple channel/polarity swap:
the two-blend split is stuck on grass regardless of which mask channel drives it.

Viable next diagnosis: sample the *raw* decompressed `_BlendMaskTexture` RGBA exactly at pad-region vs
grass-region UV1 coordinates (the GPU-decompress→ReadPixels probe path that produced the coherent
aerial plan). If every channel reads ~identically at both, the mask content itself does not encode
asphalt at the tarmac band and the fix moves off the shader onto mask authoring. Not a priority
tonight ("not a big deal right now"); deferred.

### Space-centre buildings rendered in bind pose — [reported], expected for 036d

12 facility prefabs carry `SkinnedMeshRenderer` components with `m_BindPose` element order undetermined
(`docs/14` §7.19.9, `docs/20` §12 item 7). They render in their rest pose rather than animated.
This is expected until skeletal animation is implemented.

### Hub camera has no ground clamp — [verified]

`unity/…/SpaceCenter/SpaceCenterController.cs:537-544`. `ClampCameraDistance` is a placeholder that
returns `currentDistance` unchanged, with the **only literal `TODO` in the entire `sim/` + `data/` +
`unity/Assets/Periapsis/` tree** sitting above it. The player can scroll the hub camera through and
under the ground. Deferred in `docs/plans/022b-space-center-site.md:4` and `docs/00-project-plan.md`
§7 (*"real terrain, hub-camera altitude clamp, and screen-size floor remain deferred"*).

### Atmospheric density profile is too fat at altitude — [blocked]

`sim/Aero/StockAtmosphere.cs:65` — `TopDensityFraction = 1.0 / 1000.0`. The code comment is candid
that this is *"a design choice, not a decoded stock value"*. Scale height is derived from it as
`H = atmosphereDepth / ln(1/TopDensityFraction)` = **10,134 m** for a 70 km atmosphere.

`docs/plans/027-ascent-controllability.md:268-296` measured the consequence: *"at 300+ m/s the craft
fights drag comparable to its own weight, which is why it reached only 367 m/s by 17 km."* Implied Cd
from the real drag cubes is 0.66–0.74 — sensible — so the fault is the density it multiplies, not the
cube data.

Blocked on `Q-16-pressure-model`, which needs the hydrostatic relation integrated against the
install's real temperature curve. That needs `docs/observations/QUEUE.md` **run**, which needs a
human at the reference install. No plan currently owns this — it is orphaned between 027 (closed)
and the observation queue (unrun). Also flagged at `docs/plans/019-atmosphere-and-drag.md:342` and
`docs/16-atmosphere-data.md` §6.1.

### Terrain elevation scale is short by roughly 2× — [blocked]

`elevation = texel/255 × A + B` gives the home body a 3,500 m peak against a publicly known
>6,700 m (`docs/plans/006-body-elevation-maps.md:242`, `:510`; `docs/14-planetary-scene-data.md` §8
item 12 calls it *"the single highest-value open item for close-range terrain"*). The shipped
scale/exaggeration values are placeholders — `docs/00-project-plan.md` §4.1 says so outright:
*"a placeholder pending that task, not a final answer."* Downstream: a character near the real peak
stands on ground that reads lower and smoother than it should
(`docs/plans/007-surface-character-and-gravity.md:266`).

Blocked on a texel-to-metres behavioural observation. **Never cite the current formula as
reverse-engineered** — it is known to be short.

### Stability assist drifts under load — [reported], knowingly accepted

`docs/plans/027-ascent-controllability.md:262-265`: between ut 76 and 81.5 with **zero stick input**,
pitch fell 88.4° → 74.1° and omega X grew to −0.194 rad/s while using only 226–1,748 N·m of the
available 6,923. Called *"a real defect"* in the doc.

**Block 3b was declined on 2026-09-04** (`:298-302`): the player judged the 14° walk already fixed by
the aero-frame correction, so shortening `AttitudeHoldTimeConstantSeconds` was dropped. It stays
**1.0 s** (`sim/Physics/FlightControls.cs:252`). Drift under load is recorded as acceptable; stick
authority is unchanged. Re-open only if the drift becomes player-visible again — note the plan's
header still says "Status: DONE".

### Surface-mode slope grip does not hold — [reported], undiagnosed

`docs/plans/007-surface-character-and-gravity.md:272`. `SurfaceCharacter` cancels the tangential
component of `_fallVelocity` against the collision normal within `grippedSlopeLimitDegrees` (45°),
but confirmed-in-Editor testing still shows creep on shallow inclines. **Root cause never found.**
Candidates listed: `OnControllerColliderHit` reporting a normal from a different collision than the
grip check assumes; the two-`Move()`-call split reintroducing a small uncancelled slide; or the
per-step correction simply being too weak. Accepted for Milestone 1 and explicitly deprioritised by
the user. Future Enhancement 8 in the same file carries an unexecuted redesign.

### Manoeuvre ghost line: three visualisation faults — [reported], cosmetic

`docs/plans/023d-manoeuvre-nodes-task.md:94-122`, marked *"Not fixed. Both issues are cosmetic and
don't affect the actual manoeuvre execution."*

1. **Low poly at periapsis** — uniform sampling (2048 points over the full orbit) leaves low polygon
   density where the orbit moves fastest, so the line reads jagged near the node. *May have been
   partially addressed by the adaptive-sampling fix below — worth re-checking; the doc was never
   updated either way.*
2. **Line may pass through the planet** — the post-burn trajectory is drawn in the current SOI
   without accounting for the body's position at future times, so a low-periapsis transfer can draw
   straight through the world.
3. **Solar orbit shows a full orbit instead of the transfer arc** — after SOI exit the ghost line
   draws a complete heliocentric orbit from the exit point rather than just the arc, cluttering
   interplanetary transfers.

### Vessel–vessel collision is a bounding sphere, not part geometry — [reported]

`docs/plans/023c-docking-and-translation-rcs.md:138` and `sim/Physics/VesselActivationRanges.cs:8`
(*"collision used while more than one vessel is unpacked. **Not part colliders.**"*). Orbit
unpack/pack (200 m / 350 m) resolves sphere collisions, so two long docks can pass through each
other, or a small probe can bounce off a sphere far larger than the target's visible hull. Part mesh
colliders are Future Enhancement 1.

### Smaller code-level wrongness — [reported]

| Location | Issue |
|---|---|
| `unity/…/PartVesselRenderer.cs:813` | *"For now, just use the first jettison's first name"* — parts with multiple `ModuleJettison` blocks or multi-name fairings only toggle one shroud mesh. |
| `unity/…/SolarSystemCamera.cs:21` vs `:328` | Class doc says *"V is camera-up (do not bind here)"*; `:328` binds V to `Session.CycleViewMode`. Contract violated in code. Recorded as *"pre-existing and untouched"* in `docs/00-project-plan.md` §4.1. |
| `sim/Craft/EditorAssemblyDraftCraftWriter.cs:15,27-30,83` | `SizeStub = "1,1,1"` — every saved `.craft` carries a fabricated `size`; `missionFlag` and `vesselType` are stubs too. Breaks round-trip fidelity with the reference format. |
| `sim/Craft/EditorAssemblyDraft.cs:111` | Re-Root button is inert chrome — present in the strip, deliberately unimplemented (`docs/plans/017c-editor-offset-and-rotate.md:5`). |
| `unity/…/FolderPicker.cs:84` | Install-path browse silently fails on non-Windows platforms. |
| `unity/…/LoadingSceneManager.cs:95-106` | Loading-bar phase weights are a static apportionment, so the bar lies: cold decode is ~68 s, warm under 1 s. Driving weights from the previous run's measured durations is a recorded follow-up. |
| `docs/00-project-plan.md` §4.1 | Settings `TMP_Dropdown` popups are cloned inside the scroll viewport's `RectMask2D`, so Quality/VSync **may clip at some scroll positions**. `overrideSorting` fixes draw order, not geometric clipping. Unverified in-Editor. |
| `docs/00-project-plan.md` §4.1 | StartMenu scene does not yet contain `SettingsPaneUI`; `Periapsis/Build Scenes` needs a rerun. |
| `docs/02-mu-model-container.md` §10 item 5 | **182 of 680** non-uniformly-scaled `.mu` objects can be silently scaled along a permuted axis — two readings of the 11th transform float fit every byte and agree only where scale is uniform. No error is raised. |

### Manoeuvre plans are session-only — [reported]

`docs/plans/033-manoeuvre-node-editing.md` Future Enhancement 5: nodes are not persisted in the save
file, so the player loses the whole plan on save/load. Closest thing on this list to a defect rather
than a missing feature.

### Documentation status lines that contradict the code — [reported]

These mislead the next person triaging, which is its own kind of bug. Several read as undone work
that is actually done.

- `docs/plans/033-manoeuvre-node-editing-task.md:217` still lists "Vessel orbit line choppy during
  burns" under *Known issues (deferred)* — **fixed**, see below.
- `docs/00-project-plan.md` §4.1 claims `PartVesselRenderer` renders only `PartNames[0]` and that
  multi-part assembly is "not yet implemented". Stale: the file now has `_vesselChildren`,
  `RebuildChildren`, `ReposeChildren`, `CreatePartPlaceholder` and per-part CoM/CoT markers.
- `docs/00-project-plan.md` §8 (risk register) and §4.1 both cite "2 pre-existing
  `CoastingHoldTests` failures" as unrelated noise — **fixed** (they were a missing corpus guard),
  and the suite is green.
- `docs/plans/026-control-authority-saturation.md:3` says "Status: READY" (never delegated) while
  `docs/plans/023b-stability-hold-modes.md:6` says 026 landed as `8aedb77`. The code agrees with 023b.
- `docs/plans/021d-reaction-wheels-and-rcs.md:3` says "Status: PLAN" although its own `:156` says
  "Fixed in 023c" — and the fix is real. Its `:180` historical write-up still reads as a live claim.
- `docs/plans/029-rcs-translation-and-torque.md:3` says "COMPLETE. Merged to main 2026-09-07" with
  **all 13** "Done when" boxes unchecked.
- `docs/plans/028-orbit-line-visibility.md:3` says "Status: FIXED" while 3 of 4 acceptance boxes are
  unchecked, each tagged "(needs Unity verification)".
- `docs/plans/023b…:3` says "READY", the umbrella `023-…:3` says 023d–023e "not started", and
  `docs/00-project-plan.md` §4.3 says "023a–023e implemented". Three docs, three states.
- `docs/plans/023d-manoeuvre-nodes.md:3` and `023e-body-hohmann-planner.md:3` both say "Status:
  READY. Full plan, ready to delegate" despite dated implementation notes and both being shipped.
- `docs/plans/015-multipart-vessel.md:3` says "Status: implementing."
- `docs/plans/QUESTION.md` opens by calling part 2b "an unstarted one" — largely superseded:
  `docs/15-celestial-body-data.md` §8 shows items 1, 4, 5, 6 closed and all six classical elements
  decoded. Only SOI genuinely survives, and it is derivable.
- `docs/10-presentation-layer.md` §5 lists **P1–P8 as open** with no status column, though P1 is "de
  facto settled" (`docs/00-project-plan.md` §10 item 14) and P5 is decided in practice. It reads as eight
  live blockers.
- `docs/14-planetary-scene-data.md` §8 item 0: `docs/10-presentation-layer.md` §1.3 / ADR-013 *"rests
  on a premise this document has withdrawn"*. `docs/07-architecture-decisions.md:234` carries the
  correction inline; `docs/10` §1.3 apparently does not.

### Unrun observation queue blocks several items above — [verified as a dependency]

`docs/observations/QUEUE.md` is entirely unrun — `docs/00-project-plan.md` §8 carries it as a live
risk row (*"Behavioural observations not yet **run** … blocks attachRules / flowMode / stock aero
claims"*) and §6 records *"procedures not yet run"*. Note the queue has since **grown** (four `.craft`
questions added: `Q-01-craft-root`, `Q-01-staging-cache`, `Q-01-stage-order`,
`Q-01-staging-enabled`), not shrunk. This single
gap is the upstream blocker for the atmosphere density profile, the terrain elevation scale, and the
`attachRules` gate — `docs/00-project-plan.md` §10 item 32 records `attachRules` as *"narrowed by
structural correlation, not closed"*, so the editor's attach gate is a guess and
`docs/plans/017-editor-catalogue-and-attach.md:344` concedes it *"lets you build a craft the real
game would reject (or vice versa)."*

### Facility prewarm covers only the default tier; templates are single-use — [verified]

Plan 037's fold-in prewarms **tier-3** facilities plus all connector pieces during the LoadingScene
(`LoadingSceneManager.RunFacilityPrewarmPhase` → `FacilityDataLoader._structureTemplates` →
`SpaceCenterController.TryBuildFromTemplate`). Consequences:

- A hub entered with `facilityTier` ≠ 3, or a session that never ran the LoadingScene (e.g. an
  in-Editor direct launch into a scene), builds the site through the unchanged progressive cold
  path — those entries still parse sharedassets9 on demand. Bounded, and the intended fallback —
  but it is also the path every development session that skips the loader will exercise.
- `TakeStructureTemplate` consumes a template when the hub attaches it and the site builds once per
  session, so templates are single-use by design. A template whose node fell back to cold is never
  consumed and stays (GameObject trees included) in the static store for the session; there is no
  release hook if the hub is never entered. Minor memory, no functional effect.
- `FacilityModelBuilder.BuildHierarchy`'s per-node `Debug.Log` ("applied N real material(s)…") now
  also fires during the LoadingScene, adding console noise at load.

---

## Resolved

### Vessel orbit line choppy during burns (plan 033) — fixed

FPS dropped from ~250 to 70–90 while the engine fired. Root cause, isolated by live bisection
(toggling `samplesPerOrbit` at runtime via `SerializedObject` during a burn):

| condition | fps | frame time |
|---|---|---|
| idle | 267 | 3.74 ms |
| burning @ 2048 samples | 150 | 6.65 ms |
| burning @ 128 samples | 253 | 3.96 ms |

A burning vessel's elements change every tick, so `GetOrRebuildVesselPath` cannot serve from cache
and re-runs the full `ForwardOrbitPath.Sample` up to 20×/sec. The 2.91 ms of overhead at 0.13
rebuilds/frame implies **~22 ms per 2048-sample rebuild** on the main thread. Coasting was never
affected — the path is cached, so 2048 samples cost nothing there.

Fix: added `DemoFreePlaySession.IsThrusting` and a `samplesPerOrbitWhileBurning` field (256). The
vessel path is sampled coarsely while burning and at full resolution while coasting — the orbit is a
moving target mid-burn, so the coarser polyline is visually equivalent, and full detail returns the
moment the orbit is stable. The other two original suspects were not the cause: `GetNodeBasisAtEpoch`'s
O(N²) is fixed separately below, and the LineRenderer upload is not a bottleneck.

See `AGENTS.md` § "Presentation performance" for the generalised rule and § "Measuring frame cost"
for the bisection method.

### `GetNodeBasisAtEpoch` was O(N²) per frame (plan 033) — fixed

Each call recomputed the full chained state propagation from the live vessel. Added
`GetAllNodeBasesAtEpoch`, a batch method that folds the chain once and returns every basis.
`UpdateNodeMarkersAndArrows` now calls it once per frame instead of N times.

### Orbit lines disappeared in map view (pre-033) — fixed

Vessel orbit lines flashed briefly then vanished when pressing M to enter map view while in orbit.
Confirmed fixed during plan 033 work. **If this recurs it is a regression, not this bug.**

### Warp clamp log message was misleading (pre-033) — fixed

The host logged "below the space boundary" for **all** warp clamps, but `ClampWarpRate` also clamps
for manoeuvre node approach (plan 033) and burn start (plan 035). The reported ~99.5 km clamp was
almost certainly the manoeuvre node stop, not the space boundary — the original diagnosis in this
file (altitude measured against terrain rather than `EquatorialRadius`) was **wrong**; the code
already used `EquatorialRadius`. Message now says "clamped" without attributing a reason.

### `CoastingHoldTests` failed without a reference corpus — fixed

Two of the three tests asserted attitude-dynamics behaviour without the no-corpus guard the first
one had, so the suite was permanently red on any machine without the reference install. A red
baseline hides real regressions, which matters because `AGENTS.md` makes "run `dotnet test`" the gate
before declaring anything done. Fixed using the repo's existing corpus-skip convention (early return,
as in `AeroMomentScaleTests`). Suite is now green: **1496 passed, 0 failed**.

### Missing-glyph warnings and obsolete Unity APIs — fixed

The RCS and assist lamps used U+25CF/U+25EF, which LiberationSans SDF does not cover, so they
rendered as hollow squares and logged a missing-glyph warning every frame. Replaced with ASCII
`[x]`/`[ ]`. Every other non-ASCII string in `unity/Assets/Periapsis/Scripts` was audited: the
remaining hits are `[Tooltip]` attributes (Inspector IMGUI, not TMP) and comments, so that closes the
whole class — including the U+2212 minus that rendered as a square in the burn bar countdown.

Also replaced 6 deprecated `FindObjectOfType`/`FindObjectsOfType` calls and removed two dead fields
(`OrbitLineRenderer._planDirtyDuringAsync`, written in three places and never read;
`ContentRootService._lastInstallPath`, never used at all). The Unity compile harness now reports
**zero warnings**, down from 8.

### Stage-0 counter ambiguity — [verified]

**Plan 046.** `ResourceInventory.CurrentStage` cannot express "stage 0 has fired." After the last
Stage press the counter reads 0 whether stage 0 fired or not. Phase A works around this by tracking
activated part ids explicitly instead of deriving activation from the counter. The counter still
drives tank staging and the HUD. A proper fix would change the counter semantics (e.g. start at
`maxIstg + 1`) but that touches tank staging, the HUD, and the 045 split simultaneously.

### Single-propellant thruster limitation — [verified]

**Plan 046.** `ActiveEngines.BuildThruster` reduces all activated engines to a single propellant
(the highest-ratio propellant from the largest-thrust engine). If engines disagree on propellant
(e.g. one burns LiquidFuel, another burns MonoPropellant), only the dominant one is modelled.
The warning is logged but the secondary propellant is ignored. Mixed-propellant support is deferred
to a future enhancement.
