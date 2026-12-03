# 1660 task: modhost breadth (test temp, aerodynamics mod windows and self-parent, autopilot menu, building-levels mod)

Plan: `1660-modhost-breadth.md`. Branch `1660-modhost-breadth` from `origin/experimental-native-modssupport`, squashed onto it.

## Blocks
- [x] `CorpusCopy.RunRoot` under the test temp root (`run-<pid>-<id>`, deleted at exit, stale runs swept); every modhost test temp folder under it.
- [x] Godot `ExternalGuiLayer.Text` draws every line of a multi-line text.
- [x] Provider puts `Input.PeriapsisPointer` on a pressed control; harness opens the settings drop-down and picks "Stab Aug".
- [x] `Transform.SetParent(self)` is a quiet no-op; a descendant refusal names the parent and calling frames.
- [x] Autopilot menu at start: cause found (the mod's saved global window state in a reused copy); no layer change.
- [x] Building-levels mod: `Stubs/Assembly-CSharp/Facilities.cs`, virtual `GameVariables`, instance on its own object per world; `CustomBarnKitFromDllTests`.
- [ ] The aerodynamics mod's flight model (not feasible this slice; see the plan).

## Runs
- Quick tier (install set, corpus unset): ModHost **36/36**, Data **1,332/1,332**, Sim **6,078/6,079** (1 skipped).
- Whole ModHost project with `PERIAPSIS_MOD_CORPUS`: **117/117** (guard on; 25 min 55 s).
- Census: CustomBarnKit 209/209 references, 60/60 methods (was 125/202, 37/60); total stand-in references 24,205/27,901, methods 66,037/67,964.
- Harness `editor-part-mods -mods-aero-windows` (copy `C:/tmp/modcorpus-copy-1659`): passed, exit 0; `flightDataRows` 34; settings group "Stab Aug";
  0 parent refusals; 6 PNGs incl. `flight-aero-data.png`, `flight-aero-stability-group.png`.
- `--no-incremental`: `Periapsis.sln`, ModHost tests, Godot: 0 warnings.
- After the corpus run one `run-<pid>-*` folder was left (the test host was ended without its exit event [P]); the next run's sweep deletes it.
