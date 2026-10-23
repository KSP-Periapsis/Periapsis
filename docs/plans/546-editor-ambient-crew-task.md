# Task 546: ambient crew figures and vehicles in the vessel-editor buildings

Implemented by the planning agent directly (owner pre-approval); see `546-editor-ambient-crew.md` for the changes, the `[H]` choices and the Outcome.

Acceptance:

- `dotnet test --filter EditorAmbientCrew` (Data, with `PERIAPSIS_KSP_INSTALL`) and `--filter AmbientWalker` (Sim) green; the full `dotnet test Periapsis.sln` prints two `Passed!` lines.
- `-harness editor-ambient` (temp `-saves`, `-content-settings`, `-game-settings`; `--audio-driver Dummy`) passes at `PERIAPSIS_QUALITY=0` for all three levels of both buildings; a normal-quality run with `PERIAPSIS_AMBIENT_TIERS=1` and `=3` takes the pictures.
- The frame cost with `PERIAPSIS_FRAME_PROF=1`, the figures on against `PERIAPSIS_EDITOR_AMBIENT=off` in one `-out` folder (the second run reads the first's cameras), is within a few milliseconds in a view of the busiest cluster.
- Sim builds for net8.0 and netstandard2.1; `godot/` builds.
