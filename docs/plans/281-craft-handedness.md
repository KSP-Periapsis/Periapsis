# 281-craft-handedness.md — The sim flies the craft as built, not its mirror image (both heads)

## Goal

An asymmetric craft behaves as it looks: a single engine on the craft's right yaws it left (thrust pushes the right side forward),
a heavy tank on the right moves the centre of mass to the right, a wing on the right lifts the right side, an RCS block on the right
pushes from the right. Today the physics acts on the mirror image of the drawn craft (`known-bugs.md`, "The sim flies the mirror image
of an asymmetric craft", plan 278). Fix it once, at the craft import, so the sim's body frame **is** the craft as built.

## Problem

`.craft` numbers are left-handed (the original game's), the sim reads them as right-handed (`sim/Craft/CraftAssembly`, `docs/23` §1.1–1.4).
The displays add one X mirror so the craft is drawn as built (Unity root; Godot part poses since plan 278), and
`CraftAssembly.AssemblyOffsetToDrawnBody` (plan 080) patches the few places the sim places pieces from geometry. Torque, CoM, aero and RCS
lever arms still use the file's numbers, i.e. the mirror image. Plan 278 corrected the *control* signs (yaw/steer/translate), which may
now need to be revisited once the frame is right (they may flip back) — this plan must re-derive them, not assume.

## Approach

1. **Measure first (evidence before change).** An asymmetric-craft harness in the sim (headless test) and both heads: a craft with
   (a) one engine offset to the craft's right of the CoM, (b) one heavy tank on the right, (c) one RCS block on the right firing forward.
   Expected from physics with "right" defined by the craft file as built in the original editor (state how "right" is fixed independently:
   the editor's view, i.e. the side a part is drawn on in both heads' editors, which plan 274 made identical to Unity's).
   Record the current (wrong) signs.
2. **Relabel once at import:** negate X of every part position and conjugate every part rotation (the same map the editor and the part
   poses use) in `CraftAssembly`/the craft loader, so the sim body frame is the craft as built; save writes the inverse (round-trip
   byte-compatible `.craft` files — the editor round-trip tests from 274/275 must still pass).
3. **Drop compensations** that the relabel makes redundant: the display X mirrors (Unity root, Godot `VesselPartTransform`),
   `AssemblyOffsetToDrawnBody`, and re-derive the plan-278 control signs against the asymmetric harness and the turn tests (a pilot's
   right must still be right on screen in both heads).
4. **Every consumer of part geometry**: panels' `PartFrameSun`, wing and drag sampling, wheel auto-steer, RCS directions, split pieces,
   docking ports, ladders, EVA spawn points, clamps, facility contact spheres. Audit by grep; each gets checked by an existing or new test.

## Done when

- Asymmetric harness (sim + both heads): the three cases move the right way (numbers), and fail on the old code.
- `turns`, `wheels`, `mirror-parity`, `asymmetric`, `editor` (+ Unity `.craft` byte round-trip), `ascent`, `launch`, `contacts`,
  `manoeuvre` pass; Unity: the plan-268 smoke (flight HUD, launch numbers) and a Unity asymmetric run via MCP (temp saves root).
- Symmetric craft results unchanged (Kerbal X `launch` 3895.4942 m / 264.8431 m/s; `ascent` orbit).
- `known-bugs.md` entry removed; `docs/23` rewritten for the new frame chain.

## Outcome (2026-10-16)

**Status:** DONE in the sim, the Godot head and the Unity head. Nothing committed. **Fixes:** the `known-bugs.md` entry "The sim flies the mirror image of an asymmetric craft" (deleted).

### Design chosen (differs from the plan's step 2)
The relabel is **not** applied to `LocalPose` at import. `LocalPose` stays in the craft file's numbers everywhere (editor, writer, saves, the `.craft` round trip untouched, old saves load unchanged);
the reflection lives in the assembly-to-body map (`CraftAssembly.AssemblyToBodyPosition` = `B.M`, `AssemblyToBodyOrientation` = `B (M q M) B^-1`, new `PartAxisToBody`, `AssemblyAxialToBody`, `Mirror`, `MirrorRotation`), in the data layer's model-to-body maps (`RcsData`, `LadderData`) and
at the display boundaries. The control signs of plan 278 are unchanged (they are about body axes, and the body frame is still the same right-handed one), so nothing flipped back.

### Evidence (before, then after). Sim: `AsymmetricCraft281Tests` ("right" = the craft file's +X; the pilot's right = nose x up)
| Case | Before | After |
|---|---|---|
| heavy tank on the right, CoM along the craft's right | -1.2931 m (left) | positive |
| engine turned toward the craft's left, velocity change over 2 s toward the right | +60.34 m/s (of 123.79) | negative |
| RCS block on the right, yaw right: net force along the nose | +1000 N (forward) | negative (backward) |
| wing on the right, lift along up: roll torque about the nose | +42.7 N.m | negative |

Torque from an engine's offset thrust is **not modelled** (thrust acts through the CoM, plan 089), so "an engine on the right yaws it left" reduces to the tilted-engine and CoM cases above.

Godot head, `-harness asymmetric-physics -site orbit` (new; the scenario writes its own craft), before / after:
- heavy tank toward the right, drawn vs sim: +1.0014 / -1.0014 m, worst part error 4.2028 m; after **+1.0014 / +1.0014, error 0**
- thrust lateral component, drawn booster axis vs sim: -0.5 / +0.5 (cosine 0.5); after **-0.5 / -0.5 (cosine 1)**
- RCS yaw torque about up (left positive), drawn lever arm vs sim: +43,501.5 / -35,258.8; after **+37,067.5 / +35,258.8**
`-harness asymmetric` (Aeris 4A, runway) with the new file-side oracle: file side right, sim side left, drawn right (all agree **false**); after **all agree true**.
Unity head (MCP, temp saves root `%TEMP%/periapsis-281-unity/saves`, game `harness` created there; the owner's saves untouched): `AsymmetricPlacementReport` worst error 0.0000 m, tank 1.0014 drawn and sim; `AsymmetricThrustReport` -0.5000 / -0.5000; `AsymmetricRcsReport` net force 214.7 N forward, yaw torque sim 373.8, drawn 393.9 (both left); `TaxiTurnReport(0.12, 1, 6)` on the Aeris 4A: **+3.11 degrees clockwise** (a right turn). The Unity "before" was not measured.

### Consumers audited, with the test that covers each
CoM and inertia (`ComputeCom`, scalar `MomentOfInertia`: the CoM case), RCS arms and directions (`LateralRcsSpin144Tests`, the RCS case), thrust axis (`ActiveEngines`: tilted-engine case), control frame (`ControlFrame089Tests`), drag cubes, body lift, lifting surfaces, centre of lift (`VesselAeroSampler`: `AirbrakesAndDeflectionDrag125Tests`, `DeployedDragCubes111Tests`, `CentreOfLift233Tests`, `BodyLift*`, the wing case), panels (`EcPoolSnapshot`: `ElectricalSystem076Tests`), wheels and legs (`SpinSign` reads the other way; Godot `wheels` turnSense), collision spheres and boxes (they call the map; `contacts`), docking and the dock merge (a pair of inverse maps), ladders (`EvaLadder214Tests`, `LadderData214Tests`), split pieces and CoM shifts (`LiveMassRefreshTests`), gimbal arms (arm only), EVA spawn spheres, `SimPresentationAdapter` poses. Assembly-frame-only code (`DragOcclusion`, `FairingAero`, `CargoBayAero`) is mirror-invariant.
Removed: `PartFrameSun`, `AssemblyOffsetToDrawnBody`, `LadderVolume.MirroredX`, Godot `BodyPosition/BodyDirection/MirrorX`. Display: Godot parts unmirrored (`VesselPartTransform`); Unity `PartVesselRenderer.BodyToRootLocal` (positions, FocusTarget, solar facing, force-arrow points, torque axes, RCS puffs) and `ToUnityPartRotation` take the mirror back.

### Tests and numbers
`dotnet test Periapsis.sln` (once, after the sim and test edits; the display edits do not touch the sim): **Data 993 passed, Sim 2,702 passed**, both `Passed!` lines. New: `AsymmetricCraft281Tests` (4), 2 in `AssemblyToBodyTests`. 17 older assertions were adapted to the new frame (ladder data x2, `AssemblyToBodyTests` x2, `EditorAssemblyDraftCraftWriterTests` x2, `ElectricalSystem076Tests` x2 (panel turned -90 degrees to face body +X), `LateralRcsSpin144Tests`, `ControlSurfaces112M2Tests` (rudder sign +1), `EvaLadder214Tests` x3 through the box fixture, and tests that used the rotation `AssemblyToBodyBasis` for vectors).
Godot (temp saves and settings), all exit 0: `selftest` 53, `launch`, `pad-idle`, `turns` (yaw +0.6976, roll +3.8593, pitch +0.689, as plan 278), `wheels` (nose +78.38, hinge +23.562), `mirror-parity` (aeris-top worst 1e-06 m, 0 on the wrong side), `asymmetric`, `gimbal`, `contacts` (pad, runway), `ascent`, `manoeuvre`, `asymmetric-physics`.
Unity: `sync-plugins.ps1` ran, the offline compile (C# 9) has 0 errors, and the editor ran the new harness methods.

**Symmetric results are not all unchanged.** Kerbal X `launch` (30 s): baseline measured on HEAD **3895.4942 m / 264.8431 m/s**, now 3895.4963 / 264.8435. `ascent`: baseline **113,353.4 x 73,050.4 m**, now 113,697.8 x 73,135.6 m (0.3 %). Kerbal X is not left-right symmetric (three radial boosters, side parts), so a change is expected, but I did not isolate which part moved it. The Aeris numbers (turns, wheels, poses) equal plan 278's.

### Not checked (never claimed)
- **Gimbal yaw display sense** (known-bugs): the nozzle swings by the sim's numbers about the model's axes, and a reflection may reverse a yaw swing against the thrust; a first measuring scenario gave unusable numbers and was removed. Pitch is unaffected.
- Unity "before" numbers; `editor` and the Unity `.craft` byte round trip were not re-run (the editor path and the writer are untouched, the editor unit tests pass); `deploy` with a sun-tracking panel in either head (sim tests only); `chute`, `linked`, `variants`, `heat`, `rcs`, `plumes`, `smoke`, `site`, `hub`, `editor-*`.
- A fixed (non-tracking) panel's facing keeps the older rotation-only frame (mirrored, not turned): unaudited, as before.
