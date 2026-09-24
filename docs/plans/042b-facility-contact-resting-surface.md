# 042b-facility-contact-resting-surface.md — Land on roofs, and collide while landed

## Goal

A craft that touches down on a building roof stays on the roof. A rover driven into a building stops at
its wall. Both work today's launch and terrain behaviour unchanged. This is the corrective follow-on to
`042`, which shipped working air-to-building contact and two defects that share one cause.

---

## Problem

### Observed symptoms

Reported from play, 2026-09-24:

1. **Landing on a building teleports the craft to the ground at its base.** Contact is detected and the
   descent does stop — then on the next frame the craft is somewhere else entirely, at terrain level.
2. **A rover never collides with anything at the space centre.** Not a weak or intermittent contact —
   nothing at all, at any speed, against any structure.

### Root cause: `IsLanded` is being used to mean two different things

`042`'s implementation treats `IsLanded` as "the surface hold owns this vessel, facility contact must
stand down". It is also *set* by facility contact. Those two uses are incompatible, and each symptom is
one half of the collision between them.

**Symptom 2 is a direct early-return.** Both sides of the seam refuse to run while landed:

- `VesselCollisionProbe.cs:77` — `if (session.IsCrashed || session.IsLanded) return;`
- `DemoFreePlaySession.ApplyFacilityContacts` — `if (IsCrashed || IsLanded) return;`

A rover is `IsLanded == true` by definition: `_isGroundedAndWheeled = (IsLanded || IsCrashed) &&
_wheelParts.Count > 0`. So for a rover the facility contact path is not weak, it is unreachable. The
guard arrived as `adc4112` ("skip facility contacts when vessel is on ground surface") — a workaround for
symptom 1, which is why the two defects are one item.

**Symptom 1 is the surface hold pinning to terrain.** Frame by frame:

| # | What happens |
|---|---|
| 1 | Craft descends onto a roof; the probe reports a contact whose normal is within 30° of local up. |
| 2 | `ApplyFacilityContacts` resolves it, and `normalDotUp >= 0.866` sets **`IsLanded = true`**. |
| 3 | Next `Session.Step` → `ApplySurfaceHold` takes its `if (IsLanded)` branch → `PinToRadius(phys, body, contact, …)`. |
| 4 | That `contact` came from `TryContactRadius`, which returns `SurfaceQuery.ContactRadius` — **the terrain radius at that lat/lon**. The building is not in the calculation. `PinToRadius` sets the position magnitude to it, teleporting the craft to the dirt. |
| 5 | `IsLanded` is now true, so both early-returns above fire. Nothing can push it back out. It stays at the bottom. |

So the touchdown branch sets a flag that disables the mechanism which would maintain it, then hands the
vessel to a pin that only knows about terrain.

`PinToRadius` also overwrites velocity with `BodyFixedFrame.SurfaceVelocity(pos, …)` — body-relative zero.
That matters for the rover fix too: any lateral correction a facility contact makes to a landed craft is
wiped by the next pin unless the ordering changes.

### Why the existing pad case works, and why it does not generalise

The launch pad already solves exactly this problem, by hand, for exactly one surface.
`TryContactRadius` raises `contactMetres` to `PadRestBodyFixedPosition.Magnitude` when
`SpawnedOnPad && (_standingOnPadDeck || IsInPadFootprint(phys))`. A craft on the pad is therefore pinned
to the deck, 25 m above the dirt the elevation sampler reports, and behaves correctly.

There is no equivalent for any other facility surface, because there was never any other facility surface.
`042` listed this generalisation as **Future Enhancement §2** and scoped it out as optional tidying. That
judgement was wrong: roof landing does not work without it. Recorded here rather than quietly fixed,
because the reasoning that deferred it — "the pad is the one path that currently works, don't disturb
it" — is still correct about the *risk*, and this plan has to respect that while removing the assumption.

### Three deviations from `042` that produced the surrounding thrash

Not defects in themselves, but they explain the ~30 `fix:` commits and they bear on the fix.

