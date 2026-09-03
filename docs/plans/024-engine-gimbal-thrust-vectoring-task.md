# 024 — Task: Engine gimbal thrust vectoring

Read `docs/plans/024-engine-gimbal-thrust-vectoring.md` for full architectural context, and
`docs/plans/how-to-implement-a-plan.md` for the process. **Stop before committing.**

**Unity scripts are C# 9.** Anything under `unity/Assets/` must compile as C# 9 — no `with` on
structs, no file-scoped namespaces, no `global using`, no raw strings. `sim/` and `data/` may use
modern C#; they reach Unity as netstandard2.1 plugin DLLs.

**If you touch `sim/` or `data/`, run `unity/sync-plugins.ps1` before considering this done.**

## Context files to read first

| File | Why |
|------|-----|
| `docs/18-engine-part-data.md` §5 | The `ModuleGimbal` field layout, and three findings that constrain this work: `gimbalRange` is a single uniform cone corpus-wide (§5.1), a block can ship commented out (§5.3), and the gimbal transform is usually *not* the thrust transform (§5.2) |
| `data/Parts/EnginePartData.cs` | `GimbalSpec` and `TryParseGimbal` already exist here |
| `data/Parts/RcsData.cs` | `BuildByPartName` — the shape the new gimbal map must copy |
| `data/Parts/ReactionWheelData.cs` | Second instance of the same pattern |
| `sim/Physics/FlightControls.cs` | `ControlTorque`, `RcsThruster`, `ControlTorqueResult`, and the doc comment stating the existing two-source blending policy |
| `sim/Physics/FlightSession.cs` (~line 460-520) | The substep loop that recomputes `ControlTorque` per substep and calls `StepWithAttitude` |
| `sim/Physics/PoweredPhysics.cs` | `StepWithAttitude`; its "un-gimballed-engine assumption" comment is what this task retires |
| `sim/Presentation/DemoFreePlaySession.cs` | `BuildRcsThrusters` (the join to copy), `StepPowered`, the catalogue maps built in `Create` |
| `sim/Craft/DemoEngineModule.cs` | `TryParseStockEngine` / `TryCreateStockThruster` — per-part thrust for mount shares, and the single-lumped-thruster limitation |
| `sim/Presentation/RenderFrameSnapshot.cs`, `SimPresentationAdapter.cs` | How sim state reaches the renderer |
| `unity/Assets/Periapsis/Scripts/PartVesselRenderer.cs` (~line 680-900) | `ApplyGimbalAnimation` and its call site; Block 14's rest-pose composition must survive |
| `docs/09-simulation-core.md` (~line 370-400) | The stability-assist and blending-policy paragraphs to extend |

## Block 1 — Gimbal data join

**File:** `data/Parts/EnginePartData.cs` (modify)

- Add a by-part-name build over a part list, returning each part's gimbal data, mirroring
  `RcsData.BuildByPartName` exactly in shape and null/empty behaviour.
- A part with no active `ModuleGimbal` must not appear in the map. A commented-out block is not
  active (docs/18 §5.3 names the part that ships one — use it as the test case).
- A part may carry more than one block (docs/18 §5.1 names the twin-nozzle engine). Decide and
  document whether the map keeps both or the widest cone; keeping both is preferred since the mount
  build needs per-nozzle arms later.

**Acceptance:** Block 6's build tests pass. No behaviour change anywhere else.

## Block 2 — Mount build

**File:** `sim/Presentation/DemoFreePlaySession.cs` (modify)

- Hold the catalogue gimbal map the same way `_rcsByPartName` and `_reactionWheelsByPartName` are
  held, built in `Create` from the external part catalogue.
- Build mounts from the vessel's assembly parts at step time, joined by part name, exactly as
  `BuildRcsThrusters` does: lever arm is the part's assembly-frame pose minus the assembly-frame
  centre of mass. A craft with no gimballed engine yields an empty list and therefore no authority.
- Each mount carries its lever arm, its cone half-angle, and its share of the vessel's thrust.
  Shares must be apportioned out of the session thruster's total (weight by each part's parsed max
  thrust where available, equal shares otherwise) so that force and torque remain consistent with
  the force actually applied. **Do not** change how the total thrust is computed — see the plan's
  Risk table.

**Acceptance:** a two-engine craft yields two mounts with the expected arms and shares; a
pod-only craft yields none.

## Block 3 — Gimbal authority in the torque blend

**File:** `sim/Physics/FlightControls.cs` (modify)

- Add the mount type (position, thrust share, cone half-angle) next to `RcsThruster`.
- `ControlTorque` takes the mounts and the current throttle, and fills demand in this order:
  reaction wheels, then gimbal, then RCS. Extend the existing remarks rather than writing a second
  policy note beside them.
- Per-axis gimbal capacity: for each mount, thrust share × throttle × arm × sin(cone), summed.
  **Pitch and yaw only — roll capacity is zero.** The plan explains why this is evidence-based.
- Capacity is zero when throttle is zero, when the engine is not firing, or when there are no
  mounts.
- The result must report the deflection the gimbal torque implies, so the caller can rotate the
  thrust vector by it. Do not have two places derive the angle independently.
- Stability assist interacts as it does today: with assist off, an axis with no commanded rate
  demands nothing, so it gets no gimbal either.

**Acceptance:** Block 6's authority tests pass; a craft with no mounts produces byte-identical
torque to today.

## Block 4 — Force, torque, and the deflection state

**Files:** `sim/Physics/FlightSession.cs` (modify), `sim/Physics/PoweredPhysics.cs` (modify)

