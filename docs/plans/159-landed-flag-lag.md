# 159-landed-flag-lag.md — the "IsLanded lag" was the harness resetting the landing dwell

**Status:** DONE (2026-10-10). Harness fix; known-bugs entry from plan 158 withdrawn.
**Branch:** `159-landed-flag-lag`

Plan 158 filed "`IsLanded` can lag far behind a craft standing on its legs". With `LastContactDecision` added to the
landing report, the contact path was running ("contact path: contact step") and the dwell is 0.25 s, so something
reset the dwell: `PoweredLandingReport` aimed the nose through `SetPrimaryAttitude` every step, and that placement
call runs `ResetContactState`. Fix: `LandingAimNose` stops once any contact is loaded.

Live, `Two-Stage Lander`, first moon: "landed signal: IsLanded" at t = 182.2 s; real touchdown −0.57 m/s vertical,
1.81 m/s horizontal (the 2 s fallback had been reporting the craft's rest, not its touchdown); tilt 4.2°, 45/45
parts. The pitfall is recorded in `docs/TESTING.md`.
