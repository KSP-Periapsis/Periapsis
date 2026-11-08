# Plan 1569: a craft that leaves a small moon's sphere inside one long rails jump

**Branch:** `1569-soi-exit-in-rails-jump`. Task doc: `1569-soi-exit-in-rails-jump-task.md`.
**Fixes:** the known-bugs entry "A craft that leaves a small moon's sphere inside one long rails jump is re-placed with the bodies at the jump's end" (deleted from `known-bugs.md`).

## Problem (measured)

Plan 1558 cuts a long rails jump (`deltaTime > maxStep`, bodies with ephemerides) at the first sphere **entry** (`World.EarliestSoiEntry`, `ForwardOrbitPath.TryFindSoiEntry`, children only). An **exit** was not cut: `AdvanceRailsCore` steps with the body places of the jump's end, so a craft inside a moon's sphere that leaves it during the jump was re-elementised about the parent with the moon where it is at the end, not where it was at the exit. The moon moves up to hundreds of km over the jump at high warp (more than its own sphere), so the craft got the wrong state about the parent. Test fixture: a craft leaving the 2.2e6 m sphere after about an hour, carried in one jump of 6e4 or 1.2e5 s, ended off the orbit that 60 s steps give in 3 of 3 cases.

## Change

`World.EarliestSoiEntry` also asks `PatchedPropagation.TryNextChange` (plan 1562's sphere trace and bisection, bodies at their ephemeris places) for a vessel whose dominant body has a parent, and takes the earlier of the two times. The existing cut then stops the clock at the exit, the step there uses the bodies' places at that time, and the rest of the jump follows from the new body. No second walk; `PatchedPropagation.cs` is not changed.

## Tests

`SoiEncounterSearchTests.A_craft_that_leaves_the_small_moons_sphere_inside_one_long_jump_ends_on_the_orbit_small_steps_give` (three cases: 450 and 800 m/s, 6e4 and 1.2e5 s): one `AdvanceRails` jump against 60 s steps ends in the home body's sphere with the same semi-major axis (within 1 %) and eccentricity (within 0.01). Without the change 3 of 3 fail.

## Outcome

The quick tier and the targeted tests pass (see the task doc for the counts).
