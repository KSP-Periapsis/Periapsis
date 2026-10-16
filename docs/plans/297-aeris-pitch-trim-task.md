# 297 task: Aeris pitch trim

1. [x] Re-measure on HEAD (headless `AerisPitchTrim297Tests`): slopes +0.3/+2.6 (100 %), +6.5/+46.7 (10 %); tumbles hands off. Bug unchanged by 278/281/282.
2. [x] Diagnose: per-surface lift within 3.6 % of `OBS-2026-10-11` 4.3 (magnitude refuted); lever arm: wing mass at origin while lift acts at `CoLOffset`.
3. [x] Fix: `CoMOffset` -> `MassPoint` in CoM and inertia; save/load and docking carry it.
4. [x] Tests: 5 new; full `dotnet test Periapsis.sln` Data 996, Sim 2,785.
5. [x] Godot regression: launch, contacts (pad, runway), turns, wheels, ascent all pass; numbers in the plan Outcome. Unity not run.
5b. [x] Save/load round-trip test for `comOffset`; known-bugs line for editor snapshots; owner measurements recorded in the plan Outcome.
6. [ ] Owner measurement (see plan Open).
