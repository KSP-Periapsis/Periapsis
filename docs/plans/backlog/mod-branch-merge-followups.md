# Mod branch: follow-ups left at the overnight check (2026-11-29)

Goal: what the overnight check of `experimental-native-modssupport` (plans 2104 to 2107) left for the owner or a later plan. None blocks the merge into `main` (plan 2107 found no blocker; `main` has nothing the branch lacks, a trial merge had no conflicts). Defects are in `../known-bugs.md`.

## State at the push

- Full suite on e20736cb: Data 1844 passed; Sim 7177 passed, 4 skipped; ModHost.Native 768 passed, 8 skipped, **1 failed** (the Kerbal Changelog test, a file in the modded copy: known-bugs).
- The plane assist (plans 2104, 2105) passes every FAR envelope, tap and second-tap test, and the owner flew it in the game on 2026-11-30: "plane feels good now". The tables are in `../2105-assist-settle-fast.md`.

## Owner decisions

- **`NEEDS[A|B&!C]` precedence** (plan 2106): our parser reads `A | (B & !C)`. If Module Manager reads `(A|B) & !C`, the FuelTanksPlus gate is off and the 36 tolerated skips go away. Needs a reading from the game.

## Open, not done overnight

- **The plane assist on slower surfaces than FAR's** (plan 2105): the second lag was removed for the surface share; a plane whose surfaces are slower than FAR's 0.25 s would lean on plan 2104's limit-cycle guard again. Not measured. The guard's constants (0.85, 0.6, 4 s, 60 s) are tuned on the Aeris 4A only.
- **Envelope points not measured** (plan 2105): 1 km at 550 and 700 m/s (the plane breaks up), 2 km at 700, 12 km at 200. At 12 km the plane cannot hold 350 to 700 m/s level and is flown through, not trimmed.
- **Three full taps at 2 km / 550 m/s reach 1.19 of the joint limit** (plan 2105): the stress the owner accepts, not a ring; a player who taps hard there can break the plane.
- **TweakScale known-bugs entry is probably partly stale** (plan 2107): plans 2011, 1923 and 1928 fixed its dialog cause and the `SetupFromConfig` and launch-coroutine exceptions. Re-run on the modded copy and delete what is solved.
- **Docs out of date** (plan 2107): `AGENTS.md` says the native host is behind `PERIAPSIS_MODHOST_NATIVE=1`; it is on by default since plan 1781 (`=0` turns it off). The header of plan 2008 still reads "waiting for approval" though its Outcome records slices 1 to 5 done. The instruction file was left for the owner.
- **`main` still fails three plane tests** that the mod branch fixed (plan 2096's steering, the sideslip bound, plans 2103 to 2105). They come to `main` with the merge.
