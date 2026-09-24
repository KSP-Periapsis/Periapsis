# 042b-facility-contact-resting-surface-task.md — Implementation task

Read `docs/plans/042b-facility-contact-resting-surface.md` for full context, and `docs/plans/042-facility-collision.md`
for the architecture this corrects. Do not re-derive those decisions.

**Stop before committing.** Follow `docs/plans/how-to-implement-a-plan.md` Stage 3.

**The blocks below are strictly ordered and blocks 1–2 must not change observable behaviour.** If they do,
stop and report rather than continuing — everything after builds on them.

---

## Context to read first

| File | Why |
|---|---|
| `sim/Presentation/DemoFreePlaySession.cs` — `ApplySurfaceHold`, `TryContactRadius`, `PinToRadius`, `PinToPad`, `ApplyWheelDriving`, `IsInPadFootprint`, `_standingOnPadDeck`, `PadRestBodyFixedPosition` | The whole of the surface hold. This is where the defect lives and where most of the work is. |
| `sim/Presentation/DemoFreePlaySession.cs` — `ApplyFacilityContacts`, `GetVesselCollisionSpheres`, `FacilityCollisionReady` | The `042` seam being corrected. |
| `sim/Physics/ObstacleContact.cs` | The response maths. **Do not change it** — this plan changes when it is called, not what it computes. |
| `unity/Assets/Periapsis/Scripts/VesselCollisionProbe.cs` | The probe: the `IsLanded` guard at `:77`, the collider name filter, and the `LateUpdate` application. |
| `unity/Assets/Periapsis/Scripts/DemoFreePlayHost.cs` (`:744` `Update`, `:801` `Session.Step`) | Where the ordering has to become explicit. |
| `unity/Assets/Periapsis/Scripts/SpaceCenter/FacilityCollisionBuilder.cs` | Where a ground/structure distinction can be made at build time. |
| `sim/Physics/WheelSuspension.cs` and `ApplyWheelDriving` | What facility contact must compose with for a rover. |
| `docs/07-architecture-decisions.md` ADR-002 | No `UnityEngine` in `sim/`. |
| `unity/README.md` | Unity scripts are **C# 9**. `sim/`/`data/` may use modern C#. |

---

## Block 1 — Resting surface as a value (behaviour-preserving)

**Files:** `sim/Presentation/DemoFreePlaySession.cs`, tests under `tests/Periapsis.Sim.Tests/`.

**Responsibility.** Replace the `_standingOnPadDeck` boolean with state describing *what the vessel rests
on*: nothing, terrain, or a surface at a known body-fixed radius. `TryContactRadius` returns the greater
of the terrain contact radius and the resting surface's radius.

In this block, **the only surface that can ever be recorded is the pad**, decided exactly where
`_standingOnPadDeck` is decided today (`:361`, `:481`, `:1772`, `:3856`) and cleared exactly where it is
cleared today (`:539`, `:1897`, `:2473`, `:2564`, `:3798`, `:3830`, `:3866`). Do not add facility surfaces
yet — that is Block 3.

This is a refactor. The pad's contact radius must come out **bit-identical** to
`PadRestBodyFixedPosition.Magnitude`, and the game must behave exactly as it does now.

**Acceptance criteria**
- [ ] A test asserts the pad's resting contact radius equals `PadRestBodyFixedPosition.Magnitude`
      exactly — compared against that property, **not** against a recomputation through the new path.
- [ ] Resting-surface selection returns the greater of terrain and surface radius, including the equal
      case and the case where the surface radius is *below* terrain (must not pull a craft down).
- [ ] Every existing pad, ascent and landing test passes **unedited**.
- [ ] In-Editor: launch from the pad before and after this block; deck hold radius, lift-off and altitude
      trace are the same. **This is the gate — if it differs, revert rather than continue.**

---

## Block 2 — Pending contacts, applied inside the step (behaviour-preserving)

**Files:** `sim/Presentation/DemoFreePlaySession.cs`, `unity/Assets/Periapsis/Scripts/VesselCollisionProbe.cs`,
`unity/Assets/Periapsis/Scripts/DemoFreePlayHost.cs`.

**Responsibility.** Move contact application from Unity's `LateUpdate` to inside the step, **before**
`ApplySurfaceHold` runs.

- The probe stops calling `ApplyFacilityContacts` directly. It hands contacts to the session as pending
  state.
- The step consumes and clears the pending contacts at a single defined point, ahead of the surface hold.
- **Make the ordering explicit at the host's call site.** Do not express it as a
  `[DefaultExecutionOrder]` or a reliance on `Update` running before `LateUpdate` — implicit framework
  ordering is what produced the current defect, and the next reader cannot see it.
- Contacts consumed are cleared, so a stale contact is never applied twice.

Keep the `IsLanded` guards in place for this block. Only the frame position changes; behaviour does not.

**Acceptance criteria**
- [ ] Contacts are applied before `ApplySurfaceHold` within the same step, and the ordering is legible at
      the call site without knowing Unity's execution model.
- [ ] Pending contacts are cleared on consumption; a frame with no new contacts applies nothing.
- [ ] Headless test: a lateral correction applied in step N is still present after step N+1's surface
      hold. **This is the invariant `PinToRadius`'s velocity overwrite currently breaks** — expect to
      discover it fails before Block 3 makes it pass, and say so rather than weakening the test.
- [ ] In-Editor: flying contact against a building behaves as it does today. No new jitter.

---

## Block 3 — Record a facility resting surface at touchdown

**Files:** `sim/Presentation/DemoFreePlaySession.cs`.

