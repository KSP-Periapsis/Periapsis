# 160-landed-save-load.md — a craft landed on a slowly turning body survives a quicksave/quickload

**Status:** DONE, uncommitted (2026-10-10)
**Branch:** `160-landed-save-load`

## Found by the harness sweep

`Two-Stage Lander` landed on body 6 (the first moon: radius 200 km, μ ≈ 6.51e10, slow rotation, surface speed ≈ 9
m/s) by `PoweredLandingReport`; `StepWarp(5, 1)`; `Quicksave()`; `Quickload()`. Before: landed, 4/4 legs loaded,
3,050 m altitude, stage 1. After: **not landed**, 0/4 legs, CoM 151 m above the contact radius, **ground speed 566 m/s**
— it leaves the surface.

The quicksave's VESSEL for it has **no `sit`** and an ORBIT with `SMA = 203050.07` (= its own radius) and
`ECC = 2.4e-16`, `REF = 6`: a circular orbit at ground level, i.e. orbital speed. A craft at rest on that surface
should save as a nearly radial ellipse (e ≈ 0.9997, the body's surface speed), or carry a landed marker.

Leads (unverified): `World.BuildVesselNode` writes `sit` only if `entry.Sit` is set, and only held pieces / EVA /
clamps get `Sit = "LANDED"` (`World.SetLandedBodyFixed`); the primary's ORBIT comes from `AlignToUt(entry.Vessel)`.
`DemoFreePlaySession.CommitFlightToWorld` → `RailsFromPhysics` falls back to `CraftSpawn.CircularBookkeepingAt` when
`ToRails` throws — but `TwoBody.ElementsFromState` should accept e ≈ 0.9997, so the circular record may come from
another path (a rails/warp hold for landed vessels, `_holdingOnRails`, `StepWarp`).

## Change

Mechanism: `PrepareWorldForSave` never recorded that the primary was landed. `RailsFromPhysics` turned the live
state into an ORBIT (the near-radial ellipse, e = 0.9997 on a 9 m/s surface; a ground-level circular record via
`CircularBookkeepingAt` whenever `CanFormRails` / `ToRails` rejects the state), `BuildVesselNode` wrote no `sit`, and
`ApplyLoadedVesselState` rebuilt physics from that orbit with `IsLanded = false`, so the craft came back at orbital
(or orbit-record) velocity. Reproduced as: no `sit` on every body, including the home-like one. The exact circular
record from the live repro was not reproduced in a unit run (the test bodies give e = 0.9997 to 0.99999999950).

Fix: Plan 160: `PrepareWorldForSave` saves a landed primary as the state it rests in (position with the ground's
velocity, `LandedRailsFromPhysics`) and marks it `sit = LANDED` (`World.SetLandedMark`, no World-side hold);
`ApplyLoadedVesselState` restores a `LANDED` craft with surface velocity and `IsLanded = true`, and drops the
World-side hold the load path puts on `sit = LANDED` vessels (the session owns the primary).

## Outcome

`tests/Periapsis.Sim.Tests/LandedSaveLoad160Tests.cs` (4 tests: fast body, slow body, slow body after a warp hold,
nearly static body): all fail on the old code (no `sit = LANDED`), pass now. Full suite: 736 data + 2047 sim pass.

## Tests

Sim test(s) reproducing the failure first (fail on the old code), then passing: landed primary on (a) the home body
and (b) a slow-rotating body → `World` save text → load → position within 0.5 m body-fixed of the saved one,
surface-relative speed < 0.5 m/s, and the session reports landed after a few steps.

## Live check (PeriapsisHarness, 2026-10-10)

`Two-Stage Lander` landed on body 6, `StepWarp(5)`, `Quicksave`, `Quickload`: the save now carries `sit = LANDED`;
after the load the craft is landed, 4/4 legs loaded, CoM 2.348 m above the contact radius (as saved), ground speed
0.000 m/s, unchanged after 10 s more. **Residual:** the live save's ORBIT for the landed craft is still the circular
ground-level record (`SMA` = radius, `ECC` 3.6e-16) although the tests' saves get the near-radial ellipse; the load no
longer reads it for a landed primary, but anything else that reads that ORBIT (map lines, a non-primary load) would
see an orbiting craft. Not chased further here.