| Deviation | Consequence |
|---|---|
| **Penetration recovery instead of sweeps.** The probe uses `Physics.OverlapSphere` + `ComputePenetration`. `042` Decision 4 specified sweeping from the last known-clear pose so the vessel never enters geometry and there is nothing to recover from. | The commit log is a tuning history against a state the design meant to prevent: `"skip tiny penetrations to prevent pad jitter"`, `"no-bounce contact resolution"`, threshold changes at 1 mm / 5 m / 20 m. |
| **Contacts applied after the commit.** `Session.Step` runs in `DemoFreePlayHost.Update` (`:801`); the probe runs in `LateUpdate`. `042` Block 3 specified *within* the step, after the surface hold, before the commit. | This is the mechanical reason step 3 in the table above wins: the correction lands after the world is committed, and the next step's `ApplySurfaceHold` overwrites it. |
| **Name-based ground filtering is back.** The probe skips colliders whose name contains `ground`, `pad`, `launch`, `crawlerway`, `ramp` or `shoulder`. | Ground colliders share the collision layer with buildings, so the layer is not separating what it was added to separate. It also silently disables contact with the launch pad's own structures, and it reintroduces the name heuristic `042` Block 1 removed from `PartLoader`. |

One deviation in the other direction, and it is worth recording as a success: `235988e` **decoded
`BoxCollider`, `SphereCollider` and `CapsuleCollider`** from the facility prefabs, with an `assetprobe`
mode and a write-up in `14`. That closes the primitive gap `042` measured at 66% of authored collision on
the built tiers and scoped out as a workshop milestone. `042`'s Decision 1 fallback branch is
correspondingly less load-bearing than planned.

---

## Solution

One structural change, not three patches: **separate "the vessel is resting" from "terrain owns the
vessel's altitude".**

### Decision 1 — a resting surface is a value, not a boolean

Replace the single `_standingOnPadDeck` latch with a small piece of state describing *what the vessel is
resting on*: none, terrain, or a facility surface at a known body-fixed radius.

`TryContactRadius` then has one rule instead of a special case — return the greatest of the terrain
contact radius and the current resting surface's radius, whatever that surface is. The pad becomes the
first instance of the general case rather than the only case, and `PinToRadius` holds a craft on a roof
for the same reason it already holds one on the deck.

