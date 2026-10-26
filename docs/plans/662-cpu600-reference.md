# 662: the CPU Test 600 reference launch moved from 2587.33 to 2585.14 m

**Status:** done. Investigation only, no code change. Follows plan 639.

| Build | CPU Test 600, stage every 2 s | Kerbal X `launch` |
|---|---|---|
| 2e8bc82d (before 639) | 2587.3261 m, 114.7266 m/s | |
| 6d70fa46 (639) | 2585.1403 m, 114.6331 m/s | |
| 1cf17450 (main) | 2585.1403 m, 114.6331 m/s | 3896.5029 m, 265.0219 m/s, stage 6, 70 parts |
| main with 639's exemption rule put back (temporary, not committed) | 2587.3261 m, 114.7266 m/s | |

**Finding.** The whole difference is plan 639's separation collisions (the old exemption back gives the old figure to every printed digit; no other 639 change moves the launch).
With them, 48 box contacts happen in 0.7 s (UT 11715.95 to 11716.4), all of one tier of four radial boosters dropped at UT 11715.7: they fall back 4 to 11 m/s relative to the stack, at 4.7 m
beside it and 0.8 m/s outward, and scrape the nose cones, a fuel tank and a tri-coupler of the lower tier still on the rocket (pairs: 20 rocket nose cone/booster nose cone,
12 tri-coupler/booster, 8 tri-coupler/nose cone, 8 fuel tank/nose cone). The deepest overlap is 7 cm; the largest push on a piece is 4.6 m/s, on the rocket 0.09 m/s each;
the net effect on the rocket is 0.09 m/s of vertical speed and 2.2 m of altitude (0.085 %, far inside the owner's 10 %).
Each piece's first non-exempt step came after its boxes cleared the joint (no contact with the part it left in the first steps: the 639 rule); the pieces it hits are other parts of the rocket
that lie in the path of a booster falling back past the stack. That is a legitimate collision, not a clip through the stack it just left.

**New references:** CPU Test 600 2585.14 m (114.63 m/s, stage 1, 35 parts); Kerbal X 3896.50 m unchanged. `docs/plans/orchestrator-guide.md` §8 and `tools/bench/README.md` updated.
