# 044-surface-handling-task.md — Implementation task

Read `docs/plans/044-surface-handling.md` for context, and `042`/`042b` for the architecture this
completes. Do not re-derive those decisions.

**Stop before committing.** Follow `docs/plans/how-to-implement-a-plan.md` Stage 3.

**Blocks 1 and 2 must not change any existing behaviour.** They add a capability; nothing consumes it
until Block 3. If the pad or runway moves during them, stop and report.

---

## Context to read first

| File | Why |
|---|---|
| `unity/Assets/Periapsis/Scripts/VesselCollisionProbe.cs` | What you are rewriting. Note the `ComputePenetration` call, the 1 mm filter at `:177`, and the reusable probe sphere — all artefacts of penetration recovery. |
| `unity/Assets/Periapsis/Scripts/FlightGroundCollider.cs` | The house pattern for a cast-based oracle with a body-fixed seam, including its warning about winding order and backfaces. |
| `sim/Presentation/DemoFreePlaySession.cs` — `ConsumePendingFacilityContacts`, `RestingSurfaceRadius`, `TryContactRadius`, `ApplySurfaceHold` | Where the resting surface is recorded today (in the touchdown branch — the thing that is wrong) and where it is read. |
| `sim/Physics/ObstacleContact.cs` | Response maths. Changing overlap-depth to distance-to-impact is a real change; read the existing tests first. |
| `unity/Assets/Periapsis/Scripts/PeriapsisHarness.cs` | How to test. `Launch`, `Describe`, `PlaceOverFacility`, `PlaceBesideFacility`, `ListFacilities`, `ListCraft`. |
| `docs/07-architecture-decisions.md` ADR-002 | No `UnityEngine` in `sim/`. |
| `unity/README.md` | Unity scripts are **C# 9**. |

**Verify Unity compiles by reading `Editor.log`, not the console.** `Unity_ReadConsole` filtered to
errors returned zero entries during 043 while the assembly was failing to build on a `CS1622`. Check
`%LOCALAPPDATA%\Unity\Editor\Editor.log` for `error CS`, or confirm the type is present in a loaded
assembly.

---

## Block 1 — Swept detection (behaviour-preserving except that the roof now stops a craft)

**File:** `unity/Assets/Periapsis/Scripts/VesselCollisionProbe.cs`.

Replace overlap-and-recover with `Physics.SphereCast` per collision sphere, from the craft's
**last known-clear pose** to the pose the step just produced. Keep one last-clear pose for the whole
craft, advanced only on a frame where every sphere swept clear.

Keep: the map-view guard, the `FacilityCollisionReady` guard, the layer mask, the
`FacilityGroundSurface` skip, and the report-even-when-empty contract (`042b` — an empty report is how
the session learns the craft left a surface; *no* report means "did not measure" and must stay
distinct).

Do not yet change what the session does with contacts.

**Acceptance criteria**
- [ ] `ComputePenetration`, the 1 mm filter and the reusable probe sphere are gone from the cast path.
- [ ] Pad launch and runway launch are unchanged — `Describe()` before and after, same numbers.
- [ ] `PlaceOverFacility("VehicleAssemblyBuilding", 8)` no longer falls through the roof.
- [ ] Same from 200 m. If this one still fails, the cause is the roof geometry rather than sampling —
      say so with the measurement rather than widening the sweep until it passes.
- [ ] The last-clear pose is seeded sanely at spawn and after `PlaceOverFacility` (a teleport), and a
      craft that starts inside geometry is not silently trapped.

---

## Block 2 — Support query (adds a fact, changes nothing)

**Files:** `VesselCollisionProbe.cs`, and the seam on `DemoFreePlaySession`.

Add a short downward sphere-cast from the craft's underside along local up, and report what it finds
as a *supporting surface*: its body-fixed radius, or nothing. Report it every frame the probe runs,
moving or still.

This is the fix for the defect in `044`'s Problem section: resting is a state, and asking "is
something under me" answers it for a stationary craft, where "am I penetrating something" cannot.

The session must still not act on it in this block.

**Acceptance criteria**
- [ ] A rover sitting still on the runway reports a supporting surface every frame.
- [ ] A craft in flight reports none.
- [ ] `Describe()` shows the reported support, so the next block can be judged against it.
- [ ] No existing behaviour changes. Pad and runway identical.

---

## Block 3 — Resting surface from the support query

**File:** `sim/Presentation/DemoFreePlaySession.cs`.

Set `_restingSurfaceRadiusMetres` from the reported support instead of from the touchdown branch, and
**delete `FacilitySurfaceQuietStepsBeforeRelease` and `_facilitySurfaceQuietSteps`** — the surface is
whatever the current cast found, so leaving it needs no timer.

Keep the reported/not-reported distinction: no measurement must leave the surface untouched, exactly
as now.

**Acceptance criteria**
- [ ] A rover at rest on the runway shows `resting surface > 0`. **This is the case that fails today.**
- [ ] A craft landed on the VAB roof shows `resting surface` within a metre of the roof's measured
      height, and stays there across frames.
- [ ] Sliding off a roof edge returns it to 0 with no timer involved.
- [ ] Map view does not release it.
- [ ] Pad unchanged: `restingOnPad: True`, contact radius = pad deck.

---

## Block 4 — Remove the recovery scaffolding

**Files:** `VesselCollisionProbe.cs`, `sim/Physics/ObstacleContact.cs`.

The no-bounce special case and any remaining deadbands exist because the craft used to be pushed out
of geometry. Remove them **one at a time**, running the pad and runway checks after each, so a
regression names its own cause. If one turns out to be load-bearing for a reason unrelated to
penetration recovery, keep it and write down why.

`ObstacleContact.OverlapDepth` becomes distance-to-impact under sweeps. Update the type, its tests,
and `docs/09` §6b together — a field whose name no longer matches its meaning is how the next
misreading starts.

**Acceptance criteria**
- [ ] Each removal is a separate step with the pad checked after it.
- [ ] `ObstacleContactTests` updated for swept semantics and passing.
- [ ] No jitter against a wall or on the pad.

---

## Block 5 — Verify and document

Work the plan's verification table in full with the harness and report each row's actual result,
including row 9's frame-time number. Update `docs/09-simulation-core.md` §6b.

---

## Implementation notes

- **`unity/sync-plugins.ps1` after every `sim/` change**, before Unity scripts use the new types.
- **C# 9 under `unity/Assets/`.**
- Do not touch `PinToRadius`'s missing `AftClearance` — it is deliberately out of scope and commented
  at the point it happens.
- Do not change the geometry source or the collider decode.

## Review focus

- **One owner per axis.** For landed / wheeled / on-pad / on-roof, exactly one of `PinToPad`,
  `PinToRadius`, `ApplyWheelDriving` and facility contact may set the surface-normal component.
- **Sweep origin.** The last-clear pose must be the pose the *whole shape* was clear at, not a
  per-sphere one, or a craft can be dragged through a corner.
- **Frames.** Contacts and the support query both cross the seam in body-fixed metres, with the
  rotation angle taken at the same UT on both sides.
- **The empty report still means something.** Do not let "nothing under me" and "did not look"
  collapse into one value; that collapse would drop a roof-resting craft the moment the player opened
  the map.
- **Claimed verification.** Every row of the table is one harness call. Run it; do not infer it.
