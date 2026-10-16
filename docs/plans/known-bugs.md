# Known bugs and deferred issues

Collected during implementation. Each entry names the plan/feature, the symptom, and any
diagnosis so far. Fix or triage when the relevant area is next touched.

Only game problems belong here. Editor-only resource use is not one: the Editor's Mono heap growing to tens of
GB before it collects is expected on the 64 GB development machine. Do not log it.

Entries are marked with how much confidence to place in them:

- **[verified]** — read in the code, or observed in a log/profile during the session that recorded it.
- **[reported]** — carried from a plan doc or a sweep; plausible and cited, but not independently
  re-confirmed here. Verify before acting.
- **[blocked]** — diagnosed, but the fix needs information nobody has measured yet.

---

## Open

### `TerrainBuildQueueTests.Prebake_RunsOnTheBackgroundThread_AndFillsTheCache` can time out under load — [seen 2026-10-16, plan 280]

A 20 s wall-clock limit; failed once in a full `dotnet test` run while other heavy work ran, passed alone and on the rerun.
A timing-sensitive test; consider waiting on the queue's completion signal instead of wall time.

### The sim flies the mirror image of an asymmetric craft — [reported, 2026-10-16, plan 278; reasoning checked, effect not measured]

The craft file's numbers are the game's left-handed ones, and the sim reads them as right-handed (`CraftAssembly`, `docs/23` §1.1 to §1.4). The craft on screen is the
body frame with X mirrored (the Unity root, and since plan 278 the Godot part poses), so it is drawn as built, but the physics acts on its mirror image. A craft that is
left-right symmetric cannot show it. A part on one side (a single radial engine, a one-sided tank, one RCS block, a one-sided wing) gives a torque, a CoM shift or a
force on the other side from the one it is drawn on: an engine on the craft's right turns it the wrong way. Plan 278 corrected the controls (yaw right, translate right
and wheel steering now act toward the pilot's right, `TurnDirection278Tests`), and `CraftAssembly.AssemblyOffsetToDrawnBody` (plan 080) patches the places the sim *places*
pieces from part geometry, but the torque, CoM, aerodynamic and RCS lever arms still use the file's numbers.
**Fix direction:** relabel once at the craft import (negate X of every part position and conjugate every part rotation, the same map the editor and the part poses
now use), so the sim's body frame is the craft as built, and drop the mirror from the displays and from `AssemblyOffsetToDrawnBody`. That touches every consumer of part
geometry (panels' `PartFrameSun`, wing and drag sampling, wheel auto-steer, RCS directions, split pieces) and both heads, so it is a plan of its own with an
asymmetric-craft harness (one heavy side tank, one off-axis engine) as the acceptance test.

### Editor stage dV differs from flight by 1.5 % with a thrust limit set — [measured 2026-10-16, plan 276]

Plan 276's `editor-gizmo` harness: with a 50 % thrust limit set in the editor part window, the editor's stage analysis read
2074 m/s and the flight stage stack 2043 m/s for the same stage. Without a thrust limit they agree exactly (plan 275: 2540.4578
both). Not investigated; suspect the editor analysis ignores the thrust limit in its burn-time/gravity term, or the flight side
applies it to Isp. Both heads share the analysis code, so this is a sim question.

### Map view: Unity patch drawn about the body's present position; focusing a body can put the camera inside the Sun — [found 2026-10-15, plan 269]

Unity's `OrbitLineRenderer` draws an SOI patch about where the next body is now, not where it will be at the crossing, so
the patch starts with a gap on a moving body (the Godot head draws it about the body at the crossing UT). Unity's map camera
keeps its distance when focus changes, which can leave it inside the Sun; Godot clamps to 2.5-40 radii via its own camera.
Both are Unity-only; candidates to fix through `OrbitLines` / `MapCameraRules`.

### Godot map: Ap/Pe labels overlap body labels and mix units — [found 2026-10-15, plan 269]

`map-patch` screenshot: "Pe 100,000 m" sits on top of "Kerbin", and Pe uses metres while Ap uses km ("Ap 11,400.0 km").
Label placement has no overlap avoidance; the unit switch threshold differs between the two markers' values. Cosmetic.

### Godot `PadGround.UpNormal` points about 166 deg off the site's up on the runway — [measured 2026-10-15, plan 264]

With `-site runway`, `PadGround.UpNormal` read (0.264, -0.0009, 0.965) in the Godot world while the site node's up (its basis applied to (0, 0, -1))
read (-0.507, -0.0017, -0.862) and the vessel root's +Y read (-0.460, -0.0017, -0.888): the dot product of `UpNormal` with the site's up is -0.97. At the pad
the two agree (the clamp towers and the pad camera are right). Effects seen: the harness camera (which takes its up from `UpNormal`) looks at the plane from
under the ground in the runway shots, and the old `contacts` screenshot shows the plane buried. Plan 264 sidesteps it for its own code (`Boot.SiteUp`, the site
node's up, drives the clamp unfold and the part-state check); `PadGround` and `OrbitCamera.SetUp` still use `UpNormal`. Not diagnosed. Suspect: `PadGround.Calibrate`
takes the vessel's first pose, and on the runway that pose (or the body spin angle it pairs with) is not the one the site is built for.

### Godot: the centre engine's plume is clipped to its two-radius stub on the pad for about a second; Unity's runs 4.5 m — [measured 2026-10-16, plan 277]

Kerbal X on the pad, the first frames after ignition, the plume ground clip casting against the facility collision world in both heads. Unity
(`PeriapsisHarness.IgniteAndHold`, then a `Physics.RaycastAll` from each plume's exit): the six small engines hit `col_box_PadFXReceiver` (a trigger box) 1.26 to 1.43 m
(part-frame units) below their exits over frames 1 to 3, the centre engine (radius 1.12) hits `col_model_launchpad_ground_collider_v46` **4.5 to 4.7 m** below, which fits an exit that starts
inside the box (a ray that starts inside a collider does not report it); at 30 frames the centre engine hits the box at 5.4 m. Godot (`plumes` scenario,
`PlumeNodes`): the six small ones 1.42 m at frame 3, and the centre engine's ray hits **`col_box_PadFXReceiver` 0.03 to 0.05 m** below, so its plume is the 2.24 m stub (4.46 m at frame 60,
when the craft has risen 4.4 m). The numbers are not at the same frames, but the first frames differ by an order of magnitude, which fits the Godot centre bell standing about 0.4 m higher
over the box than Unity's. Not diagnosed: the resting height of the craft over the pad (plan 263 holds the contact point to 0.1 m, not the bell), or the bell exit measured by
`ExhaustRules.TryMeasureBellExit` in the two heads (Unity skips a mesh that is not readable; Godot reads every face). Effect in Godot: a short centre plume at liftoff, and no launch
cloud on the pad (the cloud needs the radar altitude under 1.5 plume lengths: 13.7 m against 3.4 m). Unity's cloud on the pad was not measured.

### Runway roll: wheels report `terrain` as their surface after ~700–780 m — [measured 2026-10-15, plan 263, both heads]

In a 20 s full-throttle `Aeris 4A` roll from End09, the wheel contact surface switches from the runway slab to `terrain`
after about 700–780 m, in Unity (PhysX probe) and Godot (sim probe) alike, while the plane is still on the 2,428 m strip.
Not investigated. Suspects: the runway's slab colliders do not cover the whole strip, or the lead ray / ground filter
prefers the terrain contact once the slab top dips below the terrain surface.

### Unity space-centre anchor is tilted 0.029 deg against true east/north — [measured 2026-10-15, plan 262]

`DemoFreePlayHost.PlaceKscAnchor` builds the site's heading from the mesh X axis (tangent = up x mesh right), then yaws it 90 deg
(`SiteHeadingCorrectionDegrees`). At the pad latitude (-0.097 deg) that is not true east: against `SpaceCentreSiteFrame` (geodetic
east/north/up) the built site's +X is 0.0288 deg off east and +Z 0.0280 deg off north; up agrees (0.0000 deg). Over the site that is
metres-scale drift with distance from the pad: 0.0012 m at the pad, 0.16 m at the Crawlerway, 0.51 m at Administration (about 1 km
west), 0.47 m at the FlagPole (`PeriapsisHarness.SiteFrameAgreement()`, Kerbal X on the pad, tier 3). The plan 262 limits were 0.05 m
and 0.1 deg, so the origin check fails. Fix by building the anchor from `SpaceCentreSiteFrame` (convert its east/north/up through the
display swap), then re-run the harness method.

### Godot terrain: pixel cracks at chunk-level boundaries on far ridges — [measured 2026-10-15, plan 261]

Seen from 20 km up, a few pixel-wide gaps show where chunks of different levels meet on a far ridge. The Godot head hides
them with the body sphere shrunk to R − 5 km behind the terrain. Turning off back-face culling on the terrain material made
it worse (dark skirt backs as specks), so skirts are not simply culled. Suspect: skirt depth too shallow for the level jump
at grazing angles. Unity unaffected as far as known.

### Resume from a pad quicksave drops the craft 0.46 m and loses the pad latch — [measured 2026-10-15, on main and plan 258]

`Kerbal X` launched to the pad, quicksaved idle, quickloaded (`PeriapsisHarness.Quicksave`/`Quickload`), then
`Describe()` ~15 s later. Before the save: `restingOnPad True`, `aftClearance 7.850 m`, contact radius 600077.493 m,
lowest geometry −10.341 m. After the load: `restingOnPad False`, `aftClearance 0.000 m`, contact radius 600077.033 m
(0.46 m lower), lowest geometry −9.881 m; still landed, not crashed, crew and all 73 parts present. Main's Unity code
(plan 258's three Unity edits stashed) gives the same after-load numbers within 2 mm, so this predates 258. Suspect:
the resume path does not restore the pad-deck latch (`ClearPadDeckLatch`/`IsOnPadDeck`), so the craft settles on the
terrain contact under the pad instead of the deck.

### Body lift per shape: refit in plan 239, Aeris recheck pending

Plan 239 replaced the single 2.47 scale with a slenderness-dependent model fitted to five parts at AoA 3-15 deg (RMS 2-8 % of the
15 deg lift; points from 7 deg up within -15 to +16 %, 3 deg up to +37 % on small forces). Open: the `Aeris 4A` pitch slope at 300 and
1,050 m/s (owner's live recheck), since the stack-axis surface no longer lifts.

### Vessel editor: a loaded plane sits nose-down, and rotating it hides the nose gear — [reported, owner 2026-10-14]

Loading the stock `Aeris 4A` into the SPH (`EditorLoadCraft`) shows it nose-down rather than level. After the owner
rotates it, the nose LY-10 gear disappears. The plane looks right when launched.
- Measured in the SPH right after load: all three gear span Y −1.102…+0.232 m in the part frame, identical to the reference
  Deployed drag cube. The `WheelCollider` transform is zeroed (plan 236), `WheelRetract` is at 85° (extended), and
  `SuspensionPivot` is at its local rest (0, 0.062, 0.925).
- So the gear model is right at load. The fault comes with the rotation.
- Candidates: the editor preview re-posing the gear or the plan-237 linked-mesh presenter against the rotated root; or
  renderer bounds not refreshed after child transforms move, culling the nose gear.
- Separately, the SPH load orientation (planes should load level) needs its own check against how the editor maps the
  craft's root rotation for the SPH.
- An earlier "sits lower than the reference" impression came from this editor view; in flight the gear matches the
  reference (owner).

### `Aeris 4A` pitch trim: strong nose-down where the reference only oscillates gently — [measured 2026-10-14]

After plan 239 (body lift by shape) the stock load is statically stable: slope −1.4 kN·m/deg at 300 m/s and −9.6 at
1,050 m/s, against +0.9 and +7 before. At 10 % fuel it is still unstable (+6.5 / +47), and the nose-down moment at AoA 0 is
unchanged (−11.1 kN·m at 300 m/s). The reference stays stable full and empty (owner).

Top speed is settled: the reference figures below are recorded, our drag at that point is within about 10 %, and since
plan 233 our plane reaches about 1,150 m/s before the cockpit overheats, as the reference's does. What stays open is pitch
handling. The reference "slowly oscillates up and down and needs small corrections" (owner); ours still pulls hard
nose-down above about 300 m/s (−10.8 kN·m at AoA 0 at 300 m/s).


Reference (owner, stock `Aeris 4A`, jets only, gear up, heating ignored, half fuel): level top speed **1,380 m/s at
500 m**, each jet showing **353 kN** (706 kN total), so drag = 706 kN there. It also reached **1,466 m/s at 5,656 m**. It is
"extremely wobbly, needs constant adjustment even with SAS". There is no flame-out, so intake air does not set the top
speed; the earlier "intake air limits it" reading is refuted.

Ours (full tanks, gear up): drag at 1,380 m/s and 500 m is about 640 kN at level-flight AoA (`AeroNetAt`), within about 10 % of
the reference. Intake supply is far above demand. Heating at that speed (≈ 600 K/s on the cockpit) matches the
reference needing "ignore heating"; use `SetThermalScales(0)` to test. An earlier note here said the plane "breaks
into 11 pieces at once"; that was refuted the same day. The pieces came from a harness run that let the plane fly
unguided into the ground at 686 m/s.

**The defect:** our Aeris is statically unstable in pitch.
- `PitchMomentBreakdown` at 5.8 km gives a pitch-moment slope of **+11 kN·m/deg** at 1,050 m/s (−128 / −86 / −40 kN·m at
  AoA −4 / 0 / +4) and +1.5 kN·m/deg at 300 m/s.
- Hands-off from AoA 0.5° at 1,050 m/s, it reaches −13° in 1 s and tumbles.
- Per part (kN·m/deg): structural wings +67 each, R8 winglets +65 each, cockpit body +26, delta wings −97 each,
  elevons −24 each, standard control surfaces −20 each.
- Near neutral, so fuel state (centre of mass) or the per-wing-type lift at Mach 3 decides the sign.

Since plan 232 the CoM follows the fuel. At 100 / 50 / 10 % fuel the slope is +3.2 / +5.8 / +9.8 kN·m/deg at 300 m/s and
+23 / +42 / +70 at 1,050 m/s, so draining fuel moves the CoM aft and makes the plane less stable. The owner reports the
reference at full fuel and 300 m/s is "way more stable", needing only fine adjustments to hold altitude. Ours noses
down hard there.
Plan 233 moved wing lift to each part's `CoLOffset`. At the stock load the slope fell to +0.9 at 300 m/s and +7 at
1,050 m/s; at 10 % fuel it is still +9.4 / +67. Per part at 300 m/s, stock load (kN·m/deg): R8 winglets (canards) +10.1
each, structural wings +7.4 each, delta wings −9.4 each, elevons −3.1 each, standard control surfaces −2.4 each, body
lift about +3. The layout is right.
**Next:** check lift magnitude per wing type. Our canards (`deflectionLiftCoeff` 0.5) each out-pitch a delta wing (2.0)
because of their arm; compare the lift-curve and Mach scaling, and `CoMOffset` (not applied; wing mass sits at the
part origin), against a reference reading such as each surface's lift at one AoA.

### Atmosphere rendering: cosmetic leftovers from plan 240 — [verified, 2026-10-14]

- The sun disc sits a few degrees off the centre of its glow. The glow follows the light direction, the disc the
  star body's display position. Owner: not important.
- Duna's limb is faint (density floor `MinDensityScale` 0.05); the noon horizon leans slightly teal and the
  high sunset sky slightly olive (the 0.55 µm green fallback). Stars stay faintly visible at noon.
- Not captured: the night side from orbit, and looking down from inside the shell. The frame-time check (no
  measurable cost) ran on the runway before the sun halo was added, not in orbit.

### Engine plumes: one pressure for all plumes — [verified, 2026-10-14, plan 241]

- The pressure that shapes every plume is the primary vessel's (`PrimaryAmbientPressureAtm`).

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

---

This list holds open defects only; missing features and design gaps are plan stubs in `docs/plans/backlog/`. A
plan that fixes an entry deletes it here and names it on the plan's `**Fixes:**` line; the plan's Problem and Outcome
are the record. Entries fixed before 2026-10-09 are in git history
(`git log -S "<title>" -- docs/plans/known-bugs.md`).