- Hold the vessel's current deflection as state and slew it toward the demand inside the substep
  loop. Parts declaring `gimbalResponseSpeed` slew at that rate; others reach the demand at once.
  One aggregate deflection for the vessel, not one per part (see the plan).
- Rotate the thrust vector by the deflection and apply **both** the rotated force and its torque.
  The axial component falls by `cos θ` and there is a lateral component of `sin θ`; taking the
  torque without the force would manufacture angular momentum.
- Derive thrust direction per substep from that substep's attitude and deflection.
  `thrustDirectionOverride` stays the un-gimballed fallback for callers that pass one and have no
  mounts — do not silently ignore it.
- Update `PoweredPhysics`'s "un-gimballed-engine assumption" wording; it is no longer true, and a
  stale comment here is worse than none.

**Acceptance:** Block 6's momentum-consistency test passes; the editor checks in the plan's
Verification table behave as described.

## Block 5 — Snapshot and renderer

**Files:** `sim/Presentation/RenderFrameSnapshot.cs` (modify),
`sim/Presentation/SimPresentationAdapter.cs` (modify),
`unity/Assets/Periapsis/Scripts/PartVesselRenderer.cs` (modify)

- Carry the deflection the sim used (and which parts gimbal, if the renderer needs it) on the
  render snapshot, populated by the adapter.
- `ApplyGimbalAnimation` reads that and nothing else. Delete the `ReferenceMaxRate` normalisation
  and the local exponential smoothing — the sim owns the slew now, and two smoothers in series
  would lag visibly.
- **Keep Block 14's composition onto the model-authored rest rotation exactly as it is.** Replacing
  the rest pose was a real bug (nozzles rendered ~90° off) and it must not come back.
- Per docs/18 §5.2, do not assume rotating the gimbal transform carries the thrust origin — on 28
  of 35 engines they are different objects. The physics does not depend on the visual hierarchy.

**Acceptance:** with the engine lit and pitch input held, the nozzle on screen deflects in the
direction the craft is rotating, and returns to neutral when the throttle is cut.

## Block 6 — Tests

**Files:** `tests/Periapsis.Sim.Tests/GimbalAuthorityTests.cs`,
`tests/Periapsis.Sim.Tests/GimbalMountBuildTests.cs` (new)

Cover, at minimum:

- Capacity for a known single mount (1° cone, known arm, known thrust) — hand-computed expected
  value, not a value read back from the implementation.
- Zero roll capacity.
- Zero capacity at throttle 0; linear in throttle.
- Blend order: wheels-only when wheels suffice (no deflection, no RCS draw); gimbal before RCS when
  they do not.
- Momentum consistency: torque *and* lateral force present, axial thrust down by `cos θ`.
- A craft with no gimballed engine is unchanged from today.
- Engine shut mid-flip still departs (guards 021's deliberate "a flip must be able to build").
- Build: commented-out block yields nothing (docs/18 §5.3); twin-nozzle part yields both mounts;
  arms measured from the assembly CoM.

Then `dotnet test Periapsis.sln`, then `unity/sync-plugins.ps1`.

## Block 7 — Docs

**Files:** `docs/09-simulation-core.md` (modify), `docs/10-presentation-layer.md` (modify)

- `09`: extend the existing blending-policy paragraph to three sources and state the throttle
  gating and the `cos θ` cost. Record roll exclusion with its docs/18 §5.1 justification. Keep the
  existing stability-assist paragraph's point intact — assist is still a toggle over a rate-nulling
  law, and this change gives it more authority, not a different law.
- `10`: record that nozzle deflection is sim state the renderer reads, and that the renderer holds
  no angle of its own.
- Corrections go in place with the reason the earlier reasoning failed — do not silently patch.

## Implementation notes

- Do not bind new keys. Do not change `ApplyFlightInput`.
- Do not give stability assist an attitude-error term. Attitude hold is 023b's scope; this task
  only makes more authority available to it.
- Do not change how the total thrust or TWR is computed. The single-lumped-thruster limitation is
  named in the plan's Risk table and stays.
- `DebugOverlay.cs` untouched.
- Mirror `RcsData` / `BuildRcsThrusters` naming and structure rather than inventing a parallel
  vocabulary — a reader who knows the RCS path should recognise this one immediately.

## Done when

- [x] `dotnet test Periapsis.sln` green — 265 data + 839 sim
- [x] `unity/sync-plugins.ps1` run after sim/data changes
- [ ] Editor checks from the plan's Verification table — **not run.** The sim side is covered by
  four test classes, including `GimbalEndToEndTests`, which drives a real session on the pad and
  asserts the deflection reaches the render snapshot. What no test covers is what the nozzle looks
  like on screen.
- [ ] Unchanged-flight check from `docs/plans/023-flight-hud-and-orbital-ops.md` line 161 — still
  open from 023a, and this is the plan it was waiting on. Run it now.
- [x] Stop before commit — committed afterwards on explicit instruction

**Blocks 1-2 and 5 were delegated and needed correction; the record matters for the next delegation.**
Four defects were found in review, three of them in code that passed its own author's tests:
a twin-nozzle part had its thrust share counted twice (then, after the fix, halved in the fallback
branch); mount shares were apportioned from the catalogue's summed max thrusts rather than the thrust
actually applied, which would have given a three-engine craft triple authority; and the deflection
was derived from the torque MAGNITUDE, so nose-up and nose-down tilted the thrust the same way — half
of all steering inputs pushing the craft opposite to its own torque. All ten of that block's tests
passed with the sign bug in place, because every one of them tested `ControlTorque` in isolation and
none tested the force. `GimbalThrustRotationTests` and `GimbalEndToEndTests` exist to close that gap
and are the tests to extend rather than replace.
