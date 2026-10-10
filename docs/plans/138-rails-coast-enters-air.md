# 138-rails-coast-enters-air.md — A craft coasting on rails meets the air

**Status:** DONE (2026-10-10). A coasting craft on rails at 1× inside an atmosphere now leaves the rails and flies with aero
and heating.
**Branch:** `138-rails-coast-enters-air`
**Found by:** plan 137's `DeorbitAndLandReport`.

## Problem

After any time warp the primary is on rails. At 1× with throttle 0, `DemoFreePlaySession.Step` took the "coasting on
rails" branch, which never looked at the air. Even `StepPowered`, when reached on rails, called `AdvancePowered` with
`atmosphere: null` and `aeroProfile: null`, so `FlightSession`'s own "enter physics where the density is above zero"
check could never fire. Only firing an engine left the rails.

Live, the stock `Kerbal X` capsule after a deorbit burn (Ap 82.6, Pe 29.5 km) flew through its 29.6 km periapsis at
2,234 m/s with its orbit unchanged, its temperature falling, and climbed back out to 80 km. In play this is any return
where the player warps and then drops to 1× before or during entry.

## Solution

- The coasting branch takes `StepPowered` when `PrimaryInsideAtmosphere()` (density above zero at the primary's
  radius).
- `StepPowered` enters physics (`FlightSession.EnterPhysics`) itself when the craft is on rails inside the air, so the
  real aero path runs.

## Outcome

- **Tests** (`RailsCoastEntersAir138Tests`, corpus-guarded): a craft spawned on rails at 50 km leaves the rails at 1×
  and slows (2,330.9 → 2,326.0 m/s in 2 s); at 100 km it stays on rails. `dotnet test`: Data 722, Sim 2003.
- **Live, the stock Kerbal X full mission** (`AscentToOrbitReport` then `DeorbitAndLandReport`):

  | Phase | Result |
  |---|---|
  | Orbit | 70.1 × 115.6 km |
  | Deorbit | 62 m/s to Pe 29.9 km; strip to the capsule (3 parts, 3 of 3 crew) |
  | Re-entry | heat shield to 1726 K (52 %), pod cool |
  | Chute | staged at 56 km, waited for safe, opened at 32.6 km and 546 m/s, fully deployed at 1 km |
  | Touchdown | 3.7 m/s, nothing broke; **landed, crewed part intact** |

- **Noted, not changed:** peak 23 g around the full deploy, as in plan 119 (33–34 g); there is no opening-shock model to
  judge it against.
