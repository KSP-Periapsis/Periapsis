# Task 738 - launch window readout

Read `docs/plans/738-pad-target-window.md`. Done in one pass by the planning agent (owner-approved). Acceptance: the full run `dotnet test Periapsis.sln` with `PERIAPSIS_KSP_INSTALL` set prints two `Passed!` lines; `godot/` builds; `-harness padtarget` passes at 1152x648 and 1600x900 with the readout inside the screen.
