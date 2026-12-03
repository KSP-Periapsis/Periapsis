# Plan 1812: a KAS rope pulls a resting craft, and the telescopic pipe's errors

**Status:** problem 1 fixed in the sim and proven by a sim test. Problem 2 (the nine telescopic-pipe exceptions) not reproduced: the KAS 1.12 copy the
install-tier tests need is not on this machine (see Blockers). Branch `1812-kas-rope-pipe`, from `origin/experimental-native-modssupport` (`7fa43af9`).

## Problems

1. **A KAS rope or winch cable does not pull two resting craft together.** Two craft 5.2 m apart on a 4.2 m rope: the rope is taut and should pull
   them to the rope's length. Measured before (plan 1785, `known-bugs.md`): the separation stays at 5.23 m.
2. **The telescopic pipe throws nine errors** (`KASRendererTelescopicPipe`: `InitModuleSettings`, `UpdateLinkLengthAndOrientation`, the null joint model,
   plan 1751 and 1760). Target: zero runtime exceptions in the KAS craft test.

## Causes found (problem 1)

- `DemoFreePlaySession.ApplyVesselLinks` (plan 1755) acts only when both ends are in physics. A craft at rest on the pad is not in physics (the primary
  is on rails), and a craft held on the ground (`LandedBodyFixed`) is never in physics. So a stretched link had no free end and did nothing.
- Even when the primary is put into physics, `ApplySurfaceHold` → `PinToPad` puts a pad-deck craft back at the pad point after every step, which
  undoes the rope's correction. Measured in a sim test: the rope solve moved the craft 1.5 m, and the surface hold restored 7.000 m every step.
- A held craft is the other end. It cannot be moved by the rope because it is not in physics and the solver gave it no mass.

## Plan (generic, no mod named in core, ADR-019)

1. A link end is resolved by `TryLinkEnd`: a vessel in physics is a free end; a pad-deck primary is a fixed end (inverse mass 0); a held vessel is a
   movable end with its own mass (`StoreLinkEnd` writes its new place along the ground, keeping its radius).
2. A stretched link wakes the primary from rails into physics (`VesselLinkStretchedFor`, next to the existing RCS/atmosphere rule in `StepPowered`).
3. Two fixed ends do nothing.

## Checks

- Sim test `VesselLinkTests.RopeFromAPadCraftToAHeldCraft_PullsTheStretchedGapToItsRestLength`: a pad craft and a held craft 7 m apart, rope rest
  5.5 m. Before the fix: 7.000 m after 60 steps (fails). After: the gap is pulled to 5.5 m and held (passes). The two craft's own contact spheres are
  about 4 m in the test, so the gap is kept clear of contact.
- Quick tier (`Tier!=Install&Tier!=Slow`): Data 1335 passed, ModHost.Native 122 passed, Sim 6189 passed and 1 skipped (the skip was there
  before). 0 failed. `dotnet build Periapsis.sln --no-incremental` and `godot/Periapsis.Godot.csproj --no-incremental`: 0 warnings each.
- Not run: the install-tier KAS tests and the `kas-cable` harness (no KAS, see Blockers), so no distance-over-time measurement in a flight.

## Blockers (problem 2 and the KAS-level proof)

- KAS 1.12 is not in `KSP-modtest` (no `GameData/KAS`, and no KAS archive in the CKAN folder), nor in the reference install. The install-tier KAS tests
  (`KasFromDllTests`) and the `kas-cable` harness need it. Getting it means downloading `KAS_v1.12.zip` from `github.com/ihsoft/KAS` (tag 1.12), which
  needs the owner's permission. Not downloaded.
- Without it, problem 2 cannot be reproduced, and problem 1 is proven only at the sim seam (the provider-to-session link path is untested end to end).
