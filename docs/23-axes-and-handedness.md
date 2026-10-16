# Axes and Handedness — Sim Frames vs Unity

**Status:** living document
**Created:** 2026-10-08 (plan 077 review, solar-panel tracking)
**Companion to:** `19-camera-and-origin-contracts.md` §1 (the three coordinate spaces), `09-simulation-core.md`
§1.1 (frame set)

> `19` covers *positions*: which space a point is in and how far it is from the origin. This document
> covers *directions and orientations*: which way an axis points once it has been through the sim → Unity
> conversions, and in particular where a **mirror** sneaks in. In one afternoon three separate bugs in one
> feature (sun-tracking panels) came from frame mistakes. Each one looked plausible on its own and each was
> invisible from one direction of view. Read this before writing code that compares a sim direction with
> something on screen (a light, a mesh axis, a transform's `forward`).

---

## 1. The frames a direction can be in

| Frame | Handedness | Up / nose | Where it comes from | Type |
|---|---|---|---|---|
| **Assembly** | sim (right-handed maths) | assembly +Y = stack/nose | `CraftAssemblyPart.LocalPose` — **every part pose stored in a vessel is in this frame** | `Pose` / `Quat` |
| **Body** | sim | body +Z = nose | `CraftAssembly.AssemblyToBodyPose(p)` = conjugation by `AssemblyToBodyBasis` (90° about +X) | `Quat` |
| **Control** | sim | control +Z = the pilot's nose, +Y = top | `ControlFrames.Compute` (plan 089): body rotation `K`, shortest arc from body +Z to the command part's forward `(AssemblyToBodyBasis * LocalPose.Rotation).Rotate(UnitY)`; attitude is `q · K` (`DemoFreePlaySession.ControlAttitude`) | `Quat` |
| **Model** | as authored in the `.mu` | — | the part's own mesh/transform hierarchy (`sunPivot`, `thrustTransform`, …) | Unity `Transform` |
| **Inertial / camera-local** | sim | Z-up | vessel attitude × body vectors; `SimPresentationAdapter.CameraLocal*` | `Vec3`, `Float3` |
| **Unity display (world)** | **left-handed**, Y-up | — | `DisplayScale.SimDirToDisplay` = `(x, z, y)` after the surface co-rotation | `Vector3` |
| **Vessel root local** | Unity | — | children of `Vessel_N` under `SimHost` | `Vector3` |
| **Godot display (world)** | **right-handed**, Y-up | — | `GodotFrames.Position`/`Direction` = `(x, z, −y)`: a proper rotation (−90° about X), **not** a mirror (plan 258) | Godot `Vector3` (double) |
| **Godot model import** | Godot | — | `.mu` data is Unity-authored, left-handed: one reflection (negate X, flip tangent W; triangle order kept — both engines cull clockwise-front, plan 271) in `GodotFrames.MeshPosition`/`MeshTriangle`. A node with a negative composed determinant (16 of 3,841 part nodes, none a wing) is drawn correctly: the Godot renderer flips its cull mode for it, as Unity's does (measured, plan 278). Texture coordinates are never flipped; images arrive in the Unity head's row order (`TextureCache`, plan 278) | Godot `Vector3` |
| **Godot vessel parts** | Godot | the craft as built | Each part holder is posed from the snapshot's body-frame pose **mirrored once in X** (origin `M·S·P`, basis `M·(S·Q·S)·M⁻¹`; `GodotFrames.VesselPartTransform`, plan 278), the same X mirror the Unity root applies (§1.2). The root itself is unmirrored. Body-frame directions meant for the screen (an RCS push, a panel's facing) go through `GodotFrames.BodyDirection`/`BodyPosition` | Godot `Transform3D` |
| **Navball display** | **right-handed**, screen axes | +X to the viewer's right, +Y up the screen, +Z toward the viewer; the nose is always `(0, 0, 1)`, the centre of the visible face | `NavballPose.TryOrientation` / `ToDisplay` (plan 266): rows `RowX` = the craft's right, `RowY` = its up orthogonalised against the nose, `RowZ` = the nose, all in navball-frame coordinates (x right/east, y up, z forward/north). A proper rotation. Unity reads it as `(x, y, −z)` (its overlay camera looks along +Z) with the frame-local `(x, y, z)` arriving as `(x, z, y)`; Godot uses it as is | `Vec3` |
| **Space-centre site** | prefab numbers left-handed | site +X east, +Y up, +Z north at the pad marker | `data/Scene/SpaceCentreSiteFrame` (plan 262): body-fixed east/north/up from the anchor's latitude and longitude. The map to body-fixed has determinant −1, the same reflection a `.mu` takes on import; the Godot site node's basis is `M·E·S·M⁻¹` | `Vec3d` |