**Responsibility.** When `ApplyFacilityContacts` classifies a contact as a touchdown (normal within
tolerance of local up), record the contact's radius as the resting surface — then remove the session-side
`if (IsCrashed || IsLanded) return;`.

Clearing matters as much as setting. The surface must clear when the craft leaves it — under throttle, off
an edge, or on any transition that already clears `_standingOnPadDeck`. A surface that is set and never
cleared holds a craft at roof altitude over open ground; one that clears too eagerly drops it through the
roof.

**Symptom 1 closes here.** Verify it before moving on.

**Acceptance criteria**
- [ ] Land a rocket on a flat roof: it stays, across frames, with no teleport, sink or drift.
- [ ] Take off from the roof and land again: leaves cleanly, re-lands, surface re-decided not latched.
- [ ] Slide off the roof edge: falls to terrain and lands there — not held at roof altitude.
- [ ] Pad behaviour still unchanged (re-run Block 1's gate).
- [ ] Crash classification unchanged: a fast impact into a wall still crashes at the same threshold.

---

## Block 4 — Facility contact runs while landed

**Files:** `unity/Assets/Periapsis/Scripts/VesselCollisionProbe.cs`.

**Responsibility.** Delete `if (session.IsCrashed || session.IsLanded) return;` (`:77`). Keep the map-view
guard (`WorldScale.Factor != 1`) and the `FacilityCollisionReady` guard — those are legitimate.

**Before doing this, grep every reader of `IsLanded`** and state in your report which ones were considered
and why none is disturbed. This plan changes who may run while it is true; it must not change what it
means to the HUD, saves or warp.

**Symptom 2 closes here.**

**Acceptance criteria**
- [ ] A rover driven into the VAB wall stops at it.
- [ ] A rover on open terrain, far from any facility, behaves exactly as before — the contact path is
      inert when there is nothing to touch.
- [ ] Frame time on a landed rover does not regress measurably. Report the measurement; the probe runs a
      per-sphere `OverlapSphere` every frame and now runs in a state where it previously returned
      immediately.
- [ ] The list of `IsLanded` readers considered is in the report.

---

## Block 5 — Compose with the wheel path

**Files:** `sim/Presentation/DemoFreePlaySession.cs`.

**Responsibility.** For a grounded wheeled vessel, `ApplyWheelDriving` owns the surface-normal axis (ride
height, suspension). Facility contact must supply only the tangential constraint, so the two never correct
the same axis in the same step.

**Acceptance criteria**
- [ ] A rover driven along a wall under power slides; it does not stick, climb, or accelerate along the
      wall.
- [ ] A rover pressed into a wall does not jitter or oscillate.
- [ ] Wheel behaviour over open terrain is unchanged.

---

## Block 6 — Retire the collider name filter

**Files:** `unity/Assets/Periapsis/Scripts/VesselCollisionProbe.cs`,
`unity/Assets/Periapsis/Scripts/SpaceCenter/FacilityCollisionBuilder.cs`, possibly
`unity/ProjectSettings/TagManager.asset`.

**Responsibility.** The probe currently skips colliders whose name contains `ground`, `pad`, `launch`,
`crawlerway`, `ramp` or `shoulder`. Replace that with a distinction made at build time, where the builder
already knows which node it is building and from what. Prefer marking ground surfaces over allocating a
second layer.

This must be last. Un-filtering the pad before Block 3 would make the roof defect worse.

**Acceptance criteria**
- [ ] No name matching remains in the probe's hit filtering.
- [ ] Driving into the launch pad structures stops the craft (currently passes through).
- [ ] Landing on the pad deck is unchanged.
- [ ] **Log what became newly collidable and read the list.** Some of those colliders may have been
      excluded for a reason nobody wrote down; a surprise in that list is a finding, not noise.

---

## Block 7 — Documentation

- Update `docs/09-simulation-core.md`'s contact model section: the resting-surface rule replaces the pad
  special case.
- Add a note in place in `docs/plans/042-facility-collision.md` recording that its Future Enhancement §2
  turned out to be required rather than optional, pointing here. Do not silently edit `042`'s reasoning —
  the project records corrections with the reason the earlier judgement failed.
- Report every in-Editor check from the plan's table with its actual result.

---

## Implementation notes

- **`unity/sync-plugins.ps1` after any `sim/` change**, before Unity scripts reference new types.
- **C# 9 under `unity/Assets/`.**
- Do not change `ObstacleContact.cs`'s maths, the crash threshold, restitution, or the geometry source.
- Do not convert the probe to swept queries in this milestone — it is the right design and it is
  deliberately deferred so a regression here stays attributable.

## Review focus

Per `how-to-implement-a-plan.md`, defects in this project live at seams and pass their own block's tests.

- **Who owns the vertical.** For every combination of landed / wheeled / on-pad / on-roof, exactly one of
  `PinToPad`, `PinToRadius`, `ApplyWheelDriving` and facility contact may set the surface-normal
  component. Enumerate the combinations and check each.
- **Set and clear are symmetric.** Every path that records a resting surface has a path that clears it.
  The bug this plan fixes was a flag set in one place and consumed in another that did not agree.
- **Ordering is legible.** If the reason contacts land before the surface hold is "Unity runs `Update`
  before `LateUpdate`", it is not fixed.
- **Block 1 and 2 really were no-ops.** Diff the pad's behaviour, do not assume it.
- **Guard removal did not widen scope.** Dropping the `IsLanded` guards must not let contacts apply while
  crashed, in map view, or before the collision geometry is ready.
