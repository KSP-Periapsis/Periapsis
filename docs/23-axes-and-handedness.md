# Axes and Handedness — Sim Frames vs Unity

**Status:** living document
**Created:** 2026-10-08 (plan 077 review, solar-panel tracking)
**Rewritten:** 2026-10-16 (plan 281: the sim's body frame is the craft as built)
**Companion to:** `19-camera-and-origin-contracts.md` §1 (the three coordinate spaces), `09-simulation-core.md`
§1.1 (frame set)

> `19` covers *positions*: which space a point is in and how far it is from the origin. This document
> covers *directions and orientations*: which way an axis points once it has been through the sim → Unity
> conversions, and in particular where a **mirror** sits. In one afternoon three separate bugs in one
> feature (sun-tracking panels) came from frame mistakes. Each one looked plausible on its own and each was
> invisible from one direction of view. Read this before writing code that compares a sim direction with
> something on screen (a light, a mesh axis, a transform's `forward`).

---

## 0. The one fact everything else follows from (plan 281)

The craft file's numbers (`pos`, `rot`, every part-local vector of the `.mu` models and the part configs) are the original game's **left-handed** ones. The sim computes in a
**right-handed** frame. There is exactly one reflection between them, and it is taken **once, where a part's file numbers become sim numbers**, in `CraftAssembly`:

```
body = B · M · file       M = negate X (the reflection),   B = 90 degrees about +X (assembly +Y, the stack, becomes body +Z)
```

so the sim's body frame **is the craft as built**: a part the player drew on the craft's right (the file's +X, the side the editor shows it on) is on the craft's right in the
physics. In a right-handed frame with the nose on +Z and the roof on +Y the pilot's right is `nose × up`, which is body **−X**; body +X is the pilot's **left**.

Before plan 281 the sim read the file numbers right-handed with no reflection (so a part on the craft's right acted from its left: a heavy tank's lever arm, a one-sided RCS block, a
tilted engine's thrust, a one-sided wing), and each head compensated on the way to the screen (the Unity root, the Godot part poses, `PartFrameSun`, `AssemblyOffsetToDrawnBody`). The
compensations are gone; the map lives in `CraftAssembly.AssemblyToBodyPosition` and its siblings (§1.1) and everything downstream of it is right-handed and physical.

Not changed by it: the editor (it works in the file's own assembly frame and the writer emits the file numbers raw, so a `.craft` round-trips byte for byte; a save's `PART pos/rot` are file numbers too, so old saves
load unchanged), and the control signs of plan 278 (§1.4): those are rotations about body axes, and the body frame is the same right-handed frame as before.

---

## 1. The frames a direction can be in

| Frame | Handedness | Up / nose | Where it comes from | Type |
|---|---|---|---|---|
| **Assembly** | the craft file's (left-handed numbers) | assembly +Y = stack/nose; +X = the craft's right | `CraftAssemblyPart.LocalPose` — **every part pose stored in a vessel, a save or the editor is in this frame** | `Pose` / `Quat` |
| **Body** | sim (right-handed) | body +Z = nose, +Y = roof, −X = the craft's right | `CraftAssembly.AssemblyToBodyPosition(p)` = `B·M·p` (a reflection); orientations by `AssemblyToBodyOrientation(q)` = `B·(M q M)·B⁻¹` | `Vec3` / `Quat` |
| **Control** | sim | control +Z = the pilot's nose, +Y = top | `ControlFrames.Compute` (plan 089): body rotation `K`, shortest arc from body +Z to the command part's forward `PartAxisToBody(LocalPose.Rotation, UnitY)`; attitude is `q · K` (`DemoFreePlaySession.ControlAttitude`) | `Quat` |
| **Model** | as authored in the `.mu` (left-handed) | — | the part's own mesh/transform hierarchy (`sunPivot`, `thrustTransform`, …) | Unity `Transform` |
| **Inertial / camera-local** | sim | Z-up | vessel attitude × body vectors; `SimPresentationAdapter.CameraLocal*` | `Vec3`, `Float3` |
| **Unity display (world)** | **left-handed**, Y-up | — | `DisplayScale.SimDirToDisplay` = `(x, z, y)` after the surface co-rotation | `Vector3` |
| **Vessel root local (Unity)** | Unity | root local +Z = nose, +Y = roof, **+X = the craft's right** | children of `Vessel_N` under `SimHost`: the body frame with X mirrored (`PartVesselRenderer.BodyToRootLocal`, §1.2) | `Vector3` |
| **Godot display (world)** | **right-handed**, Y-up | — | `GodotFrames.Position`/`Direction` = `(x, z, −y)`: a proper rotation (−90° about X), **not** a mirror (plan 258) | Godot `Vector3` (double) |
| **Godot model import** | Godot | — | `.mu` data is Unity-authored, left-handed: one reflection (negate X, flip tangent W; triangle order kept — both engines cull clockwise-front, plan 271) in `GodotFrames.MeshPosition`/`MeshTriangle`. A node with a negative composed determinant (16 of 3,841 part nodes, none a wing) is drawn correctly: the Godot renderer flips its cull mode for it, as Unity's does (measured, plan 278). Texture coordinates are never flipped; images arrive in the Unity head's row order (`TextureCache`, plan 278) | Godot `Vector3` |
| **Godot vessel parts** | Godot | the craft as built | Each part holder is posed from the snapshot's body-frame pose with the plain sim-to-Godot map (origin `S·P`, basis `S·Q·S⁻¹`, `Q = VesselBodyLocalRotation · B`; `GodotFrames.VesselPartTransform`, plan 281): no X mirror, because the body frame already is the craft as built and the mesh import already reflects the model once. The root is the conjugation of the sim attitude. Body-frame directions meant for the screen (an RCS push, a panel's facing) go through `GodotFrames.Direction`/`Position` | `Transform3D` |
| **Navball display** | **right-handed**, screen axes | +X to the viewer's right, +Y up the screen, +Z toward the viewer; the nose is always `(0, 0, 1)`, the centre of the visible face | `NavballPose.TryOrientation` / `ToDisplay` (plan 266): rows `RowX` = the craft's right, `RowY` = its up orthogonalised against the nose, `RowZ` = the nose, all in navball-frame coordinates (x right/east, y up, z forward/north). A proper rotation. Unity reads it as `(x, y, −z)` (its overlay camera looks along +Z) with the frame-local `(x, y, z)` arriving as `(x, z, y)`; Godot uses it as is | `Vec3` |
| **Space-centre site** | prefab numbers left-handed | site +X east, +Y up, +Z north at the pad marker | `data/Scene/SpaceCentreSiteFrame` (plan 262): body-fixed east/north/up from the anchor's latitude and longitude. The map to body-fixed has determinant −1, the same reflection a `.mu` takes on import; the Godot site node's basis is `M·E·S·M⁻¹` | `Vec3d` |

**The Godot root has no X flip, and since plan 281 neither do the parts.** Plans 258 and 260 posed the parts with the body-frame numbers straight through the conjugated
attitude and checked it against the sim's own numbers, which were the mirror image of the craft; plan 278 then mirrored the part poses once in X in the Godot head, which drew the craft as
built but left the physics on the mirror image. Plan 281 moved that one reflection into the sim, so the Godot parts are posed from the body frame as it is. The independent oracle is the
craft file's own numbers composed by hand (`MirrorParityCheck`, `aeris-top`, and `AsymmetricCheck`'s file side). The full Godot chain is in the header of `godot/Scripts/VesselNodes.cs`.

The control frame is body for every rocket with an upright pod (`K` is identity) and a +90 degree turn about body X for an
SPH cockpit, where the nose is body -Y and the roof body +Z. Pilot input, the control law, stability holds and the
navball use it; thrust (from the engines' own +Y) and rendering stay in the body frame.

Three relations between these are not obvious, and each one has caused a bug.

### 1.1 Part poses are *assembly* frame, not body frame; model axes go through the whole map **[C]**

`LocalPose.Rotation` is **not** the part's orientation in the vessel body frame. The map from a part's assembly-frame data to the body frame is one reflection and one rotation
(`CraftAssembly`, plan 281):

| What | Function | Formula |
|---|---|---|
| a position (a part's offset from the centre of mass), or a direction already in the assembly frame | `AssemblyToBodyPosition(v)` | `B·M·v` |
| a part's own model or config axis `v` carried through its rotation (thrust axis, nozzle, wheel axle, panel facing) | `PartAxisToBody(q, v)` | `AssemblyToBodyPosition(q.Rotate(v))` |
| a part's orientation, to rotate vectors that are already in the body frame | `AssemblyToBodyOrientation(q)` | `B·(M q M)·B⁻¹` (a rotation: the reflection reverses a turn's sense, so the Y and Z parts of the axis change sign) |
| an **axial** vector from the assembly frame (a model-frame torque) | `AssemblyAxialToBody(v)` | `B·(x, −y, −z)`: a reflection reverses an axial vector relative to a polar one (`r × F` of a mirrored craft is `−T(r × F)`) |
| the inverses | `BodyToAssemblyPosition`, `BodyToAssemblyOrientation` | |

The consequence that matters: **a model axis `v` rotated by `q` and then mapped is `B·M·q·v`**, and `(AssemblyToBodyOrientation(q)) · (AssemblyToBodyPosition(v))` is the same vector (a conjugate rotation
applied to a mapped vector), which is why code that already holds a mapped part-local vector (the aero sampler's cube axes, the RCS nozzle directions the data layer maps with the same
reflection) rotates it by `AssemblyToBodyOrientation(q)`. Never compose `AssemblyToBodyBasis * q` (the rotation part alone: it misses the reflection) and never call
`q.Rotate(modelAxis)` and read the result as a body vector.

`q.Rotate(v)` on its own is a 90°-wrong answer that still produces reasonable-looking numbers. The original panel-tracking code did exactly this: on a rover lying along body Z it gave every radially mounted panel the same vertical tracking axis,
and five panels made 0.32 EC/s under an overhead sun instead of 8.2. Fixed in `EcPoolSnapshot` for tracking panels.

Consumers of part geometry, audited in plan 281 (each with the test that covers it, plan 281 Outcome): centre of mass and moment of inertia (`ComputeCom`, `MomentOfInertia`: the CoM is computed in the assembly frame and its offsets mapped), RCS arms and directions (`BuildRcsThrusters`,
`RcsData`), gimbal arms, the thrust axis (`ActiveEngines.ThrustAxisBody`), the control frame (`ControlFrames`), drag cubes, body lift and lifting surfaces (`VesselAeroSampler`: model vectors mapped, the cube torque axial), centre of lift/pressure offsets, solar panels (`EcPoolSnapshot`), wheels
and legs (contact elements, `SpinSign`), collision spheres and boxes (`VesselCollisionShape`), docking ports and the dock merge (`DockingMagnet`), ladders (`LadderData`, `LadderSitesOf`), split pieces (`World.ComputeSplitStates` and its siblings), the live-mass CoM shift (`RefreshLiveMass`), the EVA hatches and spawn
spheres. Assembly-frame geometry that never leaves the file's own numbers (occlusion, fairings and cargo bays: `DragOcclusion`, `FairingAero`, `CargoBayAero`) is unaffected: a reflection preserves every relation it tests.

### 1.2 Sim → display is a reflection, and the Unity vessel root is built to take the body frame's mirror **[C]**

`SimDirToDisplay` maps `(x, y, z) → (x, z, y)`. Swapping two axes has **determinant −1**: it is a mirror,
not a rotation. Positions and free vectors that go through it (the sun light, airflow, body meshes) come
out as the correct mirror image. The world on screen is internally consistent. (Plan 278 note: this is a mirror of the *numbers* only, a relabelling of axes between a right-handed and a left-handed system. It does not reverse the sense of a turn: measured in the Unity editor, the original sim's yaw-right turned the craft counterclockwise seen from above, -2.93 degrees about the roof axis, a left turn, exactly as in Godot. See §1.4.)

The vessel root is built differently:

```csharp
t.localRotation = Quaternion.LookRotation(SimDirToDisplay(forward), SimDirToDisplay(up));
```

`LookRotation` always returns a **proper rotation**. Its local X is Unity's `up × forward`. That is the
*negative* of the mirrored body +X. So the root's local frame is the body frame **with X negated**, and a body-frame vector placed under it takes that one reflection, in
`PartVesselRenderer.BodyToRootLocal`: positions of the parts, the force arrows' application points, the RCS puffs, a panel's facing. A rotation goes through the conjugate, `MirrorRotation`,
before the model's `· B` (`ToUnityPartRotation`). This is the Unity head's own business (a left-handed display with a proper-rotation root), not a compensation for the sim: before plan 281 the
sim's numbers were the mirror image and the cast was plain, which drew the same picture the sim did not simulate.

Measured 2026-10-08 on a landed rover (before plan 281): the light direction expressed in the root frame was
`(0.032, 0.326, −0.945)`, while the sim's body-frame sun was `(−0.032, 0.326, −0.945)`. Only X differed. That is now the correct relation (root-local sun = body sun with X negated), and the sim no longer
carries a "part-frame sun" (`ElectricalSystem.PartFrameSun` is gone).

Why the old mirror hid: the error is proportional to the lateral component. With the nose pointed at the sun it is near zero and everything looks right; side-on, panels turned away from the sun. Two
mirror-image 45° panels also *swapped* their facings, while the vertical-arm pair (symmetric under the mirror) looked fine. Symmetric craft cannot show a frame error at all: a deliberately asymmetric craft is the test (plan 281's
`asymmetric-physics` harness scenario and `AsymmetricCraft281Tests`).

What changed in plan 281:

- Everything the sim computes from part geometry acts on the craft as built: centre of mass, RCS lever arms and directions, thrust axes, the aero samples, panels, wheels, collision.
- `ElectricalSystem.PartFrameSun` is removed: the sun is in the body frame, and a panel's facing is mapped with the part (a tracking panel through `PartAxisToBody`; a fixed panel's facing was measured in an older rotation-only frame and is **mirrored, not turned**, to
  keep its output where plan 077 measured it).
- `CraftAssembly.AssemblyOffsetToDrawnBody` (plan 080) is removed: split pieces, the dock-merge CoM shift and `RefreshLiveMass` use `AssemblyToBodyPosition`, which is the same map.
- `LadderVolume.MirroredX` is removed: the ladder boxes come from `LadderData` already in the body frame (the data layer takes the same reflection as the RCS nozzles).
- The wheel `SpinSign` test reads the other way round (an axle and a cross product change their relation under a reflection), so the picture of a rolling wheel is the same.
- **Not changed:** the control laws. Yaw, roll, pitch and translate are about and along body axes, the body frame is the same right-handed one, and plan 278's signs (§1.4) stand. Re-derived against the asymmetric cases and the turn tests (`TurnDirection278Tests` unchanged and green).

### 1.2a World +Y is not "up" in the flight scene **[C]**

The display co-rotates with the focused body and its origin is the camera, so local up at a craft is
**radial**: `(vesselRoot.position − bodyTransform.position).normalized`. It is not `Vector3.up`. Measured
2026-10-08 on the pad: the home body's centre sat at `(−159780, 1015, 578408)` in display units, giving up =
`(0.27, 0.00, −0.96)`, exactly the upright craft's nose. An agent that took world Y as up concluded that
every part was "lying flat at Y = 0" and that the craft was rendered on its side. It was standing upright.
Anything that needs up, down or the ground below a point (tower stretch, ground probes, "is it upright")
must derive up from the body centre.

### 1.3 A model's own axes are not the part's axes **[P]**

The tracking pivot on `solarPanels2` is the transform `sunPivot` (`21` §6.1). It turns about its local Y.
In the **model** frame that is +X, and its face is model −Z. These came from measurement, not from the
data: `sunPivot`'s rest rotation inside the model maps its Y onto model X. `ElectricalSystem.TrackingPanelAxisLocal`
/ `TrackingPanelFacingLocal` hold these values. They are `[P]` for `solarPanels2` only. Another panel
model's pivot may sit differently in its model.

### 1.4 The pilot's right is forward × up, and body +X is the left **[C]**

(Plan 278. Measured in the sim alone, `TurnDirection278Tests`, and on the drawn nodes of the Godot head, harness `wheels` and `turns`. Plan 281 left it as it is.)

The sim runs in a right-handed frame, in which the pilot's right is `forward × up`, which is body **−X**; body +X is the pilot's **left**. (Before plan 281 the craft file's +X, the craft's right, was also body +X, so a part
drawn on the right sat on the sim's left; three things were written as if +X were right and the sign of a rotation were the sign of a turn on screen, which is what plan 278 corrected:)

| Control | Before plan 278 | Now |
|---|---|---|
| Yaw right (D), `YawRate` > 0 | rotation about +Y: nose toward body +X, the pilot's left (heading fell from 089.98 to 009.68 in 8 s on the runway; the nose moved −0.0628 toward the right in space) | rotation about −Y (`FlightControls.BodyRate`): a right turn (heading 089.98 to 170.33 in 8 s) |
| Wheel steering, steer > 0 | rotation about +normal: a left turn, while the hinge was posed a right turn (the owner's "turns opposite to its nose wheel") | rotation about −normal (`GroundContactDynamics.Heading`): craft and hinge both turn right |
| Translate right (L), `TranslateRight` > 0 | push along +X, toward the left (−0.106 m/s toward the right in 2 s) | push along −X (`FlightControls.TranslationForce`) |
| Roll right (E), pitch nose-down (W), translate up and forward | already right (a right-handed turn about +Z takes the +X, left, wing up, which is a bank to the right) | unchanged |

The mistake came from reading the display's axis swap as a mirror that reverses turns. It does not: `SimDirToDisplay` is a relabelling of axes (the
planet, the facilities and the sim's compass `heading = atan2(east, north)` with east = north × up all agree on it), the Godot map is the same
relabelling plus a rotation, and the two heads draw the **same picture** of the world: a positive right-handed rotation about the local up is a
counterclockwise turn seen from above, a **left** turn, in both. Plan 227's reading ("the sim's frame is mirrored on screen, so right is a positive
rotation about the ground normal") was wrong, and so was the Unity harness's note that heading falling is a right turn on screen; the Unity harness's own
`east = up × north` is the mirrored sense (`PeriapsisHarness.LocalBasis`), so a right turn now reads as falling there. The Godot ascent script pressed the
opposite yaw key to work around the old sign (`AscentCheck`, its note said "the positive yaw key swings the nose to the left"); it now presses the named one and flies the
same orbit to the digit (73,050.4 x 113,353.4 m).

EVA walking (`EvaMotion.StepGround`) already turned about −up for a positive turn, so it was right; EVA free flight was not examined.

---

## 2. Rules

1. **Never compare a sim direction with a Unity direction until both are in one named frame.** Write the
   frame in the variable name (`sunBody`, `facingWorld`, `armInPart`). Most of these bugs were a correct
   vector compared with a correct vector from a different frame.
2. **Part geometry → body:** a position or an assembly-frame direction through `CraftAssembly.AssemblyToBodyPosition`; a part's own axis through `PartAxisToBody(LocalPose.Rotation, modelAxis)`; an axial vector
   (a torque) through `AssemblyAxialToBody`. Never `AssemblyToBodyBasis * q`, never `LocalPose.Rotation.Rotate(modelAxis)` read as a body vector, never a plain rotation of a part-local vector by the body basis alone (all miss the reflection).
3. **Body → screen for something attached to the vessel, Unity:** a body-frame vector becomes a root-local vector with `PartVesselRenderer.BodyToRootLocal` (X negated), then `vesselRoot.TransformDirection`. Do not take
   the camera-local path (`SimDirToDisplay` then the parent transform) for it: that path agrees with the root's frame only up to the same mirror. **Godot:** `GodotFrames.Position`/`Direction` as they are.
4. **Inertial / free directions → screen:** `SimDirToDisplay` then the root's *parent* (the sun light,
   airflow, the navball). Do not mix the two paths for one comparison.
5. **A model-axis claim needs a measurement on the rendered model**, not a reading of the cfg. Do not
   assume pivot = part = model frame (`21` §6.1 assumed it, and was wrong).
6. **Test with the geometry turned sideways, and with a craft that is not left-right symmetric.** Every mirror and 90° error here was invisible from one
   heading, and the bug report was "works facing west, wrong facing north". A symmetric craft cannot show a handedness error at all (plan 281's asymmetric craft, `AsymmetricCraft281Tests`,
   showed four effects the symmetric ones had hidden). If a test only checks one attitude, it checks nothing about the frame.
7. **The pilot's right is `forward × up` (§1.4), body −X.** Never call body +X, `up × forward` or "positive rotation about up" a right or a right turn. State a turn test
   against the physical right or the compass (heading rises clockwise seen from above), in a unit test that does not read another number the sim made.
8. **State "right" from the craft file, not from the code under test.** The file's +X is the side the editor draws a part on and the craft's right as built; plans 260 and 278 derived their expectation from the sim's own
   numbers and passed while the craft was mirrored. Check a drawn part pose against the craft file's own numbers composed by hand (`MirrorParityCheck`, `AsymmetricCheck`), not against the snapshot that fed the drawing.
9. **Textures: images in the Unity head's row order, no flipped v (`TextureCache`).** Sampling is by index in both engines. A texture whose row order was settled by eye
   has been wrong twice (plans 262 and 258).
10. **A rotation angle read from the sim and drawn on a model must be carried across the reflection and into the node's own axes (plan 282).** The sim's gimbal and control-surface deflections are about
    body-frame axes of the as-built craft; the model's numbers are one reflection away, so the same physical turn is a turn about the carried axis by **minus** the angle, and which model axis that is depends on how the part is mounted
    (a radial engine's own X is not the vessel's pitch axis). Turning a node about its own X/Y by the sim's numbers is wrong in sense (measured on the Kerbal X, both pitch and yaw, 7 of 7 nozzles mixed) and in axis. The rules are
    `PartPoseRules.Gimbal(..., PartControlAxes, partToNode)` and `PartPoseRules.ControlSurface` (hinge from `ControlSurfaceHinges`, sign from the flow direction), with the vessel's control axes in each part's frame in `RenderPartSnapshot.ControlAxes`.
    Check the drawn result against the sim's own thrust torque / the drawn trailing edge against the commanded axis: harness `gimbal-sense` and `surfaces`.

## 3. How to check a frame claim live

All of these run from an MCP `RunCommand` in play mode (`PeriapsisHarness`; see the live-loop notes):

| Question | Measurement | Correct when |
|---|---|---|
| Does the sim's sun match the light? | `vesselRoot.InverseTransformDirection(-light.forward)` vs `DescribeEc`'s `sunBody` | equal with X negated (the root's local frame is the body frame mirrored), Y and Z equal |
| Does a panel model follow the sim? | `dot(sunPivot.up, presenter.SimFacingWorld)` | 0 (facing ⟂ arm) |
| Is the panel aimed as well as it can be? | `dot(sunPivot.forward, sun)` vs `sqrt(1 − dot(arm, sun)²)` | equal |
| Which model axis is the arm? | `clone.InverseTransformDirection(sunPivot.up)` | a stable unit axis across copies |
| Does the sim hold the craft as drawn? | `AsymmetricPlacementReport`, `AsymmetricThrustReport`, `AsymmetricRcsReport` (Unity), `-harness asymmetric-physics -site orbit` (Godot) | each reports `pass true`: part offsets within 1 cm, thrust and drawn axis within 0.98 cosine on the same side, the RCS yaw torque of the sim and of the drawn lever arm the same (left) sign |

Turn the vessel (`PeriapsisHarness.Drive(0.6, 1.0, false, 6)` gives ~65° on a rover) and repeat. A
claim that holds at only one heading is a frame bug.

---

## 4. History (corrections in place)

- **2026-10-08** — panel tracking about "part +Y" (`ElectricalSystem`, plan 076) assumed pivot, part and
  model frames aligned *and* that `LocalPose` was body frame. Both were wrong (§1.1, §1.3). Replaced by
  model +X through `B · q`.
- **2026-10-08** — the panel renderer first copied the sim's tracking *angle* onto `sunPivot`. The sim's
  angle zero is not the model's, so panels sat 90° off. Replaced by turning the pivot to the sim's facing
  *direction*.
- **2026-10-08** — that direction first went through the camera-local path. It mirrored X relative to the
  vessel root (§1.2) and swapped the two 45° panels. Replaced by a body-frame cast into the root. The sim
  sun gained `PartFrameSun` for the same mirror (removed again by plan 281).
- **2026-10-16** — plan 278 (the owner's hand test of the Godot head: the Aeris 4A turned against its controls and its nose wheel, the wings were a strip, the flag hung upside down).
  Four causes, each with a test that failed before it: the yaw-right key and the wheel steering turned the craft to the left (§1.4); translate right pushed left (§1.4);
  the Godot part poses were not mirrored once in X (this chain, now moved into the sim by plan 281); facility textures had their v flipped and PNG part textures were not flipped, against the Unity
  head's row order. Corrected in place: plan 227 and plan 068 (their notes read the display's axis swap as a mirror), plan 258 and 260's "no X flip" for the Godot vessel, and the plan 262 texture claim.
- **2026-10-16** — plan 281: the sim's body frame is the craft as built (§0, §1.1). One reflection at the map from the file's numbers; the three display mirrors and the two sim-side compensations
  (`PartFrameSun`, `AssemblyOffsetToDrawnBody`) removed; the Godot parts posed without a mirror; the Unity root takes the mirror in `BodyToRootLocal`. The open `[H]` of §1.2 ("physics may be acting on the mirror image of the craft") was
  **confirmed by measurement and fixed**: before, a heavy tank on the craft's right put the sim's centre of mass 1.29 m to its left, a tilted engine pushed the craft toward the wrong side (60.34 m/s of 123.79 toward the right
  against an engine turned toward the left), an RCS block on the right that yaws the craft right pushed forward, a wing on the right gave a roll torque of the wrong sign (`AsymmetricCraft281Tests`, every number in the plan's Outcome).
- **2026-10-16** — plan 282: control surfaces are drawn (hinge about the transform's X, sign from the flow and lift normal) and gimbal nozzles turn about the vessel's pitch and yaw axes as they lie in each node's frame, by minus the angle. The `[H]` of rule 10 was **confirmed and was wider than guessed**: before, the central Kerbal X nozzle swung the wrong way in pitch as well as yaw (drawn torque -0.255 against the sim's +711,339 N m yaw, -0.255 against +716,282 pitch) and the radial nozzles fanned in and out.
- **2026-10-15** — the navball's ball rotation and marker placement moved out of the Unity `Navball` into `sim/Presentation/NavballPose` (plan 266), so the Godot head turns its ball by the same rule. Hand cases in `NavballPoseTests`: facing east puts north on the left, facing west on the right (a mirrored ball would swap them). The Godot ball needed a half turn about its pole on the install's mesh for the painted heading ribbon to read the heading under the reticle (measured: 270 at heading 090 without it); whether the Unity ball reads 090 or 270 at heading 090 was not measured (see plan 266 Outcome).
