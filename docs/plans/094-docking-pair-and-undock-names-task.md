# 094 task — the docking pair spawns two targeted craft; undocking restores names

Read `docs/plans/094-docking-pair-and-undock-names.md` for context. Read before writing code:

- `AGENTS.md` (hard rules; C# 9 under `unity/`; "A clean console is not a compile check")
- `sim/World/World.cs`: `WorldVessel` (record near the end of the file), `TryDock`, `DecouplerSplit` (both split code
  paths that name pieces `<name>-debris`), `KeepForParts`, `MergeById`, the snapshot restore, and how `ThrustLimits` /
  `EngineModes` are carried everywhere — `DockedNames` follows the same path
- `sim/Craft/DockingMagnet.cs` (`MergeTargetIntoHost`: which two ports become joined, and how)
- `sim/Presentation/PartActions.cs`: `UndockAtPart`, `DockedCutId`, `SplitAtParts`
- `sim/Save/FlightSave.cs`, `sim/Save/FlightVesselSnapshot.cs` (how `PERIAPSIS_ENGINE_MODES` was added in plan 092 —
  copy that)
- `sim/Presentation/DemoFreePlaySession.cs`: `TrySpawnSingleCraftOrbital`, `TrySpawnOrbitalDockingPair` (~3385-3560),
  `TryDockWithTarget`, `SpawnDockingTarget`, the auto-capture path (grep `TryDock`)
- `unity/Assets/Periapsis/Scripts/DemoFreePlayHost.cs` `SpawnOrbitalDockingPair` (~2070) and
  `ResolveDockingPairCraftPath`; callers in `SettingsUI.cs` (~255) and `Tools/DockingTool.cs` (~31); and whatever key
  (F5) or other caller reaches the single-craft spawn (grep the host and input code)
- `PeriapsisHarness.cs`: `DockLonePortAt`, `ExecutePartAction`, `DescribeStaging`, `Quicksave`/`Quickload` (style to copy)
- Tests to copy: grep `tests/` for `TryDock` and `UndockHere`

## Milestone 1 — names (sim)

- `WorldVessel` gains `DockedNames` (`IReadOnlyDictionary<string,string>?`, port part id → vessel name the port arrived
  with; sparse). Carried by every split/merge/restore exactly like `ThrustLimits` (`KeepForParts`; merges union).
- `World.TryDock`: record the host port's id → host name and the target port's id → target name, without overwriting
  an existing record for either port. Identify the two ports from `DockingMagnet.MergeTargetIntoHost` (expose what it
  joined if needed, rather than guessing by proximity).
- Undock: `PartActions.UndockAtPart` → the split must name the piece that `DecouplerSplit` creates (not the root piece)
  from the record of its own port on the cut edge; the root piece keeps its current name. Add an optional parameter to
  the split path for this (e.g. a name per cut part id) rather than renaming afterwards by index guessing. Drop both cut
  ports' records from both pieces. With no record, behaviour is today's (`-debris`).
- Flight saves: write/read `DockedNames` beside the plan-092 keys (format: `portId=name` pairs; names may contain
  spaces and `-`, so choose an escaping that round-trips commas and `=` — test it with a name containing both).
- Tests (`tests/Periapsis.Sim.Tests/DockNames094Tests.cs`): dock A+B then undock at either port → vessels named A and B;
  A+B docked then C docked to B's other port, undock C → C, then undock B → B; a vessel with no records undocks to
  `<name>-debris`; save/load while docked then undock → names restored; a decoupler split of a docked vessel keeps
  each record on the piece that holds that port.
- `dotnet test Periapsis.sln` green. Do not run sync-plugins, do not use the Unity Editor. Stop and report.

## Milestone 2 — pair spawn and harness

- `DemoFreePlayHost`: `SpawnOrbitalDockingPair` calls `Session.TrySpawnOrbitalDockingPair` and keeps the same
  bookkeeping after it (flight mode, frozen = false, hub camera exit, focus); a new `SpawnSingleOrbital` keeps today's
  single-craft body; whatever was calling the single path *on purpose* (F5 per plan 034 — find it) calls
  `SpawnSingleOrbital`; `SettingsUI` and `DockingTool` "orbit pair" call the pair. Every doc comment states what the
  method does.
- Harness: `SpawnDockingPair()` (through the host method, like the button), `DescribeVessels()` (index, name, kind,
  part count, distance to the primary, which is the target), `DockReport(double seconds)` (steps the session at 0.02 s,
  calls `TryDockWithTarget` when the target is within `DockMaxDistanceMetres`, prints distance and relative speed every
  2 s and the result), `UndockAt(string partNameOrId)` (through `PartActions` / the UI path, returns the vessel list
  after).
- Offline C# 9 compile check of `unity/Assets/**/*.cs` per AGENTS.md against netstandard2.1 DLLs built into a temp
  folder (not `Plugins/`); grep changed unity `.cs` files for lines starting with a quote. Do not run sync-plugins; do
  not use the Editor. `dotnet test` green. Stop and report.

## Conventions

- No trademarks in prose or identifiers; vessel names in tests are made up.
- Epsilon comparisons for doubles.
- Do not commit.
