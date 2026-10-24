# 581 - EVA: the part window of another craft offers the person's actions

Owner report, 2026-10-24 (after plan 575): "On EVA, I get 'not controlled' on the buttons when I try to interact with items."

## Diagnosis

Plan 575 opens the part window of another craft's part on a right click while a person is controlled. The science, repair and repack rows already took the person as actor (`ActorFor` -> `Outside`, plans 405, 430, 452), but every other row in `GetAvailableActions` (`PartActions.cs`) was gated on `isControlled` alone and read "not controlled": panel, antenna, radiator, ladder, drill and bay deploy/retract, lights, converters, engines, and so on. `ExecuteAction` refused everything but science and crew-skill ids with "actions only on controlled vessel".

## Change

- A person outside (`PrimaryKind == Eva`) at another craft's part (`evaOutside`): the deployables the original lets an EVA reach (solar panel, antenna, radiator, telescopic ladder, drill deploy, generic animation bay) are enabled within reach (`ReachRefusal`, the science reach of 1.5 m) and greyed with "too far away" otherwise. `AddDeployToggle` takes the EVA state; `ExecuteAction` lets exactly those ids through for a person outside, with the same reach check, then runs the shared `SetDeployState` path.
- Everything that needs the craft under control (staging, engines, thrust limit, lights, converters, servos, gear, hibernation, ...) stays greyed, with the reason "board the craft to use this" instead of "not controlled" (one rewrite at the end of `GetAvailableActions`; the controlled-vessel texts are unchanged).
- Science (take data, run where an EVA run is allowed, store, collect, review, reset with the scientist level), repair (engineer level) and repack stay on the existing paths.

## Outcome

- Sim tests (`EvaPartWindow581Tests`, install-backed, Science Jr.): a person beside the thermometer sees no "not controlled" row, runs the experiment through `ExecuteAction` on the row's id and takes the data through the Take row; the goo's window offers its run; 60 m away the run row is greyed with "too far away"; every part of the craft, with the person placed beside each, has no row with that reason.
- Harness (`-harness science -science-script kits`, Aeris 4A, low quality, 1280x720): the person stands beside each of the 40 parts and opens its window: 22 buttons, 18 greyed, reasons are only "board the craft to use this", "empty", "no data", "nothing carried"; none says "not controlled". The cockpit's Crew Report runs from the window (enabled), its Review and Reset are enabled and Reset through the window clears the result. Crew Report is not EVA-collectable in the install's data, so Take data through a window is covered by the sim test on the thermometer.
- The kits script's earlier check "the second part's Repair says why it cannot" expects a label text the window does not produce (the reason is the tooltip since plan 535); the repair row's label is plain "Repair" in `DemoFreePlaySession.Breakage.cs`, which this plan does not touch (not run against a baseline); left as it was.
