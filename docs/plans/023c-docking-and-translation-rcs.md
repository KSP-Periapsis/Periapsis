# 023c-docking-and-translation-rcs.md — Craft target, docking readout, translation RCS

**Status: implemented.** See companion
`023c-docking-and-translation-rcs-task.md`.
**Created:** 2026-09-01
**Part of:** `docs/plans/023-flight-hud-and-orbital-ops.md` (read it first)
**Depends on:** 023a (023b optional; wire Target hold if 023b already landed)

## Goal

The player can pick another craft as target, see distance and direction to it, and slide
laterally with IJKL (and fore/aft with HN) on RCS in order to close. When the existing
proximity gate says capture is legal, a command docks the two vessels in the world
bookkeeping.

## Problem

`R` enables RCS **torque** only. There is no translation command on `FlightControls`, so
H/N/I/J/K/L do nothing. `World` can hold many vessels and `TryDock` / `DockingProximity`
already exist, but the free-play session never selects a target, never shows relative
state, and never calls `TryDock` from the host. `FlightViewMode.Docking` is a camera-up
hint with no target vector.

## Solution

**Target is a vessel index on the session**, or none. Cycle with `[` / `]` is already
*focus*; do not reuse it. Use a dedicated cycle: **`Y` sets / cycles target among
non-primary vessels**, `Y` with Shift or a HUD clear control drops it. If the only other
vessel is one, `Y` targets it.

**Spawn a docking target when none exists**, so the feature is testable without a prior
undock. A session method places a second vessel a few tens of metres along the primary’s
body +X, matching the primary’s velocity about the same body (a relative hover). Use the
existing probe/placeholder assembly, not a full editor craft. Staging debris (`World.Decouple`
/ `TailSplit`) is also a valid target when present — do not require the spawn if another
vessel already exists. HUD button: “place target”.

**Relative readout** on the flight HUD and in the snapshot: distance, relative speed,
direction in the docking / body frame (forward, right, up components), and
`DockingProximity` flags. Navball gets a target marker when the vector is set. Speed tag
`target` under `FlightViewMode.Docking` becomes real.

**Translation command** on `FlightControls`: three body-axis translations in {−1, 0, +1}
(or a small analog range). Host maps:

| Key | Body axis |
|---|---|
| `H` / `N` | +Z / −Z (fore / aft) |
| `I` / `K` | +Y / −Y (up / down) |
| `J` / `L` | −X / +X (left / right) — match the existing right-handed body axes in `FlightControls` remarks |

**`L` is not free — rebind the debug markers first.**
`PartVesselRenderer.UpdateDebugMarkerToggle` (020, Block 8) binds `L` to the CoM/CoT
debug-marker toggle and it is active in flight. Move that toggle to **`F9`** in this part
(no function key is bound anywhere in the project) and update the comment in
`PartVesselRenderer` plus the recommendation in `020-vessel-attitude-dynamics-task.md`
§“Toggle”. `L` then becomes translate-right. This is a prerequisite of the key table
above, not an optional tidy-up.

Translation applies **only when `RcsEnabled`**. It produces a world-frame force from the
same omnidirectional RCS parts 021d already gathered (`thrust × commanded unit direction`,
summed), acceleration `F/m` on the physics step, and drains monopropellant with the same
`Isp · g₀` mass-flow rule. No RCS parts, RCS off, or empty tanks → no translation, silent.
Reaction wheels do not translate.

Keep torque RCS as it is. If both translation and torque demand RCS in the same step, add
the mass flows (documented simplification).

**Dock command.** When `DockingProximity.CanDock` against the target (use the same design
thresholds Headless already uses, or constants on the session — synthetic, not
stock-claimed), a HUD button or `Enter` calls `World.TryDock`. No port transforms, no
collider. Failure reason is shown once on the HUD.

**023b hook.** If `StabilityHoldMode.Target` exists, a non-null target vector fills it;
otherwise skip.

