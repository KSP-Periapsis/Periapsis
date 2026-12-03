# 1827: KER's flight fuel pool per stage (continues 1825)

**Status:** partial. A real parity gap in the fuel-line links is fixed (flight lookups now equal the editor's). It does **not** close the KER gap: the flight total moved from 3,652 m/s to 3,465 m/s, further from the editor's 6,662 m/s. Do not merge on its own; the open question below decides the next step.

## What was measured

`editor-part-mods -mods-flight-computers`, Kerbal X on the pad, `-mods` = the 51 non-stock folders of `KSP-modtest` (Squad and SquadExpansion excluded, loose files excluded), `PERIAPSIS_MODHOST_NATIVE=1`, `-mod-log info`, `--max-fps 30`, `--audio-driver Dummy`. The run's own check fails on "no mod exception: 314" from other mods (not KER), as in plan 1823.

Run folders: `C:/tmp/p1827-run2` (before the fix, reproduces 1825 exactly), `C:/tmp/p1827-run4` (after the fix, with the one-second parts dump).

## Per-stage before and after (KER's simulation, deltaV m/s, fuel = resource mass t)

| KER stage | Editor dV | Editor fuel | Flight before dV | Flight before fuel | Flight after dV | Flight after fuel |
|---|---|---|---|---|---|---|
| 2 | 2,553 | 8.0 | 667 (isp 91) | 8.0 | 667 (isp 91) | 8.0 |
| 3 | 0 | 15.2 | 0 | 15.2 | 0 | 15.2 |
| 4 | 3,035 (thrust 1,500 kN) | 48.0 | 0 (no thrust) | 28.0 | 0 (no thrust) | 28.0 |
| 5 | 420 | 12.0 | 0 (no thrust) | 33.6 | 0 | 33.6 |
| 6 | 351 | 12.0 | 2,012 | 44.4 | 0 | 39.1 |
| 7 | 302 | 12.0 | 973 | 39.6 | 2,798 | 84.0 |
| **Sum** | **6,662** | | **3,652** | | **3,465** | |

Stage 4 has no thrust in flight either before or after the fix, while the editor's stage 4 fires a 1,500 kN engine. Stage 7's pool in flight is 84.0 t after the fix, against 12.0 t in the editor.

## What differs, part by part (`editorShipParts` against `partsAtFlightStart` and `partsFlightOneSecond`)

- **Parts and flags: equal** (name, stage, parent, `fuelCrossFeed`, resources, engine state), as plan 1825 found.
- **`fuelLookupTargets`: differs, now fixed.** Editor: 11 parts with a non-empty list (each fuel line lists the part it feeds, and each fed part lists the line's parent). Flight before the fix: 2 (the two stage-5 radial tanks). The cause: `LinkFlightPart` compared each pair once, when its second part arrived, and only linked a fed part when the line's parent was already known. A line whose parent came later never linked. Flight after the fix: 11, the same entries (checked by part index: the flight `#n` is the editor `@(n-1)`).
- **`crossfeedPartSet`: differs, not changed.** Editor: every part's set is the whole 73-part vessel (`PeriapsisJoinCrossfeed`, never rebuilt in the editor). Flight: each part's set is its crossfeed group from `PeriapsisRebuildCrossfeed` (plan 1686): the stack above the stage-3 decoupler is one set, and the decoupler (crossfeed off) is alone. The flight sets are what made the stage-7 pool 84 t after the lookup fix.
- **Attach nodes and decouplers:** not compared in this plan; plan 1825 reports them equal except the `periapsis_*` labels.

## Fix (kept, does not reach the KER total yet)

- `modhost/Runtime/NativeModuleProvider.cs`: `LinkFlightPart` calls `LinkFuelLines(vesselKey)` after the pair loop, which links every fuel line of the vessel that has a fed part, both sides, as the editor's loop does (`LinkFuelLineLookups`, a public static pure helper, idempotent).
- `modhost/Tests/FuelLineLookupTests.cs`: three tests (a line and its fed part are linked both ways; a parent linked after the first pass is picked up by the next; a second pass adds nothing and a missing fed part is skipped). All pass.
- `godot/Scripts/Harness/Editor/EditorCheck.FlightComputers.cs`: a probe `partsFlightOneSecond` (the flight parts' sets and lookups one second into the flight, `DumpActiveVesselParts`).

## Open question (what decides the next step)

Editor KER draws 12 t for stage 7, with each stage-7 engine drawing about one tank (the six radial tanks at 2.0 t each, plus the big engine). Flight KER now draws the whole stack (84 t) for the same engines, after the lookups match. So either KER reads `crossfeedPartSet` in flight (and not in the editor), or it reads something else that differs between the two paths. The brief's source route was not reachable: GitHub raw and WebFetch return 404 for the KerbalEngineer repository from this sandbox, so KER's source-set and drain rules were not read. The next step needs that source (or the owner's guidance on which KER call sites to trust) before the crossfeed-set question can be decided. Changing the editor's whole-vessel set to match the flight groups is not a candidate without it.

## Tests and builds

- `dotnet build godot/Periapsis.Godot.csproj`: 0 warnings, 0 errors (before and after the fix).
- `dotnet test modhost/Tests/...` `FuelLineLookupTests`: 3 of 3 passed.
- Quick tier (`PERIAPSIS_KSP_INSTALL` at the reference install, `dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`): Data 1,334 passed and 1 failed, ModHost.Native 141 passed, Sim 6,188 passed and 1 skipped. The failure is `ModSetTests.The_list_round_trips_through_text_argument_and_file`; it passes when run alone (`tests/Periapsis.Data.Tests`, 1 of 1) and is not touched by this change, so it reads as a flake under the parallel run.
- 0 build warnings in the quick-tier build.
