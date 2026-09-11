# Known bugs and deferred issues

Collected during implementation. Each entry names the plan/feature, the symptom, and any
diagnosis so far. Fix or triage when the relevant area is next touched.

---

## Rendering / performance

- **Vessel orbit line choppy during burns** (plan 033) — FPS drops from ~250 to 70–90 when the
  engine is firing. The 20 Hz rebuild throttle on `GetOrRebuildVesselPath` helped but did not
  eliminate it. Suspects: 2048-sample `ForwardOrbitPath.Sample` still expensive at 20 Hz;
  `GetNodeBasisAtEpoch` recomputes the full chained propagation per node per frame (O(N²));
  LineRenderer buffer uploaded every frame even when the cached path is unchanged.
  See `docs/plans/033-manoeuvre-node-editing-task.md` § Known issues.

- **Orbit lines disappear in map view** (pre-033) — Vessel orbit lines flash briefly then vanish
  when pressing M to enter map view while in orbit. Noted in `docs/plans/023d-manoeuvre-nodes-task.md`
  as a prerequisite investigation. May share a root cause with the ghost-orbit body-drift fix
  (plan 033) — verify whether that fix resolved it.

## Manoeuvre nodes

- **`GetNodeBasisAtEpoch` is O(N²) per frame** (plan 033) — Called once per node in
  `UpdateNodeMarkersAndArrows`, each call recomputes the full chained state propagation from the
  live vessel. Should be computed once per throttle interval and cached alongside the chained
  segments.

- **`StabilityHoldMode.Manoeuvre` is reserved but inert** (plan 023d) — The hold-to-manoeuvre mode
  exists in the enum and HUD but `StabilityHold.TryResolve` returns null for it. Needs the burn
  direction vector wired up from the selected node's basis.

## Warp / altitude

- **Warp clamped to 1x at ~99.5 km altitude** (pre-033) — At 20x warp and ~99,500 m altitude,
  warp dropped to 1x with "below the space boundary" (boundary is 70 km). Likely cause: altitude
  is measured above terrain rather than above the body's reference radius (`EquatorialRadius`),
  so a terrain dip or mountain at orbital heights triggers the check incorrectly. At orbital
  altitudes the space boundary should be measured against the reference ellipsoid, not terrain.
  Code: `DemoFreePlaySession.ClampWarpRate` → `state.Position.Magnitude - radius`.
