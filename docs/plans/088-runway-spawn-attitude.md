# 088-runway-spawn-attitude.md — Craft launched on the runway start upright

**Status:** DONE (2026-10-09). Every runway spawn stands the craft on its own up (assembly +Y, or its wheels' down) with its rolling direction along the strip, and applies its clearance. Deferred: SPH planes thrust along their roof, not their nose (known-bugs).
**Branch:** `088-runway-spawn-attitude`
**Fixes:** known-bugs "SPH planes launched on the runway spawn tumbled" and "A VAB craft launched on the runway spawns
on its side and falls over".

## Goal

Any craft launched on the runway starts the way it was built to stand. A plane sits level on its gear with its nose
down the strip, a rover sits on its wheels, a lander stands on its legs, and a rocket stands on its tail. Nothing
starts on its side, its back or its tail, and nothing has to be stood up by hand (`PlaceOnSurfaceHere`).

## Problem

**Measured live, 2026-10-09, on `main` at plan 087** (`LaunchStock(name, "runway")`, then `DescribeContacts`):

| Craft (facility) | First readout |
|---|---|
| `Aeris 4A` (SPH plane) | tilt 92.2°, gear loaded 0/3; gear axis in body frame (0, 0, −1) |
| `M2X Stork` (VAB, 119 t, no gear) | tilt 89.8°, lying on its side |
| Known-bugs (2026-10-03/05) | `Prospector` 136°, `Two-Stage Lander` 178°, `Aeris 4A` 137–172° once it fell |

**Cause (code).** `SeedAttitude` (`DemoFreePlaySession.cs` ~6652) handles a runway spawn as
`LookRotation(level strip direction, radialOut)`. That points body +Z (assembly +Y) along the strip and body +Y up.
Assembly +Y is the craft's "up" in both buildings:

- In a VAB craft it is the stack axis, the nose.
- In an SPH craft it is the top of the plane. Measured: `Aeris 4A`'s gear suspensions point along body −Z = assembly
  −Y, and its nose gear sits at body y = −6.5, so the nose is body −Y = assembly +Z.

So the runway seed puts a plane on its tail and a rocket on its side. The pad seed, `LookRotation(radialOut, UnitZ)`,
already puts assembly +Y radial out, which is right for both. `CraftSpawn.ToSurface(noseRadial: false)` and
`Create`'s `radialCorrection` skip the aft-clearance correction on the runway because they assume "the stack axis is
horizontal". Once assembly +Y is radial, that correction is valid again.

## Solution

**One rule for a surface spawn's attitude.** Add a pure static helper (sim, e.g.
`sim/Vessel/SurfaceSpawnAttitude.cs`) that takes radial-out, the strip direction (or null on the pad) and an optional
craft "down" in the body frame, and returns a `Quat`:

- **Craft up** (body frame) is `−craftDown` when given, else body +Z (assembly +Y).
- **Craft forward** (body frame) is body +Z projected off craft up. If that is degenerate (|.|² < 0.01), use body −Y
  projected off craft up. This is the rule `RebuildContactElements` already uses for the wheels' rolling direction,
  so the plane rolls down the strip.
- The attitude maps craft up to radial-out and craft forward to the strip direction projected level:
  `LookRotation(stripLevel, radialOut) * LookRotation(craftForward, craftUp).Inverse`. With no strip direction
  (pad), keep today's pad attitude exactly.

