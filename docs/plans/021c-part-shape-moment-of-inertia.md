# 021c-part-shape-moment-of-inertia.md — Size, not just mass position, resists spin

**Status: PLAN.** Companion task doc: `docs/plans/021c-part-shape-moment-of-inertia-task.md`. Third
of a four-plan series (`021a`–`021d`) scoped together after testing `020`'s vessel-attitude work in
Unity surfaced several related gaps — see `021a-atmosphere-corotation.md`, `021b-live-lifting-
surfaces.md`, and `021d-reaction-wheels-and-rcs.md` for the others. **Independent of all three** —
implement in any order, alone or in parallel. Follow-on to `019-atmosphere-and-drag.md` and
`020-vessel-attitude-dynamics.md`.

## Goal

A vessel's resistance to spinning reflects each part's own physical size, not only where its mass
sits. Two craft with identical part masses at identical offsets from centre of mass, but built from a
few large parts versus many small ones, currently get the exact same moment of inertia — today's
model treats every part as a point.

## Current state this plan builds on

- **`sim/Physics/MomentOfInertia.cs`'s own remarks document the simplification precisely**:
  `I = Σᵢ mᵢ|rᵢ−CoM|²`, "good enough that a long, thin craft is harder to spin than a squat one... not
  a claim of matching real or stock rotational inertia," with "a real inertia tensor" named as a local
  future upgrade. This plan is that upgrade's first, still-scalar (not tensor) increment: adding each
  part's own size, not yet its orientation-dependent shape.
- **The data to do this already exists and is already loaded**: `data/Parts/DragCubeSet.cs`'s
  `DragCube.Extent` (bounds half-extent in the part's own frame, decoded corpus-wide in `019`) is
  available for every part with a drag-cube entry — the exact same per-part join `VesselAeroSampler.
  ResolveByPartName` already performs by part name for the drag-cube path. Nothing today combines a
  part's own extent with its mass into the inertia sum; parts contribute only as points regardless of
  how large they are.

## Solution

`MomentOfInertia.Compute` gains, for every part whose `DragCube.Extent` is resolvable via the same
part-name join `VesselAeroSampler` already builds, that part's own solid-box self-inertia about its
own centre (added to the existing point-mass parallel-axis term for that part), collapsed to the same
single-scalar convention `020` already chose for this type — a representative value, not a full
tensor, consistent with "not a claim of matching real or stock rotational inertia" already stated in
this type's own remarks. A part with no resolvable extent contributes only the existing point-mass
term, exactly as today — additive, not a regression for any part the join can't resolve.

## File Changes Summary

| File | Change | Rationale |
|------|--------|-----------|
| `sim/Physics/MomentOfInertia.cs` | Modify | Add each part's own solid-box self-inertia when its extent is resolvable |
| `tests/Periapsis.Sim.Tests/*` | New/Modify | Coverage per Verification below |

## Implementation Order

1. Extend `MomentOfInertia.Compute` using data (`DragCube.Extent`) already fully available from
   `019`/`020` — no new data pipeline needed.
2. Unit-test against a hand-computed fixture.
3. Full regression pass.

## Verification

**Functional tests**
- A single wide, flat part (large extent, modest mass) at a given CoM offset yields a strictly larger
  `MomentOfInertia` than the same mass treated as a point at the same offset (today's number) —
  confirms the fix moves the number in the intended direction, not just that it changed.

**Regression tests**
- A part with no resolvable `DragCube.Extent` contributes exactly the pre-existing point-mass term,
  unchanged.

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---------|--------|-----------|
| Collapsing part-shape inertia to one scalar per part discards which axis the part is long along relative to the vessel's own spin axis | Medium — consistent with `020`'s existing "not a tensor" decision, so not a new regression, but still an approximation | Documented explicitly in `MomentOfInertia`'s own remarks; a real tensor stays the named future upgrade, now with per-part extent data already wired in as a foundation |

## Future Enhancements (optional)

1. A full per-axis inertia tensor, replacing this plan's still-scalar box approximation — `020`'s own
   Future Enhancement 1, now closer since per-part extent data is wired in as a foundation.

## Out of scope here

A full per-axis inertia tensor (stays scalar here). Atmosphere co-rotation (`021a`). Live lifting
surfaces (`021b`). Reaction-wheel/RCS torque (`021d`).
