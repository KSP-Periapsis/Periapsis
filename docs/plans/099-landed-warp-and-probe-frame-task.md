# 099 task — landed craft stay put through warp; facility spheres sit on the craft

Read `docs/plans/099-landed-warp-and-probe-frame.md` (context and measurements) and `AGENTS.md` ("Writing a flight
test": `physicsConfig`, `spawnOnPad`; and "Landed attitude needs a spinning body": the shared test body has no
rotation period, so use a body with `rotPeriod` set, as `LandedHold096Tests.cs` does).

Read: `sim/Presentation/DemoFreePlaySession.cs`: `HoldOnSurface`, `ApplySurfaceHold`, `PinToPad`, `PinToRadius`,
`CarryAttitude`, `ConsumePendingFacilityContacts` (the touchdown branch), `IsInPadFootprint`, `PadLatchClearReason`
and every `_standingOnPadDeck = …` site (each is followed by an investigation line that names a line number);
`sim/Frames/BodyFixedFrame.cs`; `unity/Assets/Periapsis/Scripts/VesselCollisionProbe.cs` (whole file; note how
`QueryContactSurfaces` builds `attitudeBodyFixed`). Tests to copy: `LandedHold096Tests.cs`, and grep tests for
`ReportFacilityContacts` and `ObstacleContact`.

## Block 1 — sim

1. `HoldOnSurface`: before re-stamping the parked state to the world UT, turn its position and velocity by the body's
   rotation between the state's own UT and the world UT (from inertial at the old angle to body-fixed, back to
   inertial at the new angle). Comment why (plan 099: 174.7 m/s drift at 50×).
2. Facility touchdown branch: if the craft is latched on the pad deck (`SpawnedOnPad && _standingOnPadDeck`), over
   the footprint, and the touchdown surface radius is within a new constant `PadDeckFacilityToleranceMetres = 0.5` of
   `PadBodyFixedPosition.Magnitude`, keep the latch and do not raise `_restingSurfaceRadiusMetres` for it. Otherwise
   unchanged.
3. Replace each investigation line (`"line N at UT …"`) with a short reason name ("facility touchdown", "lift-off",
   "crash", "touchdown off the deck", "spawned-on-pad cleared", "EVA", …) plus the UT, set only where the latch goes
   from true to false. Keep `PadLatchClearReason` public with its doc comment.
4. Tests `tests/Periapsis.Sim.Tests/LandedWarp099Tests.cs`, run against the unfixed code first where possible:
   - craft landed on terrain away from the pad, spinning body, `Step(1.0, 50)` × 2000: body-fixed position change
     < 0.01 m (report the unfixed number);
   - the same on the pad latch: < 0.01 m (unchanged behaviour);
   - deck-height facility touchdown via `ReportFacilityContacts` on a pad-latched craft: `IsRestingOnPad` stays true;
     a touchdown 3 m above the deck clears it.
   `dotnet test Periapsis.sln` green; report counts.

## Block 2 — probe (Unity, C# 9)

- In the sweep and in `QuerySupportSurface`: compute the body-fixed attitude once per frame (`Rz(-θ) *
  EffectiveAttitude`, θ from `body.RotationAngleAt(session.UniversalTime)`, exactly as `QueryContactSurfaces` does),
  rotate the assembly→body offset with it, and map the result with `BodyFixedDirectionToWorld`, not `SimToUnity`.
  Store the body-fixed attitude as the last-clear attitude.
- Keep `LastSweepHitRecord`; drop its "phys UT lag" field, keep collider, part, sweep, pushBack, normal.
- Offline compile check with the scratch csproj
  (`<scratchpad>\unitycheck\unitycheck.csproj`)
  after `powershell -File unity/sync-plugins.ps1`; report the error count.

Do not commit. Do not open the Unity Editor. Report changes per file, test counts and unfixed/fixed numbers.

## Acceptance

- [x] Rails hold carries position; terrain warp test fails before, passes after
- [x] Deck-height facility touchdown keeps the latch; roof touchdown clears it
- [x] Probe sphere offsets in the probe's frame; offline compile 0 errors
- [x] `dotnet test Periapsis.sln` green
- [x] Live recipe (reviewer)
