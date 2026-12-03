# 1713: modhost, the decoupler's explosive node and the core stage's dry tanks at circularisation

Branch `1713-modhost-decoupler-explosive-node` from `origin/experimental-native-modssupport` (993e73ff, plan 1708). Task doc:
`1713-modhost-decoupler-explosive-node-task.md`. Follows plan 1708 (crossfeed rule; core flameout cause not found).

## Goal
1. Give the stand-in's parts their real attach node ids (`top`, `bottom`, ... from the part config), linked to the parts attached there, so a
   decoupler's `explosiveNodeID` resolves as in the original.
2. Read MechJeb's `IsUnfiredDecoupler` and `HasActiveOrIdleEngineOrTankDescendant` and confirm what they need.
3. Dump `ExplosiveNode.attachedPart` and `explosiveNodeID` per decoupler at each stage change.
4. Ascent, then circularisation to a periapsis above 70 km. Landing on the Mun only if time allows.

## Findings [C unless marked]
- **The explosive-node suspicion does not change MechJeb's decision on this craft.** The stand-in named its links `periapsis_parent_<id>` and
  `periapsis_child_<id>`, so `explosiveNodeID = top` resolved to nothing and `ModuleDecouplerBase.ExplosiveNode` fell back to the node toward the
  parent. Run 1 dump (`STAGE` lines): the stock `top` node of `Decoupler_2` (inverse stage 3) names `liquidEngine2-2_v2` (the parent), so
  `parentSide=True`, with `explosiveNodeID=top`. Run 2, with the real node ids (`top->liquidEngine2-2_v2#17`, `bottom->Rockomax32_BW#19`): the same
  `parentSide=True`. In both runs the decoupler's own subtree is what would drop, and MechJeb's `IsUnfiredDecoupler` returns the decoupler itself
  (`decoupledPart == part.parent` rule, `PartExtensions.cs` 2.15.4.0). The fallback and the real id give the same answer; the premise that MechJeb
  sees the wrong side is refuted for this craft.
- **MechJeb's guard, read from `MechJebModuleStagingController.cs` 2.15.4.0.** `OnUpdate` returns before `Stage()` when
  `InverseStageDecouplesActiveOrIdleEngineOrTank(currentStage - 1)` and not `InverseStageReleasesClamps`. That test needs an unfired decoupler at the
  inverse stage whose subtree has a part with `State == ACTIVE || IDLE` and `EngineHasFuel()`, or an engine's propellant in the part's tank.
  `EngineHasFuel()` is `!getFlameoutState && !engineShutdown`.
- **The decoupler did not fire while the Mainsail had fuel. The Mainsail had none.** Run 2 `STAGE` line at the drop (`11968.0`, stage counter 4 to 3):
  `liquidEngine1-2@7+ign+out`, that is `flameout=True`, so `EngineHasFuel()` is false and the guard lets the decoupler go (MechJeb drops a dead
  stack by design). The per-part propellant at the last dump before the drop (`11940.01`, run 2):
  each of the three `Rockomax32_BW` under the Mainsail held LF 432/1440 and Ox 528/1760 (1,296 LF and 1,584 Ox), the Mainsail's whole crossfeed set.
  From 11940.0 to 11963.5 the pools fell from LF 2,015 to 972 and Ox 2,463 to 1,188 (run 1 trace): about 45 LF/s and 55 Ox/s, consistent with the
  stock Mainsail's propellant ratio [P: not checked against a stock flow model; the sim was not changed here]. 1,296 LF at 45 LF/s lasts about 29 s, so the core ran dry at about 11,965 s during the
  circularisation burn that started at 11,917 s.
- **The stage counter is consistent.** `Vessel.currentStage` is 8 on the pad (`partsAtEngage`), 7 after the launch press, and then one per MechJeb
  `ImmediateStage` (the stage request log). The sim's `CurrentStage` is one lower (7 at engage) and fires the stage of the same number on each press,
  as MechJeb's `currentStage - 1` expects. No counter fault was found.
- **Run 1 (node ids on the editor path only, the flight path still `periapsis_*`):** the flight links come from `ExternalPartRequest` (`Adopt`), so
  the editor-path change alone did not reach the flight. Apoapsis 590 km, periapsis -275 km at the end; flight report "command part is gone" at 11,995 s.
- **Run 2 (node ids on both paths):** `an=` shows `top`, `bottom`, `direct` and surface links as the craft names them. Apoapsis 483 km, periapsis
  -359 km at the end (`flightClockStoppedAt` 11,990 s). The core still flamed out at 11,968 s, and the upper stage (`liquidEngine2-2_v2`, 250 kN, its
  Rockomax16 full at LF 720 / Ox 880) ignited at 11,968.5 s and burned, but the orbit did not come up.

## Change
- `sim/World/ExternalModules.cs`: `ExternalEditorCraftPart.ParentNodeKey` / `ChildNodeKey` (from the draft's entry keys; stack links only);
  `ExternalPartRequest.AttachLinks` (each part's own node and the other part's id, from `CraftAssemblyPart.AttachLinks`).
- `sim/Presentation/DemoFreePlaySession.ExternalModules.cs`: fills `AttachLinks` from the craft's attach links.
- `modhost/Runtime/NativeModuleProvider.cs`: `EnsureConfigAttachNodes` (the part's `node_stack_*` config nodes named as the original names them,
  `top`, `bottom`, ..., unlinked), called on the editor and flight paths; `LinkAttachment` uses the named nodes when both are unlinked and falls back
  to the `periapsis_*` links otherwise; `Adopt` passes the nodes the craft names (`NodeHolding`).
- `modhost/Runtime/NativeModuleProvider.Autopilot.cs`: `DumpActiveVesselParts` adds each part's attach nodes (`an=`) and each decoupler's explosive
  node (`dec=`: id, the part it names, parent side, fired, staging flags, stage). Diagnostic.
- `modhost/Tests/ModAutopilotTests.cs`: `Craft_link_by_config_node_ids_makes_a_decoupler_explosive_node_the_top_one`.

## Outcome (2026-11-15)
**The explosive-node fix is in and works, but it does not change the flight, and the periapsis is NOT above 70 km.**
- Runs (`editor-part-mods -mods-parts 0 -mods-flight-computers 1 -mods-autopilot ascent`, install copy with the stock `PartDatabase.cfg`):
  run 1 (editor-path ids only) and run 2 (both paths). Run 2 end: apoapsis 483,373 m, periapsis -359,347 m.
- The decision the premise named is not what happened: the core's Mainsail was flamed out, so MechJeb's guard passed.
- Tests: new test passes; `Periapsis.ModHost.Native.Tests` 52 passed, 0 failed (93 skipped: install-backed, no install in the test shell).
- Warnings: see the hand-back.

## Not done
- **The circularisation propellant.** The core stage carries about 1,300 LF and 1,600 Ox at 11,940 s (the three `Rockomax32_BW`) and runs dry in about
  29 s at the Mainsail's flow. Either the ascent spends too much of the core's fuel before apoapsis (the core had burned about 3,000 LF by 11,940 s), or
  the circularisation should use the upper stage (`liquidEngine2-2_v2` with the Rockomax16, full) earlier. Not investigated in this plan; it is the next
  check: the ascent's propellant per phase, and whether MechJeb's circularisation takes the core stage's remaining fuel as the budget.
- The periapsis above 70 km: not met. The Mun landing: not attempted (depends on the orbit).
- The install-backed modhost tests were not run (no install in the test shell).