The resting surface is decided at touchdown, the one moment the geometry is fresh, and is cleared when
the craft leaves. That is the discipline `_standingOnPadDeck` already documents ("re-decided from
`IsInPadFootprint` at each touchdown"); this plan widens what can be recorded, not when.

**The pad's own behaviour must be bit-identical afterwards.** The existing latch and footprint test are
the initialiser for the general mechanism, not something it replaces. See Verification.

### Decision 2 — facility contact runs while landed

Delete both `IsLanded` early-returns. Landed is precisely when a rover needs facility contact, and a craft
resting on a roof needs the contact that is holding it there to keep being evaluated.

What replaces the guard is not another condition but the ordering in Decision 3: the surface hold stops
fighting the facility contact once it knows which surface the craft is on, so there is nothing to guard
against.

The probe keeps its two legitimate guards — map view (`WorldScale.Factor != 1`) and
`FacilityCollisionReady`.

### Decision 3 — apply contacts inside the step, ahead of the surface hold

Contacts must be applied where `042` Block 3 said: within the step, before `ApplySurfaceHold` runs, so the
hold sees the corrected position and the resting surface rather than overwriting them.

The probe computes contacts in Unity and cannot be called from inside `sim/`. The arrangement that keeps
ADR-002 intact and the ordering explicit: the probe hands its contacts to the session as *pending* state,
and the step consumes and clears them at the defined point. One frame of latency, which the ground contact
path effectively has too.

Do not rely on Unity script execution order to achieve this. Make the host's call sequence explicit —
implicit ordering between `Update` and `LateUpdate` is what produced the current behaviour, and an
ordering that is a property of the call site can be read; one that is a property of the framework cannot.

### Decision 4 — composition with the wheel path, not replacement

For a grounded wheeled vessel, `ApplySurfaceHold` calls `ApplyWheelDriving`, which holds ride height and
drives tangentially. Facility contact must compose with that: the wheel model keeps owning the vertical
against terrain, and facility contact supplies a lateral constraint that stops the rover at a wall.

The failure to avoid is double resolution — the wheel path and the facility path both correcting the same
axis in the same step. Facility contact for a landed wheeled vessel should apply its tangential correction
and leave the surface-normal axis to the wheel model.

### Decision 5 — retire the name filter, once, and by fixing the layer

The probe's `ground`/`pad`/`launch`/… name check exists because ground colliders are on the collision
layer. Either give ground surfaces their own layer or mark them at build time from the data — the
`FacilityCollisionBuilder` already knows which node it is building and from what. Then the probe stops
guessing from strings, and contact with the launch pad's structures starts working.

This is the lowest-risk item here and the easiest to verify, but it must not be done *before* Decision 1:
un-filtering the pad while the surface hold still pins to terrain would make symptom 1 worse, not better.

### What this plan does not do

- **It does not convert the probe from penetration recovery to sweeps.** That is `042` Decision 4 and it
  remains the better design, but changing detection and response in one milestone would make a regression
  impossible to attribute. Deferred deliberately; see Future Enhancements.
- **It does not touch the crash threshold, restitution, or the response maths** in `ObstacleContact.cs`.
- **It does not change the geometry source.** The collider decode from `235988e` stands.

---

## File Changes Summary

| File | Change | Rationale |
|---|---|---|
| `sim/Presentation/DemoFreePlaySession.cs` | Modify | Resting-surface state replacing the `_standingOnPadDeck` latch; `TryContactRadius` returns the greatest of terrain and resting surface; pending-contact intake; `ApplyFacilityContacts` loses its `IsLanded` guard and moves inside the step ahead of `ApplySurfaceHold`. |
| `unity/Assets/Periapsis/Scripts/VesselCollisionProbe.cs` | Modify | Drop the `IsLanded`/`IsCrashed` early-return; hand contacts over as pending state instead of applying them in `LateUpdate`; remove the collider name filter. |
| `unity/Assets/Periapsis/Scripts/DemoFreePlayHost.cs` | Modify | Make the probe → step ordering explicit at the call site rather than implicit in `Update`/`LateUpdate`. |
| `unity/Assets/Periapsis/Scripts/SpaceCenter/FacilityCollisionBuilder.cs` | Modify | Distinguish ground surfaces from structures at build time so the probe needs no name filter. |
| `unity/ProjectSettings/TagManager.asset` | Modify (maybe) | Only if ground surfaces get their own layer rather than a build-time mark. Prefer the mark. |
| `tests/Periapsis.Sim.Tests/` | New/Modify | Resting-surface selection; the pad's radius unchanged; landed-vessel contact reaches resolution. |
| `tools/Headless` | Modify | Ordering test: a facility correction survives the following step's surface hold. |
| `docs/09-simulation-core.md` | Modify | Update the contact model section `042` added — the resting-surface rule replaces the pad special case. |
| `docs/plans/042-facility-collision.md` | Modify | Record in place that Future Enhancement §2 was required, not optional, and point here. |

---

## Implementation Order

Strictly ordered — the intermediate states are worse than the current behaviour if taken out of order.

1. **Resting-surface state and `TryContactRadius`.** Terrain and pad only; no facility surfaces recorded
   yet. **The observable behaviour after this step is unchanged** — the pad's radius must come out
   identical. This is a refactor with a regression bar, and it is the risky one.
2. **Pending-contact intake and ordering.** Move application inside the step ahead of `ApplySurfaceHold`.
   Still guarded on `IsLanded`, so behaviour is again unchanged; only the frame position moves.
3. **Record a facility resting surface at touchdown**, and drop the `IsLanded` guard in the session. Roof
   landing should now work. Symptom 1 closes here.
4. **Drop the probe's `IsLanded` guard.** Rover collision should now work. Symptom 2 closes here.
5. **Wheel-path composition** — verify a rover is not double-resolved, and constrain facility contact to
   the tangential axis for a grounded wheeled vessel.
6. **Retire the name filter** via a build-time ground/structure distinction. Pad structures become
   collidable.
7. **Tune and verify in-Editor**, then update `09` and the `042` cross-reference.

Steps 1 and 2 are deliberately no-ops in observable behaviour. If either changes what the game does, stop:
something about the current behaviour was not understood, and steps 3–6 will build on that
misunderstanding.

---

## Verification

### In-Editor — the checks that matter

| # | Check | Expected | Why it is independent |
|---|---|---|---|
| 1 | **Launch from the pad, ordinary ascent.** Run before and after step 1, compare. | Identical: deck hold at the same radius, same lift-off behaviour, same altitude trace. | `PadRestBodyFixedPosition.Magnitude` is a value the refactor must reproduce exactly. A regression here means the generalisation changed the case it was supposed to preserve. |
| 2 | Land a rocket on a flat building roof. | Stays on the roof across frames. No teleport, no sink, no drift. | The reported symptom. |
| 3 | Take off from that roof and land again. | Leaves cleanly, re-lands on the roof. Resting surface is re-decided, not latched from before. | Catches a resting surface that is set but never cleared — which would make a craft "land" on a roof it has flown away from. |
| 4 | Land on the roof, then drive/slide off the edge. | Falls to terrain and lands there. | Catches the opposite: a resting surface that never clears, holding the craft at roof altitude over open ground. |
| 5 | Drive a rover into the VAB wall. | Stops at the wall. | The reported symptom. |
| 6 | Drive a rover along a wall under power. | Slides, does not stick, does not accelerate along the wall, does not climb. | Catches double resolution between the wheel path and facility contact (Decision 4). |
| 7 | Drive a rover over open terrain, nowhere near a facility. | Wheel behaviour identical to today. | Facility contact now runs while landed; this confirms it is inert when there is nothing to touch. |
| 8 | Drive into the launch pad structures (after step 6). | Stops. | The name filter currently makes this pass through. |
| 9 | Land on the pad deck normally. | Unchanged from today. | Step 6 removes `pad` from the filter; the deck must still be the deck. |
| 10 | Rocket into a wall at high speed. | Crashes, at the same threshold as a hard terrain landing. | Unchanged from `042`; confirms the reordering did not change classification. |

### Automated

- **The pad radius is unchanged** by the Decision 1 refactor — assert against
  `PadRestBodyFixedPosition.Magnitude` directly, not against a recomputation of the new code path.
- Resting-surface selection returns the greater of terrain and facility radius, including when they are
  equal and when the facility is *below* terrain (a surface in a hollow must not pull the craft down).
- A landed vessel's reported contact reaches `ObstacleContactResolution` — a direct test of the guard
  whose removal is the whole of symptom 2.
- **Ordering, headless:** a lateral facility correction applied in step N is still present after step
  N+1's `ApplySurfaceHold`. This is the invariant `PinToRadius`'s velocity overwrite currently breaks.
- Existing `042` tests (`ObstacleContactTests`, `VesselCollisionShapeTests`) pass unedited — this plan
  changes when and whether resolution is called, never its maths.

---

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---|---|---|
| **The pad is the one path that reliably works, and step 1 rewrites its mechanism.** `011`/`027` behaviour is worth more than this plan's tidiness. | **High** | Step 1 is a behaviour-preserving refactor with check 1 as its gate, run before and after. If the pad's radius is not bit-identical, revert step 1 rather than proceeding. |
| Resting surface set but never cleared → craft held at roof altitude over open ground, or "landing" on a building it left. | High | Checks 3 and 4 are specifically these two failure directions. Clear-on-leave must be tested, not assumed. |
| Double resolution between wheel path and facility contact — a rover that climbs walls or jitters. | Medium | Decision 4 constrains facility contact to the tangential axis while grounded and wheeled; check 6. |
| Facility contact now runs every frame while landed, where it previously returned immediately. Cost, and exposure to bugs that the guard was hiding. | Medium | Check 7 covers the inert case. Watch the frame time on a rover with many parts; the probe is per-sphere `OverlapSphere`, which is not free. |
| Penetration recovery is retained, so jitter tuning (1 mm threshold, no-bounce) stays load-bearing. | Medium | Accepted for this milestone, and the reason the sweep conversion is written up rather than dropped. Deliberately not combined with this change. |
| Removing the name filter exposes colliders that were silently excluded — possibly including ones that should be excluded for a reason nobody recorded. | Low–Medium | Step 6 is last and independently revertible. Log what becomes newly collidable and read the list before accepting it. |
| `IsLanded` is read in many places beyond the surface hold. | Medium | This plan changes what *sets* it on a roof and who is allowed to run while it is true; it does not change its meaning for HUD, save/load or warp. Grep every reader before step 3 and state which were considered. |

---

## Future Enhancements

1. **Convert the probe from penetration recovery to swept queries** — `042` Decision 4, unimplemented.
   The invariant it buys is that the vessel never enters geometry, which retires the 1 mm threshold, the
   no-bounce special case and the jitter tuning as a class rather than one at a time. The single highest
   -value follow-up, and deliberately not bundled here.
2. **Retire `SpawnedOnPad` from the contact path.** Once a resting surface is a value, the pad needs no
   flag of its own; `SpawnedOnPad` should govern spawn, not contact.
3. **Per-part contact instead of spheres**, using the collision meshes Block 1 now flags — matters for
   landing legs and for resting on a structure edge.
4. **Facility damage.** `17` §8.1's 76 destructible structures and their wreck spawners; `17` §10 item 4's
   undecoded `661100F7` payload is the blocker for using a building's own authored impact tolerance.
