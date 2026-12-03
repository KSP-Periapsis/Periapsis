# 1708: modhost, the core stage's flameout at circularisation (crossfeed rule; cause not found)

Branch `1708-modhost-mechjeb-core-flameout` from `origin/experimental-native-modssupport` (71fe7a5d, plan 1700). Task doc:
`1708-modhost-mechjeb-core-flameout-task.md`. Follows plan 1700, whose Outcome left the core stage dropping at about 11,964 s with its tanks full.

## Goal
1. Check `fuelCrossFeed` on the core engine and its tanks.
2. Dump each part's crossfeed set and `EngineHasFuel` at the stage change.
3. Fix the crossfeed model to the original's rule: stack nodes crossfeed by default; a part with `fuelCrossFeed` off blocks flow only through itself.
4. Circularisation reaching a periapsis above 70 km.

## Findings [C unless marked]
- **Step 1: the flags are not the cause.** The stock `liquidEngine1-2` (Mainsail) and `Rockomax32_BW` configs have no `fuelCrossFeed` line, so both default to on
  (`GameData/Squad/Parts/FuelTank/RockomaxTanks/Rockomax32.cfg` in the install; the live Mainsail config is not in the corpus, only the zDeprecated copy, which
  also has no line). The stock `Decoupler_2` has no `fuelCrossFeed` line either; its `ModuleToggleCrossfeed` starts off in the craft (`crossfeedStatus = False`).
- **Step 2: the dump (run 2, baseline code, `editor-part-mods -mods-parts 0 -mods-flight-computers 1 -mods-autopilot ascent`, install copy with the stock
  `PartDatabase.cfg`).** At the stage change at 11,940.04 s the Mainsail (`liquidEngine1-2`, inverse stage 7, `ign=True`, `flameout=False`, thrust 1,500 kN) has
  as its crossfeed set the three `Rockomax32_BW` tanks (LF 370/1,440, Ox 453/1,760 each) and itself. `EngineHasFuel()` is therefore true
  (MechJeb's `EngineHasFuel` is `!getFlameoutState && !engineShutdown`, MechJeb2 `PartExtensions.cs` at 2.15.4.0). No part reports `flameout=True` anywhere in the
  report.
- **The stage that dropped the core.** The stage counter was 6 at lift-off (the Mainsail, inverse stage 7, was already lit) and went 4 to 3 at 11,940 s and 3
  to 2 at 11,965 s. The counter-3 stage change fired `Decoupler_2` (inverse stage 3, `crossfeedStatus False`), whose child is the Rockomax32 stack with the lit
  Mainsail. The 17-part list after 11,965 s has no Rockomax32 and no Mainsail.
- **MechJeb's rule that should have stopped it [C, from `MechJeb2/MechJebModuleStagingController.cs` 2.15.4.0].** Before `Stage()`, `OnUpdate` returns if the next
  inverse stage would decouple an active or idle engine or tank (`InverseStageDecouplesActiveOrIdleEngineOrTank`: an unfired decoupler at that inverse stage whose
  `HasActiveOrIdleEngineOrTankDescendant` is true). The Mainsail is `IDLE` or `ACTIVE` (stand-in `force_activate`) with fuel, so the descendant test should hold; the
  decoupler fired anyway.
- **Suspect, not verified [H].** The stand-in names attach nodes after the linked part (`LinkAttachment`: `periapsis_parent_<id>` and `periapsis_child_<id>`), so a
  config node id such as the stock decoupler's `explosiveNodeID = top` is never found. `ModuleDecouplerBase.ExplosiveNode` then falls back to the node toward the
  parent (`FlightComputers.cs`), so MechJeb's "decoupled part" for `Decoupler_2` may be the upper stack, not the lower one the sim dropped. The dump does not print
  the explosive node, so this was not confirmed in a run.
- **The sim is not starving the engine.** `StarvedParts` (the sim's flameout feed) is empty for the Mainsail: the group liveness in `ActiveEngines.IsGroupLive` is true
  while its tanks hold propellant.

## Change (crossfeed rule, step 3)
- `modhost/Stubs/Assembly-CSharp/World.cs` `PeriapsisRebuildCrossfeed`: a parent and child link is cut only when one side blocks (`BlocksFuelFlow`: the part has
  `fuelCrossFeed` off and both a parent and children). Before, any part with the flag off cut its links, so a flagged tank at the top of a stack split off its engine.
  The decoupler and the middle-of-stack case are unchanged.
- `modhost/Runtime/NativeModuleProvider.Autopilot.cs` `DumpActiveVesselParts`: each part's `fuelCrossFeed`, crossfeed set and fuel-line targets (diagnostic).
- Tests (`modhost/Tests/ModAutopilotTests.cs`): the existing decoupler test now fills `children`; new `Crossfeed_off_blocks_only_a_part_fuel_passes_through_not_an_end_tank`.

## Outcome (2026-11-15)
**Step 3 is done; the flameout is NOT fixed and the periapsis is NOT above 70 km.**
- Run 2 (baseline code, the ascent): stage changes at 11,940.04 s, 11,965.11 s, 11,965.64 s; the Mainsail stack drops at 11,965 s with its tanks full.
  Not re-run after the crossfeed change. The change touches no part on the core's path in this craft (every part on it has the flag on), so the same drop is expected [H].
- Tests: ModHost native suite 51 passed, 0 failed (91 skipped: install-backed, no install in the test shell); crossfeed filter 2 passed.
- Quick tier (`dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`): Data 1,349 passed; Sim 6,173 passed, 1 skipped; ModHost native 49 passed. Three
  `Passed!` lines, 0 failed.
- Warnings: `dotnet build Periapsis.sln --no-incremental` and `dotnet build godot/Periapsis.Godot.csproj --no-incremental`: 0 warnings, 0 errors.

## Not done
- The core flameout cause. Next check: print `ExplosiveNode.attachedPart` and `explosiveNodeID` for each decoupler in `DumpActiveVesselParts`, and whether MechJeb's
  `IsUnfiredDecoupler` and `HasActiveOrIdleEngineOrTankDescendant` (MechJeb2 sources not yet read) see the Mainsail under `Decoupler_2`. If the explosive node is
  the parent side, the fix is to map the stock node ids (`node_stack_top` / `_bottom`) to the linked parts rather than fall back to the parent.
- Periapsis above 70 km: not met (it stays at the stage drop; -67 km at its best per plan 1700).
- The MechJeb 2.15.4.0 source was read through the GitHub API (WebFetch) for this plan; it is not in the repository.