**Craft down from wheels.** If the craft has contact parts (wheels, gear, legs: the parts `BuildWheelPartsForVessel`
picks), take their consensus down. That is the normalised mean of each part's `AssemblyToBodyPosition(part
rotation · −Y)`, the same "Risk 8 consensus" `RebuildContactElements` computes. Extract it into one shared static
helper and use it in both places. Pass it as craft down **only when it is more than 30° from body −Z**. Otherwise pass
null, so a craft whose wheels agree with assembly −Y gets exactly the pad rule. This covers craft built with their
gear along another axis.

**Height.** With assembly +Y radial, apply the same aft-clearance correction on the runway as on the pad: drop the
`noseRadial`/`radialCorrection` exception in `CraftSpawn.ToSurface` and `Create`. Keep `RunwaySpawnClearanceMetres`
on top. When the wheel override applied, AftClearance is not along radial. Then use the collision-sphere clearance
along radial at the seeded attitude (`VesselCollisionShape.ClearanceBelowCentre`, the plan 065 rule the surface hold
uses) instead. Every runway path must use this: `Create(surfaceSpawnBodyFixed, surfaceSpawnNoseBodyFixed)` and
`TrySpawnCraftOnSurface(…, noseBodyFixed)` (revert and relaunch).

Update the comments that state the old assumption: `SeedAttitude`'s runway branch, the `noseRadial` remarks in
`CraftSpawn`, and `RunwaySpawnClearanceMetres`.

**Harness.** Add `PeriapsisHarness.SettleReport(double seconds, double dt = 0.02)`. Step the sim at zero throttle
and, every 0.5 s and at the end, report tilt, roll, pitch, the CoM height above contact, contacts loaded/total,
landed and crashed flags, and the heading of the craft's forward relative to the runway strip. Reuse what
`DescribeContacts` reads (`TryGround`). Assume one craft per play session (known-bugs: relaunching several craft
leaves placeholders).

## File Changes Summary

| File | Change | Rationale |
|------|--------|-----------|
| `sim/Vessel/SurfaceSpawnAttitude.cs` (or beside `SeedAttitude`) | New | The pure attitude rule |
| `sim/Presentation/DemoFreePlaySession.cs` | Modify | Runway seed uses the rule; consensus helper shared; height |
| `sim/Vessel/CraftSpawn.cs` | Modify | Aft clearance applies on the runway too |
| `tests/Periapsis.Sim.Tests/RunwaySpawnAttitude088Tests.cs` | New | Below |
| `unity/Assets/Periapsis/Scripts/PeriapsisHarness.cs` | Modify | `SettleReport` |

## Implementation Order (one commit each)

1. The attitude helper + unit tests.
2. Wire it into both runway spawn paths, with the wheel consensus and the height; session tests; `dotnet test`.
3. Harness `SettleReport`; sync plugins; live checks.

## Verification

Unit tests (helper):
- No craft down, strip along +X at a point with radial-out +Y: body +Z maps to radial-out; body −Y maps to the strip.
- Craft down = body −Y (gear along assembly +Z, a VAB-built plane): body +Y maps to −radial; the forward (body +Z)
  maps to the strip.
- The result is level: craft up · radial = 1 within 1e-9, and craft forward · radial = 0.
- The pad case (no strip) equals today's pad attitude.

Session tests (runway `Create` with a toy craft): the spawned attitude maps body +Z to radial-out, and the CoM radius
is the runway surface + `AftClearance` + `RunwaySpawnClearanceMetres`. Grep the existing runway spawn tests
(`surfaceSpawnNoseBodyFixed`, `ResolveRunwayBodyFixedPosition`) and update any that encode the old "nose along the
strip" attitude, saying why in the test.

Live (Unity, MCP), one craft per play session, `LaunchStock(name, "runway")`, then `SettleReport(5)`:

| Craft | Before | Expected after |
|---|---|---|
| `Aeris 4A` (SPH plane) | tilt 92°, 0/3 gear loaded | tilt < 5°, 3/3 gear loaded, nose along the strip (±5°), not crashed |
| `Prospector Rover` (SPH rover) | 136° | tilt < 5°, wheels loaded |
| `Two-Stage Lander` (VAB) | 178° | tilt < 5°, standing on its legs |
| `M2X Stork` (VAB, no gear) | 89.8° | tilt < 5°, standing on its tail, not crashed |
| `Kerbal X` on the **pad** (regression) | upright on the clamps | unchanged |

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---------|--------|-----------|
| A tall rocket on the runway stands upright and could tip | Low | Same as the pad; the player chose the runway |
| The wheel consensus is noisy for odd craft (legs splayed) | Medium | Override only when it is more than 30° from assembly −Y; otherwise the pad rule |
| Existing tests assume the old runway attitude | Medium | Update with a comment giving the reason (they encoded the bug) |
| Saved games resume with their own attitude | None | Only fresh spawns and reverts change |

## Outcome

- **Live (Unity, MCP), one craft per play session, `LaunchStock(name, "runway")` then `SettleReport(5)`:**

  | Craft | Before | After (5 s) |
  |---|---|---|
  | `Aeris 4A` (SPH plane) | tilt 92°, 0/3 gear | tilt 0.71°, 3/3 gear, forward along the strip (0.0°), not crashed |
  | `Prospector Rover` (SPH) | 136° | 0.11°, 4/4 wheels; `Drive(1, 0, false, 6)` went 45.8 m straight, max tilt 0.27° |
  | `Two-Stage Lander` (VAB) | 178° | 0.00°, 4/4 legs |
  | `M2X Stork` (VAB, no gear) | 89.8° | 0.17°, standing on its tail, landed |
  | `Kerbal X` on the pad (regression) | 11.45 m above the deck, 0° | unchanged: 11.45 m, 0.00° |

- **Found, not fixed: SPH planes thrust along their roof.** At full throttle `Aeris 4A` rose 28 m in 4.5 s at 12 m/s
  ground speed, then crashed at 40.2 m/s. `PoweredPhysics` pushes along vessel body +Z (assembly +Y), the rocket stack
  axis. That axis is a plane's roof, while its engines point along its nose (body −Y). Before this plan, planes tumbled
  at spawn, so they were not flyable either way. The fix is a vessel control frame taken from the command part, and
  thrust along each engine's own axis. That touches thrust, gimbal, SAS and the navball, so it needs its own plan.
  Recorded in known-bugs.
- **Tests:** Sim 1662/1662 (20 new runway tests; `RunwaySpawn_laysTheCraftLevelAlongTheStrip` rewritten, because it
  asserted the old attitude), Data 692/692. The offline C# 9 compile of the Unity scripts has 0 errors, and the
  positive check (`SettleReport` callable from `Unity_RunCommand`) passed.
