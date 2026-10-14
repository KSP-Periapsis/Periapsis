# smoke-effects — smoke trails, launch smoke and debris smoke

**Goal.** Solid boosters and engines leave smoke trails, launches raise smoke at the pad, and crashes and explosions
smoke.

**Diagnosis so far (owner request, 2026-10-13).**
- No particle effect of any kind exists today. `EngineExhaustEffect` is the plan 241 procedural plume (no particles).
- Engine smoke is declared in part configs' `EFFECTS` nodes beside the flame (plan 241 did not use them: its plume is project-authored); specify both from one
  census.
- Launch and crash smoke are not part data. Where their look comes from (install assets, or a project-authored effect)
  is undecided.
- Needs a particle approach that holds up at floating-origin shifts and time warp (`19-camera-and-origin-contracts.md`).