**The Godot root has no X flip; the parts do (plan 278 correction).** Plan 258 posed the parts with the body-frame numbers
straight through the conjugated attitude (a part on body +X stayed on +X) and plan 260's asymmetric check agreed with it, because
the check derived its expectation from the same sim numbers. Both were wrong: the craft file's numbers are left-handed, so the
craft as built is the body frame with X mirrored, which is what the Unity root does (§1.2). With the unmirrored poses a part at
authored +X (the craft's right) hung on the craft's left and every part with a turn about Y or Z turned the wrong way round: the
Aeris 4A's delta wings came out edge-on (a strip of geometry) and its elevons at odd angles (worst vertex 13.65 m from the file's
composition, 26 of 40 parts on the wrong side). The independent oracle is the craft file's own numbers composed by hand
(`MirrorParityCheck`, `aeris-top`). The full Godot chain is in the header of `godot/Scripts/VesselNodes.cs`.

The control frame is body for every rocket with an upright pod (`K` is identity) and a +90 degree turn about body X for an
SPH cockpit, where the nose is body -Y and the roof body +Z. Pilot input, the control law, stability holds and the
navball use it; thrust (from the engines' own +Y) and rendering stay in the body frame.

Three relations between these are not obvious, and each one has caused a bug.

### 1.1 Part poses are *assembly* frame, not body frame **[C]**

`LocalPose.Rotation` is **not** the part's orientation in the vessel body frame. The renderer gets to body
frame with `AssemblyToBodyPose` (conjugation `B·q·B⁻¹`). It then poses the model with
`ToUnityPartRotation(body) = body · B`, so **the model frame in body coordinates is `B · q`**:

```
model axis v  →  body direction  (AssemblyToBodyBasis * LocalPose.Rotation).Rotate(v)
```

`q.Rotate(v)` on its own is a 90°-wrong answer that still produces reasonable-looking numbers. The
original panel-tracking code did exactly this. On a rover lying along body Z it gave every radially
mounted panel the same vertical tracking axis, and five panels made 0.32 EC/s under an overhead sun
instead of 8.2. Fixed in `EcPoolSnapshot` for tracking panels.

**Not yet audited:** fixed (non-tracking) panels still use `q.Rotate(DefaultPanelFacingLocal)`. Their +Z
facing was "confirmed" on two craft in that frame, which may only have matched by coincidence (`22`
review notes). Any other code that does `LocalPose.Rotation.Rotate(someModelAxis)` has the same suspicion
on it. Grep for it.

### 1.2 Sim → display is a reflection, and the vessel root is not one **[C]**

`SimDirToDisplay` maps `(x, y, z) → (x, z, y)`. Swapping two axes has **determinant −1**: it is a mirror,
not a rotation. Positions and free vectors that go through it (the sun light, airflow, body meshes) come
out as the correct mirror image. The world on screen is internally consistent. (Plan 278 note: this is a mirror of the *numbers* only, a relabelling of axes between a right-handed and a left-handed system. It does not reverse the sense of a turn: measured in the Unity editor, the original sim's yaw-right turned the craft counterclockwise seen from above, -2.93 degrees about the roof axis, a left turn, exactly as in Godot. See §1.4.)

The vessel root is built differently:

```csharp
t.localRotation = Quaternion.LookRotation(SimDirToDisplay(forward), SimDirToDisplay(up));
```

`LookRotation` always returns a **proper rotation**. Its local X is Unity's `up × forward`. That is the
*negative* of the mirrored body +X. Children are then posed by casting body-frame numbers straight into
the root's local space (`ReposeChildren`, "a plain double → float cast").

**Consequence:** the vessel root's local frame is the body frame **with X negated**. A body-frame direction
`(x, y, z)` and the same numbers read as root-local `(x, y, z)` point to mirror-image places across the
vessel's left/right plane.

Measured 2026-10-08 on a landed rover: the light direction expressed in the root frame was
`(0.032, 0.326, −0.945)`, while the sim's body-frame sun was `(−0.032, 0.326, −0.945)`. Only X differed.
After a 65° turn it was `(0.850, 0.387, −0.358)` in both once corrected.

**Why it hid:** the error is proportional to the lateral component. With the nose pointed at the sun it is
near zero and everything looks right; side-on, panels turned away from the sun. Two mirror-image 45°
panels also *swapped* their facings, while the vertical-arm pair (symmetric under the mirror) looked fine.

What we did about it, and what we did not:

- `ElectricalSystem.PartFrameSun` mirrors X on the sun direction before it meets part-pose geometry. The
  part numbers *are* what the player built and sees, so the sun is brought into their frame.
- The renderer turns a panel to a sim **body-frame** direction with `root.TransformDirection(new
  Vector3(x, y, z))`, a plain cast into the root. It does **not** go through the camera-local path
  (`SimDirToDisplay` then the parent transform). That path disagrees with the root's frame by the same
  mirror.
- Plan 080: pieces the sim *places* from part geometry (`DecouplerSplit` positions and ejection direction,
  `RemoveParts`, the dock-merge CoM shift, `ComputeSplitStates`) go through
  `CraftAssembly.AssemblyOffsetToDrawnBody`, which negates X after the assembly-to-body change of basis, so a
  split piece lands where it was drawn. Measured before the fix on stock three-clamp launch: fixtures jumped
  4.07 m and 2.03 m horizontally (exactly -2x) at release. Torque, CoM, docking and collision keep the
  unmirrored offset.
- **Open [H]:** the underlying mismatch is still there. Physics, torque and anything else that mixes
  body-frame part geometry with inertial directions may be acting on the mirror image of the craft on
  screen. Symmetric craft cannot show it. A deliberately asymmetric craft (one heavy side tank, one side
  RCS block) is the test. Plan 278 reasoned it through (the sim's craft is the mirror image of the craft as built, so
  a one-sided part turns it the wrong way) and filed it in `known-bugs.md` with the fix direction; the controls were fixed (§1.4).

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

### 1.4 The pilot's right is forward × up, and the sim's "right" axis is the left **[C]**

(Plan 278. Measured in the sim alone, `TurnDirection278Tests`, and on the drawn nodes of the Godot head, harness `wheels` and `turns`.)

The sim runs in a right-handed frame, in which the pilot's right is `forward × up`. The craft file's numbers are the game's
left-handed ones read right-handed, so body +X, which the code calls "right" (`FlightControls.Right`, "right = up × forward"), is the pilot's
**left**. Three things were written as if +X were right and the sign of a rotation were the sign of a turn on screen:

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
`east = up × north` is the mirrored sense (`PeriapsisHarness.LocalBasis`), so a right turn now reads as heading falling there. The Unity head has not been run
for this change (the MCP was unreachable); its sim is the same code, so the D key now turns its craft to the right. The Godot ascent script pressed the
opposite yaw key to work around the old sign (`AscentCheck`, its note said "the positive yaw key swings the nose to the left"); it now presses the named one and flies the
same orbit to the digit (73,050.4 x 113,353.4 m).

EVA walking (`EvaMotion.StepGround`) already turned about −up for a positive turn, so it was right; EVA free flight was not examined.

---

## 2. Rules

1. **Never compare a sim direction with a Unity direction until both are in one named frame.** Write the
   frame in the variable name (`sunBody`, `facingWorld`, `armInPart`). Most of these bugs were a correct
   vector compared with a correct vector from a different frame.
2. **Part pose → body:** `(AssemblyToBodyBasis * LocalPose.Rotation).Rotate(modelAxis)`. Never
   `LocalPose.Rotation.Rotate(...)` for a model axis.
3. **Body → screen for something attached to the vessel:** `vesselRoot.TransformDirection(new
   Vector3(x, y, z))`. Do not take the camera-local path. It mirrors X relative to the root.
4. **Inertial / free directions → screen:** `SimDirToDisplay` then the root's *parent* (the sun light,
   airflow, the navball). Do not mix the two paths for one comparison.
5. **A model-axis claim needs a measurement on the rendered model**, not a reading of the cfg. Do not
   assume pivot = part = model frame (`21` §6.1 assumed it, and was wrong).
6. **Test with the geometry turned sideways.** Every mirror and 90° error here was invisible from one
   heading, and the bug report was "works facing west, wrong facing north". If a test only checks one
   attitude, it checks nothing about the frame.

7. **The pilot's right is `forward × up` (§1.4).** Never call body +X, `up × forward` or "positive rotation about up" a right or a right turn. State a turn test
   against the physical right or the compass (heading rises clockwise seen from above), in a unit test that does not read another number the sim made.
8. **A craft on screen is the body frame mirrored once in X (§1.2).** The Unity root does it; the Godot part holders do it (`GodotFrames.VesselPartTransform`), and a body-frame
   vector meant for the screen goes through `BodyDirection`/`BodyPosition`. Check a drawn part pose against the craft file's own numbers composed by hand, not against the
   snapshot that fed the drawing.
9. **Textures: images in the Unity head's row order, no flipped v (`TextureCache`).** Sampling is by index in both engines. A texture whose row order was settled by eye
   has been wrong twice (plans 262 and 258).

## 3. How to check a frame claim live

All of these run from an MCP `RunCommand` in play mode (`PeriapsisHarness`; see the live-loop notes):

| Question | Measurement | Correct when |
|---|---|---|
| Does the sim's sun match the light? | `vesselRoot.InverseTransformDirection(-light.forward)` vs `DescribeEc`'s `sunBody` | equal, all three components |
| Does a panel model follow the sim? | `dot(sunPivot.up, presenter.SimFacingWorld)` | 0 (facing ⟂ arm) |
| Is the panel aimed as well as it can be? | `dot(sunPivot.forward, sun)` vs `sqrt(1 − dot(arm, sun)²)` | equal |
| Which model axis is the arm? | `clone.InverseTransformDirection(sunPivot.up)` | a stable unit axis across copies |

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
  sun gained `PartFrameSun` for the same mirror.
- **2026-10-16** — plan 278 (the owner's hand test of the Godot head: the Aeris 4A turned against its controls and its nose wheel, the wings were a strip, the flag hung upside down).
  Four causes, each with a test that failed before it: the yaw-right key and the wheel steering turned the craft to the left (§1.4); translate right pushed left (§1.4);
  the Godot part poses were not mirrored once in X (§1, "Godot vessel parts"); facility textures had their v flipped and PNG part textures were not flipped, against the Unity
  head's row order. Corrected in place: plan 227 and plan 068 (their notes read the display's axis swap as a mirror), plan 258 and 260's "no X flip" for the Godot vessel, and the plan 262 texture claim.
- **2026-10-15** — the navball's ball rotation and marker placement moved out of the Unity `Navball` into `sim/Presentation/NavballPose` (plan 266), so the Godot head turns its ball by the same rule. Hand cases in `NavballPoseTests`: facing east puts north on the left, facing west on the right (a mirrored ball would swap them). The Godot ball needed a half turn about its pole on the install's mesh for the painted heading ribbon to read the heading under the reticle (measured: 270 at heading 090 without it); whether the Unity ball reads 090 or 270 at heading 090 was not measured (see plan 266 Outcome).
