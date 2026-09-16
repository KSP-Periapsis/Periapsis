# 039e-wheel-visual-presentation — Task

Read `docs/plans/039-rover-driving.md` first, particularly milestone 039e's own description. This
milestone touches both `sim/Presentation/RenderFrameSnapshot.cs` (adding the scalars) and
`unity/Assets/Periapsis/Scripts/PartVesselRenderer.cs` (consuming them) — it is the bridge milestone, not
purely one side. No code in this doc is prescriptive — read the actual files. **This cannot be fully
verified without the Unity Editor — see the note at the end. Stop before committing.**

## Context to read first

- `sim/Presentation/RenderFrameSnapshot.cs` — read `RenderVesselSnapshot`/`RenderPartSnapshot` in full,
  and specifically the existing `GimbalPitchRadians`/`GimbalYawRadians` scalars: these are the precedent
  for "per-part animation state travels as scalars on the snapshot," not as a richer per-part object
  graph. Follow that shape for the three new wheel scalars (steering angle, spin angle, suspension
  compression).
- `sim/Presentation/SimPresentationAdapter.cs:203` (`BuildRenderParts`) — where `RebaseToCentreOfMass`
  then `AssemblyToBodyPose` currently run to build each part's snapshot pose. This is where the new
  wheel scalars get read off 039c's `WheelState` and attached to the corresponding part's snapshot.
  **Ordering matters here already project-wide** — `sim/Craft/CraftAssembly.cs:204`–`:216` documents
  why rebase-then-basis, never the reverse; this milestone doesn't add a new ordering rule, but must
  not violate the existing one while wiring wheel data through the same path.
- `unity/Assets/Periapsis/Scripts/PartVesselRenderer.cs:834` (`ApplyGimbalAnimation`) — **read this
  method line by line; it is the template for `ApplyWheelAnimation`.** Note in particular:
  - `:406` (`RebuildChildren`) and `:479`–`:496` — how each gimbal transform's authored rest
    `localRotation` is captured once at clone time, keyed by transform name (a part can have several
    named sub-transforms). A wheel needs at least three: a steering hinge, a spin axle, and a
    suspension strut.
  - `:665` (`ReposeChildren`) — where per-frame values get applied.
  - `:859`–`:863` — **the trap this milestone must not repeat.** The comment there explains that
    composing onto the captured rest rotation (`restRotation * Quaternion.Euler(...)`), never
    replacing it (`Quaternion.Euler(...)` alone), is what gimbal got wrong the first time, producing
    90°-rotated nozzles. The same mistake on a wheel would misorient the tyre or strut, not just look
    slightly off.
  - `:1270`–`:1290` (`ToUnityPartRotation`) — the `(B q B⁻¹) ⊗ B = B ⊗ q` recovery. Read before writing
    any wheel-visual rotation math; do not re-derive this from scratch.
- `unity/Assets/Periapsis/Scripts/RcsThrusterVisualizer.cs` — a second precedent, for a duty-cycle-style
  visual driven by a per-thruster scalar rather than a single continuous angle; worth a skim for how it
  finds its target transforms, even though gimbal is the closer structural match.
- `docs/plans/how-to-implement-a-plan.md`'s "What cannot be delegated at all" section — this milestone
  is exactly the kind of change that section is about.

## Block 1 — Snapshot scalars

Add per-wheel steering angle, spin angle, and suspension compression to the vessel render snapshot,
alongside the existing gimbal scalars. Match whatever indexing/keying 039c's `WheelState` array already
uses (by part instance id, if that's what 039c settled on) so `BuildRenderParts` can look each one up
without inventing a second key scheme.

## Block 2 — `ApplyWheelAnimation`

In `PartVesselRenderer`, following `ApplyGimbalAnimation`'s exact shape: at clone time, find each
wheel's named sub-transforms (steering hinge, spin axle, suspension strut — the actual transform names
depend on the corpus's wheel part models; find them by inspecting the part's hierarchy the way gimbal's
`GimbalTransformName` was identified) and capture their rest rotations/positions. Every frame, compose
the live steering/spin/compression values onto those captured rest poses — never replace them.
Suspension compression is a translation along the strut's travel axis, not a rotation; steering and
spin are rotations about their respective transform's own axis.

## Block 3 — In-Editor verification

This is the part of the milestone that cannot be delegated or unit-tested. Load a corpus rover part (or
a test craft assembled from one) in the Unity Editor, drive it (using 039c's driving branch — this
milestone assumes 039c and, for a real drive test, 039d/039f are far enough along to move the vessel;
if they aren't yet, verify statically by setting `WheelState` values directly and checking the visual
response) across a location with a known, visible slope, and confirm:

- The wheel on the uphill side visibly compresses more than the downhill one.
- The steering hinge visibly turns with steering input, composed onto its authored rest angle (not
  snapped to a fixed absolute angle).
- The spin axle visibly rotates with vehicle speed, in the correct rotational sense for the direction of
  travel (a wheel spinning backwards while the vehicle moves forward is the sign-error failure mode
  `how-to-implement-a-plan.md`'s "Seam" table warns about generally).

Record what was actually seen, not just "implemented," in this milestone's completion note — per this
project's working agreement to run the acceptance test before accepting.

## Done when

- [ ] Snapshot scalars added, correctly keyed to 039c's per-wheel state.
- [ ] `ApplyWheelAnimation` composes onto captured rest poses (verified by reading the diff, not just
  by it looking right once).
- [ ] Block 3's in-Editor checks are done and their outcome is recorded.
- [ ] `dotnet test` for `sim/`/`data/` stays green (the snapshot addition should not touch anything
  Editor-dependent).
- [ ] `docs/plans/039-rover-driving.md` has 039e ticked.

Then **stop and report what you saw.** Do not commit.