## File Changes Summary

| File | Change | Rationale |
|------|--------|-----------|
| `sim/Physics/FlightControls.cs` | Modify | Translation axes |
| `sim/Physics/PoweredPhysics.cs` / session step | Modify | Apply RCS translation acceleration + drain |
| `sim/Presentation/DemoFreePlaySession.cs` | Modify | Target index, spawn target, relative state, dock |
| `sim/Presentation/FlightHudSnapshot.cs` | Modify | Distance, direction, rel speed, can-dock |
| `sim/Presentation/NavReference.cs` | Modify | Target marker |
| `tests/Periapsis.Sim.Tests/RcsTranslationTests.cs` | New | Force, drain, RCS-off is zero |
| `tests/Periapsis.Sim.Tests/DockingTargetTests.cs` | New | Spawn, relative snapshot, TryDock happy path |
| `unity/Assets/Periapsis/Scripts/DemoFreePlayHost.cs` | Modify | H/N/I/J/K/L, Y cycle, Enter dock |
| `unity/Assets/Periapsis/Scripts/FlightHud.cs` | Modify | Readout + place-target + dock |
| `unity/Assets/Periapsis/Scripts/Navball.cs` | Modify | Target marker |

## Implementation Order

1. Translation on `FlightControls` + physics/session application + tests.
2. Target index, relative snapshot, spawn-target + tests.
3. `TryDock` from the session.
4. `sync-plugins.ps1`.
5. Host keys + HUD + navball marker.

## Verification

**Unit**
- RCS on, +X translation, RCS parts present: acceleration along body right, inventory
  drops.
- RCS off: zero acceleration, no drain.
- Spawned target: distance finite, same dominant body, relative speed near zero at spawn.
- `TryDock` succeeds inside the gate and removes the target vessel; fails outside it.

**Functional**
- Place target, see it drawn (placeholder or parts — whatever the renderer already does
  for `frame.Vessels[1]`).
- HUD shows distance; IJKL changes the lateral components; `R` off ignores IJKL.
- `V` to Docking: speed tag is target-relative.
- Close in and Enter: vessels merge; HUD clears the target.

**Regression**
- `R` torque behaviour, staging, 022 loop. IJKL must not move the camera. `SolarSystemCamera`
  orbits on **right**-drag, so left-click HUD controls do not contend for the mouse.
- `F9` still toggles the 020 CoM/CoT markers; `L` no longer does.

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---|---|---|
| Omnidirectional translation overstates real blocks | Medium | Same 021d simplification; document |
| Spawned target has no docking port mesh | Low | Bookkeeping dock; port meshes are M5 |
| `Y` / `Enter` collide with unused binds | Low | Verified free against the full key census in the umbrella §3; document on the HUD |
| `L` collides with the 020 debug-marker toggle | **Confirmed, not a risk** | Rebind that toggle to `F9` in Block 4 before taking `L` |
| **RCS lever arms are in the assembly frame, not the body frame** — `BuildRcsThrusters` never applies `CraftAssembly.AssemblyToBodyPosition`, so a centreline block gets roll authority it should not have and **zero yaw**, with pitch and roll swapped | **Confirmed defect, not a risk** — found 2026-09-03, written up in `021d`'s "Known defect" section with the numbers | Fix it in this plan before trusting any translation or torque figure, and test it *through* `BuildRcsThrusters`: every existing authority test hand-builds body-frame arms and so cannot see the join. The identical bug in the gimbal join deleted yaw authority on every stack rocket |

## Future Enhancements

1. Port-to-port alignment and capture colliders.
2. Per-nozzle RCS.
3. Target a body for intercept readout (not dock).

**Nearby physics (added while testing 023c).** Orbit `unpack`/`pack` from docs/09 §1.4.7 (200 m / 350 m) now pulls other vessels off rails inside that bubble and resolves **bounding-sphere** collisions. Part mesh colliders are still Future Enhancement 1.
