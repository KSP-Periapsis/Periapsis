# Task: plan 1733, nested Radial twin rotation

Scope: the editor's surface-mounted Radial twins of wheels (`wheelMed`, the TR-2L), and the harness check that measures them.

1. `sim/Craft/EditorPlacement.cs`: `SurfaceNodeDirection` no longer returns null for a part whose name contains "wheel". Its doc comment says so.
2. `tests/Periapsis.Sim.Tests/EditorRadialMove653Tests.cs`: new test `Nudging_a_wheel_on_a_Radial_girder_pair_turns_its_twin_as_the_reflection_of_it_whichever_one_is_nudged` and the helper `PlaceOn`. Owner's build in synthetic parts (no install needed).
3. `godot/Scripts/Harness/Editor/EditorCheck.Reflection.cs`: mode `wheelnest` (`AddSym638WheelNest`, `MeasureWheelNest`), registered in `AddSym638`.

Do not touch: `TwinLocalDelta` (correct for the flips it is given), the gear and leg exclusion, the ring-turn path, `sim/flight` (agent 1732 works on wheel steering there).

Checks to run:
- `dotnet build godot/Periapsis.Godot.csproj` and the test project, 0 new warnings.
- `dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"` (two `Passed!` lines) plus the targeted filters `Radial`, `Fixes353`, `Symmetr`, `Rover`, `Wheel`.
- `godot.windows.editor.double.x86_64.llvm.mono.console.exe --path godot -- -harness editor-fixes -sym638 wheelnest` (background, `--audio-driver Dummy --max-fps 30`, temporary `-saves`, `-content-settings`, `-game-settings`, `-out`, `PERIAPSIS_KSP_INSTALL` set to the read-only install).
- The screenshot `wheelnest-placed.png` and `wheelnest-nudged.png` in the `-out` folder, looked at by eye.
