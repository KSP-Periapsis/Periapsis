# Plan 777: vessels are told apart by id; launches take the craft's name

**Problem.** A station contract never completed. The owner's quicksave: parameter `excluded: ["Launch Vehicle"]`, the vessel is "Launch Vehicle" (every launch got that name: the launch file was written with a fixed ship name), so a new vessel counted as one that was flying at the accept. Also asked: 4 crew seats; the craft has 0 (probe core), resources 1847/1800 LF and 2258/2200 Ox are fine.

**Change.** `WorldVessel.Pid` (new `World.NewPid`, stamped in `AddVessel`/`ReplaceEntry`/load/staging debris; the primary keeps its pid across staging, docking), saved as `pid`. Contracts key vessels by `VesselObservation.Key` (pid, name for a host with none). Stranded craft by part id. `EditorCraftFiles.WriteLaunch(..., shipName)`. Old saves: name-only exclusions match no pid and are pruned.

**Tests.** `VesselIdentityTests`, `EditorCraftFilesTests`, `Contracts609Tests` (recovery passes part ids, as the game does).
