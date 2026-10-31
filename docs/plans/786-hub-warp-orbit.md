# 786 Hub warp with a craft in orbit

**Problem (owner, 2026-10-31).** In the hub a craft in a 73 x 90 km orbit refused the sun button ("cannot be warped here") and the warp bar stopped at 100x: the flown vessel's altitude limits (`ClampWarpRate`) applied although nobody flies the craft in the hub.

**Fix.** `ClampWarpRate` takes no altitude limit while the session is `Frozen` (hub, tracking station) and the craft is not inside an atmosphere. `DemoFreePlaySession.CanWarpOnRails()` says whether any rails rate is granted; the sun button refuses only when it is not (craft in the air), with a text that says so.

**Test.** `WarpLimits602Tests`: flown at 73 km the top step is capped; frozen it is granted; the morning skip steps the orbit on rails to the exact UT.

**Outcome.** Sim quick tier 4911 passed.
