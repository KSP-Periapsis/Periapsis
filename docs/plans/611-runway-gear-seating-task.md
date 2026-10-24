# Task 611: stand a runway spawn on its gear

Plan: `611-runway-gear-seating.md`. Done by the planner (small, one session).

- [x] Reproduce the tip-back of Ravenspear Mk1, Mk3 and Thunderbird on the runway, with numbers (pitch, wheel loads, hull points per second).
- [x] Find the cause (the spawn drops the craft level; the lowest wheel lands alone and kicks the nose up past the tipping angle).
- [x] `GearSeating.Solve` and `DemoFreePlaySession.SeatOnGear`, wired into both surface-spawn paths.
- [x] `RunwaySeating611Tests`: three planes plus three control planes stay level for 10 s; the solver's cases; a revert is the same as a fresh launch from four states.
- [x] Revert-above-the-runway: tried in the sim, not reproduced; entry updated with what was tried.
- [ ] Acceptance: `dotnet test Periapsis.sln` two `Passed!` lines; sim builds for net8.0 and netstandard2.1; `godot/` builds.
