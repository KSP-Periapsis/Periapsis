# 1734: wheel twins steer about the suspension axis, rover drive direction and speed asymmetry

**Status:** items 1 and 4 DONE (squash-merged). Items 2 and 3 are measured only: their code is untouched and the decision is open (see below).
**Fixes:** nothing in known-bugs yet (owner reports 2026-11-16, main).

## Owner reports and what was found

### 1. The steer of a Radial twin wheel (`wheelMed`, TR-2L) tilts with the roll (FIXED)

Cause (`PartPoseNodes.UndoFlip`): a flipped (reflected) node takes its rotation conjugated by the reflection
`D = Mn^-1 F Mn`, where `Mn` is its parent's basis times its rest. `Mn` was the parent's *current* global basis. The
spin node sits under the steering hinge, so its parent's current basis carries the steer: the spin axle was reflected in a
frame that moves with the steer, and it was turned about the wrong axis. The tilt grows with the distance rolled and goes
when the steer is released, as the owner saw.

Fix: the reflection is taken in the parent's rest chain (`RestFrameUnder`, `RestOf`): every animated ancestor between the
flipped holder and the node is at its rest. An unanimated chain gives the same basis as before.

Checks:
- `GodotFrames.SelfTest` case 10c (a flipped node under an animated parent): passes with the fix. With the old frame
  (negative control, substituted temporarily and reverted) it fails with
  `a flipped node under an animated parent must turn as the unflipped one, reflected in its rest chain`.
  `-harness selftest`: 73 checks pass.
- Steered-twin check, drawn (`-harness wheels -site runway -craft testrover.craft`, the owner's craft, twins flipped by `mir`):
  the drawn spin axle's dot product with its steering hinge's up drifts from its first value by
  **0.986 with the old frame** (`axleTiltWithin: false`) and **0 with the fix** (`axleTiltWithin: true`). The steer is
  exercised: the drawn hinge matches the snapshot's steer angle to 0 degrees over 208 samples on both wheels of the pair.
- The same testrover run still exits 1 with both frames, on `steerWorldWithin` (hinge up 0.232, a tipped craft). That
  criterion is unrelated to this change and is not touched here.

### 2. Forward for "control from here" (NOT changed; decision needed)

The drive direction of a rolling wheel is `ForwardVesselFrame` = body +Z projected off the suspension axis, falling back to
body -Y (`DemoFreePlaySession.BuildContactElements`). It does not read the control part. For the owner's testrover the control
part is `landerCabinSmall` at identity rotation, so the control nose (the part's own +Y) is body +Y, the rover's up (the pod
sits on top). Its projection on the ground is zero, so there is no control-frame forward for that craft. The owner's note "the
window faces down" suggests a different front. **Question for the owner:** which horizontal direction should W drive for this
craft (the pod's window, the build facing, or a rule for a pod on top)?

### 3. One direction accelerates slower (measured; NOT changed)

Measured with a temporary install-backed test (removed; numbers kept here). 0 to 10 m/s at full throttle from rest on the pad:

| Craft | Forward | Reverse | Note |
|---|---|---|---|
| Crater Crawler, fresh rover | 3.80 s | 3.84 s | symmetric |
| testrover (owner craft), fresh rover | 1.16 s | 3.62 s | asymmetric |
| testrover, `TractionLimit` disabled (experiment, reverted) | 1.16 s | 1.56 s | the lead-load cut is most of the gap |
| Crater Crawler, reverse after a forward run that left the ground | - | 13.5 s | rover airborne at the end of the forward run |

Cause: `GroundContactDynamics.TractionLimit` (plan 341's lead-load rule). It takes the wheels ahead of the middle along the
drive direction; in reverse these are the rear pair, which carries little load on this craft, so the motor is cut. The
twins' torque is not the cause: with the cut off the remaining gap is 1.16 s against 1.56 s. Changing the wheelie guard is a
gameplay decision. Options: keep it, or base the lead on the direction the craft pitches (the drive's moment about the centre
of mass) rather than the heading sign.

### 4. The wheels harness `turnSense.within` on the Crater Crawler (FIXED: criterion corrected)

Cause: the harness judged the spin about `up x nose`, with the control nose. The Crater Crawler's control nose stands along
its suspension (the wheelbase runs along body Y), so `up x nose` is degenerate and the spin sum was zero; the heading used the
same nose. The criterion now follows the sim: each wheel's spin is judged about its own left (`up x ForwardVesselFrame` of
that wheel, carried in `ContactReadout.ForwardVesselFrame`), and the craft's heading uses `WheelSteerAxis` (the ahead axis the
steering uses; equal to the control nose for a plane).
Result: `-harness wheels -site runway -craft "Crater Crawler.craft"`: `turnSense.within: true` (nose 185.2 degrees clockwise
over the run, steering hinge 15.7 degrees clockwise, spin about left 591.7 rad over 2400 frames). Exit 0.

## Changed files
- `godot/Scripts/PartPoseNodes.cs`: `UndoFlip` takes the rest frame (`RestFrameUnder`, `RestOf`).
- `godot/Scripts/GodotFrames.cs`: `SelfTest` case 10c.
- `godot/Scripts/Harness/Flight/PartStateCheck.cs`: per-wheel spin sense, ahead-axis heading, `spinAxleTiltMax` / `axleTiltWithin`.
- `sim/Physics/GroundContactDynamics.cs`: `ContactReadout.ForwardVesselFrame` (optional trailing field).
- `sim/Presentation/DemoFreePlaySession.cs`: fills it.

## Checks
- Quick tier: `Periapsis.Data.Tests` 1346 passed; `Periapsis.Sim.Tests` 6181 passed, 1 skipped, 0 failed; 0 build warnings.
- `godot/Periapsis.Godot.csproj`: 0 warnings, 0 errors.
- `-harness selftest`: 73 checks pass.
- `-harness wheels` on the Crater Crawler: exit 0.
- `-harness wheels` on the owner's testrover: exit 1 on `steerWorldWithin` (both frames; see item 1).
